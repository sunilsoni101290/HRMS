using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;

namespace Domain.Entities
{
    // ======================================================================
    // Training & Development - PHASE 3 (operations): attendance, materials,
    // assessments (with results) and trainee feedback.
    // ======================================================================

    public static class TrainingAttendanceStatus
    {
        public const string Present = "Present", Absent = "Absent", Late = "Late", Excused = "Excused";
        public static readonly string[] All = { Present, Absent, Late, Excused };
    }

    public static class TrainingAssessmentStatus
    {
        public const string Scheduled = "Scheduled", Completed = "Completed", Cancelled = "Cancelled";
        public static readonly string[] All = { Scheduled, Completed, Cancelled };
    }

    public static class TrainingAssessmentResultStatus
    {
        public const string Pass = "Pass", Fail = "Fail", Absent = "Absent", Pending = "Pending";
    }

    public static class TrainingOpsOptions
    {
        public static readonly string[] AssessmentTypes = { "Written", "Practical", "Oral", "Quiz", "Final" };
        public static readonly string[] MaterialTypes = { "Document", "Presentation", "Video", "Link", "Other" };
    }

    /// <summary>One trainee's attendance mark for one session. Unique per (session, trainee).</summary>
    public class TrainingAttendance : BaseEntity
    {
        [Required] public string TrainingSessionId { get; set; } = "";
        public TrainingSession? TrainingSession { get; set; }
        [Required] public string TraineeId { get; set; } = "";
        public Trainee? Trainee { get; set; }
        [Required, MaxLength(20)] public string Status { get; set; } = TrainingAttendanceStatus.Present;
        [MaxLength(300)] public string? Remarks { get; set; }
        public override string GetSequencePrefix() => "TAT";
    }

    /// <summary>Learning material of a program (optionally narrowed to one batch): an uploaded file (private store) or an external link.</summary>
    public class TrainingMaterial : BaseEntity
    {
        [Required] public string TrainingProgramId { get; set; } = "";
        public TrainingProgram? TrainingProgram { get; set; }
        public string? TrainingBatchId { get; set; }
        public TrainingBatch? TrainingBatch { get; set; }
        [Required, MaxLength(200)] public string Title { get; set; } = "";
        [Required, MaxLength(30)] public string MaterialType { get; set; } = "Document";
        [MaxLength(500)] public string? Description { get; set; }
        [MaxLength(500)] public string? ExternalUrl { get; set; }
        [MaxLength(250)] public string? FileName { get; set; }
        /// <summary>Private storage reference (never exposed to the browser).</summary>
        [MaxLength(500)] public string? StoredPath { get; set; }
        [MaxLength(10)] public string? Extension { get; set; }
        public long FileSize { get; set; }
        public override string GetSequencePrefix() => "TMT";
    }

    public class TrainingAssessment : BaseEntity
    {
        [Required, MaxLength(30)] public string Code { get; set; } = "";
        [Required] public string TrainingBatchId { get; set; } = "";
        public TrainingBatch? TrainingBatch { get; set; }
        [Required, MaxLength(200)] public string Title { get; set; } = "";
        [Required, MaxLength(30)] public string AssessmentType { get; set; } = "Written";
        public DateTime AssessmentDate { get; set; }
        public decimal MaxMarks { get; set; }
        public decimal PassMarks { get; set; }
        [MaxLength(20)] public string Status { get; set; } = TrainingAssessmentStatus.Scheduled;
        [MaxLength(500)] public string? Remarks { get; set; }
        public ICollection<TrainingAssessmentResult> Results { get; set; } = new List<TrainingAssessmentResult>();
        public override string GetSequencePrefix() => "TAS";
    }

    public class TrainingAssessmentResult : BaseEntity
    {
        [Required] public string TrainingAssessmentId { get; set; } = "";
        public TrainingAssessment? TrainingAssessment { get; set; }
        [Required] public string TraineeId { get; set; } = "";
        public Trainee? Trainee { get; set; }
        public decimal? MarksObtained { get; set; }
        public bool IsAbsent { get; set; }
        [MaxLength(300)] public string? Remarks { get; set; }
        public override string GetSequencePrefix() => "TAR";
    }

    /// <summary>Feedback of one trainee on one batch (entered by HR / trainer on the trainee's behalf). Unique per (batch, trainee).</summary>
    public class TrainingFeedback : BaseEntity
    {
        [Required] public string TrainingBatchId { get; set; } = "";
        public TrainingBatch? TrainingBatch { get; set; }
        [Required] public string TraineeId { get; set; } = "";
        public Trainee? Trainee { get; set; }
        public int ContentRating { get; set; }
        public int TrainerRating { get; set; }
        public int FacilityRating { get; set; }
        public int OverallRating { get; set; }
        public bool? WouldRecommend { get; set; }
        [MaxLength(1000)] public string? Comments { get; set; }
        public override string GetSequencePrefix() => "TFB";
    }
}
