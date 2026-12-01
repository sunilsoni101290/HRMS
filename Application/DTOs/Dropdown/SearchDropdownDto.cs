using System.Collections.Generic;

namespace Application.DTOs.Dropdown
{
    /// <summary>Query for the global searchable dropdown (server-side search + paging).</summary>
    public class DropdownSearchQuery
    {
        public string? Search { get; set; }
        public int Page { get; set; } = 1;
        public int PageSize { get; set; } = 20;
        public string? CompanyId { get; set; }
        public string? BranchId { get; set; }
        public string? DepartmentId { get; set; }
        public string? DesignationId { get; set; }
        /// <summary>Include inactive records (default false). An already-saved value is always resolvable by id.</summary>
        public bool IncludeInactive { get; set; }
    }

    /// <summary>One selectable row. Id is the real database key (EmployeeId etc.); Code is for display/search only.</summary>
    public class SearchDropdownItem
    {
        public string Id { get; set; } = "";
        public string? Code { get; set; }
        public string Text { get; set; } = "";
        public string? Description { get; set; }
    }

    public class SearchDropdownResult
    {
        public List<SearchDropdownItem> Items { get; set; } = new();
        public bool HasMore { get; set; }
    }

    /// <summary>Employee-specific data loaded when an employee is selected.</summary>
    public class EmployeeRelatedDataDto
    {
        public string Id { get; set; } = "";
        public string EmployeeCode { get; set; } = "";
        public string FullName { get; set; } = "";
        public string? CompanyId { get; set; }
        public string? BranchId { get; set; }
        public string? BranchName { get; set; }
        public string? DepartmentId { get; set; }
        public string? DepartmentName { get; set; }
        public string? DesignationId { get; set; }
        public string? DesignationName { get; set; }
        public System.DateTime JoiningDate { get; set; }
    }
}
