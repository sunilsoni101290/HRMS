namespace Application.DTOs.Payroll
{
    public static class CtcBasicMethod
    {
        public const int PercentOfGross = 1;
        public const int PercentOfCtc = 2;
        public const int FixedMonthly = 3;
    }

    public static class CtcHraMethod
    {
        public const int PercentOfBasic = 1;
        public const int PercentOfGross = 2;
        public const int FixedMonthly = 3;
    }

    public static class CtcPolicyStatus
    {
        public const int Draft = 1;
        public const int Approved = 2;
        public const int Retired = 3;      // deactivated
        public const int Pending = 4;      // submitted for HR approval
        public const int Rejected = 5;
    }

    /// <summary>The numbers the pure engine needs (mapped from CtcSalaryPolicy).</summary>
    public class CtcPolicySettings
    {
        public string? PolicyId { get; set; }
        public int Version { get; set; }

        public int BasicMethod { get; set; } = CtcBasicMethod.PercentOfGross;
        public decimal? BasicPercent { get; set; }
        public decimal? BasicFixedMonthly { get; set; }

        public int HraMethod { get; set; } = CtcHraMethod.PercentOfBasic;
        public decimal? HraPercent { get; set; }
        public decimal? HraFixedMonthly { get; set; }

        public decimal TransportMonthly { get; set; }
        public decimal MedicalMonthly { get; set; }
        public decimal SpecialMonthly { get; set; }

        public bool PfEnabled { get; set; } = true;
        public decimal PfBasicCeiling { get; set; } = 15000m;
        public decimal EmployeePfRate { get; set; } = 12m;
        public decimal EmployerPfRate { get; set; } = 12m;
        public decimal EmployeePfMax { get; set; } = 1800m;
        public decimal EmployerPfMax { get; set; } = 1800m;

        public bool EsiEnabled { get; set; } = true;
        public decimal EmployeeEsiRate { get; set; } = 0.75m;
        public decimal EmployerEsiRate { get; set; } = 3.25m;
        public decimal EsiGrossLimit { get; set; } = 21000m;
        public bool PreferEsiAtBoundary { get; set; }
        public bool EmployerPtInCtc { get; set; }

        public decimal GratuityRate { get; set; } = 0m;
        public decimal OtherEmployerBenefitsMonthly { get; set; }
        public bool AllowNegativeOtherAllowance { get; set; }
        public decimal RoundingTolerance { get; set; } = 1m;
    }

    public class CtcCalculateRequest
    {
        public decimal AnnualCtc { get; set; }

        public string? EmployeeId { get; set; }
        public DateTime? EffectiveFrom { get; set; }

        /// <summary>Optional TDS per month (not calculated here - see analysis doc, issue 9).</summary>
        public decimal TdsMonthly { get; set; }

        /// <summary>Optional override; normally resolved from the employee's branch state.</summary>
        public decimal? ProfessionalTaxMonthly { get; set; }

        /// <summary>Optional: an APPROVED policy chosen by the user. When empty the policy effective on the date is used.</summary>
        public string? PolicyId { get; set; }
    }

    /// <summary>Approved policy offered in the salary structure screen's policy selector.</summary>
    public class CtcPolicyOptionDto
    {
        public string Id { get; set; } = "";
        public string Text { get; set; } = "";
        public DateTime EffectiveFrom { get; set; }
        public DateTime? EffectiveTo { get; set; }
    }

    public class CtcSaveRequest : CtcCalculateRequest
    {
        public string? StructureName { get; set; }

        public string? TenantId { get; set; }
        public string? CreatedBy { get; set; }
    }

    public class CtcComponentLine
    {
        public string Code { get; set; } = "";
        public string Name { get; set; } = "";

        /// <summary>Earning | Deduction | EmployerBenefit</summary>
        public string Group { get; set; } = "";
        public string Rule { get; set; } = "";
        public decimal Monthly { get; set; }
        public decimal Annual { get; set; }
    }

    public class CtcCalculationResult
    {
        public bool IsValid { get; set; }
        public List<string> Errors { get; set; } = new();
        public List<string> Warnings { get; set; } = new();

        public decimal AnnualCtc { get; set; }
        public decimal MonthlyCtc { get; set; }

        public List<CtcComponentLine> Earnings { get; set; } = new();
        public List<CtcComponentLine> Deductions { get; set; } = new();
        public List<CtcComponentLine> EmployerBenefits { get; set; } = new();

        public decimal MonthlyGross { get; set; }
        public decimal AnnualGross { get; set; }
        public decimal MonthlyEmployeeDeductions { get; set; }
        public decimal AnnualEmployeeDeductions { get; set; }
        public decimal MonthlyNet { get; set; }
        public decimal AnnualNet { get; set; }
        public decimal MonthlyEmployerBenefits { get; set; }
        public decimal AnnualEmployerBenefits { get; set; }

        /// <summary>Annual gross + annual employer benefits.</summary>
        public decimal CalculatedAnnualCtc { get; set; }

        /// <summary>Entered annual CTC - calculated annual CTC.</summary>
        public decimal Difference { get; set; }
        public bool Reconciled { get; set; }

        public bool EsiApplied { get; set; }
        public bool PfCapped { get; set; }

        public string? PolicyId { get; set; }
        public int PolicyVersion { get; set; }
        public bool PolicyApproved { get; set; }

        /// <summary>How the PT figure was derived (state, slab, period amount, explanation).</summary>
        public CtcPtDetail? ProfessionalTax { get; set; }
    }

    public class CtcSaveResult
    {
        public string SalaryStructureId { get; set; } = "";
        public CtcCalculationResult Calculation { get; set; } = new();
    }

    public class CtcSalaryPolicyDto
    {
        public string? Id { get; set; }
        public string? Name { get; set; } = "";
        public int Version { get; set; }
        public int PolicyStatus { get; set; }
        public string? PolicyCode { get; set; }
        public string? Description { get; set; }
        public string? RevisionOfId { get; set; }
        public DateTime EffectiveFrom { get; set; } = DateTime.Today;
        public DateTime? EffectiveTo { get; set; }
        public string? SubmittedBy { get; set; }
        public DateTime? SubmittedOn { get; set; }
        public string? ApprovedBy { get; set; }
        public DateTime? ApprovedOn { get; set; }
        public string? RejectedBy { get; set; }
        public DateTime? RejectedOn { get; set; }
        public string? ApprovalRemarks { get; set; }
        public string? TdsMethod { get; set; }

        // display names resolved by the service (never posted)
        public string? CreatedByName { get; set; }
        public string? ModifiedByName { get; set; }
        public string? SubmittedByName { get; set; }
        public string? ApprovedByName { get; set; }
        public string? RejectedByName { get; set; }
        public DateTime CreatedOn { get; set; }
        public DateTime? ModifiedOn { get; set; }

        /// <summary>Draft | Pending | Approved | Active | Inactive | Rejected (computed from status and dates).</summary>
        public string StatusText { get; set; } = "";

        public int BasicMethod { get; set; } = CtcBasicMethod.PercentOfGross;
        public decimal? BasicPercent { get; set; }
        public decimal? BasicFixedMonthly { get; set; }
        public int HraMethod { get; set; } = CtcHraMethod.PercentOfBasic;
        public decimal? HraPercent { get; set; }
        public decimal? HraFixedMonthly { get; set; }

        public decimal TransportMonthly { get; set; }
        public decimal MedicalMonthly { get; set; }
        public decimal SpecialMonthly { get; set; }

        public bool PfEnabled { get; set; } = true;
        public decimal PfBasicCeiling { get; set; } = 15000m;
        public decimal EmployeePfRate { get; set; } = 12m;
        public decimal EmployerPfRate { get; set; } = 12m;
        public decimal EmployeePfMax { get; set; } = 1800m;
        public decimal EmployerPfMax { get; set; } = 1800m;

        public bool EsiEnabled { get; set; } = true;
        public decimal EmployeeEsiRate { get; set; } = 0.75m;
        public decimal EmployerEsiRate { get; set; } = 3.25m;
        public decimal EsiGrossLimit { get; set; } = 21000m;
        public bool PreferEsiAtBoundary { get; set; }
        public bool EmployerPtInCtc { get; set; }
        public string PtMethod { get; set; } = "StateWise";
        public decimal FixedPtMonthly { get; set; }

        public decimal GratuityRate { get; set; } = 0m;
        public decimal OtherEmployerBenefitsMonthly { get; set; }
        public bool AllowNegativeOtherAllowance { get; set; }
        public decimal RoundingTolerance { get; set; } = 1m;

        public string? TenantId { get; set; }
        public string? CreatedBy { get; set; }
        public string? ModifiedBy { get; set; }
    }

    /// <summary>Unsaved policy values + sample CTC -> breakup, computed by the existing engine.</summary>
    public class CtcPolicyPreviewRequest
    {
        public decimal AnnualCtc { get; set; }
        public decimal ProfessionalTaxMonthly { get; set; }
        public CtcSalaryPolicyDto Policy { get; set; } = new();
    }

    public class CtcPolicyEventDto
    {
        public string Action { get; set; } = "";
        public int Version { get; set; }
        public string? Remarks { get; set; }
        public string? By { get; set; }
        public DateTime On { get; set; }
    }

    public class CtcPolicyDetailDto
    {
        public CtcSalaryPolicyDto Policy { get; set; } = new();
        public List<CtcPolicyEventDto> Events { get; set; } = new();
        /// <summary>All versions sharing this policy code, newest first.</summary>
        public List<CtcSalaryPolicyDto> Versions { get; set; } = new();
        public List<CtcProfessionalTaxRuleDto> PtRules { get; set; } = new();
        public bool InUse { get; set; }
    }

    public class CtcPolicySaveResult
    {
        public string Id { get; set; } = "";
        public int Version { get; set; }
        public string PolicyCode { get; set; } = "";
        /// <summary>True when an approved policy was edited and a new version was created instead.</summary>
        public bool IsRevision { get; set; }
    }

    public class CtcPolicyActionRequest
    {
        public string? Remarks { get; set; }
    }

    public class CtcProfessionalTaxRuleDto
    {
        public string? Id { get; set; }
        public string StateId { get; set; } = "";
        public string? StateName { get; set; }
        public decimal MonthlyAmount { get; set; }
        public DateTime EffectiveFrom { get; set; } = DateTime.Today;
        public string? Remarks { get; set; }
        public string? TenantId { get; set; }
        public string? CreatedBy { get; set; }
    }

    public class CtcStateOption
    {
        public string Value { get; set; } = "";
        public string Text { get; set; } = "";
    }
}
