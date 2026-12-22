using System;
using System.ComponentModel.DataAnnotations;

namespace Domain.Entities
{
    /// <summary>
    /// One in-portal notification for one trainee. Rows are derived idempotently from real events (assignments, exams, decisions, stipend, certificates);
    /// SourceKey makes every event produce exactly one row per trainee.
    /// </summary>
    public class TraineeNotification : BaseEntity
    {
        [Required] public string TraineeId { get; set; } = "";
        [Required, MaxLength(30)] public string Category { get; set; } = "General";
        [Required, MaxLength(150)] public string Title { get; set; } = "";
        [MaxLength(500)] public string? Message { get; set; }
        [MaxLength(300)] public string? LinkUrl { get; set; }
        [Required, MaxLength(150)] public string SourceKey { get; set; } = "";
        public DateTime EventOn { get; set; }
        public bool IsRead { get; set; }
        public DateTime? ReadOn { get; set; }
        public override string GetSequencePrefix() => "TNF";
    }
}
