using System;
using System.ComponentModel.DataAnnotations;

namespace Domain.Entities
{
    public static class StipendAssignmentStatus { public const int Active = 1, Cancelled = 2; }

    /// <summary>
    /// An approved stipend structure version assigned to one employee / intern / trainee for a date range.
    /// Amount, structure code/version and frequency are SNAPSHOTS: later structure changes never alter history.
    /// Amount / structure / start date are never edited in place - a revision creates a new row and closes the previous one.
    /// Separate from regular payroll (no reference to SalaryStructure / CtcSalaryPolicy).
    /// </summary>
    public class StipendSalaryAssignment : BaseEntity
    {
        [Required, MaxLength(450)] public string EmployeeId { get; set; } = "";
        public virtual Employee? Employee { get; set; }
        [MaxLength(450)] public string? CompanyId { get; set; }

        [Required, MaxLength(450)] public string StructureId { get; set; } = "";
        public virtual StipendSalaryStructure? Structure { get; set; }
        [MaxLength(30)] public string StructureCode { get; set; } = "";
        public int StructureVersion { get; set; }

        /// <summary>Snapshot of the structure's method (1 Fixed monthly, 2 Daily, 3 Hourly, 4 Custom).</summary>
        public int CalculationMethod { get; set; } = 1;
        /// <summary>Snapshot of the configured rate for that method (monthly amount, daily rate or hourly rate).</summary>
        public decimal Amount { get; set; }
        [MaxLength(20)] public string PaymentFrequency { get; set; } = "Monthly";

        public DateTime EffectiveFrom { get; set; }
        public DateTime? EffectiveTo { get; set; }

        [MaxLength(30)] public string PaymentMethod { get; set; } = "BankTransfer";
        [MaxLength(450)] public string? BankAccountId { get; set; }
        /// <summary>Masked display reference only (bank name + last four digits) - never the full account number.</summary>
        [MaxLength(120)] public string? BankAccountReference { get; set; }
        [MaxLength(500)] public string? Remarks { get; set; }

        /// <summary>See <see cref="StipendAssignmentStatus"/>. Upcoming / Active / Ended are derived from the dates.</summary>
        public int Status { get; set; } = StipendAssignmentStatus.Active;
        public string? RevisionOfId { get; set; }

        /// <summary>Set when an authorised user overrode overlap / eligibility rules; the reason is mandatory.</summary>
        [MaxLength(500)] public string? OverrideReason { get; set; }
        public string? OverrideBy { get; set; }
    }

    /// <summary>Append-only record of every stipend change for an employee (amount / structure / effective date).</summary>
    public class StipendSalaryRevision : BaseEntity
    {
        [Required, MaxLength(450)] public string EmployeeId { get; set; } = "";
        [Required, MaxLength(450)] public string OldAssignmentId { get; set; } = "";
        [Required, MaxLength(450)] public string NewAssignmentId { get; set; } = "";
        [MaxLength(30)] public string? OldStructureCode { get; set; }
        [MaxLength(30)] public string? NewStructureCode { get; set; }
        public decimal OldAmount { get; set; }
        public decimal NewAmount { get; set; }
        public DateTime EffectiveFrom { get; set; }
        [MaxLength(500)] public string? Reason { get; set; }
        [MaxLength(450)] public string? RevisedBy { get; set; }
        public DateTime RevisedOn { get; set; } = DateTime.UtcNow;
    }
}
