using Application.DTOs.Dropdown;
using Application.Interfaces;
using Domain.Entities;
using Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Configuration;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Claims;
using System.Threading;
using System.Threading.Tasks;

namespace Application.Services
{
    /// <summary>
    /// Centralized branch-wise employee filtering + branch authorization.
    ///
    /// Access model (no new tables - built on User.BranchId / Employee.BranchId / role names, same convention as
    /// SessionHelper.IsAdminRole):
    ///   * Admin / System Configurator roles ("admin", "configurator" in the role name) -> every branch of their tenant
    ///   * every other role (Branch HR, Department HR, managers ...) -> ONLY the branch on their user record and the
    ///     branch of their linked employee record; roles containing "department" are further limited to that employee's
    ///     department.
    ///   * a non-admin user with no branch at all sees NOTHING (fail closed) unless
    ///     BranchAccess:UnassignedUsersSeeAllBranches=true is set in configuration.
    /// Every query below is tenant scoped, branch scoped, AsNoTracking, paged and runs in a single SQL statement.
    /// </summary>
    public class BranchEmployeeService : IBranchEmployeeService
    {
        private const int MaxPageSize = 50;
        private static readonly TimeSpan ScopeTtl = TimeSpan.FromMinutes(3);
        private static readonly TimeSpan MasterTtl = TimeSpan.FromMinutes(5);

        private readonly ApplicationDbContext _db;
        private readonly IMemoryCache _cache;
        private readonly IConfiguration _config;

        public BranchEmployeeService(ApplicationDbContext db, IMemoryCache cache, IConfiguration config)
        {
            _db = db; _cache = cache; _config = config;
        }

        // ------------------------------------------------------------------ scope

        public async Task<BranchAccessScope> GetScopeAsync(ClaimsPrincipal user, CancellationToken ct = default)
        {
            var tenant = user.FindFirst("TenantId")?.Value ?? "";
            var userId = user.FindFirst("UserId")?.Value ?? "";
            if (string.IsNullOrEmpty(tenant) || string.IsNullOrEmpty(userId))
                return new BranchAccessScope { TenantId = tenant, UserId = userId };   // nothing allowed

            var roles = user.FindAll(ClaimTypes.Role).Concat(user.FindAll("role"))
                .Select(c => (c.Value ?? "").Trim().ToLowerInvariant()).Where(r => r.Length > 0).Distinct().ToList();
            var key = $"bef:scope:{tenant}:{userId}:{string.Join('|', roles)}";
            if (_cache.TryGetValue(key, out BranchAccessScope? cached) && cached != null) return cached;

            var scope = new BranchAccessScope { TenantId = tenant, UserId = userId };
            if (roles.Any(r => r.Contains("admin") || r.Contains("configurator")))
            {
                scope.AllBranches = true;
            }
            else
            {
                var u = await _db.Users.AsNoTracking().Where(x => x.Id == userId && x.TenantId == tenant)
                    .Select(x => new
                    {
                        x.BranchId,
                        EmpBranchId = x.Employee != null ? x.Employee.BranchId : null,
                        EmpDepartmentId = x.Employee != null ? x.Employee.DepartmentId : null
                    }).FirstOrDefaultAsync(ct);

                if (u != null)
                {
                    if (!string.IsNullOrEmpty(u.BranchId)) scope.BranchIds.Add(u.BranchId);
                    if (!string.IsNullOrEmpty(u.EmpBranchId)) scope.BranchIds.Add(u.EmpBranchId);
                    if (roles.Any(r => r.Contains("department")) && !string.IsNullOrEmpty(u.EmpDepartmentId))
                        scope.DepartmentId = u.EmpDepartmentId;
                }
                if (scope.BranchIds.Count == 0 && _config.GetValue<bool>("BranchAccess:UnassignedUsersSeeAllBranches"))
                    scope.AllBranches = true;
            }
            _cache.Set(key, scope, ScopeTtl);
            return scope;
        }

        public IQueryable<Employee> ApplyScope(IQueryable<Employee> query, BranchAccessScope scope)
        {
            query = query.Where(e => e.TenantId == scope.TenantId);
            if (!scope.AllBranches)
            {
                var ids = scope.BranchIds.ToList();
                query = ids.Count == 0 ? query.Where(e => false) : query.Where(e => e.BranchId != null && ids.Contains(e.BranchId));
                if (!string.IsNullOrEmpty(scope.DepartmentId)) { var d = scope.DepartmentId; query = query.Where(e => e.DepartmentId == d); }
            }
            return query;
        }

        public bool IsInScope(BranchAccessScope scope, string? branchId, string? departmentId = null)
        {
            if (scope.AllBranches) return true;
            if (!scope.CanSeeBranch(branchId)) return false;
            return string.IsNullOrEmpty(scope.DepartmentId) || scope.DepartmentId == departmentId;
        }

        public async Task<bool> CanAccessEmployeeAsync(ClaimsPrincipal user, string employeeId, CancellationToken ct = default)
        {
            if (string.IsNullOrWhiteSpace(employeeId)) return false;
            var scope = await GetScopeAsync(user, ct);
            return await ApplyScope(_db.Employees.AsNoTracking(), scope).AnyAsync(e => e.Id == employeeId, ct);
        }

        // ------------------------------------------------------------------ cached masters

        private sealed record BranchRow(string Id, string Code, string Name);
        private sealed record DeptRow(string Id, string Code, string Name, string? BranchId);

        private async Task<List<BranchRow>> BranchMasterAsync(string tenant, CancellationToken ct) =>
            await _cache.GetOrCreateAsync($"bef:branches:{tenant}", async e =>
            {
                e.AbsoluteExpirationRelativeToNow = MasterTtl;
                return await _db.Branches.AsNoTracking().Where(b => b.TenantId == tenant && b.IsActive)
                    .OrderBy(b => b.Name).Select(b => new BranchRow(b.Id, b.Code, b.Name)).ToListAsync(ct);
            }) ?? new List<BranchRow>();

        private async Task<List<DeptRow>> DepartmentMasterAsync(string tenant, CancellationToken ct) =>
            await _cache.GetOrCreateAsync($"bef:depts:{tenant}", async e =>
            {
                e.AbsoluteExpirationRelativeToNow = MasterTtl;
                return await _db.Departments.AsNoTracking().Where(d => d.TenantId == tenant && d.IsActive)
                    .OrderBy(d => d.Name).Select(d => new DeptRow(d.Id, d.Code, d.Name, d.BranchId)).ToListAsync(ct);
            }) ?? new List<DeptRow>();

        // ------------------------------------------------------------------ branches / departments

        public async Task<BranchOptionsResult> GetBranchesAsync(ClaimsPrincipal user, string? search, CancellationToken ct = default)
        {
            var scope = await GetScopeAsync(user, ct);
            var result = new BranchOptionsResult { AllowAllBranches = scope.AllBranches };
            if (string.IsNullOrEmpty(scope.TenantId)) return result;

            IEnumerable<BranchRow> rows = await BranchMasterAsync(scope.TenantId, ct);
            if (!scope.AllBranches) rows = rows.Where(r => scope.BranchIds.Contains(r.Id));
            var term = search?.Trim();
            if (!string.IsNullOrEmpty(term))
                rows = rows.Where(r => r.Name.Contains(term, StringComparison.OrdinalIgnoreCase) || r.Code.Contains(term, StringComparison.OrdinalIgnoreCase));
            result.Items = rows.Take(200).Select(r => new BranchOptionItem { Id = r.Id, Code = r.Code, Text = r.Name }).ToList();
            return result;
        }

        public async Task<DepartmentOptionsResult> GetDepartmentsAsync(ClaimsPrincipal user, BranchEmployeeFilterDto f, CancellationToken ct = default)
        {
            var scope = await GetScopeAsync(user, ct);
            var result = new DepartmentOptionsResult();
            if (string.IsNullOrEmpty(scope.TenantId)) return result;

            var branches = EffectiveBranches(scope, f);
            IEnumerable<DeptRow> rows = await DepartmentMasterAsync(scope.TenantId, ct);
            // resolving one saved department (label for a pre-selected value)
            if (!string.IsNullOrEmpty(f.DepartmentId)) rows = rows.Where(d => d.Id == f.DepartmentId);
            // departments of the chosen branch(es) + company-wide departments (no branch)
            if (branches.Count > 0) rows = rows.Where(d => d.BranchId == null || branches.Contains(d.BranchId));
            if (!string.IsNullOrEmpty(scope.DepartmentId) && !scope.AllBranches) rows = rows.Where(d => d.Id == scope.DepartmentId);

            var term = f.Search?.Trim();
            if (!string.IsNullOrEmpty(term))
                rows = rows.Where(d => d.Name.Contains(term, StringComparison.OrdinalIgnoreCase) || d.Code.Contains(term, StringComparison.OrdinalIgnoreCase));

            var (skip, take) = Paging(f);
            var page = rows.Skip(skip).Take(take + 1).ToList();
            result.HasMore = page.Count > take;
            result.Items = page.Take(take).Select(d => new BranchOptionItem { Id = d.Id, Code = d.Code, Text = d.Name }).ToList();
            return result;
        }

        // ------------------------------------------------------------------ employees

        public async Task<BranchEmployeeResult> SearchEmployeesAsync(ClaimsPrincipal user, BranchEmployeeFilterDto f, CancellationToken ct = default)
        {
            var scope = await GetScopeAsync(user, ct);
            var result = new BranchEmployeeResult();
            if (string.IsNullOrEmpty(scope.TenantId)) return result;

            var branches = EffectiveBranches(scope, f);          // throws UnauthorizedAccessException for foreign branches
            var term = f.Search?.Trim();
            if (term != null && term.Length > 100) term = term[..100];

            // Do not dump the whole company: an "All Branches" user must pick a branch/department or type something.
            if (string.IsNullOrEmpty(f.EmployeeId) && branches.Count == 0 && string.IsNullOrEmpty(f.DepartmentId) && (term == null || term.Length < 2))
            {
                result.Hint = scope.AllBranches ? "Select a branch or type 2+ characters to search employees" : "No branch is assigned to your account";
                return result;
            }

            var q = ApplyScope(_db.Employees.AsNoTracking(), scope);
            if (!string.IsNullOrEmpty(f.EmployeeId)) q = q.Where(e => e.Id == f.EmployeeId);
            else
            {
                if (branches.Count > 0) { var bl = branches.ToList(); q = q.Where(e => e.BranchId != null && bl.Contains(e.BranchId)); }
                if (!string.IsNullOrEmpty(f.DepartmentId)) { var d = f.DepartmentId; q = q.Where(e => e.DepartmentId == d); }
                q = ApplyStatus(q, f.EmploymentStatus);
                if (term != null)
                    q = q.Where(e => e.EmployeeCode.Contains(term) || e.FirstName.Contains(term)
                        || (e.LastName != null && e.LastName.Contains(term))
                        || (e.FirstName + " " + (e.LastName ?? "")).Contains(term)
                        || (e.EmployeeCode + " - " + e.FirstName + " " + (e.LastName ?? "")).Contains(term));
            }

            var (skip, take) = Paging(f);
            var rows = await q.OrderBy(e => e.EmployeeCode).Skip(skip).Take(take + 1)
                .Select(e => new BranchEmployeeItem
                {
                    Id = e.Id,
                    Code = e.EmployeeCode,
                    Text = (e.FirstName + " " + (e.LastName ?? "")).Trim(),
                    Description = e.Department != null ? e.Department.Name : null,
                    BranchId = e.BranchId,
                    BranchName = e.Branch != null ? e.Branch.Name : null
                }).ToListAsync(ct);

            result.HasMore = rows.Count > take;
            if (result.HasMore) rows.RemoveAt(rows.Count - 1);
            result.Items = rows;
            return result;
        }

        public async Task<HashSet<string>> GetEmployeeIdsAsync(ClaimsPrincipal user, BranchEmployeeFilterDto f, CancellationToken ct = default)
        {
            var scope = await GetScopeAsync(user, ct);
            if (string.IsNullOrEmpty(scope.TenantId)) return new HashSet<string>();

            var requested = f.BranchIdList();
            if (!scope.AllBranches && requested.Any(b => !scope.BranchIds.Contains(b)))
                throw new UnauthorizedAccessException("Access Denied: you do not have access to the selected branch.");

            var q = ApplyScope(_db.Employees.AsNoTracking(), scope);
            if (requested.Count > 0) q = q.Where(e => e.BranchId != null && requested.Contains(e.BranchId));
            if (!string.IsNullOrEmpty(f.DepartmentId)) { var d = f.DepartmentId; q = q.Where(e => e.DepartmentId == d); }
            if (!string.IsNullOrEmpty(f.EmployeeId)) { var id = f.EmployeeId; q = q.Where(e => e.Id == id); }
            if (!string.IsNullOrWhiteSpace(f.EmploymentStatus)) q = ApplyStatus(q, f.EmploymentStatus);
            return new HashSet<string>(await q.Select(e => e.Id).ToListAsync(ct), StringComparer.Ordinal);
        }

        // ------------------------------------------------------------------ helpers

        /// <summary>Branches the query is limited to. Requested branches must all be permitted; empty = user's whole scope.</summary>
        private static HashSet<string> EffectiveBranches(BranchAccessScope scope, BranchEmployeeFilterDto f)
        {
            var requested = f.BranchIdList();
            if (!scope.AllBranches && requested.Any(b => !scope.BranchIds.Contains(b)))
                throw new UnauthorizedAccessException("Access Denied: you do not have access to the selected branch.");
            if (requested.Count > 0) return new HashSet<string>(requested, StringComparer.Ordinal);
            return scope.AllBranches ? new HashSet<string>(StringComparer.Ordinal) : new HashSet<string>(scope.BranchIds, StringComparer.Ordinal);
        }

        private static (int skip, int take) Paging(BranchEmployeeFilterDto f)
        {
            int size = f.PageSize <= 0 ? 20 : Math.Min(f.PageSize, MaxPageSize);
            int page = f.Page <= 0 ? 1 : f.Page;
            return ((page - 1) * size, size);
        }

        /// <summary>active (default, includes people serving notice) | notice | relieved | inactive | all</summary>
        private static IQueryable<Employee> ApplyStatus(IQueryable<Employee> q, string? status)
        {
            var today = DateTime.UtcNow.Date;
            switch ((status ?? "active").Trim().ToLowerInvariant())
            {
                case "all": return q;
                case "inactive": return q.Where(e => !e.IsActive);
                case "relieved": return q.Where(e => e.RelievingDate != null && e.RelievingDate <= today);
                case "notice": return q.Where(e => e.IsActive && e.RelievingDate != null && e.RelievingDate > today);
                default: return q.Where(e => e.IsActive && (e.RelievingDate == null || e.RelievingDate > today));
            }
        }
    }
}
