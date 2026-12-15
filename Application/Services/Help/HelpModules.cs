namespace Application.Services.Help
{
    /// <summary>
    /// Registry of application modules that documentation can be mapped to. The same list is kept in docs/Help/module-map.json
    /// (used by tools/Check-HelpImpact.ps1 to find guides affected by a code change). Controllers are the APP controller names without the suffix.
    /// </summary>
    public record HelpModuleInfo(string Key, string Name, string Description, string[] Controllers);

    public static class HelpModules
    {
        public static readonly IReadOnlyList<HelpModuleInfo> All = new List<HelpModuleInfo>
        {
            new("GETTING_STARTED", "Getting Started", "Login, dashboard, profile and navigation", new[] { "Auth", "Home", "Dashboard", "EmployeeDashboard", "AttendanceDashboard", "Notification", "Announcement", "Event" }),
            new("EMPLOYEE", "Employee Management", "Employee master, profile, onboarding and lifecycle", new[] { "Employee", "EmployeeProfile", "EmployeeStatutory", "EmployeeBank", "Onboarding", "OnboardingTemplate", "EmployeeTransfer", "Rejoining", "ProbationConfirmation", "Pip", "EmployeeTask", "EmployeeFeedback" }),
            new("EMPLOYEE_DOCUMENT", "Employee Documents", "Document types, upload, verification, expiry", new[] { "EmployeeDocument" }),
            new("ORGANIZATION", "Organization Management", "Company, branch, department, designation and masters", new[] { "Company", "Branch", "Department", "Designation", "Location", "City", "State", "Country", "FinancialYear", "Tenant" }),
            new("ATTENDANCE", "Attendance Management", "Attendance, biometric, regularization, shifts, week-off, holidays", new[] { "Attendance", "AttendanceLog", "AttendancePolicy", "AttendanceRegularization", "AttendanceSummary", "TeamAttendance", "BiometricAgent", "BiometricDevice", "BiometricSimulator", "BiometricSync", "EmployeeBiometricMapping", "EsslAttendance", "EsslSync", "HistoricalAttendanceSync", "MonthWiseBiometricSync", "Shift", "EmployeeShiftMapping", "WeekOff", "HolidayGroup", "OnDutyRequest", "WfhRequest", "ShortLeaveRequest", "AttendanceInsights" }),
            new("LEAVE", "Leave Management", "Leave types, applications, approvals, balances", new[] { "LeaveApplication", "LeaveBalance", "LeaveType", "LeaveApprovalHistory", "CompOff", "Leave" }),
            new("OVERTIME", "Overtime Management", "OT policy, requests, approvals, reports", new[] { "OvertimePolicy", "OvertimeRequest", "OvertimeReport", "OvertimeControllerBase", "WeeklyWorkingHours" }),
            new("PAYROLL", "Payroll & Salary", "Salary components, structures, CTC policy, payroll, payslips, tax", new[] { "Payroll", "PayslipRequest", "PayslipVerification", "PayrollLoanRecovery", "SalaryComponent", "SalaryStructure", "SalaryTemplate", "CtcSalary", "CtcStatutory", "CtcBuilder", "CtcExcel", "ComponentMaster", "TaxSlab", "TaxDeclaration", "TaxComputation" }),
            new("STIPEND", "Stipend Management", "Stipend structure, assignment, processing, payslip", new[] { "StipendStructure", "StipendAssignment", "StipendProcessing", "StipendPayslip" }),
            new("LOAN_ADVANCE", "Loans & Advances", "Loan / advance types, policy, requests, recovery", new[] { "EmployeeLoan", "EmployeeAdvance", "AdvanceType", "LoanType", "LoanPolicy", "LoanAdvanceAttachment", "LoanAdvanceAuditLog", "LoanAdvanceDashboard", "LoanAdvanceReport" }),
            new("RECRUITMENT", "Recruitment", "Job openings, candidates, interviews", new[] { "JobOpening", "Candidate", "CandidateApplication", "InterviewSchedule", "RecruitmentDashboard" }),
            new("ASSETS", "Asset Management", "Asset master, categories, allocation", new[] { "Asset", "AssetCategory", "AssetAllocation" }),
            new("SECURITY", "Security & Administration", "Users, roles, permissions, delegation, audit and error logs", new[] { "User", "Role", "Rbac", "Permission", "AppFeatures", "LoginHistory", "ErrorLog", "ClientErrorLog", "RecycleBin", "DatabaseManagement", "ApprovalDelegation" }),
            new("HELP", "Help & Support", "Help Center, FAQ, support tickets", new[] { "Help", "HelpAdmin", "Faq", "SupportTicket" })
        };

        public static HelpModuleInfo? Find(string? key) =>
            All.FirstOrDefault(m => string.Equals(m.Key, key, StringComparison.OrdinalIgnoreCase));

        public static string NameOf(string? key) => Find(key)?.Name ?? (key ?? "");

        /// <summary>Module that owns a controller (case-insensitive), or null.</summary>
        public static HelpModuleInfo? ForController(string? controller) =>
            string.IsNullOrWhiteSpace(controller) ? null :
            All.FirstOrDefault(m => m.Controllers.Any(c => string.Equals(c, controller, StringComparison.OrdinalIgnoreCase)));
    }
}
