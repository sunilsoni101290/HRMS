using System.ComponentModel.DataAnnotations;

namespace Domain.Entities
{
    /// <summary>
    /// Append-only trail of every soft delete and restore (who, when, which row).
    /// Written centrally by SoftDeleteProcessor / SoftDeleteService; never edited or deleted.
    /// </summary>
    public class SoftDeleteAuditLog : BaseEntity
    {
        [Required, MaxLength(150)]
        public string EntityType { get; set; } = "";

        [Required, MaxLength(450)]
        public string EntityId { get; set; } = "";

        /// <summary>Deleted | Restored</summary>
        [Required, MaxLength(20)]
        public string Action { get; set; } = "";

        public string? PerformedBy { get; set; }
        public DateTime PerformedOn { get; set; } = DateTime.UtcNow;
        public string? Reason { get; set; }

        public override string GetSequencePrefix() => "SDL";
    }
}
