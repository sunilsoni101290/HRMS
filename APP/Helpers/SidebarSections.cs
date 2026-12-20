namespace APP.Helpers
{
    /// <summary>
    /// Presentation-only grouping of the (already role/permission-filtered) top-level sidebar menus into
    /// labelled sections. Menus still come from the AppFeatures table; this only decides which section header
    /// a top-level entry is listed under. Anything that matches no rule is shown under <see cref="Fallback"/>,
    /// so no menu is ever hidden. To re-home a menu or add a new keyword, edit <see cref="Rules"/> only.
    /// </summary>
    public static class SidebarSections
    {
        public const string Workspace = "Workspace";
        public const string Employee = "Employee Management";
        public const string Time = "Time Management";
        public const string Payroll = "Payroll & Benefits";
        public const string Talent = "Talent Management";
        public const string Admin = "Administration";
        public const string Reports = "Reports & Analytics";
        public const string Fallback = "More Modules";

        /// <summary>Order in which the sections are rendered.</summary>
        public static readonly string[] DisplayOrder = { Workspace, Employee, Time, Payroll, Talent, Admin, Reports, Fallback };

        // Evaluated top to bottom, first match wins (so "Employee Reports" lands in Reports, not Employee).
        private static readonly (string Section, string[] Keywords)[] Rules =
        {
            (Reports,  new[] { "report", "analytic" }),
            (Payroll,  new[] { "payroll", "salary", "payslip", "tax", "benefit", "stipend", "ctc", "loan", "advance", "statutory", "reimbursement", "bonus", "gratuity" }),
            (Time,     new[] { "attendance", "leave", "shift", "holiday", "week off", "weekoff", "overtime", "biometric", "essl", "roster", "on duty", "comp off" }),
            (Talent,   new[] { "training", "performance", "skill", "appraisal", "learning", "kpi" }),
            (Employee, new[] { "employee", "organization", "organisation", "recruitment", "onboarding", "company", "department", "designation", "branch" }),
            (Admin,    new[] { "system", "master", "security", "error", "database", "administration", "setting", "audit", "role", "user", "permission", "rbac" }),
        };

        private static readonly string[] WorkspaceExact = { "dashboard", "my dashboard", "tasks", "task", "my tasks" };

        public static string SectionOf(string name)
        {
            var n = (name ?? string.Empty).Trim().ToLowerInvariant();
            if (n.Length == 0) return Fallback;
            if (WorkspaceExact.Contains(n)) return Workspace;
            foreach (var (section, keywords) in Rules)
                if (keywords.Any(k => n.Contains(k))) return section;
            return Fallback;
        }
    }
}
