using System;
using System.Collections.Generic;
using System.Linq;

namespace Application.DTOs.Dropdown
{
    /// <summary>
    /// Query accepted by the centralized Branch / Department / Employee / Status filter
    /// (BranchEmployeeFilter component -> api/branch-employee-filter/*). Every module uses this one shape.
    /// </summary>
    public class BranchEmployeeFilterDto
    {
        /// <summary>Comma separated branch ids (single or multi select). Empty = "All Branches" (only if the user may).</summary>
        public string? BranchIds { get; set; }
        public string? DepartmentId { get; set; }
        /// <summary>Resolve one already-saved employee (still checked against the caller's branch scope).</summary>
        public string? EmployeeId { get; set; }
        /// <summary>active | notice | relieved | inactive | all (default: active)</summary>
        public string? EmploymentStatus { get; set; }
        /// <summary>Name / employee code / department-name search term.</summary>
        public string? Search { get; set; }
        public int Page { get; set; } = 1;
        public int PageSize { get; set; } = 20;

        public List<string> BranchIdList() =>
            (BranchIds ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Distinct(StringComparer.Ordinal).Take(50).ToList();
    }

    /// <summary>What the signed-in user may see. Computed once per user (cached) and enforced inside every query.</summary>
    public class BranchAccessScope
    {
        public string TenantId { get; set; } = "";
        public string UserId { get; set; } = "";
        /// <summary>True only for admin / System Configurator roles - never the default.</summary>
        public bool AllBranches { get; set; }
        public HashSet<string> BranchIds { get; set; } = new(StringComparer.Ordinal);
        /// <summary>Department HR: limited to this department inside the permitted branch(es).</summary>
        public string? DepartmentId { get; set; }

        public bool CanSeeBranch(string? branchId) =>
            AllBranches || (!string.IsNullOrEmpty(branchId) && BranchIds.Contains(branchId));
    }

    public class BranchOptionItem
    {
        public string Id { get; set; } = "";
        public string Code { get; set; } = "";
        public string Text { get; set; } = "";
    }

    public class BranchOptionsResult
    {
        /// <summary>Show the "All Branches" option (authorized users only).</summary>
        public bool AllowAllBranches { get; set; }
        public List<BranchOptionItem> Items { get; set; } = new();
    }

    public class BranchEmployeeItem
    {
        public string Id { get; set; } = "";
        public string Code { get; set; } = "";
        public string Text { get; set; } = "";
        public string? Description { get; set; }
        public string? BranchId { get; set; }
        public string? BranchName { get; set; }
    }

    public class BranchEmployeeResult
    {
        public List<BranchEmployeeItem> Items { get; set; } = new();
        public bool HasMore { get; set; }
        /// <summary>Set when nothing is returned on purpose (e.g. "Select a branch or type 2+ characters").</summary>
        public string? Hint { get; set; }
    }

    public class DepartmentOptionsResult
    {
        public List<BranchOptionItem> Items { get; set; } = new();
        public bool HasMore { get; set; }
    }
}
