namespace Application.DTOs.Payroll
{
    /// <summary>Record counts shown in the Reset confirmation modal (only live, non-deleted rows of the tenant).</summary>
    public class SalaryConfigResetPreviewDto
    {
        // Salary Structure
        public int SalaryAssignments { get; set; }          // SalaryStructure rows (employee salary assignments)
        public int EmployeesAssigned { get; set; }
        public int SalaryTemplates { get; set; }
        public int SalaryComponents { get; set; }
        public int ComponentsUsedByPayroll { get; set; }    // will be DEACTIVATED, never deleted
        // CTC
        public int CtcPolicies { get; set; }
        public int CtcStructureLinks { get; set; }
        // Statutory
        public int StatutoryConfigs { get; set; }
        public int ProfessionalTaxStateRules { get; set; }
        public int CtcProfessionalTaxRules { get; set; }
        // Kept untouched (shown for reassurance)
        public int ProcessedPayrolls { get; set; }
    }

    public class SalaryConfigResetRequest
    {
        /// <summary>structures | ctc | statutory | all</summary>
        public string Scope { get; set; } = "";
        /// <summary>Must be exactly RESET SALARY.</summary>
        public string Confirmation { get; set; } = "";
    }

    public class SalaryConfigResetResultDto
    {
        public string Scope { get; set; } = "";
        public int SalaryAssignmentsDeleted { get; set; }
        public int SalaryTemplatesDeleted { get; set; }
        public int ComponentsDeleted { get; set; }
        public int ComponentsDeactivated { get; set; }
        public int CtcPoliciesDeleted { get; set; }
        public int CtcStructureLinksDeleted { get; set; }
        public int StatutoryConfigsDeleted { get; set; }
        public int ProfessionalTaxRulesDeleted { get; set; }
        public string Message { get; set; } = "";
    }
}
