using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;

namespace Domain.Entities
{
    // Training & Development - Phase 2: planning (programs, batches, enrolment, schedule).
    // Trainee <-> Batch is a mapping row, so the Trainee table is untouched (backward compatible).

    public static class TrainingProgramStatus
    {
        public const string Draft = "Draft", Active = "Active", Retired = "Retired";
        public static readonly string[] All = { Draft, Active, Retired };
    }

    public static class TrainingBatchStatus
    {
        public const string Planned = "Planned", Ongoing = "Ongoing", Completed = "Completed", Cancelled = "Cancelled";
        public static readonly string[] All = { Planned, Ongoing, Completed, Cancelled };
    }

    public static class TrainingSessionStatus
    {
        public const string Scheduled = "Scheduled", Completed = "Completed", Cancelled = "Cancelled";
        public static readonly string[] All = { Scheduled, Completed, Cancelled };
    }

    public class TrainingProgram : BaseEntity
    {
        [Required, MaxLength(30)] public string Code { get; set; } = "";
        [Required, MaxLength(200)] public string Name { get; set; } = "";
        [Required] public string TrainingCategoryId { get; set; } = "";
        public TrainingCategory? TrainingCategory { get; set; }
        public string? TrainingTypeId { get; set; }
        public TrainingType? TrainingType { get; set; }
        [MaxLength(1000)] public string? Description { get; set; }
        [MaxLength(1000)] public string? Objectives { get; set; }
        public int DurationDays { get; set; }
        public decimal TotalHours { get; set; }
        /// <summary>Minimum score to pass (used by the Phase 3 assessments); null = not defined.</summary>
        public decimal? PassPercentage { get; set; }
        /// <summary>Phase 5 completion rule: minimum attendance % to complete the program; null = not enforced.</summary>
        public decimal? MinAttendancePercentage { get; set; }
        /// <summary>Phase 5 completion rule: a passed Practical assessment is required to complete.</summary>
        public bool RequirePractical { get; set; }
        [MaxLength(20)] public string Status { get; set; } = TrainingProgramStatus.Active;
        public ICollection<TrainingProgramSkill> Skills { get; set; } = new List<TrainingProgramSkill>();
        public override string GetSequencePrefix() => "TPR";
    }

    public class TrainingProgramSkill : BaseEntity
    {
        [Required] public string TrainingProgramId { get; set; } = "";
        public TrainingProgram? TrainingProgram { get; set; }
        [Required] public string TrainingSkillId { get; set; } = "";
        public TrainingSkill? TrainingSkill { get; set; }
        public override string GetSequencePrefix() => "TPS";
    }

    public class TrainingBatch : BaseEntity
    {
        [Required, MaxLength(30)] public string Code { get; set; } = "";
        [Required, MaxLength(200)] public string Name { get; set; } = "";
        [Required] public string TrainingProgramId { get; set; } = "";
        public TrainingProgram? TrainingProgram { get; set; }
        [Required] public string BranchId { get; set; } = "";
        public Branch? Branch { get; set; }
        public string? TrainingLocationId { get; set; }
        public TrainingLocation? TrainingLocation { get; set; }
        public string? TrainerId { get; set; }
        public TrainingTrainer? Trainer { get; set; }
        public DateTime StartDate { get; set; }
        public DateTime EndDate { get; set; }
        public int Capacity { get; set; }
        [MaxLength(20)] public string Status { get; set; } = TrainingBatchStatus.Planned;
        [MaxLength(500)] public string? Remarks { get; set; }
        public ICollection<TrainingBatchTrainee> Trainees { get; set; } = new List<TrainingBatchTrainee>();
        public ICollection<TrainingSession> Sessions { get; set; } = new List<TrainingSession>();
        public override string GetSequencePrefix() => "TBA";
    }

    public class TrainingBatchTrainee : BaseEntity
    {
        [Required] public string TrainingBatchId { get; set; } = "";
        public TrainingBatch? TrainingBatch { get; set; }
        [Required] public string TraineeId { get; set; } = "";
        public Trainee? Trainee { get; set; }
        public DateTime EnrolledOn { get; set; }
        /// <summary>Enrolled | Removed</summary>
        [MaxLength(20)] public string Status { get; set; } = "Enrolled";
        public DateTime? RemovedOn { get; set; }
        [MaxLength(500)] public string? Remarks { get; set; }
        public override string GetSequencePrefix() => "TBT";
    }

    public class TrainingSession : BaseEntity
    {
        [Required, MaxLength(30)] public string Code { get; set; } = "";
        [Required] public string TrainingBatchId { get; set; } = "";
        public TrainingBatch? TrainingBatch { get; set; }
        [Required, MaxLength(200)] public string Title { get; set; } = "";
        [MaxLength(500)] public string? Topic { get; set; }
        public DateTime SessionDate { get; set; }
        public TimeSpan StartTime { get; set; }
        public TimeSpan EndTime { get; set; }
        public string? TrainerId { get; set; }
        public TrainingTrainer? Trainer { get; set; }
        public string? TrainingLocationId { get; set; }
        public TrainingLocation? TrainingLocation { get; set; }
        [MaxLength(20)] public string Status { get; set; } = TrainingSessionStatus.Scheduled;
        [MaxLength(500)] public string? Remarks { get; set; }
        public override string GetSequencePrefix() => "TSS";
    }
}
