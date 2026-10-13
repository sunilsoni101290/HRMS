using System;
using System.ComponentModel.DataAnnotations;

namespace Domain.Entities
{
    // Append-only audit trail for security-sensitive RBAC changes (role,
    // permission, role-permission and user-role changes). The app had no
    // generic audit table (only PayrollAuditLog / LoanAdvanceAuditLog,
    // which are module specific), so this is the single place RBAC
    // changes are recorded - see Application/Services/Rbac/RbacAuditService.
    // Rows are never edited or soft-deleted by the application.
    public class RbacAuditLog : BaseEntity
    {
        // Role / Permission / RolePermission / UserRole
        [Required, MaxLength(50)]
        public string EntityType { get; set; }

        public string? EntityId { get; set; }

        // Created / Updated / Deleted / Activated / Deactivated /
        // Assigned / Removed
        [Required, MaxLength(50)]
        public string Action { get; set; }

        // Human-readable before / after values (JSON or short text).
        public string? OldValue { get; set; }
        public string? NewValue { get; set; }

        // User.Id of whoever made the change.
        public string? PerformedBy { get; set; }

        [MaxLength(64)]
        public string? IpAddress { get; set; }

        [MaxLength(300)]
        public string? UserAgent { get; set; }

        public override string GetSequencePrefix() => "RAL";
    }
}
