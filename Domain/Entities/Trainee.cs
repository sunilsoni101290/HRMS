using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;

namespace Domain.Entities
{
    /// <summary>Lifecycle of a trainee. Stored as text so new statuses never need a data migration.</summary>
    public static class TraineeStatus
    {
        public const string Registered = "Registered";
        public const string InTraining = "In Training";
        public const string OnHold = "On Hold";
        public const string Extended = "Extended";
        public const string Completed = "Completed";
        public const string Failed = "Failed";
        public const string Discontinued = "Discontinued";
        /// <summary>Set only by the Employee Conversion workflow (Phase 5).</summary>
        public const string Converted = "Converted";

        public static readonly string[] All =
            { Registered, InTraining, OnHold, Extended, Completed, Failed, Discontinued, Converted };
    }

    /// <summary>
    /// Trainee master. Deliberately independent from Employee Master: a trainee becomes an employee only through the
    /// conversion workflow, which keeps the original TraineeCode and a Trainee -> Employee mapping.
    /// </summary>
    public class Trainee : BaseEntity
    {
        /// <summary>Auto generated through the existing ERP id sequence (e.g. TRN-FY26-27-00001).</summary>
        [Required, MaxLength(50)] public string TraineeCode { get; set; } = "";

        public string? CompanyId { get; set; }
        public string? BranchId { get; set; }
        public virtual Branch? Branch { get; set; }

        // ---- personal
        [Required, MaxLength(150)] public string FullName { get; set; } = "";
        [Required, MaxLength(20)] public string Gender { get; set; } = "";
        public DateTime? DateOfBirth { get; set; }
        [MaxLength(20)] public string? Mobile { get; set; }
        [MaxLength(150)] public string? Email { get; set; }
        [MaxLength(500)] public string? Address { get; set; }
        [MaxLength(150)] public string? EmergencyContactName { get; set; }
        [MaxLength(20)] public string? EmergencyContactPhone { get; set; }
        [MaxLength(50)] public string? EmergencyContactRelation { get; set; }

        // ---- classification (three separate, configurable fields)
        [Required] public string TrainingCategoryId { get; set; } = "";
        public virtual TrainingCategory? TrainingCategory { get; set; }
        public string? TrainingTypeId { get; set; }
        public virtual TrainingType? TrainingType { get; set; }
        /// <summary>Legal employment classification (e.g. Apprentices Act apprentice, NATS, intern ...). Never inferred from the category.</summary>
        [Required, MaxLength(50)] public string LegalClassification { get; set; } = "NotClassified";

        // ---- organisation
        public string? DepartmentId { get; set; }
        public virtual Department? Department { get; set; }
        public string? DesignationId { get; set; }
        public virtual Designation? Designation { get; set; }
        public string? ReportingManagerId { get; set; }
        public virtual Employee? ReportingManager { get; set; }
        public string? AssignedTrainerId { get; set; }
        public virtual TrainingTrainer? AssignedTrainer { get; set; }

        // ---- dates / status
        public DateTime JoiningDate { get; set; }
        public DateTime? TrainingStartDate { get; set; }
        public DateTime? ExpectedEndDate { get; set; }
        public DateTime? ActualEndDate { get; set; }
        /// <summary>Calendar days between start and expected end (inclusive); calculated by the service.</summary>
        public int? DurationDays { get; set; }
        [Required, MaxLength(30)] public string Status { get; set; } = TraineeStatus.Registered;
        [MaxLength(1000)] public string? Remarks { get; set; }

        public virtual ICollection<TraineeEducation> Education { get; set; } = new List<TraineeEducation>();
        public virtual ICollection<TraineeDocument> Documents { get; set; } = new List<TraineeDocument>();

        public override string GetSequencePrefix() => "TRE";
    }

    public class TraineeEducation : BaseEntity
    {
        [Required] public string TraineeId { get; set; } = "";
        public virtual Trainee? Trainee { get; set; }
        [Required, MaxLength(100)] public string Qualification { get; set; } = "";
        [MaxLength(200)] public string? Institute { get; set; }
        [MaxLength(200)] public string? UniversityBoard { get; set; }
        public int? PassingYear { get; set; }
        public decimal? Percentage { get; set; }
        [MaxLength(150)] public string? Specialization { get; set; }
        public override string GetSequencePrefix() => "TED";
    }

    public class TraineeDocument : BaseEntity
    {
        [Required] public string TraineeId { get; set; } = "";
        public virtual Trainee? Trainee { get; set; }
        /// <summary>Photograph / Resume / Identity / Education / Appointment Letter / Other.</summary>
        [Required, MaxLength(50)] public string DocumentType { get; set; } = "Other";
        [Required, MaxLength(250)] public string FileName { get; set; } = "";
        /// <summary>Private storage reference (never exposed to the browser).</summary>
        [Required, MaxLength(500)] public string StoredPath { get; set; } = "";
        [MaxLength(10)] public string? Extension { get; set; }
        public long FileSize { get; set; }
        [MaxLength(300)] public string? Remarks { get; set; }
        public override string GetSequencePrefix() => "TDC";
    }

    public class TraineeStatusHistory : BaseEntity
    {
        [Required] public string TraineeId { get; set; } = "";
        public virtual Trainee? Trainee { get; set; }
        [MaxLength(30)] public string? FromStatus { get; set; }
        [Required, MaxLength(30)] public string ToStatus { get; set; } = "";
        public DateTime EffectiveDate { get; set; }
        [MaxLength(500)] public string? Remarks { get; set; }
        public string? ChangedBy { get; set; }
        public DateTime ChangedOn { get; set; } = DateTime.UtcNow;
        public override string GetSequencePrefix() => "TSH";
    }
}
