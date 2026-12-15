using Microsoft.AspNetCore.Mvc;

namespace APP.ViewComponents
{
    /// <summary>
    /// BranchEmployeeFilterComponent - the one reusable Branch / Department / Employee / Employment Status filter
    /// for every HR / Admin screen.
    ///
    ///   @await Component.InvokeAsync("BranchEmployeeFilter", new BranchEmployeeFilterOptions { ... })
    ///
    /// Only the fields a screen needs are switched on (ShowDepartment / ShowEmployee / ShowStatus), so screens where
    /// employee selection is irrelevant stay untouched. Data is loaded lazily by wwwroot/js/branch-employee-filter.js
    /// from /BranchEmployeeFilter/* (server-side search, branch-authorized). Values are posted/read via the hidden
    /// names below and announced to the page through the "bef:change" / "bef:apply" / "bef:clear" DOM events.
    /// </summary>
    public class BranchEmployeeFilterViewComponent : ViewComponent
    {
        public IViewComponentResult Invoke(BranchEmployeeFilterOptions? options)
        {
            options ??= new BranchEmployeeFilterOptions();
            var q = HttpContext.Request.Query;
            if (options.PreselectFromQuery)
            {
                string? Q(string k) => q.TryGetValue(k, out var v) && !string.IsNullOrWhiteSpace(v) ? v.ToString() : null;
                options.SelectedBranchIds ??= Q(options.BranchName) ?? Q("branchIds");
                options.SelectedDepartmentId ??= Q(options.DepartmentName);
                options.SelectedEmployeeId ??= Q(options.EmployeeName);
                options.SelectedStatus ??= Q(options.StatusName);
            }
            return View(options);
        }
    }

    public class BranchEmployeeFilterOptions
    {
        /// <summary>DOM id prefix - give each filter on a page a different one.</summary>
        public string Id { get; set; } = "bef";

        public bool ShowBranch { get; set; } = true;
        public bool ShowDepartment { get; set; } = true;
        public bool ShowEmployee { get; set; } = true;
        public bool ShowStatus { get; set; } = true;
        /// <summary>Renders "Clear Filters" (always useful) and, when true, a "Search" button firing bef:apply.</summary>
        public bool ShowSearchButton { get; set; } = false;
        public bool ShowClearButton { get; set; } = true;

        public bool MultiBranch { get; set; } = false;
        /// <summary>A branch must be picked (auto-selected when the user has exactly one branch).</summary>
        public bool BranchRequired { get; set; } = false;

        /// <summary>Statuses offered, comma separated, from: active,notice,relieved,inactive,all</summary>
        public string Statuses { get; set; } = "active,notice,relieved,inactive,all";
        public string DefaultStatus { get; set; } = "active";

        // form field names (what a plain <form> GET/POST or JS reads)
        public string BranchName { get; set; } = "branchId";
        public string DepartmentName { get; set; } = "departmentId";
        public string EmployeeName { get; set; } = "employeeId";
        public string StatusName { get; set; } = "status";

        public bool PreselectFromQuery { get; set; } = true;
        public string? SelectedBranchIds { get; set; }
        public string? SelectedDepartmentId { get; set; }
        public string? SelectedEmployeeId { get; set; }
        public string? SelectedStatus { get; set; }
        /// <summary>Optional preselected employee label ("EMP001 - Name") so a saved value shows before any request.</summary>
        public string? SelectedEmployeeText { get; set; }

        /// <summary>Extra CSS class on the wrapper (e.g. "bef-inline" to drop the card chrome).</summary>
        public string? CssClass { get; set; }
    }
}
