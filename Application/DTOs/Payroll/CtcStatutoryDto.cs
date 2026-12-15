namespace Application.DTOs.Payroll
{
    /// <summary>Pure-engine copy of CtcStatutoryConfig (all rates are fractions, e.g. 0.12; percent fields 0.5 = 50%).</summary>
    public class CtcStatutorySettings
    {
        public string? ConfigName { get; set; }
        public DateTime? ConfigEffectiveFrom { get; set; }
        public string? ConfigState { get; set; }
        public decimal MinWageUnskilled { get; set; }
        public decimal MinWageSemiSkilled { get; set; }
        public decimal MinWageSkilled { get; set; }
        public decimal MinWageHighlySkilled { get; set; }
        public decimal BasicPctOfCtc { get; set; } = 0.5m;
        public decimal HraPctOfBasic { get; set; } = 0.4m;
        public decimal ConveyancePctOfBasic { get; set; } = 0.1m;
        public decimal MedicalBelowThreshold { get; set; } = 1250m;
        public decimal MedicalOtherwise { get; set; } = 2000m;
        public decimal MedicalCtcThreshold { get; set; } = 30000m;
        public bool CodeWages { get; set; } = true;
        public int FixedDivisor { get; set; } = 31;
        public decimal PfWageCeiling { get; set; }
        public decimal EmployeePfRate { get; set; }
        public decimal EmployerPfRate { get; set; }
        public decimal EpsRate { get; set; }
        public decimal EdliRate { get; set; }
        public decimal PfAdminRate { get; set; }
        public bool IncludeEdliAdminInCtc { get; set; }
        public decimal EsiWageCeiling { get; set; }
        public decimal EsiWageCeilingDisabled { get; set; }
        public decimal EmployeeEsiRate { get; set; }
        public decimal EmployerEsiRate { get; set; }
        public bool LwfApplicable { get; set; }
        public decimal LwfEmployeeRate { get; set; }
        public decimal LwfEmployeeCap { get; set; }
        public decimal LwfEmployerMultiple { get; set; } = 2m;
        public decimal ProfessionalTaxMonthly { get; set; }
        public bool IncludeGratuityInCtc { get; set; }
        public decimal GratuityDays { get; set; } = 15m;
        public decimal GratuityDivisor { get; set; } = 26m;
        public bool IncludeBonusInCtc { get; set; }
        public decimal BonusEligibilityLimit { get; set; }
        public decimal BonusCalcFloor { get; set; }
        public decimal BonusRate { get; set; }
        public decimal OvertimeMultiplier { get; set; } = 2m;
        public decimal OvertimeHoursPerMonth { get; set; } = 208m;
    }

    public enum CtcSkill { Unskilled = 0, SemiSkilled = 1, Skilled = 2, HighlySkilled = 3 }
    public enum PfWagePolicy { Ceiling = 0, Actual = 1, NotApplicable = 2 }   // when wages exceed the ceiling

    public class CtcStatutoryInput
    {
        public decimal MonthlyCtc { get; set; }
        public CtcSkill Skill { get; set; }
        public PfWagePolicy PfPolicy { get; set; } = PfWagePolicy.Ceiling;
        public bool EpsMember { get; set; } = true;
        public bool AlreadyEsiCovered { get; set; }
        public bool Disabled { get; set; }
        public decimal LopDays { get; set; }
        /// <summary>Payroll month the LOP / earned-this-month figures are for. Its calendar days are the salary divisor.</summary>
        public int? PayrollYear { get; set; }
        public int? PayrollMonth { get; set; }
        public decimal OvertimeHours { get; set; }
        public decimal OtherDeductions { get; set; }
        public decimal TdsMonthly { get; set; }
        /// <summary>When TdsMonthly is 0, estimate TDS from this CTC (new regime, slabs/settings of the payroll month's financial year).</summary>
        public bool AutoTds { get; set; } = true;
        /// <summary>Set by the server (never by the browser): monthly PT from the state's Professional Tax master slabs instead of the flat statutory-config figure.</summary>
        public decimal? PtMonthlyOverride { get; set; }
    }

    public class CtcStatLine
    {
        public string Code { get; set; } = "";
        public string Name { get; set; } = "";
        public string Group { get; set; } = "";   // Earning | EmployeeDeduction | EmployerContribution
        public decimal Monthly { get; set; }
        public decimal Earned { get; set; }
        public string Formula { get; set; } = "";
    }

    public class CtcStatutoryResult
    {
        public string? ConfigName { get; set; }
        public DateTime? ConfigEffectiveFrom { get; set; }
        public string? ConfigState { get; set; }
        public int FixedDivisor { get; set; }
        public List<string> Errors { get; set; } = new();
        public List<string> Warnings { get; set; } = new();
        public List<CtcStatLine> Lines { get; set; } = new();
        public decimal CtcEntered { get; set; }
        public decimal CtcUsed { get; set; }
        public decimal LowestLawfulCtc { get; set; }
        public decimal MinimumWage { get; set; }
        public decimal Gross { get; set; }
        public decimal EmployerCost { get; set; }
        public decimal RoundingAdjustment { get; set; }
        public decimal AnnualCtc { get; set; }
        public decimal StatutoryWages { get; set; }
        public decimal EmployeeDeductions { get; set; }
        public decimal NetMonthly { get; set; }
        public decimal LopDeduction { get; set; }
        public decimal OvertimeAmount { get; set; }
        public decimal NetThisMonth { get; set; }
        public bool EsiApplied { get; set; }
        public bool BonusApplied { get; set; }
        public bool PfApplied { get; set; }
        // TDS estimate (workbook method). TdsSource: "Estimated from CTC" | "Manual" | "" (none / not available).
        public string TdsSource { get; set; } = "";
        public decimal TdsAnnualSalary { get; set; }
        public decimal TdsEmployerPfTaxable { get; set; }
        public decimal TdsStandardDeduction { get; set; }
        public decimal TdsTaxableIncome { get; set; }
        public decimal TdsAnnualTax { get; set; }
        public decimal TdsMonthly { get; set; }
        public bool Valid => Errors.Count == 0;
        public decimal Get(string code) => Lines.FirstOrDefault(l => l.Code == code)?.Monthly ?? 0m;
    }
}

namespace Application.DTOs.Payroll
{
    /// <summary>Flat, same-named copy of Domain.Entities.CtcStatutoryConfig (percent units). Copied by name in the service.</summary>
    public class CtcStatutoryConfigDto
    {
        public string? Id { get; set; }
        public string? TenantId { get; set; }
        public string? CreatedBy { get; set; }
        public string? ModifiedBy { get; set; }
        public string Name { get; set; } = "";
        public string? StateName { get; set; }
        public DateTime EffectiveFrom { get; set; } = DateTime.Today;
        public DateTime? EffectiveTo { get; set; }
        public int ConfigStatus { get; set; } = 1;
        public string? SourceNote { get; set; }
        public string? ApprovedBy { get; set; }
        public DateTime? ApprovedOn { get; set; }
        public string? ApprovalRemarks { get; set; }
        public string StatusText { get; set; } = "";

        public decimal MinWageUnskilled { get; set; }
        public decimal MinWageSemiSkilled { get; set; }
        public decimal MinWageSkilled { get; set; }
        public decimal MinWageHighlySkilled { get; set; }
        public decimal BasicPctOfCtc { get; set; } = 50m;
        public decimal HraPctOfBasic { get; set; } = 40m;
        public decimal ConveyancePctOfBasic { get; set; } = 10m;
        public decimal MedicalBelowThreshold { get; set; } = 1250m;
        public decimal MedicalOtherwise { get; set; } = 2000m;
        public decimal MedicalCtcThreshold { get; set; } = 30000m;
        public string WageBase { get; set; } = "CodeWages";
        public int FixedDivisor { get; set; } = 31;
        public decimal PfWageCeiling { get; set; }
        public decimal EmployeePfRate { get; set; }
        public decimal EmployerPfRate { get; set; }
        public decimal EpsRate { get; set; }
        public decimal EdliRate { get; set; }
        public decimal PfAdminRate { get; set; }
        public bool IncludeEdliAdminInCtc { get; set; }
        public decimal EsiWageCeiling { get; set; }
        public decimal EsiWageCeilingDisabled { get; set; }
        public decimal EmployeeEsiRate { get; set; }
        public decimal EmployerEsiRate { get; set; }
        public bool LwfApplicable { get; set; }
        public decimal LwfEmployeeRate { get; set; }
        public decimal LwfEmployeeCap { get; set; }
        public decimal LwfEmployerMultiple { get; set; } = 2m;
        public decimal ProfessionalTaxMonthly { get; set; }
        public bool IncludeGratuityInCtc { get; set; }
        public decimal GratuityDays { get; set; } = 15m;
        public decimal GratuityDivisor { get; set; } = 26m;
        public bool IncludeBonusInCtc { get; set; }
        public decimal BonusEligibilityLimit { get; set; }
        public decimal BonusCalcFloor { get; set; }
        public decimal BonusRate { get; set; }
        public decimal OvertimeMultiplier { get; set; } = 2m;
        public decimal OvertimeHoursPerMonth { get; set; } = 208m;
    }

    public class CtcStatutoryPreviewRequest
    {
        public CtcStatutoryConfigDto Config { get; set; } = new();
        public CtcStatutoryInput Input { get; set; } = new();
    }

    public class CtcStatutoryActionRequest { public string? Remarks { get; set; } }
}
