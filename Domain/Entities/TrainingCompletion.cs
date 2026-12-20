using System;
using System.ComponentModel.DataAnnotations;

namespace Domain.Entities
{
    // ======================================================================
    // Training & Development - Phase 5: completion, certification, employee conversion.
    // The Trainee stays independent from Employee Master. Conversion only LINKS a completed trainee to an Employee record that
    // HR created in Employee Master (so user account / role / leave set-up stay in the existing Employee flow) and keeps the
    // Trainee -> Employee mapping, the original trainee code, the training history and the stipend history untouched.
    // ======================================================================
    public static class TrainingCompletionStatus
    {
        public const string InProgress = "In Progress", Completed = "Completed", Failed = "Failed", Extended = "Extended", Discontinued = "Discontinued", OnHold = "On Hold";
        /// <summary>Decisions HR can record (the remaining value, In Progress, is the system state).</summary>
        public static readonly string[] Decisions = { Completed, Failed, Extended, Discontinued, OnHold };
    }

    public static class TrainingCertificateStatus { public const string Issued = "Issued", Cancelled = "Cancelled"; }
    public static class TrainingConversionStatus { public const string Initiated = "Initiated", Converted = "Converted", Cancelled = "Cancelled"; }

    /// <summary>One trainee's completion evaluation for one batch: criteria snapshot + trainer sign-off + HR decision.</summary>
    public class TrainingCompletion : BaseEntity
    {
        [Required, MaxLength(450)] public string TraineeId { get; set; } = "";
        public virtual Trainee? Trainee { get; set; }
        [Required, MaxLength(450)] public string TrainingBatchId { get; set; } = "";
        public virtual TrainingBatch? TrainingBatch { get; set; }
        [Required, MaxLength(20)] public string Status { get; set; } = TrainingCompletionStatus.InProgress;

        // ---- criteria snapshot (recomputed by Evaluate; never typed in)
        public int SessionsHeld { get; set; }
        public int SessionsAttended { get; set; }
        public int PendingSessions { get; set; }
        public decimal AttendancePercentage { get; set; }
        public int AssessmentsTotal { get; set; }
        public int AssessmentsPassed { get; set; }
        public bool AttendanceMet { get; set; }
        public bool SessionsMet { get; set; }
        public bool AssessmentMet { get; set; }
        public bool PracticalMet { get; set; }
        public DateTime? EvaluatedOn { get; set; }

        // ---- trainer evaluation sign-off
        public bool TrainerApproved { get; set; }
        public string? TrainerApprovedBy { get; set; }
        public DateTime? TrainerApprovedOn { get; set; }
        [MaxLength(500)] public string? TrainerRemarks { get; set; }

        // ---- HR decision
        public DateTime? CompletionDate { get; set; }
        [MaxLength(30)] public string? Grade { get; set; }
        [MaxLength(500)] public string? DecisionRemarks { get; set; }
        public string? DecidedBy { get; set; }
        public DateTime? DecidedOn { get; set; }
        public override string GetSequencePrefix() => "TCM";
    }

    /// <summary>Issued certificate. Name / program / dates are snapshots so later master edits never alter an issued certificate.</summary>
    public class TrainingCertificate : BaseEntity
    {
        [Required, MaxLength(40)] public string CertificateNumber { get; set; } = "";
        [Required, MaxLength(20)] public string VerificationCode { get; set; } = "";
        [Required, MaxLength(450)] public string TraineeId { get; set; } = "";
        public virtual Trainee? Trainee { get; set; }
        [Required, MaxLength(450)] public string TrainingCompletionId { get; set; } = "";
        public virtual TrainingCompletion? TrainingCompletion { get; set; }
        [MaxLength(450)] public string? TrainingBatchId { get; set; }

        [MaxLength(150)] public string TraineeName { get; set; } = "";
        [MaxLength(50)] public string TraineeCode { get; set; } = "";
        [MaxLength(200)] public string ProgramName { get; set; } = "";
        [MaxLength(200)] public string BatchName { get; set; } = "";
        public DateTime TrainingFrom { get; set; }
        public DateTime TrainingTo { get; set; }
        public DateTime CompletionDate { get; set; }
        [MaxLength(30)] public string? Grade { get; set; }
        [MaxLength(150)] public string? TrainerName { get; set; }
        [MaxLength(150)] public string? AuthorizedSignatory { get; set; }

        [Required, MaxLength(20)] public string Status { get; set; } = TrainingCertificateStatus.Issued;
        public DateTime IssuedOn { get; set; } = DateTime.UtcNow;
        public string? IssuedBy { get; set; }
        [MaxLength(500)] public string? CancelReason { get; set; }
        public string? CancelledBy { get; set; }
        public DateTime? CancelledOn { get; set; }
        public string? ReissueOfId { get; set; }
        public override string GetSequencePrefix() => "TCF";
    }

    /// <summary>Employee conversion plan + the Trainee -> Employee mapping once linked.</summary>
    public class TrainingConversion : BaseEntity
    {
        [Required, MaxLength(450)] public string TraineeId { get; set; } = "";
        public virtual Trainee? Trainee { get; set; }
        [Required, MaxLength(20)] public string Status { get; set; } = TrainingConversionStatus.Initiated;
        [MaxLength(450)] public string? BranchId { get; set; }
        public virtual Branch? Branch { get; set; }
        [MaxLength(450)] public string? DepartmentId { get; set; }
        public virtual Department? Department { get; set; }
        [MaxLength(450)] public string? DesignationId { get; set; }
        public virtual Designation? Designation { get; set; }
        public DateTime ProposedJoiningDate { get; set; }
        /// <summary>HR intends to start Probation Management for the new employee (the probation workflow itself stays in its own module).</summary>
        public bool InitiateProbation { get; set; }
        [MaxLength(500)] public string? Remarks { get; set; }

        /// <summary>Set when the Employee Master record is linked (this is the Trainee -> Employee mapping).</summary>
        [MaxLength(450)] public string? EmployeeId { get; set; }
        public virtual Employee? Employee { get; set; }
        public DateTime? ConvertedOn { get; set; }
        public string? ConvertedBy { get; set; }
        [MaxLength(500)] public string? CancelReason { get; set; }
        public override string GetSequencePrefix() => "TCV";
    }
}
