using Application.Common.Exceptions;
using Application.DTOs.Permissions;
using Application.Interfaces.Permissions;
using Domain.Entities;
using Domain.Helper;
using Infrastructure;
using Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Application.Interfaces.Rbac;

namespace Application.Services.Permissions
{
    public class PermissionService : IPermissionService
    {
        private readonly ApplicationDbContext _context;
        private readonly IMemoryCache _cache;
        private readonly IRbacAuditService _audit;

        private static readonly TimeSpan CacheTtl = TimeSpan.FromMinutes(10);

        public PermissionService(ApplicationDbContext context, IMemoryCache cache, IRbacAuditService audit)
        {
            _context = context;
            _cache = cache;
            _audit = audit;
        }

        // ==================================================================
        // CENTRAL AUTHORIZATION ENGINE
        // ==================================================================

        public async Task<IReadOnlyList<string>> GetUserPermissionsAsync(string? userId)
        {
            if (string.IsNullOrEmpty(userId))
                return Array.Empty<string>();

            var set = await GetPermissionSetAsync(userId);

            // The MVC layer (IPermissionContext) builds its allow-list from
            // this method, so the security-administration bootstrap must be
            // reflected here too - otherwise the API would allow the
            // System Configurator while the MVC page gate still said "no".
            if (await SecurityBootstrap.IsSystemConfiguratorAsync(_context, userId))
            {
                set = new HashSet<string>(set, StringComparer.OrdinalIgnoreCase);
                foreach (var feature in SecurityBootstrap.FeatureCodes)
                    foreach (var action in Actions.All)
                        set.Add(Key(feature, action));
            }

            return set.OrderBy(x => x).ToList();
        }

        public async Task<bool> HasPermissionAsync(string? userId, string featureCode, string action)
        {
            if (string.IsNullOrEmpty(userId) || string.IsNullOrEmpty(featureCode) || string.IsNullOrEmpty(action))
                return false;

            // Security-administration bootstrap (see SecurityBootstrap).
            if (SecurityBootstrap.Covers(featureCode) && await SecurityBootstrap.IsSystemConfiguratorAsync(_context, userId))
                return true;

            var set = await GetPermissionSetAsync(userId);
            return set.Contains(Key(featureCode, action));
        }

        public Task<bool> CanViewAsync(string? userId, string featureCode) => HasPermissionAsync(userId, featureCode, Actions.View);
        public Task<bool> CanCreateAsync(string? userId, string featureCode) => HasPermissionAsync(userId, featureCode, Actions.Create);
        public Task<bool> CanEditAsync(string? userId, string featureCode) => HasPermissionAsync(userId, featureCode, Actions.Edit);
        public Task<bool> CanDeleteAsync(string? userId, string featureCode) => HasPermissionAsync(userId, featureCode, Actions.Delete);
        public Task<bool> CanApproveAsync(string? userId, string featureCode) => HasPermissionAsync(userId, featureCode, Actions.Approve);

        private static string Key(string featureCode, string action) => $"{featureCode}:{action}";

        // One query per user per cache window (not one per button/check):
        // User -> UserRoles -> Role(active) -> RolePermissions(IsAllowed)
        // -> Permission(active) projected to Feature+Action, DISTINCT.
        private async Task<HashSet<string>> GetPermissionSetAsync(string userId)
        {
            if (_cache.TryGetValue(PermissionCache.KeyFor(userId), out HashSet<string>? cached) && cached != null)
                return cached;

            var rows = await (
                from ur in _context.UserRoles.AsNoTracking()
                join r in _context.Roles.AsNoTracking().Where(x => x.IsActive) on ur.RoleId equals r.Id
                join rp in _context.RolePermissions.AsNoTracking().Where(x => x.IsAllowed) on ur.RoleId equals rp.RoleId
                join p in _context.Permissions.AsNoTracking().Where(x => x.IsActive) on rp.PermissionId equals p.Id
                where ur.UserId == userId
                select new { p.FeatureId, p.Action }
            ).Distinct().ToListAsync();

            var set = rows
                .Where(x => !string.IsNullOrEmpty(x.FeatureId) && !string.IsNullOrEmpty(x.Action))
                .Select(x => Key(x.FeatureId, x.Action))
                .ToHashSet(StringComparer.OrdinalIgnoreCase);

            // Hierarchical menu gate: features under a module whose own View is
            // not held are unavailable (their saved settings are preserved).
            var viewCodes = set.Where(k => k.EndsWith(":View", StringComparison.OrdinalIgnoreCase))
                               .Select(k => k.Substring(0, k.Length - ":View".Length))
                               .ToHashSet(StringComparer.OrdinalIgnoreCase);
            var blocked = await MenuGate.BlockedCodesAsync(_context, viewCodes);
            if (blocked.Count > 0)
                set = set.Where(k => { var i = k.LastIndexOf(':'); return i < 0 || !blocked.Contains(k.Substring(0, i)); })
                         .ToHashSet(StringComparer.OrdinalIgnoreCase);

            _cache.Set(PermissionCache.KeyFor(userId), set, new MemoryCacheEntryOptions()
                .SetAbsoluteExpiration(CacheTtl)
                .AddExpirationToken(PermissionCache.GetChangeToken()));

            return set;
        }

        // ==================================================================
        // PERMISSION MASTER (UI-driven CRUD). Permissions are created ONLY
        // here - there is no seeder. Uniqueness is FeatureId(code) + Action,
        // enforced here and by UX_Permissions_Feature_Action.
        // ==================================================================

        public async Task<List<PermissionFeatureLookupDto>> GetFeatureLookupAsync(string actingUserId)
        {
            await EnsurePermissionAsync(actingUserId, Actions.View);

            return await _context.AppFeatures.AsNoTracking()
                .Where(f => f.IsActive && !f.IsDeleted)
                .OrderBy(f => f.Module).ThenBy(f => f.Name)
                .Select(f => new PermissionFeatureLookupDto { Id = f.Id, Code = f.Code, Name = f.Name, Module = f.Module, ParentId = f.ParentFeatureId, Icon = f.Icon })
                .ToListAsync();
        }

        public async Task<List<PermissionListDto>> GetAllAsync(string actingUserId)
        {
            await EnsurePermissionAsync(actingUserId, Actions.View);

            var permissions = await _context.Permissions.AsNoTracking()
                .Where(x => !x.IsDeleted)
                .OrderBy(x => x.FeatureId).ThenBy(x => x.Action)
                .ToListAsync();

            // First feature per Code (AppFeatures.Code isn't guaranteed unique).
            var features = (await _context.AppFeatures.AsNoTracking()
                    .Where(x => !x.IsDeleted)
                    .Select(x => new { x.Id, x.Code, x.Name })
                    .ToListAsync())
                .GroupBy(x => x.Code)
                .ToDictionary(g => g.Key, g => g.First());

            var roleCounts = await _context.RolePermissions.AsNoTracking()
                .Where(x => !x.IsDeleted && x.IsAllowed)
                .GroupBy(x => x.PermissionId)
                .Select(g => new { PermissionId = g.Key, Count = g.Count() })
                .ToDictionaryAsync(x => x.PermissionId, x => x.Count);

            return permissions.Select(p =>
            {
                features.TryGetValue(p.FeatureId ?? "", out var f);
                return new PermissionListDto
                {
                    Id = p.Id,
                    Name = p.Name,
                    Code = p.Code,
                    Module = p.Module,
                    FeatureId = p.FeatureId,
                    FeatureRefId = f?.Id,
                    FeatureName = f?.Name ?? p.FeatureId,
                    Action = p.Action,
                    Description = p.Description,
                    IsActive = p.IsActive,
                    RoleCount = roleCounts.TryGetValue(p.Id, out var rc) ? rc : 0,
                    CreatedOn = p.CreatedOn,
                    ModifiedOn = p.ModifiedOn
                };
            }).ToList();
        }

        public async Task<PermissionDto> GetByIdAsync(string id, string actingUserId)
        {
            await EnsurePermissionAsync(actingUserId, Actions.View);

            var p = await _context.Permissions.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id && !x.IsDeleted);
            if (p == null) return null;

            var feature = await _context.AppFeatures.AsNoTracking()
                .Where(f => f.Code == p.FeatureId && !f.IsDeleted)
                .Select(f => new { f.Id, f.Name })
                .FirstOrDefaultAsync();

            return new PermissionDto
            {
                Id = p.Id,
                Name = p.Name,
                Code = p.Code,
                Module = p.Module,
                FeatureId = feature?.Id ?? p.FeatureId,
                FeatureName = feature?.Name,
                Action = p.Action,
                Description = p.Description,
                DisplayOrder = p.DisplayOrder,
                IsActive = p.IsActive
            };
        }

        public async Task<string> CreateAsync(PermissionDto dto, string actingUserId)
        {
            await EnsurePermissionAsync(actingUserId, Actions.Create);

            var (feature, action) = await ValidateAsync(dto);

            if (await _context.Permissions.AnyAsync(x => !x.IsDeleted && x.FeatureId == feature.Code && x.Action == action))
                throw new BadRequestException("This permission already exists for the selected feature and action.", "PERMISSION_DUPLICATE");

            var code = $"{feature.Code}_{action}".ToUpperInvariant();
            if (await _context.Permissions.AnyAsync(x => !x.IsDeleted && x.Code == code))
                throw new BadRequestException("This permission already exists for the selected feature and action.", "PERMISSION_DUPLICATE");

            var entity = new Permission
            {
                Id = IDManager.GetNewId(new Permission()),
                Name = dto.Name.Trim(),
                Code = code,
                Module = string.IsNullOrWhiteSpace(dto.Module) ? feature.Module : dto.Module.Trim(),
                FeatureId = feature.Code,
                Action = action,
                Description = string.IsNullOrWhiteSpace(dto.Description) ? null : dto.Description.Trim(),
                DisplayOrder = dto.DisplayOrder,
                IsActive = dto.IsActive,
                TenantId = feature.TenantId,
                CreatedBy = actingUserId,
                CreatedOn = DateTime.UtcNow
            };

            await _context.Permissions.AddAsync(entity);
            await SaveWithDuplicateGuardAsync();

            PermissionCache.Reset();
            await _audit.LogAsync("Permission", entity.Id, "Created", null,
                $"{entity.Code} ({entity.FeatureId}/{entity.Action})", actingUserId);

            return entity.Id;
        }

        // All-or-nothing bulk create: every row is re-validated here (the UI's
        // checks are only a convenience), all problems are reported together,
        // and the whole set is inserted by ONE SaveChanges (a single DB
        // transaction) so either every permission is created or none is.
        public async Task<CreatePermissionsMatrixResultDto> CreateMatrixAsync(CreatePermissionsMatrixRequestDto request, string actingUserId)
        {
            await EnsurePermissionAsync(actingUserId, Actions.Create);

            const int MaxCombos = 2000;
            var featureIds = (request?.FeatureIds ?? new List<string>()).Where(x => !string.IsNullOrWhiteSpace(x)).Select(x => x.Trim()).Distinct().ToList();
            var rawActions = (request?.Actions ?? new List<string>()).Where(x => !string.IsNullOrWhiteSpace(x)).Select(x => x.Trim()).ToList();
            if (featureIds.Count == 0) throw new BadRequestException("Select at least one feature.", "PERMISSION_BULK_INVALID");
            if (rawActions.Count == 0) throw new BadRequestException("Select at least one action.", "PERMISSION_BULK_INVALID");

            // Actions must be known actions (canonical casing), no duplicates.
            var actions = new List<string>();
            foreach (var a in rawActions)
            {
                var canon = Actions.All.FirstOrDefault(x => string.Equals(x, a, StringComparison.OrdinalIgnoreCase));
                if (canon == null) throw new BadRequestException($"'{a}' is not a valid action.", "PERMISSION_ACTION_INVALID");
                if (!actions.Contains(canon)) actions.Add(canon);
            }
            if (featureIds.Count * actions.Count > MaxCombos)
                throw new BadRequestException($"You can create at most {MaxCombos} permissions at a time.", "PERMISSION_BULK_INVALID");

            var features = await _context.AppFeatures.AsNoTracking()
                .Where(f => featureIds.Contains(f.Id) && !f.IsDeleted && f.IsActive).ToListAsync();
            if (features.Count != featureIds.Count)
                throw new BadRequestException("One or more selected features were not found or are inactive.", "PERMISSION_FEATURE_INVALID");

            var codes = features.Select(f => f.Code).ToList();
            var existing = (await _context.Permissions.AsNoTracking()
                    .Where(p => !p.IsDeleted && codes.Contains(p.FeatureId))
                    .Select(p => new { p.FeatureId, p.Action }).ToListAsync())
                .Select(p => (p.FeatureId + "|" + p.Action).ToUpperInvariant()).ToHashSet();

            var fmt = request!.NameFormat == "{Feature} {Action}" ? "{Feature} {Action}" : "{Feature} - {Action}";
            var now = DateTime.UtcNow;
            var rows = new List<Permission>();
            int candidates = 0, skipped = 0;

            foreach (var f in features)
                foreach (var a in actions)
                {
                    candidates++;
                    if (existing.Contains((f.Code + "|" + a).ToUpperInvariant())) { skipped++; continue; }
                    var name = fmt.Replace("{Feature}", f.Name).Replace("{Action}", a);
                    if (name.Length > 150) name = name.Substring(0, 150);
                    rows.Add(new Permission
                    {
                        Id = IDManager.GetNewId(new Permission()),
                        Name = name,
                        Code = $"{f.Code}_{a}".ToUpperInvariant(),
                        Module = f.Module,
                        FeatureId = f.Code,
                        Action = a,
                        Description = request.GenerateDescription ? $"Allows user to {a.ToLowerInvariant()} {f.Name.ToLowerInvariant()} records" : null,
                        DisplayOrder = 0,
                        IsActive = request.IsActive,
                        TenantId = f.TenantId,
                        CreatedBy = actingUserId,
                        CreatedOn = now
                    });
                }

            if (rows.Count > 0)
            {
                await _context.Permissions.AddRangeAsync(rows);
                try { await SaveWithDuplicateGuardAsync(); }   // single SaveChanges = one transaction
                catch
                {
                    foreach (var r in rows) _context.Entry(r).State = EntityState.Detached;
                    throw;
                }
                PermissionCache.Reset();
                foreach (var r in rows)
                    await _audit.LogAsync("Permission", r.Id, "Created", null, $"{r.Code} ({r.FeatureId}/{r.Action}) [bulk-matrix]", actingUserId);
            }

            return new CreatePermissionsMatrixResultDto { Candidates = candidates, Created = rows.Count, SkippedExisting = skipped, Failed = 0 };
        }

        public async Task<CreatePermissionsBulkResultDto> CreateBulkAsync(CreatePermissionsBulkRequestDto request, string actingUserId)
        {
            await EnsurePermissionAsync(actingUserId, Actions.Create);

            const int MaxItems = 200;
            if (request == null || string.IsNullOrWhiteSpace(request.FeatureId))
                throw new BadRequestException("Please select a feature.", "PERMISSION_BULK_INVALID");
            if (request.Items == null || request.Items.Count == 0)
                throw new BadRequestException("Select at least one action.", "PERMISSION_BULK_INVALID");
            if (request.Items.Count > MaxItems)
                throw new BadRequestException($"You can create at most {MaxItems} permissions at a time.", "PERMISSION_BULK_INVALID");

            var feature = await _context.AppFeatures.AsNoTracking()
                .FirstOrDefaultAsync(x => x.Id == request.FeatureId && !x.IsDeleted && x.IsActive);
            if (feature == null)
                throw new BadRequestException("The selected feature was not found or is inactive.", "PERMISSION_FEATURE_INVALID");

            var errors = new List<BulkPermissionErrorDto>();
            void Err(string action, string field, string code, string message)
                => errors.Add(new BulkPermissionErrorDto { Action = action ?? "", Field = field, Code = code, Message = message });

            // One query each for existing actions and existing codes (no per-row queries).
            var existingActions = (await _context.Permissions.AsNoTracking()
                    .Where(x => !x.IsDeleted && x.FeatureId == feature.Code)
                    .Select(x => x.Action).ToListAsync())
                .ToHashSet(StringComparer.OrdinalIgnoreCase);

            var candidateCodes = request.Items
                .Where(i => !string.IsNullOrWhiteSpace(i?.Action))
                .Select(i => $"{feature.Code}_{i.Action.Trim()}".ToUpperInvariant())
                .Distinct().ToList();
            var existingCodes = (await _context.Permissions.AsNoTracking()
                    .Where(x => !x.IsDeleted && x.Code != null && candidateCodes.Contains(x.Code))
                    .Select(x => x.Code).ToListAsync())
                .ToHashSet(StringComparer.OrdinalIgnoreCase);

            var seenActions = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var rows = new List<Permission>();
            var now = DateTime.UtcNow;

            foreach (var item in request.Items)
            {
                var rawAction = item?.Action?.Trim();
                if (string.IsNullOrEmpty(rawAction)) { Err("", "Action", "REQUIRED", "An action is required."); continue; }

                var action = Actions.All.FirstOrDefault(a => string.Equals(a, rawAction, StringComparison.OrdinalIgnoreCase));
                if (action == null) { Err(rawAction, "Action", "INVALID_ACTION", $"'{rawAction}' is not a valid action."); continue; }

                if (!seenActions.Add(action)) { Err(action, "Action", "DUPLICATE", $"'{action}' was selected more than once."); continue; }

                var name = item.Name?.Trim();
                var rowOk = true;
                if (string.IsNullOrEmpty(name)) { Err(action, "Name", "REQUIRED", "Permission name is required."); rowOk = false; }
                else if (name.Length > 150) { Err(action, "Name", "TOO_LONG", "Permission name must be 150 characters or fewer."); rowOk = false; }

                var description = string.IsNullOrWhiteSpace(item.Description) ? null : item.Description.Trim();

                var code = $"{feature.Code}_{action}".ToUpperInvariant();
                if (existingActions.Contains(action) || existingCodes.Contains(code))
                { Err(action, "Action", "DUPLICATE", $"A permission for '{feature.Name}' / {action} already exists."); rowOk = false; }

                if (!rowOk) continue;

                rows.Add(new Permission
                {
                    Id = IDManager.GetNewId(new Permission()),
                    Name = name,
                    Code = code,
                    Module = feature.Module,
                    FeatureId = feature.Code,
                    Action = action,
                    Description = description,
                    DisplayOrder = 0,
                    IsActive = request.IsActive,
                    TenantId = feature.TenantId,
                    CreatedBy = actingUserId,
                    CreatedOn = now
                });
            }

            if (errors.Count > 0)
                throw new PermissionBulkException(
                    errors.Any(e => e.Code == "DUPLICATE")
                        ? "Some permissions already exist or are duplicated. No permissions were created."
                        : "Some permissions are invalid. No permissions were created.",
                    errors);

            await _context.Permissions.AddRangeAsync(rows);
            try
            {
                await SaveWithDuplicateGuardAsync();   // single SaveChanges = single transaction
            }
            catch
            {
                // Leave the (shared, scoped) context clean so nothing half-tracked is retried.
                foreach (var r in rows) _context.Entry(r).State = EntityState.Detached;
                throw;
            }

            PermissionCache.Reset();
            foreach (var r in rows)
                await _audit.LogAsync("Permission", r.Id, "Created", null,
                    $"{r.Code} ({r.FeatureId}/{r.Action}) [bulk]", actingUserId);

            return new CreatePermissionsBulkResultDto
            {
                Created = rows.Count,
                Permissions = rows.Select(r => new BulkPermissionCreatedDto { Id = r.Id, Action = r.Action, Name = r.Name, Code = r.Code }).ToList()
            };
        }

        public async Task<string> UpdateAsync(string id, PermissionDto dto, string actingUserId)
        {
            await EnsurePermissionAsync(actingUserId, Actions.Edit);

            var entity = await _context.Permissions.FirstOrDefaultAsync(x => x.Id == id && !x.IsDeleted);
            if (entity == null) throw new NotFoundException("Permission not found.");

            var (feature, action) = await ValidateAsync(dto);

            var identityChanged = !string.Equals(entity.FeatureId, feature.Code, StringComparison.OrdinalIgnoreCase)
                                  || !string.Equals(entity.Action, action, StringComparison.OrdinalIgnoreCase);

            if (identityChanged)
            {
                // Re-pointing an assigned permission would silently change
                // what every role holding it can do.
                if (await IsAssignedAsync(id))
                    throw new BadRequestException("This permission is assigned to one or more roles. Remove the role assignments before changing its feature or action.", "PERMISSION_IN_USE");

                if (await _context.Permissions.AnyAsync(x => !x.IsDeleted && x.Id != id && x.FeatureId == feature.Code && x.Action == action))
                    throw new BadRequestException("This permission already exists for the selected feature and action.", "PERMISSION_DUPLICATE");

                entity.FeatureId = feature.Code;
                entity.Action = action;
                entity.Code = $"{feature.Code}_{action}".ToUpperInvariant();
                entity.Module = feature.Module;
            }

            var oldValue = $"{entity.Name} ({entity.FeatureId}/{entity.Action}) active={entity.IsActive}";

            entity.Name = dto.Name.Trim();
            entity.Description = string.IsNullOrWhiteSpace(dto.Description) ? null : dto.Description.Trim();
            entity.DisplayOrder = dto.DisplayOrder;
            entity.IsActive = dto.IsActive;
            entity.ModifiedBy = actingUserId;
            entity.ModifiedOn = DateTime.UtcNow;

            await SaveWithDuplicateGuardAsync();

            PermissionCache.Reset();
            await _audit.LogAsync("Permission", entity.Id, "Updated", oldValue,
                $"{entity.Name} ({entity.FeatureId}/{entity.Action}) active={entity.IsActive}", actingUserId);

            return entity.Id;
        }

        public async Task SetActiveAsync(string id, bool isActive, string actingUserId)
        {
            await EnsurePermissionAsync(actingUserId, Actions.Edit);

            var entity = await _context.Permissions.FirstOrDefaultAsync(x => x.Id == id && !x.IsDeleted);
            if (entity == null) throw new NotFoundException("Permission not found.");
            if (entity.IsActive == isActive) return;

            entity.IsActive = isActive;
            entity.ModifiedBy = actingUserId;
            entity.ModifiedOn = DateTime.UtcNow;
            await _context.SaveChangesAsync();

            // Immediately effective: the authorization engine only counts
            // active permissions, and every user's cached set is invalidated.
            PermissionCache.Reset();
            await _audit.LogAsync("Permission", id, isActive ? "Activated" : "Deactivated",
                null, $"{entity.Code} ({entity.FeatureId}/{entity.Action})", actingUserId);
        }

        public async Task<bool> DeleteAsync(string id, string actingUserId)
        {
            await EnsurePermissionAsync(actingUserId, Actions.Delete);

            var entity = await _context.Permissions.FirstOrDefaultAsync(x => x.Id == id && !x.IsDeleted);
            if (entity == null) throw new NotFoundException("Permission not found.");

            // Never silently strip a permission from roles.
            if (await IsAssignedAsync(id))
                throw new BadRequestException("This permission is assigned to one or more roles. Remove the role assignments before deleting this permission.", "PERMISSION_IN_USE");

            entity.IsDeleted = true;
            entity.IsActive = false;
            entity.ModifiedBy = actingUserId;
            entity.ModifiedOn = DateTime.UtcNow;
            await _context.SaveChangesAsync();

            PermissionCache.Reset();
            await _audit.LogAsync("Permission", id, "Deleted", $"{entity.Code} ({entity.FeatureId}/{entity.Action})", null, actingUserId);

            return true;
        }

        private Task<bool> IsAssignedAsync(string permissionId)
            => _context.RolePermissions.AsNoTracking().AnyAsync(x => x.PermissionId == permissionId && !x.IsDeleted);

        private async Task<(AppFeature feature, string action)> ValidateAsync(PermissionDto dto)
        {
            if (dto == null) throw new BadRequestException("Invalid request.");
            if (string.IsNullOrWhiteSpace(dto.FeatureId)) throw new BadRequestException("Please select the feature this permission applies to.");
            if (string.IsNullOrWhiteSpace(dto.Action)) throw new BadRequestException("Please select an action.");
            if (string.IsNullOrWhiteSpace(dto.Name)) throw new BadRequestException("Permission name is required.");
            if (dto.Name.Trim().Length > 150) throw new BadRequestException("Permission name must be 150 characters or fewer.");

            var action = Actions.All.FirstOrDefault(a => string.Equals(a, dto.Action.Trim(), StringComparison.OrdinalIgnoreCase));
            if (action == null) throw new BadRequestException("The selected action is not valid.");

            var feature = await _context.AppFeatures.AsNoTracking()
                .FirstOrDefaultAsync(x => x.Id == dto.FeatureId && !x.IsDeleted);
            if (feature == null) throw new BadRequestException("The selected feature was not found.");

            return (feature, action);
        }

        // Race-safe: the unique index is the final arbiter.
        private async Task SaveWithDuplicateGuardAsync()
        {
            try { await _context.SaveChangesAsync(); }
            catch (DbUpdateException ex) when (ex.InnerException?.Message.Contains("UX_Permissions_Feature_Action") == true
                                               || ex.InnerException?.Message.Contains("duplicate key", StringComparison.OrdinalIgnoreCase) == true)
            {
                throw new BadRequestException("This permission already exists for the selected feature and action.", "PERMISSION_DUPLICATE");
            }
        }

        // ==================================================================
        // PERMISSION CHECK - Permission Management is System Configurator
        // ONLY. Same shape as ErrorLogService.EnsurePermissionAsync /
        // DatabaseManagementService.EnsurePermissionAsync - a real,
        // data-driven RolePermission/Permission check against
        // AppFeatureConstants.PERMISSION, not a hard-coded role-name
        // string. In practice only System Configurator ever holds it (see
        // DbSeeder's PERMISSION carve-out), but a tenant could grant it to
        // another role later without any code change here.
        // ==================================================================

        private async Task EnsurePermissionAsync(string? actingUserId, string action)
        {
            if (string.IsNullOrEmpty(actingUserId))
                throw new UnauthorizedException("You are not authorized to manage Permissions.");

            if (await SecurityBootstrap.IsSystemConfiguratorAsync(_context, actingUserId))
                return;

            var allowed = await (
                from ur in _context.UserRoles.AsNoTracking()
                join rp in _context.RolePermissions.AsNoTracking().Where(x => x.IsAllowed) on ur.RoleId equals rp.RoleId
                join p in _context.Permissions.AsNoTracking().Where(x =>
                        x.FeatureId == AppFeatureConstants.PERMISSION && x.Action == action)
                    on rp.PermissionId equals p.Id
                where ur.UserId == actingUserId
                select p.Id
            ).AnyAsync();

            if (!allowed)
                throw new UnauthorizedException("You are not authorized to manage Permissions.");
        }
    }
}
