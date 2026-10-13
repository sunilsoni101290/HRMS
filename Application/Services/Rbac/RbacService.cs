using Application.DTOs.Rbac;
using Application.Interfaces.Rbac;
using Application.Services.Permissions;
using Domain.Entities;
using Domain.Helper;
using Infrastructure;
using Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace Application.Services.Rbac
{
    public class RbacService : IRbacService
    {
        private readonly ApplicationDbContext _context;
        private readonly IRbacAuditService _audit;

        // A System Configurator role that loses these can no longer repair
        // RBAC from the UI, so they are protected from removal.
        private static readonly string[] SecurityAdminFeatures =
        {
            AppFeatureConstants.ROLE,
            AppFeatureConstants.PERMISSION,
            AppFeatureConstants.APP_FEATURE,
            AppFeatureConstants.RBAC
        };

        public RbacService(ApplicationDbContext context, IRbacAuditService audit)
        {
            _context = context;
            _audit = audit;
        }

        // ------------------------------------------------------------------
        // Summary / lookups
        // ------------------------------------------------------------------

        public async Task<RbacSummaryDto> GetSummaryAsync(string tenantId)
        {
            var roleIds = _context.Roles.AsNoTracking().Where(r => r.TenantId == tenantId).Select(r => r.Id);

            return new RbacSummaryDto
            {
                TotalUsers = await _context.Users.AsNoTracking().CountAsync(u => u.TenantId == tenantId),
                TotalRoles = await _context.Roles.AsNoTracking().CountAsync(r => r.TenantId == tenantId),
                TotalFeatures = await _context.AppFeatures.AsNoTracking().CountAsync(),
                TotalPermissions = await _context.Permissions.AsNoTracking().CountAsync(),
                RoleMappings = await _context.RolePermissions.AsNoTracking()
                    .CountAsync(rp => rp.IsAllowed && roleIds.Contains(rp.RoleId))
            };
        }

        // Active features (menu hierarchy) for the Roles & Permissions page.
        // Features are global (not tenant-scoped), like Permissions.
        public async Task<List<RbacFeatureNodeDto>> GetFeatureTreeAsync()
        {
            return await _context.AppFeatures.AsNoTracking()
                .Where(f => f.IsActive && f.IsVisible)
                .OrderBy(f => f.DisplayOrder).ThenBy(f => f.Name)
                .Select(f => new RbacFeatureNodeDto
                {
                    Id = f.Id,
                    ParentId = f.ParentFeatureId,
                    Code = f.Code,
                    Name = f.Name,
                    Icon = f.Icon,
                    Description = f.Description,
                    DisplayOrder = f.DisplayOrder
                })
                .ToListAsync();
        }

        public async Task<List<RbacRoleLookupDto>> GetRolesAsync(string tenantId)
        {
            return await _context.Roles.AsNoTracking()
                .Where(r => r.TenantId == tenantId)
                .OrderBy(r => r.Name)
                .Select(r => new RbacRoleLookupDto { Id = r.Id, Name = r.Name, Code = r.Code, IsActive = r.IsActive })
                .ToListAsync();
        }

        // ------------------------------------------------------------------
        // Role -> Permissions
        // ------------------------------------------------------------------

        public async Task<List<RbacRolePermissionRowDto>> GetRolePermissionsAsync(string roleId, string tenantId)
        {
            var roleExists = await _context.Roles.AsNoTracking()
                .AnyAsync(r => r.Id == roleId && r.TenantId == tenantId);
            if (!roleExists) return new List<RbacRolePermissionRowDto>();

            var allowed = (await _context.RolePermissions.AsNoTracking()
                    .Where(rp => rp.RoleId == roleId && rp.IsAllowed)
                    .Select(rp => rp.PermissionId)
                    .ToListAsync())
                .ToHashSet();

            var featureNames = await _context.AppFeatures.AsNoTracking()
                .GroupBy(f => f.Code)
                .Select(g => new { Code = g.Key, Name = g.Select(x => x.Name).FirstOrDefault() })
                .ToDictionaryAsync(x => x.Code, x => x.Name);

            var permissions = await _context.Permissions.AsNoTracking()
                .Where(p => p.IsActive)
                .OrderBy(p => p.Module).ThenBy(p => p.DisplayOrder)
                .ToListAsync();

            return permissions.Select(p => new RbacRolePermissionRowDto
            {
                PermissionId = p.Id,
                FeatureCode = p.FeatureId,
                FeatureName = !string.IsNullOrEmpty(p.FeatureId) && featureNames.TryGetValue(p.FeatureId, out var n) && n != null ? n : p.FeatureId,
                Action = p.Action,
                Code = p.Code,
                Description = string.IsNullOrWhiteSpace(p.Description) ? p.Name : p.Description,
                Allowed = allowed.Contains(p.Id)
            })
            .OrderBy(r => r.FeatureName).ThenBy(r => r.Action)
            .ToList();
        }

        public async Task<RbacOperationResult> SaveRolePermissionsAsync(
            string roleId, List<string> permissionIds, string actingUserId, string tenantId)
        {
            var role = await _context.Roles.FirstOrDefaultAsync(r => r.Id == roleId && r.TenantId == tenantId);
            if (role == null)
                return RbacOperationResult.Fail("Role not found.");

            var requested = (permissionIds ?? new List<string>())
                .Where(x => !string.IsNullOrEmpty(x)).Distinct().ToHashSet();

            var validPermissions = await _context.Permissions.AsNoTracking()
                .Where(p => p.IsActive && requested.Contains(p.Id))
                .Select(p => new { p.Id, p.Code, p.FeatureId })
                .ToListAsync();

            if (validPermissions.Count != requested.Count)
                return RbacOperationResult.Fail("One or more selected permissions no longer exist or are inactive. Reload and try again.");

            var codes = validPermissions.ToDictionary(p => p.Id, p => p.Code);

            var existingRows = await _context.RolePermissions.Where(rp => rp.RoleId == roleId).ToListAsync();

            // Lock-out protection for the System Configurator role.
            if (role.Code == ConstantHelper.SYSTEM_CONFIGURATOR)
            {
                var protectedIds = await _context.Permissions.AsNoTracking()
                    .Where(p => SecurityAdminFeatures.Contains(p.FeatureId))
                    .Select(p => p.Id).ToListAsync();

                var wouldLose = existingRows
                    .Where(rp => rp.IsAllowed && protectedIds.Contains(rp.PermissionId) && !requested.Contains(rp.PermissionId))
                    .Any();

                if (wouldLose)
                    return RbacOperationResult.Fail("System Configurator must keep its Role, Permission, Feature and RBAC permissions - otherwise nobody could fix access afterwards.");
            }

            var auditEntries = new List<(string action, string value)>();
            int added = 0, removed = 0;

            // Legacy duplicate rows for the same permission: keep the first,
            // soft-delete the rest (the unique index would reject them).
            foreach (var dup in existingRows.GroupBy(r => r.PermissionId).SelectMany(g => g.Skip(1)))
            {
                dup.IsDeleted = true;
                dup.IsAllowed = false;
            }

            // The screen only lists ACTIVE permissions, so an assignment to an
            // inactive one is invisible to it - never revoke those implicitly.
            var existingPermIds = existingRows.Select(r => r.PermissionId).Distinct().ToList();
            var activePermIds = (await _context.Permissions.AsNoTracking()
                    .Where(p => p.IsActive && existingPermIds.Contains(p.Id)).Select(p => p.Id).ToListAsync())
                .ToHashSet();

            foreach (var group in existingRows.GroupBy(r => r.PermissionId))
            {
                var row = group.First();
                var shouldAllow = requested.Contains(row.PermissionId);

                if (row.IsAllowed && !shouldAllow && activePermIds.Contains(row.PermissionId))
                {
                    row.IsAllowed = false;
                    row.ModifiedBy = actingUserId;
                    row.ModifiedOn = DateTime.UtcNow;
                    removed++;
                    auditEntries.Add(("Removed", codes.TryGetValue(row.PermissionId, out var c) ? c : row.PermissionId));
                }
                else if (!row.IsAllowed && shouldAllow)
                {
                    row.IsAllowed = true;
                    row.ModifiedBy = actingUserId;
                    row.ModifiedOn = DateTime.UtcNow;
                    added++;
                    auditEntries.Add(("Assigned", codes[row.PermissionId]));
                }
            }

            var existingIds = existingRows.Select(r => r.PermissionId).ToHashSet();
            foreach (var permissionId in requested.Where(id => !existingIds.Contains(id)))
            {
                await _context.RolePermissions.AddAsync(new RolePermission
                {
                    Id = IDManager.GetNewId(new RolePermission()),
                    RoleId = roleId,
                    PermissionId = permissionId,
                    IsAllowed = true,
                    TenantId = role.TenantId,
                    CreatedBy = actingUserId
                });
                added++;
                auditEntries.Add(("Assigned", codes[permissionId]));
            }

            if (added == 0 && removed == 0)
                return RbacOperationResult.Ok("No changes to save.");

            await _context.SaveChangesAsync();
            PermissionCache.Reset();

            foreach (var (action, value) in auditEntries)
                await _audit.LogAsync("RolePermission", roleId, action,
                    action == "Removed" ? value : null, action == "Assigned" ? value : null,
                    actingUserId, role.TenantId);

            return RbacOperationResult.Ok($"Permissions saved ({added} added, {removed} removed).", added, removed);
        }

        // ------------------------------------------------------------------
        // User -> Roles
        // ------------------------------------------------------------------

        public async Task<List<RbacUserLookupDto>> SearchUsersAsync(string? search, string tenantId)
        {
            var q = _context.Users.AsNoTracking().Where(u => u.TenantId == tenantId);

            if (!string.IsNullOrWhiteSpace(search))
            {
                var term = search.Trim();
                q = q.Where(u => u.Username.Contains(term) || (u.Email != null && u.Email.Contains(term)));
            }

            var users = await q.OrderBy(u => u.Username).Take(50)
                .Select(u => new RbacUserLookupDto
                {
                    Id = u.Id,
                    Username = u.Username,
                    Email = u.Email,
                    FullName = u.Employee != null ? (u.Employee.FirstName + " " + u.Employee.LastName) : null,
                    IsActive = u.IsActive
                })
                .ToListAsync();

            var ids = users.Select(u => u.Id).ToList();
            var roleNames = await (
                from ur in _context.UserRoles.AsNoTracking()
                join r in _context.Roles.AsNoTracking() on ur.RoleId equals r.Id
                where ids.Contains(ur.UserId)
                select new { ur.UserId, r.Name }
            ).ToListAsync();

            var byUser = roleNames.GroupBy(x => x.UserId)
                .ToDictionary(g => g.Key, g => string.Join(", ", g.Select(x => x.Name).Distinct().OrderBy(x => x)));

            foreach (var u in users)
                u.Roles = byUser.TryGetValue(u.Id, out var r) ? r : null;

            return users;
        }

        public async Task<List<RbacUserRoleRowDto>> GetUserRolesAsync(string userId, string tenantId)
        {
            var userExists = await _context.Users.AsNoTracking().AnyAsync(u => u.Id == userId && u.TenantId == tenantId);
            if (!userExists) return new List<RbacUserRoleRowDto>();

            var assigned = (await _context.UserRoles.AsNoTracking()
                    .Where(ur => ur.UserId == userId).Select(ur => ur.RoleId).ToListAsync())
                .ToHashSet();

            var roles = await _context.Roles.AsNoTracking()
                .Where(r => r.TenantId == tenantId && (r.IsActive || assigned.Contains(r.Id)))
                .OrderBy(r => r.Name).ToListAsync();

            return roles.Select(r => new RbacUserRoleRowDto
            {
                RoleId = r.Id,
                Name = r.Name,
                Code = r.Code,
                Assigned = assigned.Contains(r.Id)
            }).ToList();
        }

        public async Task<RbacOperationResult> SaveUserRolesAsync(
            string userId, List<string> roleIds, string actingUserId, string tenantId)
        {
            var user = await _context.Users.AsNoTracking()
                .FirstOrDefaultAsync(u => u.Id == userId && u.TenantId == tenantId);
            if (user == null)
                return RbacOperationResult.Fail("User not found.");

            var requested = (roleIds ?? new List<string>()).Where(x => !string.IsNullOrEmpty(x)).Distinct().ToHashSet();

            // Only roles of THIS tenant can be assigned (tenant isolation).
            var validRoles = await _context.Roles.AsNoTracking()
                .Where(r => r.TenantId == tenantId && requested.Contains(r.Id))
                .Select(r => new { r.Id, r.Name, r.Code, r.IsActive })
                .ToListAsync();

            if (validRoles.Count != requested.Count)
                return RbacOperationResult.Fail("One or more selected roles do not exist. Reload and try again.");

            var existingRows = await _context.UserRoles.Where(ur => ur.UserId == userId).ToListAsync();
            var currentRoleIds = existingRows.Select(r => r.RoleId).ToHashSet();

            // Don't let someone strip their own System Configurator role.
            if (userId == actingUserId)
            {
                var scRoleIds = await _context.Roles.AsNoTracking()
                    .Where(r => r.TenantId == tenantId && r.Code == ConstantHelper.SYSTEM_CONFIGURATOR)
                    .Select(r => r.Id).ToListAsync();

                if (scRoleIds.Any(id => currentRoleIds.Contains(id) && !requested.Contains(id)))
                    return RbacOperationResult.Fail("You cannot remove your own System Configurator role.");
            }

            var names = await _context.Roles.AsNoTracking()
                .Where(r => r.TenantId == tenantId).ToDictionaryAsync(r => r.Id, r => r.Name);

            var toAdd = requested.Where(id => !currentRoleIds.Contains(id)).ToList();
            var toRemove = existingRows.Where(r => !requested.Contains(r.RoleId)).ToList();

            // Legacy duplicates of a still-assigned role.
            var dupRows = existingRows.GroupBy(r => r.RoleId).SelectMany(g => g.Skip(1)).ToList();
            toRemove = toRemove.Union(dupRows).ToList();

            if (toAdd.Count == 0 && toRemove.Count == 0)
                return RbacOperationResult.Ok("No changes to save.");

            _context.UserRoles.RemoveRange(toRemove);

            foreach (var roleId in toAdd)
            {
                await _context.UserRoles.AddAsync(new UserRole
                {
                    Id = IDManager.GetNewId(new UserRole()),
                    UserId = userId,
                    RoleId = roleId,
                    TenantId = tenantId,
                    CreatedBy = actingUserId
                });
            }

            await _context.SaveChangesAsync();
            PermissionCache.Reset();

            foreach (var roleId in toAdd)
                await _audit.LogAsync("UserRole", userId, "Assigned", null, names.GetValueOrDefault(roleId, roleId), actingUserId, tenantId);
            foreach (var row in toRemove.Where(r => !dupRows.Contains(r)))
                await _audit.LogAsync("UserRole", userId, "Removed", names.GetValueOrDefault(row.RoleId, row.RoleId), null, actingUserId, tenantId);

            return RbacOperationResult.Ok($"Roles saved ({toAdd.Count} assigned, {toRemove.Count(r => !dupRows.Contains(r))} removed).",
                toAdd.Count, toRemove.Count);
        }
    }
}
