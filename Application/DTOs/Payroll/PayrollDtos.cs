using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;

namespace Application.DTOs.Payroll
{
    // ==============================
    // Salary Component
    // ==============================

    public class SalaryComponentDto
    {
        public string? Id { get; set; }

        [Required(ErrorMessage = "Please enter Component Name.")]
        [MaxLength(100)]
        [Display(Name = "Component Name")]
        public string Name { get; set; }

        [Required(ErrorMessage = "Please enter Component Code.")]
        [MaxLength(50)]
        [Display(Name = "Code")]
        public string Code { get; set; }

        // 1 = Earning, 2 = Deduction
        [Display(Name = "Component Type")]
        public int ComponentType { get; set; } = 1;
        public string? ComponentTypeText { get; set; }

        [Display(Name = "Taxable")]
        public bool IsTaxable { get; set; }

        [Display(Name = "PF Applicable")]
        public bool IsPFApplicable { get; set; }

        [Display(Name = "ESIC Applicable")]
        public bool IsESICApplicable { get; set; }

        public string? TenantId { get; set; }
        public string CreatedBy { get; set; }
        public DateTime? ModifiedOn { get; set; }
        public string? ModifiedBy { get; set; }
    }

    public class SalaryComponentListDto
    {
        public string Id { get; set; }
        public string Name { get; set; }
        public string Code { get; set; }
        public int ComponentType { get; set; }
        public string? ComponentTypeText { get; set; }
        public bool IsTaxable { get; set; }
        public bool IsPFApplicable { get; set; }
        public bool IsESICApplicable { get; set; }
    }

    // ==============================
    // Salary Structure
    // ==============================

    public class SalaryStructureDto
    {
        public string? Id { get; set; }

        [Required(ErrorMessage = "Please select an Employee.")]
        [Display(Name = "Employee")]
        public string EmployeeId { get; set; }
        public string? EmployeeName { get; set; }

        [Required(ErrorMessage = "Please select the Effective Date.")]
        [Display(Name = "Effective From")]
        [DataType(DataType.Date)]
        public DateTime EffectiveFrom { get; set; } = DateTime.UtcNow;

        // Set only when this assignment was created by applying a
        // Salary Template (single/bulk Assign) - null for one-off
        // assignments (including legacy Excel import).
        public string? SourceTemplateId { get; set; }
        public string? SourceTemplateName { get; set; }

        public string? TenantId { get; set; }
        public string CreatedBy { get; set; }
        public DateTime? ModifiedOn { get; set; }
        public string? ModifiedBy { get; set; }

        public List<SalaryStructureLineDto> Details { get; set; } = new();

        // Display helpers
        public decimal TotalEarnings { get; set; }
        public decimal TotalDeductions { get; set; }
        public decimal NetSalary { get; set; }
    }

    public class SalaryStructureLineDto
    {
        public string? Id { get; set; }
        public string SalaryComponentId { get; set; }
        public string? SalaryComponentName { get; set; }
        public int ComponentType { get; set; } // 1 earning / 2 deduction
        public decimal Amount { get; set; }
    }

    public class SalaryStructureListDto
    {
        public string Id { get; set; }
        public string? EmployeeId { get; set; }
        public string? EmployeeName { get; set; }
        public string? EmployeeCode { get; set; }
        public DateTime EffectiveFrom { get; set; }
        public decimal TotalEarnings { get; set; }
        public decimal TotalDeductions { get; set; }
        public decimal NetSalary { get; set; }
        public int ComponentCount { get; set; }

        // Set only when this per-employee assignment was created by
        // applying a Salary Template (single/bulk Assign) - null for
        // one-off assignments (including legacy Excel import).
        public string? SourceTemplateId { get; set; }
        public string? SourceTemplateName { get; set; }
    }

    // ==============================
    // Salary Template (reusable master - Section: Salary Structure
    // Management. See Domain/Entities/SalaryTemplate.cs remarks for how
    // this differs from SalaryStructure above, which is the actual
    // per-employee assignment record.)
    // ==============================

    public class SalaryTemplateDto
    {
        public string? Id { get; set; }

        [Required(ErrorMessage = "Please enter a Structure Name.")]
        [MaxLength(150)]
        [Display(Name = "Structure Name")]
        public string Name { get; set; }

        // Unique per tenant. Leave blank on create to auto-generate (SS-0001...).
        [MaxLength(50)]
        [RegularExpression(@"^[A-Za-z0-9][A-Za-z0-9_\-]{1,49}$", ErrorMessage = "Structure Code may contain letters, digits, '-' and '_' (2 to 50 characters).")]
        [Display(Name = "Structure Code")]
        public string? Code { get; set; }

        [MaxLength(500)]
        public string? Description { get; set; }

        [Display(Name = "Salary Type")]
        public string SalaryType { get; set; } = "Custom";

        [Display(Name = "Department")]
        public string? DepartmentId { get; set; }
        public string? DepartmentName { get; set; }

        [Display(Name = "CTC Policy (PF / ESI / PT)")]
        public string? CtcSalaryPolicyId { get; set; }
        public string? CtcSalaryPolicyName { get; set; }

        [Required(ErrorMessage = "Please select the Effective Date.")]
        [Display(Name = "Effective From")]
        [DataType(DataType.Date)]
        public DateTime EffectiveFrom { get; set; } = DateTime.UtcNow;

        [Display(Name = "Effective To")]
        [DataType(DataType.Date)]
        public DateTime? EffectiveTo { get; set; }

        // Draft / Active / Inactive / Archived. Only a user holding Approve
        // can save a structure as Active; everyone else's save is a Draft.
        [Display(Name = "Status")]
        public string Status { get; set; } = "Draft";

        // Mirrors Status == Active (kept so older callers keep working).
        public bool IsActive { get; set; }

        public int Version { get; set; } = 1;

        [Display(Name = "Allow employee-specific amounts")]
        public bool AllowEmployeeOverride { get; set; } = true;

        [MaxLength(500)]
        [Display(Name = "Change Remarks")]
        public string? ChangeRemarks { get; set; }

        public string? TenantId { get; set; }
        public string CreatedBy { get; set; }
        public DateTime? ModifiedOn { get; set; }
        public string? ModifiedBy { get; set; }

        public List<SalaryTemplateLineDto> Details { get; set; } = new();

        // Display helpers
        public decimal TotalEarnings { get; set; }
        public decimal TotalDeductions { get; set; }
        public decimal GrossSalary { get; set; }

        // How many DISTINCT employees currently carry an assignment
        // sourced from this template - read-only, populated on GetById.
        public int EmployeeCount { get; set; }
    }

    public class SalaryTemplateLineDto
    {
        public string? Id { get; set; }

        [Required(ErrorMessage = "Please select a Salary Component.")]
        public string SalaryComponentId { get; set; }
        public string? SalaryComponentName { get; set; }
        public int ComponentType { get; set; } // 1 earning / 2 deduction

        [Range(0, double.MaxValue, ErrorMessage = "Amount cannot be negative.")]
        public decimal Amount { get; set; }

        // 1 = Fixed (only supported value today - see
        // SalaryTemplateDetail.CalculationType's remarks)
        public int CalculationType { get; set; } = 1;
    }

    public class SalaryTemplateListDto
    {
        public string Id { get; set; }
        public string? Code { get; set; }
        public string Name { get; set; }
        public string? Description { get; set; }
        public string SalaryType { get; set; } = "Custom";
        public string? DepartmentId { get; set; }
        public string? DepartmentName { get; set; }
        public string Status { get; set; } = "Draft";
        public int Version { get; set; } = 1;
        public DateTime EffectiveFrom { get; set; }
        public DateTime? EffectiveTo { get; set; }
        public decimal GrossSalary { get; set; }
        public int ComponentCount { get; set; }
        public int EmployeeCount { get; set; }
        public bool IsActive { get; set; }
    }

    // Bulk "Assign Salary Structure" - applies one template to many
    // employees in a single call/transaction (see SalaryTemplateService.
    // AssignAsync's remarks for the per-employee skip/overlap rules).
    public class SalaryTemplateAssignDto
    {
        [Required(ErrorMessage = "Please select a Salary Structure (template).")]
        public string SalaryTemplateId { get; set; }

        [Required(ErrorMessage = "Please select at least one employee.")]
        [MinLength(1, ErrorMessage = "Please select at least one employee.")]
        public List<string> EmployeeIds { get; set; } = new();

        [Required(ErrorMessage = "Please select the Effective Date.")]
        [Display(Name = "Effective From")]
        [DataType(DataType.Date)]
        public DateTime EffectiveFrom { get; set; } = DateTime.UtcNow;

        [Display(Name = "Effective To")]
        [DataType(DataType.Date)]
        public DateTime? EffectiveTo { get; set; }

        [MaxLength(500)]
        public string? Remarks { get; set; }

        // Employee-specific amounts (only when the structure allows it);
        // applied to every employee in this call. Components not listed
        // keep the structure's amount.
        public List<SalaryTemplateAmountOverrideDto> Overrides { get; set; } = new();

        public string? TenantId { get; set; }
        public string CreatedBy { get; set; }
    }

    public class SalaryTemplateAmountOverrideDto
    {
        public string SalaryComponentId { get; set; }
        public decimal Amount { get; set; }
    }

    public class SalaryTemplateAssignResultLineDto
    {
        public string EmployeeId { get; set; }
        public string? EmployeeName { get; set; }
        public bool Success { get; set; }
        public string Message { get; set; }
    }

    public class SalaryTemplateAssignResultDto
    {
        public int TotalSelected { get; set; }
        public int AppliedCount { get; set; }
        public int SkippedCount { get; set; }
        public List<SalaryTemplateAssignResultLineDto> Results { get; set; } = new();
    }

    public class SalaryTemplateSummaryDto
    {
        public int Total { get; set; }
        public int Active { get; set; }
        public int Draft { get; set; }
        // Inactive + Archived
        public int Inactive { get; set; }
        // Distinct employees with a current/future assignment from any structure
        public int AssignedEmployees { get; set; }
    }

    // What the Delete confirmation shows BEFORE anything is deleted.
    // Mode: Draft | ActiveUnassigned | Assigned | PayrollProtected
    public class SalaryTemplateDeleteCheckDto
    {
        public string Id { get; set; }
        public string Name { get; set; }
        public string Status { get; set; }
        public string Mode { get; set; }
        public bool CanDelete { get; set; }
        public bool CanDeactivate { get; set; }
        public int AssignedEmployees { get; set; }
        public int PayrollRecords { get; set; }
        public int FinalizedPayrollRecords { get; set; }
        public string Message { get; set; }
    }

    public class SalaryTemplateActionRequest
    {
        public string? Remarks { get; set; }
    }

    public class SalaryTemplateAssignmentDto
    {
        public string Id { get; set; }
        public string EmployeeId { get; set; }
        public string? EmployeeCode { get; set; }
        public string? EmployeeName { get; set; }
        public string? DepartmentName { get; set; }
        public string? TemplateId { get; set; }
        public string? TemplateCode { get; set; }
        public string? TemplateName { get; set; }
        public int? TemplateVersion { get; set; }
        public DateTime EffectiveFrom { get; set; }
        public DateTime? EffectiveTo { get; set; }
        // Current | Future | Ended
        public string State { get; set; }
        public decimal Gross { get; set; }
        public string? Remarks { get; set; }
        public DateTime CreatedOn { get; set; }
        public string? CreatedBy { get; set; }
    }

    public class SalaryTemplateAuditDto
    {
        public string Action { get; set; }
        public string? Details { get; set; }
        public string? PerformedBy { get; set; }
        public DateTime PerformedOn { get; set; }
    }

    public class SalaryTemplatePolicyOptionDto
    {
        public string Id { get; set; } = "";
        public string Text { get; set; } = "";
    }

    // ==============================
    // Payroll
    // ==============================

    public class PayrollGenerateDto
    {
        [Display(Name = "Year")]
        public int SalaryYear { get; set; } = DateTime.UtcNow.Year;

        [Display(Name = "Month")]
        public int SalaryMonth { get; set; } = DateTime.UtcNow.Month;

        // Optional: single employee. Empty = all employees with a structure.
        [Display(Name = "Employee")]
        public string? EmployeeId { get; set; }

        public string? CompanyId { get; set; }
        public string? BranchId { get; set; }

        [Display(Name = "Prorate by Attendance")]
        public bool Prorated { get; set; } = true;

        public string? TenantId { get; set; }
        public string CreatedBy { get; set; }
    }

    public class PayrollDto
    {
        public string? Id { get; set; }

        public string EmployeeId { get; set; }
        public string? EmployeeName { get; set; }
        public string? EmployeeCode { get; set; }
        public string? EmployeePhotoUrl { get; set; }

        // Payslip letterhead / employee-detail fields - all optional/nullable
        // since not every employee has a PF or bank record on file, and a
        // payslip must still render (blank rather than throw) if one is
        // missing. Populated in PayrollBusinessService from Company/
        // Department/Designation/EmployeePFDetail/EmployeeBankDetail, none
        // of which PayrollDto carried before this redesign.
        public string? CompanyName { get; set; }
        public string? CompanyAddress { get; set; }
        public string? CompanyLogoUrl { get; set; }

        public string? DepartmentName { get; set; }
        public string? DesignationName { get; set; }

        public string? PAN { get; set; }
        public string? UAN { get; set; }

        // Masked for display (e.g. "XXXXXX4589") - never the full account
        // number, matching the sample payslip's own masking convention.
        public string? BankAccountMasked { get; set; }

        // "Rupees Seventy Three Thousand Eight Hundred Only." - computed
        // server-side (NumberToWordsHelper) so the view never has to
        // duplicate currency-formatting logic.
        public string? NetPayInWords { get; set; }

        public string? CompanyId { get; set; }
        public string? BranchId { get; set; }

        public int SalaryYear { get; set; }
        public int SalaryMonth { get; set; }
        public string? MonthName { get; set; }
        public DateTime SalaryDate { get; set; }

        public decimal GrossSalary { get; set; }
        public decimal TotalEarnings { get; set; }
        public decimal TotalDeductions { get; set; }
        public decimal NetSalary { get; set; }

        public decimal? TotalWorkingDays { get; set; }
        public decimal? PresentDays { get; set; }
        public decimal? LeaveDays { get; set; }
        public decimal? PaidLeaveDays { get; set; }
        public decimal? UnpaidLeaveDays { get; set; }
        public decimal? PayableDays { get; set; }
        public int? ProrationBasisUsed { get; set; }
        public string? ProrationBasisUsedName { get; set; }

        public string? Status { get; set; }

        public int RecalculatedCount { get; set; }
        public DateTime? LastRecalculatedOn { get; set; }
        public string? LastRecalculatedBy { get; set; }

        public List<PayrollLineDto> Details { get; set; } = new();
    }

    public class PayrollLineDto
    {
        public string Id { get; set; }
        public string? SalaryComponentId { get; set; }
        public string? SalaryComponentName { get; set; }
        public decimal Amount { get; set; }
        public bool IsEarning { get; set; }
    }

    public class PayrollListDto
    {
        public string Id { get; set; }
        public string? EmployeeId { get; set; }
        public string? EmployeeName { get; set; }
        public string? EmployeeCode { get; set; }
        public int SalaryYear { get; set; }
        public int SalaryMonth { get; set; }
        public string? MonthName { get; set; }
        public string? DepartmentName { get; set; }
        public string? DesignationName { get; set; }
        // Both derived from existing PayrollDetail rows for this payroll
        // (Code == "BASIC" vs. other earning components) - a display split
        // of the already-final GrossSalary, never a recalculation of it.
        public decimal BasicSalary { get; set; }
        public decimal Allowances { get; set; }
        public decimal GrossSalary { get; set; }
        // Sourced directly from Payroll.TotalDeductions (the payroll engine's
        // own stored figure) - never recomputed as Gross - Net here.
        public decimal Deductions { get; set; }
        public decimal NetSalary { get; set; }
        public decimal? PresentDays { get; set; }
        public decimal? TotalWorkingDays { get; set; }
        public decimal? PayableDays { get; set; }
        public string? Status { get; set; }
        public int RecalculatedCount { get; set; }
    }

    public class PayrollGenerateResultDto
    {
        public int Generated { get; set; }
        public int Skipped { get; set; }
        public List<string> Messages { get; set; } = new();
    }

    // ==============================
    // Salary Processing (attendance-based proration) - see
    // SalaryCalculationService. PayableDays = Present + Paid Leave, capped
    // to TotalDaysInPeriod and to the employee's employed window in the
    // month. NetSalary-per-earning-line = FullAmount * PayableDays /
    // TotalDaysInPeriod (Deductions are NOT prorated - flat, unchanged from
    // the Salary Structure, matching this codebase's existing behavior;
    // there is no PF/ESI/PT/TDS calculation engine here today).
    // ==============================

    public class SalaryCalculationLineDto
    {
        public string SalaryComponentId { get; set; }
        public string? SalaryComponentName { get; set; }
        public int ComponentType { get; set; } // 1 Earning / 2 Deduction
        public decimal FullAmount { get; set; }
        public decimal ProratedAmount { get; set; }
        public decimal LopDeduction { get; set; }          // M x LOP days / calendar days (applied once, here)
        public decimal JoiningExitDeduction { get; set; }  // M x (calendar days - EligibleDays) / calendar days
    }

    public class SalaryCalculationResultDto
    {
        public string EmployeeId { get; set; }
        public string? EmployeeName { get; set; }
        public string? EmployeeCode { get; set; }

        public int SalaryYear { get; set; }
        public int SalaryMonth { get; set; }

        // The basis actually used for THIS calculation (from the
        // employee's Company's active AttendancePolicy at calculation
        // time).
        public int ProrationBasisUsed { get; set; }
        public string? ProrationBasisUsedName { get; set; }
        public decimal TotalDaysInPeriod { get; set; }

        public decimal PresentDays { get; set; }
        public decimal PaidLeaveDays { get; set; }
        public decimal UnpaidLeaveDays { get; set; }
        public decimal PayableDays { get; set; }

        // Calendar-days breakdown (Domain.Helper.PayrollPolicy)
        public decimal CalendarDays { get; set; }          // days in the payroll month = the salary divisor
        public decimal EligibleDays { get; set; }          // calendar days - joining/exit non-payable days
        public decimal JoiningExitNonPayableDays { get; set; }
        public decimal LopDays { get; set; }               // final LOP days, counted once (also stored as UnpaidLeaveDays)
        public decimal DailyRate { get; set; }             // MonthlySalary / calendar days
        public decimal LopDeduction { get; set; }
        public decimal JoiningExitDeduction { get; set; }
        public string? FormulaVersion { get; set; }
        public List<string> Breakdown { get; set; } = new();

        public decimal MonthlySalary { get; set; }     // full, unprorated gross earnings
        public decimal GrossSalary { get; set; }        // prorated earnings total
        public decimal TotalDeductions { get; set; }     // flat, unprorated
        public decimal NetSalary { get; set; }

        public List<SalaryCalculationLineDto> Lines { get; set; } = new();

        // Non-fatal notices for the Review screen - e.g. "2 duplicate
        // attendance rows on 2026-01-05 were de-duplicated", "Employee
        // joined mid-month - days before Joining Date are excluded".
        public List<string> Warnings { get; set; } = new();

        // Fatal - this employee cannot be processed (no salary structure,
        // etc.) - CanProcess is false and NetSalary/Lines are meaningless.
        public bool CanProcess { get; set; } = true;
        public string? BlockReason { get; set; }

        public bool AlreadyProcessed { get; set; }
        public string? ExistingPayrollId { get; set; }
        public string? ExistingPayrollStatus { get; set; }
    }

    public class SalaryProcessingPreviewDto
    {
        public int SalaryYear { get; set; }
        public int SalaryMonth { get; set; }
        public string? MonthName { get; set; }

        // Diagnostic only - how many employees matched Tenant/Company/Branch
        // BEFORE the salary-structure requirement was applied. Lets the UI
        // tell "no employees at all for this company/branch" apart from
        // "employees exist, but none have a salary structure effective for
        // this period" instead of showing one blanket message for both -
        // see PayrollBusinessService.PreviewAsync.
        public int EmployeesMatchingFilterCount { get; set; }

        public List<SalaryCalculationResultDto> Employees { get; set; } = new();
    }

    // Bulk "Process Salary" - Review screen posts back exactly the
    // employees the user confirmed (never a bare month/company filter
    // re-evaluated blind at process time - what HR reviewed is what gets
    // processed).
    public class SalaryProcessRequestDto
    {
        [Required]
        public int SalaryYear { get; set; }

        [Required]
        public int SalaryMonth { get; set; }

        [Required(ErrorMessage = "Please select at least one employee to process.")]
        [MinLength(1, ErrorMessage = "Please select at least one employee to process.")]
        public List<string> EmployeeIds { get; set; } = new();

        public string? TenantId { get; set; }
        public string CreatedBy { get; set; }
    }

    public class SalaryRecalculateRequestDto
    {
        [Required]
        public string PayrollId { get; set; }

        // Required (server-enforced) when the target Payroll's Status is
        // "Processed" - see PayrollBusinessService.RecalculateAsync's
        // Draft/Processed/Paid rules.
        public string? Remarks { get; set; }

        public string PerformedBy { get; set; }
    }

    // ==============================
    // Payroll Dashboard
    // ==============================

    public class PayrollDashboardDto
    {
        public int Year { get; set; }
        public int Month { get; set; }
        public string? MonthName { get; set; }

        // KPI cards (selected month)
        public decimal TotalGross { get; set; }
        public decimal TotalDeductions { get; set; }
        public decimal TotalNet { get; set; }
        public decimal AverageNet { get; set; }
        public int EmployeesPaid { get; set; }

        // Status breakdown (selected month)
        public int DraftCount { get; set; }
        public int ProcessedCount { get; set; }
        public int PaidCount { get; set; }

        // Setup coverage
        public int SalaryStructureCount { get; set; }
        public int SalaryComponentCount { get; set; }

        // Company-wide active employee count (NOT limited to employees who
        // have a payroll record for the selected month - EmployeesPaid above
        // is that narrower count). Used for the "Total Employees" KPI card.
        public int TotalActiveEmployees { get; set; }

        public List<PayrollTrendPointDto> MonthlyTrend { get; set; } = new();
        public List<PayrollTopEarnerDto> TopEarners { get; set; } = new();

        // Earning-component breakdown for the selected month, derived purely
        // from existing PayrollDetail rows (IsEarning == true) grouped by
        // SalaryComponent name - never a recalculation of payroll amounts.
        public List<PayrollSalaryDistributionItemDto> SalaryDistribution { get; set; } = new();

        // Most recently processed payroll records (latest first), for the
        // "Recent Payroll Payments" table.
        public List<PayrollRecentPaymentDto> RecentPayments { get; set; } = new();
    }

    public class PayrollSalaryDistributionItemDto
    {
        public string ComponentName { get; set; } = "";
        public decimal Amount { get; set; }
        public decimal Percentage { get; set; }
    }

    public class PayrollRecentPaymentDto
    {
        public string Id { get; set; } = "";
        public string? EmployeeCode { get; set; }
        public string? EmployeeName { get; set; }
        public string? DepartmentName { get; set; }
        public int SalaryYear { get; set; }
        public int SalaryMonth { get; set; }
        public string? MonthName { get; set; }
        public decimal GrossSalary { get; set; }
        public decimal Deductions { get; set; }
        public decimal NetSalary { get; set; }
        public string? Status { get; set; }
    }

    public class PayrollTrendPointDto
    {
        public int Year { get; set; }
        public int Month { get; set; }
        public string? MonthName { get; set; }
        public decimal TotalGross { get; set; }
        public decimal TotalDeductions { get; set; }
        public decimal TotalNet { get; set; }
        public int Count { get; set; }
    }

    public class PayrollTopEarnerDto
    {
        public string? EmployeeName { get; set; }
        public string? EmployeeCode { get; set; }
        public decimal NetSalary { get; set; }
    }
}
