using Application.DTOs.EmployeeProfile;

namespace Application.DTOs.Ess
{
    /// <summary>One payroll month for the signed-in employee. Amounts stay hidden until the existing payslip-request workflow (manager -> finance) has completed.</summary>
    public class EssPayslipRowDto
    {
        public string PayrollId { get; set; } = "";
        public int Year { get; set; }
        public int Month { get; set; }
        public string PayrollStatus { get; set; } = "";
        public string? RequestId { get; set; }
        public string? RequestStatus { get; set; }
        public bool Unlocked { get; set; }
        public bool CanRequest { get; set; }
        public decimal? Gross { get; set; }
        public decimal? Net { get; set; }
    }

    public class EssPayslipsDto
    {
        public bool HasEmployee { get; set; }
        public int Year { get; set; }
        public List<int> Years { get; set; } = new();
        public List<EssPayslipRowDto> Rows { get; set; } = new();
    }

    public class EssSalaryDto
    {
        public bool HasEmployee { get; set; }
        public PayrollSummaryDto Payroll { get; set; } = new();
    }

    public class EssTaxComputationDto
    {
        public string Regime { get; set; } = "";
        public decimal AnnualGross { get; set; }
        public decimal TaxableIncome { get; set; }
        public decimal AnnualTax { get; set; }
        public decimal TdsTillDate { get; set; }
        public decimal MonthlyTds { get; set; }
        public DateTime ComputedOn { get; set; }
    }

    public class EssTaxDto
    {
        public bool HasEmployee { get; set; }
        public string? FinancialYearId { get; set; }
        public string? FinancialYear { get; set; }
        public string? DeclarationId { get; set; }
        public string? DeclarationStatus { get; set; }
        public string? Regime { get; set; }
        public DateTime? SubmittedOn { get; set; }
        public DateTime? VerifiedOn { get; set; }
        public string? VerifierRemarks { get; set; }
        public EssTaxComputationDto? Computation { get; set; }
    }

    public class EssLoanRowDto
    {
        public string Id { get; set; } = "";
        public string Kind { get; set; } = "Loan";   // Loan | Advance
        public string Type { get; set; } = "";
        public decimal Amount { get; set; }
        public int Installments { get; set; }
        public string Status { get; set; } = "";
        public bool IsOpen { get; set; }
        public decimal? Outstanding { get; set; }
        public DateTime? NextDueDate { get; set; }
        public decimal? NextDueAmount { get; set; }
        public DateTime AppliedOn { get; set; }
    }

    public class EssLoansDto
    {
        public bool HasEmployee { get; set; }
        public decimal OutstandingTotal { get; set; }
        public List<EssLoanRowDto> Rows { get; set; } = new();
    }

    public class EssFinanceOverviewDto
    {
        public bool HasEmployee { get; set; }
        public bool HasSalaryStructure { get; set; }
        public decimal MonthlyGross { get; set; }
        public decimal AnnualCtc { get; set; }
        public EssPayslipRowDto? LatestPayslip { get; set; }
        public string? TaxStatus { get; set; }
        public string? FinancialYear { get; set; }
        public int OpenLoans { get; set; }
        public int OpenAdvances { get; set; }
        public decimal OutstandingTotal { get; set; }
    }
}
