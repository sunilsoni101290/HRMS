using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;

namespace Domain.Entities
{
    // ======================================================================
    // Training & Development - Phase 4: trainee stipend.
    // REUSES the existing Stipend Salary Structure master (rates, method, rounding, proration, deduction flags).
    // The existing Stipend assignment / processing tables are employee based (EmployeeId is mandatory) and a trainee is NOT an
    // employee, so trainees get their own assignment + monthly run tables here. Nothing in the existing Stipend or payroll
    // tables is changed, and no rate / rule is hard-coded: everything comes from the approved structure version.
    // ======================================================================
    public static class TraineeStipendRunStatus
    {
        public const string Draft = "Draft", Approved = "Approved", Paid = "Paid", Cancelled = "Cancelled";
        public static readonly string[] All = { Draft, Approved, Paid, Cancelled };
    }

    /// <summary>An approved stipend structure version assigned to one trainee for a date range. Rate and method are SNAPSHOTS.</summary>
    public class TraineeStipendAssignment : BaseEntity
    {
        [Required, MaxLength(450)] public string TraineeId { get; set; } = "";
        public virtual Trainee? Trainee { get; set; }
        [Required, MaxLength(450)] public string StructureId { get; set; } = "";
        public virtual StipendSalaryStructure? Structure { get; set; }
        [MaxLength(30)] public string StructureCode { get; set; } = "";
        public int StructureVersion { get; set; }
        public int CalculationMethod { get; set; } = 1;
        public decimal Amount { get; set; }
        [MaxLength(20)] public string PaymentFrequency { get; set; } = "Monthly";
        public DateTime EffectiveFrom { get; set; }
        public DateTime? EffectiveTo { get; set; }
        [MaxLength(30)] public string PaymentMethod { get; set; } = "BankTransfer";
        [MaxLength(500)] public string? Remarks { get; set; }
        public bool IsCancelled { get; set; }
        [MaxLength(500)] public string? CancelReason { get; set; }
        public override string GetSequencePrefix() => "TSA";
    }

    /// <summary>One monthly stipend run for trainees. Never touches regular payroll or employee stipend runs.</summary>
    public class TraineeStipendRun : BaseEntity
    {
        [Required, MaxLength(30)] public string RunNumber { get; set; } = "";
        public int PeriodYear { get; set; }
        public int PeriodMonth { get; set; }
        public DateTime PeriodFrom { get; set; }
        public DateTime PeriodTo { get; set; }
        [Required, MaxLength(20)] public string Status { get; set; } = TraineeStipendRunStatus.Draft;
        public int TotalTrainees { get; set; }
        public decimal TotalGross { get; set; }
        public decimal TotalDeductions { get; set; }
        public decimal TotalNet { get; set; }
        [MaxLength(500)] public string? Remarks { get; set; }
        public string? ApprovedBy { get; set; }
        public DateTime? ApprovedOn { get; set; }
        [MaxLength(500)] public string? ApprovalRemarks { get; set; }
        public DateTime? PaidOn { get; set; }
        [MaxLength(100)] public string? PaymentReference { get; set; }
        public string? PaidBy { get; set; }
        [MaxLength(500)] public string? CancelReason { get; set; }
        public virtual ICollection<TraineeStipendRunLine> Lines { get; set; } = new List<TraineeStipendRunLine>();
        public override string GetSequencePrefix() => "TSR";
    }

    /// <summary>One trainee's stipend for the run. Rates / rules are snapshots taken at calculation time.</summary>
    public class TraineeStipendRunLine : BaseEntity
    {
        [Required, MaxLength(450)] public string RunId { get; set; } = "";
        public virtual TraineeStipendRun? Run { get; set; }
        [Required, MaxLength(450)] public string TraineeId { get; set; } = "";
        public virtual Trainee? Trainee { get; set; }
        [MaxLength(450)] public string? AssignmentId { get; set; }
        [MaxLength(30)] public string StructureCode { get; set; } = "";
        public int StructureVersion { get; set; }
        public int CalculationMethod { get; set; } = 1;
        public decimal Rate { get; set; }
        /// <summary>Copied from the run so the duplicate guard index needs no join.</summary>
        public int PeriodYear { get; set; }
        public int PeriodMonth { get; set; }
        /// <summary>True while the parent run is live (Draft / Approved / Paid); the unique index applies only to these rows.</summary>
        public bool Counted { get; set; } = true;
        public decimal PeriodDays { get; set; }
        public decimal PayableDays { get; set; }
        public decimal AbsentDays { get; set; }
        public decimal Hours { get; set; }
        public decimal GrossAmount { get; set; }
        public decimal DeductionAmount { get; set; }
        public decimal NetAmount { get; set; }
        [MaxLength(300)] public string? DeductionRemarks { get; set; }
        [MaxLength(1000)] public string? Breakdown { get; set; }
        [MaxLength(500)] public string? Remarks { get; set; }
        public bool Excluded { get; set; }
        [MaxLength(300)] public string? ExcludeReason { get; set; }
        [MaxLength(30)] public string PaymentMethod { get; set; } = "BankTransfer";
        [MaxLength(20)] public string PaymentStatus { get; set; } = "Unpaid";
        public override string GetSequencePrefix() => "TSL";
    }
}
