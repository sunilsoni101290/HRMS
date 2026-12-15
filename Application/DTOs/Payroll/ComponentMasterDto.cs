namespace Application.DTOs.Payroll
{
    public static class ComponentCategories
    {
        public const int Earning = 1, EmployeeDeduction = 2, EmployerContribution = 3, CtcProvision = 4;
        public static string Text(int c) => c switch { 1 => "Earning", 2 => "Employee Deduction", 3 => "Employer Contribution", 4 => "CTC Provision", _ => "Legacy" };
    }

    public static class CalcMethods
    {
        public const int Fixed = 1, Percentage = 2, PctOfBasic = 3, PctOfCtc = 4, PctOfGross = 5, Balance = 6, Formula = 7;
        public static string Text(int m) => m switch { 1 => "Fixed", 2 => "Percentage", 3 => "% of Basic", 4 => "% of CTC", 5 => "% of Gross", 6 => "Balance", 7 => "Formula", _ => "?" };
    }

    /// <summary>Advanced view of Domain.Entities.SalaryComponent (same table; legacy pages keep using SalaryComponentDto).</summary>
    public class ComponentMasterDto
    {
        public string? Id { get; set; }
        public string? TenantId { get; set; }
        public string? CreatedBy { get; set; }
        public string? ModifiedBy { get; set; }
        public string Name { get; set; } = "";
        public string Code { get; set; } = "";
        public int ComponentCategory { get; set; } = 1;
        public string CategoryText { get; set; } = "";
        public int CalculationMethod { get; set; } = 1;
        public string MethodText { get; set; } = "";
        public decimal? DefaultValue { get; set; }
        public decimal? MinAmount { get; set; }
        public decimal? MaxAmount { get; set; }
        public string? Formula { get; set; }
        public bool IsTaxable { get; set; }
        public bool IncludeInGross { get; set; } = true;
        public bool IncludeInCtc { get; set; } = true;
        public bool IsPfWage { get; set; }
        public bool IsEsiWage { get; set; }
        public bool IsGratuityWage { get; set; }
        public bool IsBonusWage { get; set; }
        public bool ShowOnPayslip { get; set; } = true;
        public bool IsProratable { get; set; } = true;
        public int RoundingMode { get; set; }
        public int SortOrder { get; set; }
        public DateTime? EffectiveFrom { get; set; }
        public DateTime? EffectiveTo { get; set; }
        public bool IsActive { get; set; } = true;
    }
}
