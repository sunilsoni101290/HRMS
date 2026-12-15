namespace Application.DTOs.Payroll
{
    public class CtcBuilderRequest
    {
        public string? EmployeeId { get; set; }
        /// <summary>Bulk apply: all employees get the same structure from EffectiveFrom (each as its own dated assignment).</summary>
        public List<string> EmployeeIds { get; set; } = new();
        public string? StateName { get; set; }
        public DateTime EffectiveFrom { get; set; } = DateTime.Today;
        /// <summary>Annual CTC; the SERVER derives the monthly CTC (annual / 12, 2 decimals). If 0, Input.MonthlyCtc is used.</summary>
        public decimal AnnualCtc { get; set; }
        public CtcStatutoryInput Input { get; set; } = new();
        public string? TemplateName { get; set; }
        public string? Remarks { get; set; }
    }

    public class CtcBuilderSaveResult
    {
        public bool Success { get; set; }
        public string Message { get; set; } = "";
        public string? TemplateId { get; set; }
        public bool TemplateActive { get; set; }
        public bool Applied { get; set; }
        public List<string> MissingComponents { get; set; } = new();
        public List<string> Errors { get; set; } = new();
        public int AppliedCount { get; set; }
        public int SkippedCount { get; set; }
        public List<string> EmployeeResults { get; set; } = new();
        public List<CtcEmployeeLine> EmployeeLines { get; set; } = new();
    }

    public class CtcHistoryLine
    {
        public string Component { get; set; } = "";
        public bool IsEarning { get; set; }
        public decimal Amount { get; set; }
    }

    public class CtcHistoryRow
    {
        public string StructureId { get; set; } = "";
        public DateTime EffectiveFrom { get; set; }
        public DateTime? EffectiveTo { get; set; }
        /// <summary>Current | Past | Future</summary>
        public string Status { get; set; } = "";
        public string? SourceTemplate { get; set; }
        public int? SourceTemplateVersion { get; set; }
        public string? Remarks { get; set; }
        public decimal Gross { get; set; }
        public decimal Deductions { get; set; }
        /// <summary>True when payroll already exists on/after the effective month; such history is never recalculated.</summary>
        public bool PayrollGenerated { get; set; }
        public List<CtcHistoryLine> Lines { get; set; } = new();
    }

    public class CtcEnsureResult
    {
        public List<string> Created { get; set; } = new();
        public List<string> Existing { get; set; } = new();
    }

    public class CtcEmployeeLine
    {
        public string EmployeeId { get; set; } = "";
        public string? EmployeeName { get; set; }
        public bool Success { get; set; }
        public string Message { get; set; } = "";
    }

    /// <summary>One row of the Excel import: apply a monthly CTC to an employee from an effective date.</summary>
    public class CtcImportRow
    {
        public int RowNumber { get; set; }
        public string EmployeeCode { get; set; } = "";
        public decimal MonthlyCtc { get; set; }
        public DateTime? EffectiveFrom { get; set; }
        public string? StateName { get; set; }
        public CtcSkill Skill { get; set; }
        public PfWagePolicy PfPolicy { get; set; } = PfWagePolicy.Ceiling;
        public bool EpsMember { get; set; } = true;
        public bool AlreadyEsiCovered { get; set; }
        public bool Disabled { get; set; }
        public string? Remarks { get; set; }
    }

    public class CtcImportRequest
    {
        /// <summary>true = validate and calculate only (statutory contribution report); nothing is saved or assigned.</summary>
        public bool DryRun { get; set; }
        public List<CtcImportRow> Rows { get; set; } = new();
    }

    public class CtcImportRowResult
    {
        public int RowNumber { get; set; }
        public string EmployeeCode { get; set; } = "";
        public string? EmployeeName { get; set; }
        public bool Success { get; set; }
        public string Message { get; set; } = "";
        public decimal MonthlyCtc { get; set; }
        public decimal AnnualCtc { get; set; }
        public decimal Gross { get; set; }
        public decimal EmployerCost { get; set; }
        public decimal EmployeeDeductions { get; set; }
        public decimal NetMonthly { get; set; }
        public string? ConfigName { get; set; }
        /// <summary>Monthly amount per engine line code (BASIC, HRA, EPF_ER, ...).</summary>
        public Dictionary<string, decimal> Amounts { get; set; } = new();
    }

    public class CtcImportResult
    {
        public bool DryRun { get; set; }
        public int Total => Rows.Count;
        public int Succeeded => Rows.Count(x => x.Success);
        public int Failed => Rows.Count - Succeeded;
        public List<CtcImportRowResult> Rows { get; set; } = new();
    }

    public class CtcStructureExportRow
    {
        public string EmployeeCode { get; set; } = "";
        public string EmployeeName { get; set; } = "";
        public DateTime EffectiveFrom { get; set; }
        public DateTime? EffectiveTo { get; set; }
        public string? SourceTemplate { get; set; }
        public decimal MonthlyGross { get; set; }
        public decimal MonthlyDeductions { get; set; }
        public decimal MonthlyNet { get; set; }
        public decimal AnnualGross { get; set; }
        public Dictionary<string, decimal> Components { get; set; } = new();
    }
}
