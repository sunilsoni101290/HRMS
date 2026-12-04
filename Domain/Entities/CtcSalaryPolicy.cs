using System;
using System.ComponentModel.DataAnnotations;

namespace Domain.Entities
{
    /// <summary>
    /// Versioned policy that drives the CTC -> salary breakup engine
    /// (Application.Services.PayrollService.CtcSalaryCalculationEngine).
    /// Basic / HRA rules are deliberately nullable: the workbook (Sheet1)
    /// has no formula for them, so a policy cannot be Approved until HR has
    /// entered them. Only an Approved policy can be used to save a structure.
    /// </summary>
    public class CtcSalaryPolicy : BaseEntity
    {
        [Required, MaxLength(150)]
        public string Name { get; set; }

        public int Version { get; set; } = 1;

        /// <summary>Stable code shared by every version of one policy (e.g. CTC-001).</summary>
        [MaxLength(30)]
        public string? PolicyCode { get; set; }

        [MaxLength(500)]
        public string? Description { get; set; }

        /// <summary>Id of the version this one was created from (revision / duplicate).</summary>
        public string? RevisionOfId { get; set; }

        /// <summary>1 = Draft, 2 = Approved, 3 = Retired (deactivated), 4 = Pending approval, 5 = Rejected.</summary>
        public int PolicyStatus { get; set; } = 1;

        public DateTime EffectiveFrom { get; set; }

        /// <summary>Set when a later approved version supersedes this one, or on deactivation.</summary>
        public DateTime? EffectiveTo { get; set; }

        public string? SubmittedBy { get; set; }
        public DateTime? SubmittedOn { get; set; }
        public string? ApprovedBy { get; set; }
        public DateTime? ApprovedOn { get; set; }
        public string? RejectedBy { get; set; }
        public DateTime? RejectedOn { get; set; }

        [MaxLength(500)]
        public string? ApprovalRemarks { get; set; }

        /// <summary>Informational only: TDS is entered per structure, not computed by the policy.</summary>
        [MaxLength(40)]
        public string? TdsMethod { get; set; }

        // ---- Basic: 1 = % of gross, 2 = % of CTC, 3 = fixed monthly ----
        public int BasicMethod { get; set; } = 1;
        public decimal? BasicPercent { get; set; }
        public decimal? BasicFixedMonthly { get; set; }

        // ---- HRA: 1 = % of basic, 2 = % of gross, 3 = fixed monthly ----
        public int HraMethod { get; set; } = 1;
        public decimal? HraPercent { get; set; }
        public decimal? HraFixedMonthly { get; set; }

        // ---- Fixed monthly allowances (0 = none) ----
        public decimal TransportMonthly { get; set; }
        public decimal MedicalMonthly { get; set; }
        public decimal SpecialMonthly { get; set; }

        // ---- PF ----
        public bool PfEnabled { get; set; } = true;
        public decimal PfBasicCeiling { get; set; } = 15000m;
        public decimal EmployeePfRate { get; set; } = 12m;
        public decimal EmployerPfRate { get; set; } = 12m;
        public decimal EmployeePfMax { get; set; } = 1800m;
        public decimal EmployerPfMax { get; set; } = 1800m;

        // ---- ESI ----
        public bool EsiEnabled { get; set; } = true;
        public decimal EmployeeEsiRate { get; set; } = 0.75m;
        public decimal EmployerEsiRate { get; set; } = 3.25m;
        public decimal EsiGrossLimit { get; set; } = 21000m;
        public bool PreferEsiAtBoundary { get; set; }

        /// <summary>When true the Professional Tax is treated as an employer cost inside CTC (gross is reduced by it).</summary>
        public bool EmployerPtInCtc { get; set; }

        /// <summary>Fixed | StateWise (default) | NotApplicable - see PtMethods.</summary>
        [MaxLength(20)]
        public string PtMethod { get; set; } = "StateWise";

        /// <summary>Used only when PtMethod = Fixed.</summary>
        public decimal FixedPtMonthly { get; set; }

        // ---- Gratuity / other ----
        public decimal GratuityRate { get; set; } = 0m;
        public decimal OtherEmployerBenefitsMonthly { get; set; }
        public bool AllowNegativeOtherAllowance { get; set; }
        public decimal RoundingTolerance { get; set; } = 1m;

        public override string GetSequencePrefix() => "CSP";
    }

    /// <summary>
    /// Append-only audit trail of a policy: created / updated / submitted /
    /// approved / rejected / deactivated / revision. Who and when come from
    /// CreatedBy / CreatedOn, so the timeline shows real recorded events only.
    /// </summary>
    public class CtcSalaryPolicyEvent : BaseEntity
    {
        [Required]
        public string PolicyId { get; set; }

        public int Version { get; set; }

        [Required, MaxLength(30)]
        public string Action { get; set; }

        [MaxLength(500)]
        public string? Remarks { get; set; }

        public override string GetSequencePrefix() => "CPE";
    }

    /// <summary>Professional tax per state (monthly amount). No rule for a state = no PT.</summary>
    public class CtcProfessionalTaxRule : BaseEntity
    {
        [Required]
        public string StateId { get; set; }
        public decimal MonthlyAmount { get; set; }
        public DateTime EffectiveFrom { get; set; }
        public string? Remarks { get; set; }

        public override string GetSequencePrefix() => "CPT";
    }

    /// <summary>
    /// 1:1 snapshot of a CTC-calculated salary structure. SalaryStructure /
    /// SalaryDetail (earnings + employee deductions) stay what payroll reads;
    /// employer benefits live only here so payroll never double-counts them.
    /// </summary>
    public class CtcSalaryStructure : BaseEntity
    {
        [Required]
        public string SalaryStructureId { get; set; }
        public SalaryStructure SalaryStructure { get; set; }

        [Required]
        public string EmployeeId { get; set; }

        [MaxLength(150)]
        public string? StructureName { get; set; }

        public string? PolicyId { get; set; }
        public int PolicyVersion { get; set; }

        public decimal AnnualCtc { get; set; }
        public decimal MonthlyCtc { get; set; }
        public decimal MonthlyGross { get; set; }
        public decimal MonthlyEmployeeDeductions { get; set; }
        public decimal MonthlyNet { get; set; }
        public decimal MonthlyEmployerBenefits { get; set; }
        public decimal ProfessionalTaxMonthly { get; set; }
        public decimal TdsMonthly { get; set; }

        /// <summary>Full calculation result (all lines) as JSON for audit/history.</summary>
        public string? CalculationJson { get; set; }

        public override string GetSequencePrefix() => "CSS";
    }
}
