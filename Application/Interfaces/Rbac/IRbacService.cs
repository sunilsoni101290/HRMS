using Application.DTOs.Rbac;

namespace Application.Interfaces.Rbac
{
    // Backing service for the RBAC console (api/rbac). Reuses the existing
    // Role / Permission / UserRole / RolePermission tables - no parallel
    // model. Authorization of the CALLER is enforced by the
    // [PermissionAuthorize] filter on RbacController (central engine);
    // this service enforces tenant isolation and business rules
    // (lock-out protection, validation, audit).
    public interface IRbacService
    {
        Task<RbacSummaryDto> GetSummaryAsync(string tenantId);
        Task<List<RbacRoleLookupDto>> GetRolesAsync(string tenantId);
        Task<List<RbacFeatureNodeDto>> GetFeatureTreeAsync();

        Task<List<RbacRolePermissionRowDto>> GetRolePermissionsAsync(string roleId, string tenantId);
        Task<RbacOperationResult> SaveRolePermissionsAsync(string roleId, List<string> permissionIds, string actingUserId, string tenantId);

        Task<List<RbacUserLookupDto>> SearchUsersAsync(string? search, string tenantId);
        Task<List<RbacUserRoleRowDto>> GetUserRolesAsync(string userId, string tenantId);
        Task<RbacOperationResult> SaveUserRolesAsync(string userId, List<string> roleIds, string actingUserId, string tenantId);
    }
}
