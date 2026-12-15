using Application.DTOs.Dropdown;
using Domain.Entities;
using System.Collections.Generic;
using System.Linq;
using System.Security.Claims;
using System.Threading;
using System.Threading.Tasks;

namespace Application.Interfaces
{
    /// <summary>
    /// The single place that answers "which branches / departments / employees may this user see and pick".
    /// Reused by the BranchEmployeeFilter UI component and by list/report endpoints (ApplyScope / IsInScope),
    /// so no controller needs its own branch filtering or branch authorization logic.
    /// </summary>
    public interface IBranchEmployeeService
    {
        Task<BranchAccessScope> GetScopeAsync(ClaimsPrincipal user, CancellationToken ct = default);
        Task<BranchOptionsResult> GetBranchesAsync(ClaimsPrincipal user, string? search, CancellationToken ct = default);
        Task<DepartmentOptionsResult> GetDepartmentsAsync(ClaimsPrincipal user, BranchEmployeeFilterDto filter, CancellationToken ct = default);
        Task<BranchEmployeeResult> SearchEmployeesAsync(ClaimsPrincipal user, BranchEmployeeFilterDto filter, CancellationToken ct = default);

        /// <summary>
        /// Ids of every employee the caller may see that also match the filter (branch / department / employee / status).
        /// Lets any list or report endpoint enforce branch authorization and apply the common filter to its own rows
        /// (rows.Where(r => ids.Contains(r.EmployeeId))) without re-implementing branch logic. A null/empty status = no status filter.
        /// Throws UnauthorizedAccessException when the filter names a branch the caller may not access.
        /// </summary>
        Task<HashSet<string>> GetEmployeeIdsAsync(ClaimsPrincipal user, BranchEmployeeFilterDto filter, CancellationToken ct = default);

        /// <summary>True when the employee exists in the caller's tenant AND inside the caller's branch scope.</summary>
        Task<bool> CanAccessEmployeeAsync(ClaimsPrincipal user, string employeeId, CancellationToken ct = default);

        /// <summary>Adds the scope (branch / department) restriction to any Employee query (database level).</summary>
        IQueryable<Employee> ApplyScope(IQueryable<Employee> query, BranchAccessScope scope);

        /// <summary>Scope check for already materialised rows (e.g. DTO lists).</summary>
        bool IsInScope(BranchAccessScope scope, string? branchId, string? departmentId = null);
    }
}
