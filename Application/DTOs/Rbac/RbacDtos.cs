using System.ComponentModel.DataAnnotations;

namespace Application.DTOs.Rbac
{
    public class RbacSummaryDto
    {
        public int TotalUsers { get; set; }
        public int TotalRoles { get; set; }
        public int TotalFeatures { get; set; }
        public int TotalPermissions { get; set; }
        public int RoleMappings { get; set; }
    }

    // One node of the menu/feature tree shown on Roles & Permissions.
    public class RbacFeatureNodeDto
    {
        public string Id { get; set; }
        public string? ParentId { get; set; }
        public string Code { get; set; }
        public string Name { get; set; }
        public string? Icon { get; set; }
        public string? Description { get; set; }
        public int DisplayOrder { get; set; }
    }

    public class RbacRoleLookupDto
    {
        public string Id { get; set; }
        public string Name { get; set; }
        public string? Code { get; set; }
        public bool IsActive { get; set; }
    }

    public class RbacRolePermissionRowDto
    {
        public string PermissionId { get; set; }
        public string FeatureCode { get; set; }
        public string FeatureName { get; set; }
        public string Action { get; set; }
        public string Code { get; set; }
        public string? Description { get; set; }
        public bool Allowed { get; set; }
    }

    public class RbacSaveRolePermissionsDto
    {
        // The COMPLETE set of permission ids that should be allowed for the
        // role after the save (bulk save). Anything not listed is removed.
        public List<string> PermissionIds { get; set; } = new();
    }

    public class RbacUserLookupDto
    {
        public string Id { get; set; }
        public string Username { get; set; }
        public string? Email { get; set; }
        public string? FullName { get; set; }
        public bool IsActive { get; set; }
        public string? Roles { get; set; }
    }

    public class RbacUserRoleRowDto
    {
        public string RoleId { get; set; }
        public string Name { get; set; }
        public string? Code { get; set; }
        public bool Assigned { get; set; }
    }

    public class RbacSaveUserRolesDto
    {
        public List<string> RoleIds { get; set; } = new();
    }

    public class RbacAuditLogDto
    {
        public string Id { get; set; }
        public string EntityType { get; set; }
        public string? EntityId { get; set; }
        public string Action { get; set; }
        public string? OldValue { get; set; }
        public string? NewValue { get; set; }
        public string? PerformedBy { get; set; }
        public string? PerformedByName { get; set; }
        public string? IpAddress { get; set; }
        public DateTime PerformedOn { get; set; }
    }

    // Outcome of a validated RBAC operation (so controllers can return a
    // 400 with a friendly message instead of throwing).
    public class RbacOperationResult
    {
        public bool Success { get; set; }
        public string? Message { get; set; }
        public int Added { get; set; }
        public int Removed { get; set; }

        public static RbacOperationResult Ok(string? message = null, int added = 0, int removed = 0)
            => new() { Success = true, Message = message, Added = added, Removed = removed };

        public static RbacOperationResult Fail(string message)
            => new() { Success = false, Message = message };
    }
}
