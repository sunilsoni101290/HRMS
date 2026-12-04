namespace APP.Models.DTOs
{
    // MVC-side copies of the API DTOs for the CTC Salary Policy module.
    // Property names match Application.DTOs.Payroll.CtcSalaryPolicyDto etc., so they round-trip through the API.
    // All calculations stay on the server (CtcSalaryCalculationEngine) - nothing here computes money.

    public static class CtcPolicyStatusText
    {
        public const string Draft = "Draft";
        public const string Pending = "Pending";
        public const string Approved = "Approved";
        public const string Active = "Active";
        public const string Inactive = "Inactive";
        public const string Rejected = "Rejected";
    }

    public class CtcPolicyVm
    {
        public string? Id { get; set; }
        public string Name { get; set; } = "";
        public string? PolicyCode { get; set; }
        public string? Description { get; set; }
        public string? RevisionOfId { get; set; }
        public int Version { get; set; }
        public int PolicyStatus { get; set; }
        public string StatusText { get; set; } = "";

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

        public string? CreatedByName { get; set; }
        public string? ModifiedByName { get; set; }
        public string? SubmittedByName { get; set; }
        public string? ApprovedByName { get; set; }
        public string? RejectedByName { get; set; }
        public DateTime CreatedOn { get; set; }
        public DateTime? ModifiedOn { get; set; }

        // Basic: 1 = % of gross, 2 = % of CTC, 3 = fixed monthly
        public int BasicMethod { get; set; } = 1;
        public decimal? BasicPercent { get; set; }
        public decimal? BasicFixedMonthly { get; set; }
        // HRA: 1 = % of basic, 2 = % of gross, 3 = fixed monthly
        public int HraMethod { get; set; } = 1;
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

        // helpers for views (display only)
        public bool IsEditableInPlace => PolicyStatus == 1 || PolicyStatus == 5;
        public bool IsApproved => PolicyStatus == 2;
        public bool IsPending => PolicyStatus == 4;
        public string VersionText => "v" + Version + ".0";
        public string BasicMethodText => BasicMethod switch { 1 => "% of Gross", 2 => "% of CTC", 3 => "Fixed Amount", _ => "-" };
        public string HraMethodText => HraMethod switch { 1 => "% of Basic", 2 => "% of Gross", 3 => "Fixed Amount", _ => "-" };
    }

    public class CtcPolicyEventVm
    {
        public string Action { get; set; } = "";
        public int Version { get; set; }
        public string? Remarks { get; set; }
        public string? By { get; set; }
        public DateTime On { get; set; }
    }

    public class CtcPtRuleVm
    {
        public string? Id { get; set; }
        public string StateId { get; set; } = "";
        public string? StateName { get; set; }
        public decimal MonthlyAmount { get; set; }
        public DateTime EffectiveFrom { get; set; }
        public string? Remarks { get; set; }
    }

    public class CtcPolicyDetailVm
    {
        public CtcPolicyVm Policy { get; set; } = new();
        public List<CtcPolicyEventVm> Events { get; set; } = new();
        public List<CtcPolicyVm> Versions { get; set; } = new();
        public List<CtcPtRuleVm> PtRules { get; set; } = new();
        public bool InUse { get; set; }
    }

    public class CtcPolicySaveResultVm
    {
        public string Id { get; set; } = "";
        public int Version { get; set; }
        public string PolicyCode { get; set; } = "";
        public bool IsRevision { get; set; }
    }

    // posted by the live-preview JS; relayed to api/ctc-salary/policies/preview
    public class CtcPolicyPreviewVm
    {
        public decimal AnnualCtc { get; set; }
        public decimal ProfessionalTaxMonthly { get; set; }
        public CtcPolicyVm Policy { get; set; } = new();
    }

    // view model of PolicyEditor.cshtml (Create + Edit share it)
    public class CtcPolicyEditorVm
    {
        public CtcPolicyVm Policy { get; set; } = new();
        public bool IsEdit { get; set; }
        // Approved / inactive source -> saving creates a NEW version
        public bool CreatesRevision { get; set; }
        public bool CanDeactivate { get; set; }
    }

    // header strip shared by the editor and details pages (Views/CtcSalary/_PolicyHeader.cshtml)
    public class CtcPolicyHeaderVm
    {
        public string Title { get; set; } = "";
        public string Icon { get; set; } = "bi bi-file-earmark-ruled";
        public string CrumbLast { get; set; } = "";
        public string? StatusText { get; set; }
        public List<(string Label, string Value)> Chips { get; set; } = new();
    }
}
