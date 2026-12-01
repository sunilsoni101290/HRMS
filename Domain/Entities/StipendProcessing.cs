using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;

namespace Domain.Entities
{
    /// <summary>Lifecycle of a monthly stipend run. Separate from regular payroll runs.</summary>
    public static class StipendProcessingStatus
    {
        public const int Draft = 1, Pending = 2, Approved = 3, Processed = 4, Paid = 5, Rejected = 6, Cancelled = 7, Reversed = 8;
        public static string Text(int s) => s switch
        {
            Draft => "Draft", Pending => "Pending", Approved => "Approved", Processed => "Processed", Paid => "Paid",
            Rejected => "Rejected", Cancelled => "Cancelled", Reversed => "Reversed", _ => "Draft"
        };
    }

    /// <summary>One monthly stipend run (all included interns / trainees / apprentices for a month). Never touches regular payroll tables.</summary>
    public class StipendProcessing : BaseEntity
    {
        [MaxLength(450)] public string? CompanyId { get; set; }
        [Required, MaxLength(30)] public string RunNumber { get; set; } = "";
        public int PeriodYear { get; set; }
        public int PeriodMonth { get; set; }
        public DateTime PeriodFrom { get; set; }
        public DateTime PeriodTo { get; set; }
        public int Status { get; set; } = StipendProcessingStatus.Draft;

        public int TotalEmployees { get; set; }
        public decimal TotalGross { get; set; }
        public decimal TotalDeductions { get; set; }
        public decimal TotalNet { get; set; }
        [MaxLength(500)] public string? Remarks { get; set; }

        public string? SubmittedBy { get; set; }
        public DateTime? SubmittedOn { get; set; }
        public string? ApprovedBy { get; set; }
        public DateTime? ApprovedOn { get; set; }
        public string? ProcessedBy { get; set; }
        public DateTime? ProcessedOn { get; set; }
        public DateTime? PaidOn { get; set; }
        [MaxLength(100)] public string? PaymentReference { get; set; }
        [MaxLength(500)] public string? ApprovalRemarks { get; set; }

        public virtual ICollection<StipendProcessingDetail> Details { get; set; } = new List<StipendProcessingDetail>();
    }

    /// <summary>One employee's stipend for the run. All rates / rules are snapshots taken at calculation time.</summary>
    public class StipendProcessingDetail : BaseEntity
    {
        [Required, MaxLength(450)] public string ProcessingId { get; set; } = "";
        public virtual StipendProcessing? Processing { get; set; }
        [Required, MaxLength(450)] public string EmployeeId { get; set; } = "";
        public virtual Employee? Employee { get; set; }
        [MaxLength(450)] public string? AssignmentId { get; set; }
        [MaxLength(30)] public string StructureCode { get; set; } = "";
        public int StructureVersion { get; set; }
        public int CalculationMethod { get; set; } = 1;
        public decimal Rate { get; set; }
        [MaxLength(20)] public string ProrationBasis { get; set; } = "CalendarDays";

        /// <summary>Period snapshot copied from the run so the duplicate guard index needs no join.</summary>
        public int PeriodYear { get; set; }
        public int PeriodMonth { get; set; }
        /// <summary>True while the parent run is live (not rejected / cancelled / reversed); the unique index applies only to these rows.</summary>
        public bool Counted { get; set; } = true;

        public decimal PeriodDays { get; set; }
        public decimal PayableDays { get; set; }
        public decimal AbsentDays { get; set; }
        public decimal Hours { get; set; }
        public decimal GrossAmount { get; set; }
        public decimal TotalDeductions { get; set; }
        public decimal NetAmount { get; set; }
        [MaxLength(1000)] public string? Breakdown { get; set; }
        [MaxLength(500)] public string? Remarks { get; set; }
        /// <summary>Excluded rows stay visible but are not paid and are not counted.</summary>
        public bool Excluded { get; set; }
        [MaxLength(300)] public string? ExcludeReason { get; set; }
        [MaxLength(30)] public string PaymentMethod { get; set; } = "BankTransfer";
        [MaxLength(120)] public string? BankAccountReference { get; set; }
        [MaxLength(20)] public string PaymentStatus { get; set; } = "Unpaid";

        public virtual ICollection<StipendDeduction> Deductions { get; set; } = new List<StipendDeduction>();
    }

    /// <summary>A deduction line on a processing detail. Only types enabled on the structure may be added; amounts are entered, never guessed.</summary>
    public class StipendDeduction : BaseEntity
    {
        [Required, MaxLength(450)] public string DetailId { get; set; } = "";
        public virtual StipendProcessingDetail? Detail { get; set; }
        /// <summary>PT / TDS / Other / Recovery / Advance.</summary>
        [Required, MaxLength(20)] public string DeductionType { get; set; } = "Other";
        public decimal Amount { get; set; }
        [MaxLength(300)] public string? Remarks { get; set; }
    }

    /// <summary>Append-only payment log (Paid / Reversed) per employee line.</summary>
    public class StipendPaymentHistory : BaseEntity
    {
        [Required, MaxLength(450)] public string ProcessingId { get; set; } = "";
        [Required, MaxLength(450)] public string DetailId { get; set; } = "";
        [Required, MaxLength(450)] public string EmployeeId { get; set; } = "";
        public decimal Amount { get; set; }
        [MaxLength(30)] public string PaymentMethod { get; set; } = "BankTransfer";
        [MaxLength(100)] public string? Reference { get; set; }
        public DateTime PaidOn { get; set; }
        /// <summary>Paid / Reversed.</summary>
        [MaxLength(20)] public string Status { get; set; } = "Paid";
        [MaxLength(450)] public string? RecordedBy { get; set; }
        [MaxLength(500)] public string? Remarks { get; set; }
    }
}

namespace Domain.Entities
{
    /// <summary>Issue record for a stipend payslip (one per processed employee line). The payslip content is always rendered from the locked processing line, never stored twice.</summary>
    public class StipendPayslip : BaseEntity
    {
        [Required, MaxLength(450)] public string DetailId { get; set; } = "";
        [Required, MaxLength(450)] public string ProcessingId { get; set; } = "";
        [Required, MaxLength(450)] public string EmployeeId { get; set; } = "";
        [Required, MaxLength(60)] public string PayslipNumber { get; set; } = "";
        public int PeriodYear { get; set; }
        public int PeriodMonth { get; set; }
        public decimal NetAmount { get; set; }
        public DateTime GeneratedOn { get; set; } = DateTime.UtcNow;
        [MaxLength(450)] public string? GeneratedBy { get; set; }
        public DateTime? LastEmailedOn { get; set; }
        public int EmailCount { get; set; }
    }
}
