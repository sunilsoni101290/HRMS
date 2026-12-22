using System;
using System.ComponentModel.DataAnnotations;

namespace Domain.Entities
{
    public static class ExamAttemptStatus
    {
        public const string InProgress = "InProgress", Submitted = "Submitted", Expired = "Expired";
    }

    /// <summary>Online-exam settings of an existing TrainingAssessment (one row per assessment). Trainees see the exam only when IsPublished.</summary>
    public class OnlineExamConfig : BaseEntity
    {
        [Required] public string TrainingAssessmentId { get; set; } = "";
        public int DurationMinutes { get; set; } = 30;
        public DateTime? OpensOn { get; set; }
        public DateTime? ClosesOn { get; set; }
        public bool IsPublished { get; set; }
        public bool ShowAnswersAfterSubmit { get; set; }
        public override string GetSequencePrefix() => "OEC";
    }

    /// <summary>Single-choice question (2 to 4 options A-D). CorrectOption is never sent to a trainee before the exam is submitted.</summary>
    public class OnlineExamQuestion : BaseEntity
    {
        [Required] public string TrainingAssessmentId { get; set; } = "";
        public int SortOrder { get; set; }
        [Required, MaxLength(1000)] public string Text { get; set; } = "";
        [Required, MaxLength(300)] public string OptionA { get; set; } = "";
        [Required, MaxLength(300)] public string OptionB { get; set; } = "";
        [MaxLength(300)] public string? OptionC { get; set; }
        [MaxLength(300)] public string? OptionD { get; set; }
        [Required, MaxLength(1)] public string CorrectOption { get; set; } = "A";
        public decimal Marks { get; set; } = 1;
        [MaxLength(500)] public string? Explanation { get; set; }
        public override string GetSequencePrefix() => "OEQ";
    }

    /// <summary>One trainee's single attempt at an online exam (unique per assessment + trainee; HR can reset it).</summary>
    public class OnlineExamAttempt : BaseEntity
    {
        [Required] public string TrainingAssessmentId { get; set; } = "";
        [Required] public string TraineeId { get; set; } = "";
        public DateTime StartedOn { get; set; }
        public DateTime DeadlineOn { get; set; }
        public DateTime? SubmittedOn { get; set; }
        [Required, MaxLength(20)] public string Status { get; set; } = ExamAttemptStatus.InProgress;
        public int CorrectCount { get; set; }
        public int QuestionCount { get; set; }
        /// <summary>Marks on the assessment's own scale (MaxMarks).</summary>
        public decimal? Score { get; set; }
        public override string GetSequencePrefix() => "OEA";
    }

    public class OnlineExamAnswer : BaseEntity
    {
        [Required] public string OnlineExamAttemptId { get; set; } = "";
        [Required] public string OnlineExamQuestionId { get; set; } = "";
        [Required, MaxLength(1)] public string SelectedOption { get; set; } = "";
        public bool? IsCorrect { get; set; }
        public override string GetSequencePrefix() => "OEN";
    }
}
