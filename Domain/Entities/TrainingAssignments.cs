using System;
using System.ComponentModel.DataAnnotations;

namespace Domain.Entities
{
    public static class AssignmentStatus
    {
        public const string Draft = "Draft", Published = "Published", Closed = "Closed";
        public static readonly string[] All = { Draft, Published, Closed };
    }

    public static class AssignmentSubmissionStatus
    {
        public const string Submitted = "Submitted", Graded = "Graded", Returned = "Returned";
    }

    /// <summary>A task given to every trainee of a batch (instructions, optional attachment, due date, marks). Visible to trainees only when Published.</summary>
    public class TrainingAssignment : BaseEntity
    {
        [Required, MaxLength(30)] public string Code { get; set; } = "";
        [Required] public string TrainingBatchId { get; set; } = "";
        public virtual TrainingBatch? TrainingBatch { get; set; }
        [Required, MaxLength(200)] public string Title { get; set; } = "";
        [MaxLength(2000)] public string? Instructions { get; set; }
        public DateTime DueDate { get; set; }
        public decimal MaxMarks { get; set; }
        public bool AllowLateSubmission { get; set; }
        [Required, MaxLength(20)] public string Status { get; set; } = AssignmentStatus.Draft;
        [MaxLength(250)] public string? AttachmentName { get; set; }
        /// <summary>Private storage reference (never exposed to the browser).</summary>
        [MaxLength(500)] public string? AttachmentPath { get; set; }
        [MaxLength(10)] public string? AttachmentExtension { get; set; }
        public long AttachmentSize { get; set; }
        public override string GetSequencePrefix() => "TAG";
    }

    /// <summary>One trainee's answer to one assignment (unique per assignment + trainee). Re-submission replaces the answer until it is graded.</summary>
    public class TrainingAssignmentSubmission : BaseEntity
    {
        [Required] public string TrainingAssignmentId { get; set; } = "";
        public virtual TrainingAssignment? TrainingAssignment { get; set; }
        [Required] public string TraineeId { get; set; } = "";
        public virtual Trainee? Trainee { get; set; }
        public DateTime SubmittedOn { get; set; } = DateTime.UtcNow;
        [MaxLength(4000)] public string? AnswerText { get; set; }
        [MaxLength(250)] public string? FileName { get; set; }
        [MaxLength(500)] public string? StoredPath { get; set; }
        [MaxLength(10)] public string? Extension { get; set; }
        public long FileSize { get; set; }
        public bool IsLate { get; set; }
        public int AttemptCount { get; set; } = 1;
        /// <summary>Submitted | Graded | Returned (returned for re-submission)</summary>
        [Required, MaxLength(20)] public string Status { get; set; } = AssignmentSubmissionStatus.Submitted;
        public decimal? Marks { get; set; }
        [MaxLength(1000)] public string? Feedback { get; set; }
        public string? GradedBy { get; set; }
        public DateTime? GradedOn { get; set; }
        public override string GetSequencePrefix() => "TAB";
    }
}
