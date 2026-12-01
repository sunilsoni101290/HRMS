using System;
using System.ComponentModel.DataAnnotations;

namespace Domain.Entities
{
    /// <summary>Lifecycle of a stipend structure version. Active / Upcoming / Expired are derived from dates, not stored.</summary>
    public static class StipendStructureStatus
    {
        public const int Draft = 1, Pending = 2, Approved = 3, Rejected = 4, Inactive = 5;
    }

    public static class StipendCalcMethod
    {
        public const int FixedMonthly = 1, DailyRate = 2, HourlyRate = 3, Custom = 4;
    }

    /// <summary>
    /// Stipend Salary Structure master (interns / trainees / apprentices). COMPLETELY separate from the regular
    /// CTC / salary-structure tables: nothing here references SalaryStructure, CtcSalaryPolicy or Payroll.
    /// Approved versions are never edited - a change creates a new version (same StructureCode, Version + 1).
    /// PF / ESI / gratuity are NOT modelled: statutory treatment must come from an explicitly reviewed policy.
    /// </summary>
    public class StipendSalaryStructure : BaseEntity
    {
        [MaxLength(450)] public string? CompanyId { get; set; }

        [Required, MaxLength(30)] public string StructureCode { get; set; } = "";
        public int Version { get; set; } = 1;
        [Required, MaxLength(150)] public string Name { get; set; } = "";
        [MaxLength(500)] public string? Description { get; set; }
        /// <summary>Internship / Trainee / Apprentice / Other.</summary>
        [Required, MaxLength(30)] public string StipendType { get; set; } = "Internship";
        public string? RevisionOfId { get; set; }

        /// <summary>See <see cref="StipendStructureStatus"/>.</summary>
        public int Status { get; set; } = StipendStructureStatus.Draft;
        public DateTime EffectiveFrom { get; set; }
        public DateTime? EffectiveTo { get; set; }

        // ---- B. configuration
        public int CalculationMethod { get; set; } = StipendCalcMethod.FixedMonthly;
        public decimal MonthlyAmount { get; set; }
        public decimal DailyRate { get; set; }
        public decimal HourlyRate { get; set; }
        [MaxLength(20)] public string PaymentFrequency { get; set; } = "Monthly";
        [MaxLength(3)] public string Currency { get; set; } = "INR";
        public decimal? MinAmount { get; set; }
        public decimal? MaxAmount { get; set; }
        /// <summary>None / Nearest / Up / Down.</summary>
        [MaxLength(20)] public string RoundingRule { get; set; } = "Nearest";
        /// <summary>Round to the nearest 1, 5, 10 ... rupees.</summary>
        public int RoundingPrecision { get; set; } = 1;

        // ---- C. payment
        [MaxLength(20)] public string PaymentCycle { get; set; } = "Monthly";
        /// <summary>Day of month the stipend is paid (1-31); 0 = month end.</summary>
        public int PaymentDay { get; set; }
        public bool ProrationApplicable { get; set; }
        /// <summary>CalendarDays / WorkingDays / Fixed30 - never assumed globally.</summary>
        [MaxLength(20)] public string ProrationBasis { get; set; } = "CalendarDays";
        public bool AttendanceBased { get; set; }
        public bool UnpaidAbsenceDeduction { get; set; }
        public bool JoiningDateProration { get; set; }
        public bool ExitDateProration { get; set; }
        /// <summary>PaidHolidaysAndWeeklyOff / ExcludeHolidaysAndWeeklyOff.</summary>
        [MaxLength(40)] public string HolidayTreatment { get; set; } = "PaidHolidaysAndWeeklyOff";

        // ---- D. deductions (each one individually opt-in)
        public bool PtApplicable { get; set; }
        public bool TdsApplicable { get; set; }
        public bool OtherDeductionsApplicable { get; set; }
        public bool RecoveryApplicable { get; set; }
        public bool AdvanceAdjustmentApplicable { get; set; }

        // ---- E. approval
        public bool ApprovalRequired { get; set; } = true;
        [MaxLength(60)] public string? ApprovalAuthority { get; set; }
        public int ApprovalLevel { get; set; } = 1;
        public string? SubmittedBy { get; set; }
        public DateTime? SubmittedOn { get; set; }
        public string? ApprovedBy { get; set; }
        public DateTime? ApprovedOn { get; set; }
        public string? RejectedBy { get; set; }
        public DateTime? RejectedOn { get; set; }
        [MaxLength(500)] public string? ApprovalRemarks { get; set; }
    }

    /// <summary>Append-only approval / status history shared by the stipend modules (EntityType = Structure, Assignment, Processing ...).</summary>
    public class StipendApprovalHistory : BaseEntity
    {
        [Required, MaxLength(30)] public string EntityType { get; set; } = "Structure";
        [Required, MaxLength(450)] public string EntityId { get; set; } = "";
        public int Version { get; set; } = 1;
        [Required, MaxLength(30)] public string Action { get; set; } = "";
        public int? PreviousStatus { get; set; }
        public int NewStatus { get; set; }
        [MaxLength(500)] public string? Remarks { get; set; }
        [MaxLength(450)] public string? ActionBy { get; set; }
        public DateTime ActionOn { get; set; } = DateTime.UtcNow;
    }
}
