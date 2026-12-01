using Application.Common.Exceptions;
using Application.DTOs.Roles;
using Application.Interfaces.Roles;
using Domain.Entities;
using Domain.Helper;
using Infrastructure;
using Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Application.Interfaces.Rbac;
using Application.Services.Permissions;

namespace Application.Services.Roles
{
    public class RoleService : IRoleService
    {
        private readonly ApplicationDbContext _context;
        private readonly IRbacAuditService _audit;

        public RoleService(ApplicationDbContext context, IRbacAuditService audit)
        {
            _context = context;
            _audit = audit;
        }

        public async Task<List<RoleListDto>> GetAllAsync(string actingUserId)
        {
            await EnsurePermissionAsync(actingUserId, Actions.View);

            try
            {
                var roles = await _context.Roles
                    .AsNoTracking()
                    .Where(x => !x.IsDeleted)
                    .OrderBy(x => x.Name)
                    .ToListAsync();

                var userCounts = await _context.UserRoles
                    .AsNoTracking()
                    .Where(x => !x.IsDeleted)
                    .GroupBy(x => x.RoleId)
                    .Select(g => new { RoleId = g.Key, Count = g.Count() })
                    .ToDictionaryAsync(x => x.RoleId, x => x.Count);

                var permCounts = await _context.RolePermissions
                    .AsNoTracking()
                    .Where(x => !x.IsDeleted && x.IsAllowed)
                    .GroupBy(x => x.RoleId)
                    .Select(g => new { RoleId = g.Key, Count = g.Count() })
                    .ToDictionaryAsync(x => x.RoleId, x => x.Count);

                return roles.Select(r => new RoleListDto
                {
                    Id = r.Id,
                    Name = r.Name,
                    Code = r.Code,
                    Description = r.Description,
                    IsActive = r.IsActive,
                    UserCount = userCounts.TryGetValue(r.Id, out var uc) ? uc : 0,
                    PermissionCount = permCounts.TryGetValue(r.Id, out var pc) ? pc : 0,
                    CreatedOn = r.CreatedOn
                }).ToList();
            }
            catch (Exception)
            {
                return new List<RoleListDto>();
            }
        }

        public async Task<RoleDto> GetByIdAsync(string id, string actingUserId)
        {
            await EnsurePermissionAsync(actingUserId, Actions.View);

            try
            {
                var r = await _context.Roles.AsNoTracking()
                    .FirstOrDefaultAsync(x => x.Id == id && !x.IsDeleted);

                if (r == null) return null;

                return new RoleDto
                {
                    Id = r.Id,
                    Name = r.Name,
                    Code = r.Code,
                    Description = r.Description,
                    IsActive = r.IsActive,
                    TenantId = r.TenantId
                };
            }
            catch (Exception)
            {
                return null;
            }
        }

        public async Task<RoleDetailDto> GetDetailAsync(string id, string actingUserId)
        {
            await EnsurePermissionAsync(actingUserId, Actions.View);

            try
            {
                var role = await _context.Roles.AsNoTracking()
                    .FirstOrDefaultAsync(x => x.Id == id && !x.IsDeleted);

                if (role == null) return null;

                var allPermissions = await _context.Permissions
                    .AsNoTracking()
                    .Where(x => !x.IsDeleted)
                    .OrderBy(x => x.Module).ThenBy(x => x.DisplayOrder)
                    .ToListAsync();

                var assignedPermissionIds = await _context.RolePermissions
                    .AsNoTracking()
                    .Where(x => x.RoleId == id && !x.IsDeleted && x.IsAllowed)
                    .Select(x => x.PermissionId)
                    .ToListAsync();

                var assignedSet = assignedPermissionIds.ToHashSet();

                var featureNames = await _context.AppFeatures
                    .AsNoTracking()
                    .Where(x => !x.IsDeleted)
                    .Select(x => new { x.Code, x.Name })
                    .ToDictionaryAsync(x => x.Code, x => x.Name);

                var groups = allPermissions
                    .GroupBy(p => string.IsNullOrEmpty(p.Module) ? "Other" : p.Module)
                    .Select(g => new RolePermissionGroupDto
                    {
                        Module = g.Key,
                        Permissions = g.Select(p => new RolePermissionItemDto
                        {
                            PermissionId = p.Id,
                            PermissionName = p.Name,
                            Action = p.Action,
                            FeatureId = p.FeatureId,
                            FeatureName = !string.IsNullOrEmpty(p.FeatureId) && featureNames.TryGetValue(p.FeatureId, out var fn)
                                ? fn : p.FeatureId,
                            IsAssigned = assignedSet.Contains(p.Id)
                        }).ToList()
                    })
                    .OrderBy(g => g.Module)
                    .ToList();

                var users = await _context.UserRoles
                    .AsNoTracking()
                    .Where(x => x.RoleId == id && !x.IsDeleted)
                    .Include(x => x.User).ThenInclude(u => u.Employee)
                    .Select(x => new RoleUserSummaryDto
                    {
                        UserId = x.User.Id,
                        Username = x.User.Username,
                        EmployeeName = x.User.Employee != null
                            ? (x.User.Employee.FirstName + " " + x.User.Employee.LastName)
                            : null,
                        IsActive = x.User.IsActive
                    })
                    .ToListAsync();

                return new RoleDetailDto
                {
                    Id = role.Id,
                    Name = role.Name,
                    Code = role.Code,
                    Description = role.Description,
                    IsActive = role.IsActive,
                    PermissionGroups = groups,
                    Users = users
                };
            }
            catch (Exception)
            {
                return null;
            }
        }

        public async Task<string> CreateAsync(RoleDto dto, string actingUserId)
        {
            await EnsurePermissionAsync(actingUserId, Actions.Create);

            try
            {
                var exists = await _context.Roles
                    .AnyAsync(x => !x.IsDeleted && x.Name.ToLower() == dto.Name.ToLower());

                if (exists)
                    return null;

                var entity = new Role
                {
                    Id = IDManager.GetNewId(new Role()),
                    Name = dto.Name,
                    Code = string.IsNullOrWhiteSpace(dto.Code)
                        ? dto.Name.ToUpper().Replace(" ", "_")
                        : dto.Code,
                    Description = dto.Description,
                    IsActive = dto.IsActive,
                    TenantId = dto.TenantId,
                    CreatedBy = dto.CreatedBy
                };

                await _context.Roles.AddAsync(entity);
                await _context.SaveChangesAsync();

                await _audit.LogAsync("Role", entity.Id, "Created", null, $"{entity.Name} ({entity.Code})", actingUserId, entity.TenantId);

                return entity.Id;
            }
            catch (Exception)
            {
                return null;
            }
        }

        public async Task<string> UpdateAsync(string id, RoleDto dto, string actingUserId)
        {
            await EnsurePermissionAsync(actingUserId, Actions.Edit);

            try
            {
                var entity = await _context.Roles.FirstOrDefaultAsync(x => x.Id == id && !x.IsDeleted);
                if (entity == null) return null;

                var oldValue = $"{entity.Name}; active={entity.IsActive}";

                entity.Name = dto.Name;
                entity.Description = dto.Description;
                entity.IsActive = dto.IsActive;
                entity.ModifiedBy = dto.ModifiedBy;
                entity.ModifiedOn = DateTime.UtcNow;
                // Code is intentionally immutable after creation - several
                // places in the app (menu visibility, ESS role checks)
                // key off the Code, not the Id.

                await _context.SaveChangesAsync();

                PermissionCache.Reset();
                await _audit.LogAsync("Role", entity.Id, "Updated", oldValue, $"{entity.Name}; active={entity.IsActive}", actingUserId, entity.TenantId);

                return entity.Id;
            }
            catch (Exception)
            {
                return null;
            }
        }

        public async Task<bool> ToggleActiveAsync(string id, string actingUserId)
        {
            await EnsurePermissionAsync(actingUserId, Actions.Edit);

            try
            {
                var entity = await _context.Roles.FirstOrDefaultAsync(x => x.Id == id && !x.IsDeleted);
                if (entity == null) return false;

                entity.IsActive = !entity.IsActive;
                entity.ModifiedOn = DateTime.UtcNow;

                await _context.SaveChangesAsync();

                PermissionCache.Reset();
                await _audit.LogAsync("Role", entity.Id, entity.IsActive ? "Activated" : "Deactivated",
                    (!entity.IsActive).ToString(), entity.IsActive.ToString(), actingUserId, entity.TenantId);

                return true;
            }
            catch (Exception)
            {
                return false;
            }
        }

        public async Task<bool> DeleteAsync(string id, string actingUserId)
        {
            await EnsurePermissionAsync(actingUserId, Actions.Delete);

            try
            {
                var entity = await _context.Roles.FirstOrDefaultAsync(x => x.Id == id && !x.IsDeleted);
                if (entity == null) return false;

                // Don't silently orphan users still assigned to this role -
                // an admin has to reassign them first.
                var hasUsers = await _context.UserRoles
                    .AnyAsync(x => x.RoleId == id && !x.IsDeleted);

                if (hasUsers)
                    return false;

                entity.IsDeleted = true;
                entity.IsActive = false;
                entity.ModifiedOn = DateTime.UtcNow;

                await _context.SaveChangesAsync();

                PermissionCache.Reset();
                await _audit.LogAsync("Role", entity.Id, "Deleted", $"{entity.Name} ({entity.Code})", null, actingUserId, entity.TenantId);

                return true;
            }
            catch (Exception)
            {
                return false;
            }
        }

        public async Task<bool> AssignPermissionsAsync(AssignRolePermissionsRequestDto request)
        {
            // Reuses request.ModifiedBy as the acting user rather than a
            // separate parameter - it's already the field the APP/API
            // callers populate with the logged-in user's id for this
            // action (see APP/Controllers/RoleController.cs).
            await EnsurePermissionAsync(request?.ModifiedBy, Actions.Edit);

            try
            {
                var role = await _context.Roles.FirstOrDefaultAsync(x => x.Id == request.RoleId && !x.IsDeleted);
                if (role == null) return false;

                var existing = _context.RolePermissions.Where(x => x.RoleId == request.RoleId);
                var previousCount = await existing.CountAsync(x => x.IsAllowed);
                _context.RolePermissions.RemoveRange(existing);

                var requestedIds = (request.PermissionIds ?? new List<string>()).Distinct().ToList();

                if (requestedIds.Count > 0)
                {
                    var validPermissionIds = await _context.Permissions
                        .Where(p => requestedIds.Contains(p.Id) && !p.IsDeleted)
                        .Select(p => p.Id)
                        .ToListAsync();

                    var newLinks = validPermissionIds.Select(pid => new RolePermission
                    {
                        Id = IDManager.GetNewId(new RolePermission()),
                        RoleId = request.RoleId,
                        PermissionId = pid,
                        IsAllowed = true,
                        CreatedBy = request.ModifiedBy
                    });

                    await _context.RolePermissions.AddRangeAsync(newLinks);
                }

                await _context.SaveChangesAsync();

                PermissionCache.Reset();
                await _audit.LogAsync("RolePermission", request.RoleId, "Updated",
                    $"{previousCount} permissions", $"{requestedIds.Count} permissions (bulk replace from Role Details)",
                    request.ModifiedBy, role.TenantId);

                return true;
            }
            catch (Exception)
            {
                return false;
            }
        }

        // ==================================================================
        // PERMISSION CHECK - Role Management is System Configurator ONLY.
        // Same shape as ErrorLogService.EnsurePermissionAsync /
        // DatabaseManagementService.EnsurePermissionAsync - a real,
        // data-driven RolePermission/Permission check against
        // AppFeatureConstants.ROLE, not a hard-coded role-name string. In
        // practice only System Configurator ever holds it (see DbSeeder's
        // ROLE carve-out), but a tenant could grant it to another role
        // later without any code change here.
        // ==================================================================

        private async Task EnsurePermissionAsync(string? actingUserId, string action)
        {
            if (string.IsNullOrEmpty(actingUserId))
                throw new UnauthorizedException("You are not authorized to manage Roles.");

            if (await Application.Services.Permissions.SecurityBootstrap.IsSystemConfiguratorAsync(_context, actingUserId))
                return;

            var allowed = await (
                from ur in _context.UserRoles.AsNoTracking()
                join rp in _context.RolePermissions.AsNoTracking().Where(x => x.IsAllowed) on ur.RoleId equals rp.RoleId
                join p in _context.Permissions.AsNoTracking().Where(x =>
                        x.FeatureId == AppFeatureConstants.ROLE && x.Action == action)
                    on rp.PermissionId equals p.Id
                where ur.UserId == actingUserId
                select p.Id
            ).AnyAsync();

            if (!allowed)
                throw new UnauthorizedException("You are not authorized to manage Roles.");
        }
    }
}
