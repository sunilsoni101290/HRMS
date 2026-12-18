namespace Application.DTOs.Payroll
{
    /// <summary>Filters for the Employee-wise CTC &amp; Salary Component Matrix report. Branch / department / employee / status
    /// are resolved to an employee-id set by IBranchEmployeeService in the API controller (same scope rules as every other module).</summary>
    public class PayrollMatrixFilter
    {
        /// <summary>Salary period (any day of the month). Defaults to the current month.</summary>
        public DateTime? Period { get; set; }
        public string? BranchIds { get; set; }
        public string? DepartmentId { get; set; }
        public string? DesignationId { get; set; }
        public string? EmployeeId { get; set; }
        /// <summary>Salary Template (Salary Structure) the assignment was created from.</summary>
        public string? SalaryTemplateId { get; set; }
        /// <summary>CTC Salary Policy the structure was calculated with.</summary>
        public string? PolicyId { get; set; }
        /// <summary>active | notice | relieved | inactive | all</summary>
        public string? EmploymentStatus { get; set; }
        /// <summary>1-based page; PageSize 0 = every row (Excel / PDF / Print).</summary>
        public int Page { get; set; } = 1;
        public int PageSize { get; set; } = 100;
    }

    public class PayrollMatrixColumn
    {
        /// <summary>Unique key, e.g. E:BASIC, D:EPF_EE, C:EPS_ER.</summary>
        public string Key { get; set; } = "";
        public string Code { get; set; } = "";
        public string Name { get; set; } = "";
        /// <summary>Earning | Deduction | Employer</summary>
        public string Group { get; set; } = "";
    }

    public class PayrollMatrixAmount
    {
        public decimal Monthly { get; set; }
        public decimal Annual { get; set; }
    }

    public class PayrollMatrixRow
    {
        public string EmployeeId { get; set; } = "";
        public string EmployeeCode { get; set; } = "";
        public string EmployeeName { get; set; } = "";
        public string? Department { get; set; }
        public string? Designation { get; set; }
        public string? Branch { get; set; }
        public DateTime? DateOfJoining { get; set; }
        public string? SalaryStructure { get; set; }
        public string? Policy { get; set; }
        public bool HasStructure { get; set; }
        /// <summary>Component key -> amount. A missing key means "not applicable / not assigned" (shown as a dash), 0 means applicable but nil.</summary>
        public Dictionary<string, PayrollMatrixAmount> Amounts { get; set; } = new();
        public decimal TotalEarnings { get; set; }
        public decimal EmployeeDeductions { get; set; }
        public decimal NetSalary { get; set; }
        public decimal EmployerContributions { get; set; }
        public decimal TotalCtc { get; set; }
        public decimal AnnualCtc { get; set; }
        public decimal AnnualEarnings { get; set; }
        public decimal AnnualDeductions { get; set; }
        public decimal AnnualNet { get; set; }
        public decimal AnnualEmployer { get; set; }
        public string? Note { get; set; }
    }

    public class PayrollMatrixResult
    {
        public DateTime Period { get; set; }
        public DateTime AsOf { get; set; }
        public List<PayrollMatrixColumn> Columns { get; set; } = new();
        public List<PayrollMatrixRow> Rows { get; set; } = new();
        /// <summary>Grand totals over EVERY filtered employee (not just the page).</summary>
        public PayrollMatrixRow Totals { get; set; } = new();
        public int TotalEmployees { get; set; }
        public int EmployeesWithStructure { get; set; }
        public int Page { get; set; }
        public int PageSize { get; set; }
        public List<string> Warnings { get; set; } = new();
        public DateTime GeneratedOn { get; set; } = DateTime.Now;
    }

    public class PayrollMatrixLookups
    {
        public List<PayrollMatrixLookupItem> Designations { get; set; } = new();
        public List<PayrollMatrixLookupItem> SalaryTemplates { get; set; } = new();
        public List<PayrollMatrixLookupItem> Policies { get; set; } = new();
    }

    public class PayrollMatrixLookupItem
    {
        public string Id { get; set; } = "";
        public string Name { get; set; } = "";
    }
}
