using System;
using System.ComponentModel.DataAnnotations;

namespace Domain.Entities
{
    // Previous state of a salary structure, written every time it is edited
    // (Version = the version being replaced). Deliberately has NO foreign
    // key to SalaryTemplate: it is history, so it must never block, or be
    // removed by, a delete of the structure.
    public class SalaryTemplateVersion : BaseEntity
    {
        [Required, MaxLength(450)]
        public string SalaryTemplateId { get; set; } = "";

        public int Version { get; set; }

        // JSON: header fields + component lines as they were.
        [Required]
        public string SnapshotJson { get; set; } = "";

        [MaxLength(500)]
        public string? ChangeRemarks { get; set; }

        public override string GetSequencePrefix() => "STV";
    }

    // Append-only trail of everything done to a salary structure
    // (Created, Edited, Duplicated, Activated, Deactivated, Archived,
    // Assigned, Deleted). No FK for the same reason as above; survives the
    // structure being deleted.
    public class SalaryTemplateAuditLog : BaseEntity
    {
        [Required, MaxLength(450)]
        public string SalaryTemplateId { get; set; } = "";

        [Required, MaxLength(40)]
        public string Action { get; set; } = "";

        [MaxLength(1000)]
        public string? Details { get; set; }

        [MaxLength(450)]
        public string? PerformedBy { get; set; }

        public DateTime PerformedOn { get; set; } = DateTime.UtcNow;

        public override string GetSequencePrefix() => "STA";
    }
}
