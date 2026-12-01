using Application.DTOs.Dropdown;
using Application.Interfaces;
using Infrastructure;
using Microsoft.EntityFrameworkCore;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace Application.Services
{
    /// <summary>
    /// Server-side search behind the global searchable dropdown. Every query is tenant-scoped, parameterised
    /// (EF LINQ), AsNoTracking and paged; soft-deleted rows are excluded by the global query filter.
    /// Employee rows return the real EmployeeId as the value; EmployeeCode/Name are only for search and display.
    /// </summary>
    public class DropdownSearchService : IDropdownSearchService
    {
        private const int MaxPageSize = 50;
        private readonly ApplicationDbContext _db;

        public DropdownSearchService(ApplicationDbContext db) { _db = db; }

        private static (int skip, int take) Paging(DropdownSearchQuery q)
        {
            int size = q.PageSize <= 0 ? 20 : Math.Min(q.PageSize, MaxPageSize);
            int page = q.Page <= 0 ? 1 : q.Page;
            return ((page - 1) * size, size);
        }

        private static string? Term(DropdownSearchQuery q)
        {
            var t = q.Search?.Trim();
            return string.IsNullOrEmpty(t) ? null : (t.Length > 100 ? t[..100] : t);
        }

        private static SearchDropdownResult Finish(List<SearchDropdownItem> rows, int take)
        {
            bool more = rows.Count > take;
            if (more) rows.RemoveAt(rows.Count - 1);
            return new SearchDropdownResult { Items = rows, HasMore = more };
        }

        public async Task<SearchDropdownResult> SearchEmployeesAsync(string tenantId, DropdownSearchQuery q, CancellationToken ct = default)
        {
            var (skip, take) = Paging(q);
            var term = Term(q);
            var query = _db.Employees.AsNoTracking().Where(e => e.TenantId == tenantId);
            if (!q.IncludeInactive) query = query.Where(e => e.IsActive);
            if (!string.IsNullOrEmpty(q.CompanyId)) query = query.Where(e => e.CompanyId == q.CompanyId);
            if (!string.IsNullOrEmpty(q.BranchId)) query = query.Where(e => e.BranchId == q.BranchId);
            if (!string.IsNullOrEmpty(q.DepartmentId)) query = query.Where(e => e.DepartmentId == q.DepartmentId);
            if (!string.IsNullOrEmpty(q.DesignationId)) query = query.Where(e => e.DesignationId == q.DesignationId);
            if (term != null)
                query = query.Where(e => e.EmployeeCode.Contains(term)
                    || e.FirstName.Contains(term)
                    || (e.LastName != null && e.LastName.Contains(term))
                    || (e.FirstName + " " + (e.LastName ?? "")).Contains(term)
                    || (e.EmployeeCode + " - " + e.FirstName + " " + (e.LastName ?? "")).Contains(term));

            var rows = await query.OrderBy(e => e.EmployeeCode)
                .Skip(skip).Take(take + 1)
                .Select(e => new SearchDropdownItem
                {
                    Id = e.Id,
                    Code = e.EmployeeCode,
                    Text = (e.FirstName + " " + (e.LastName ?? "")).Trim(),
                    Description = e.Department != null ? e.Department.Name : null
                }).ToListAsync(ct);
            return Finish(rows, take);
        }

        public async Task<SearchDropdownResult> SearchDepartmentsAsync(string tenantId, DropdownSearchQuery q, CancellationToken ct = default)
        {
            var (skip, take) = Paging(q); var term = Term(q);
            var query = _db.Departments.AsNoTracking().Where(x => x.TenantId == tenantId);
            if (!q.IncludeInactive) query = query.Where(x => x.IsActive);
            if (!string.IsNullOrEmpty(q.CompanyId)) query = query.Where(x => x.CompanyId == q.CompanyId);
            if (!string.IsNullOrEmpty(q.BranchId)) query = query.Where(x => x.BranchId == q.BranchId);
            if (term != null) query = query.Where(x => x.Name.Contains(term) || x.Code.Contains(term));
            var rows = await query.OrderBy(x => x.Name).Skip(skip).Take(take + 1)
                .Select(x => new SearchDropdownItem { Id = x.Id, Code = x.Code, Text = x.Name }).ToListAsync(ct);
            return Finish(rows, take);
        }

        public async Task<SearchDropdownResult> SearchDesignationsAsync(string tenantId, DropdownSearchQuery q, CancellationToken ct = default)
        {
            var (skip, take) = Paging(q); var term = Term(q);
            var query = _db.Designations.AsNoTracking().Where(x => x.TenantId == tenantId);
            if (!q.IncludeInactive) query = query.Where(x => x.IsActive);
            if (!string.IsNullOrEmpty(q.CompanyId)) query = query.Where(x => x.CompanyId == q.CompanyId);
            if (!string.IsNullOrEmpty(q.BranchId)) query = query.Where(x => x.BranchId == q.BranchId);
            if (term != null) query = query.Where(x => x.Name.Contains(term) || x.Code.Contains(term));
            var rows = await query.OrderBy(x => x.Name).Skip(skip).Take(take + 1)
                .Select(x => new SearchDropdownItem { Id = x.Id, Code = x.Code, Text = x.Name }).ToListAsync(ct);
            return Finish(rows, take);
        }

        public async Task<SearchDropdownResult> SearchBranchesAsync(string tenantId, DropdownSearchQuery q, CancellationToken ct = default)
        {
            var (skip, take) = Paging(q); var term = Term(q);
            var query = _db.Branches.AsNoTracking().Where(x => x.TenantId == tenantId);
            if (!q.IncludeInactive) query = query.Where(x => x.IsActive);
            if (!string.IsNullOrEmpty(q.CompanyId)) query = query.Where(x => x.CompanyId == q.CompanyId);
            if (term != null) query = query.Where(x => x.Name.Contains(term) || x.Code.Contains(term));
            var rows = await query.OrderBy(x => x.Name).Skip(skip).Take(take + 1)
                .Select(x => new SearchDropdownItem { Id = x.Id, Code = x.Code, Text = x.Name }).ToListAsync(ct);
            return Finish(rows, take);
        }

        public async Task<SearchDropdownResult> SearchCompaniesAsync(string tenantId, DropdownSearchQuery q, CancellationToken ct = default)
        {
            var (skip, take) = Paging(q); var term = Term(q);
            var query = _db.Companies.AsNoTracking().Where(x => x.TenantId == tenantId);
            if (!q.IncludeInactive) query = query.Where(x => x.IsActive);
            if (term != null) query = query.Where(x => x.Name.Contains(term) || x.Code.Contains(term));
            var rows = await query.OrderBy(x => x.Name).Skip(skip).Take(take + 1)
                .Select(x => new SearchDropdownItem { Id = x.Id, Code = x.Code, Text = x.Name }).ToListAsync(ct);
            return Finish(rows, take);
        }

        public async Task<EmployeeRelatedDataDto?> GetEmployeeRelatedDataAsync(string tenantId, string? employeeId, string? employeeCode, CancellationToken ct = default)
        {
            var query = _db.Employees.AsNoTracking().Where(e => e.TenantId == tenantId);
            if (!string.IsNullOrWhiteSpace(employeeId)) query = query.Where(e => e.Id == employeeId);
            else if (!string.IsNullOrWhiteSpace(employeeCode)) query = query.Where(e => e.EmployeeCode == employeeCode.Trim());
            else return null;

            var list = await query.Take(2).Select(e => new EmployeeRelatedDataDto
            {
                Id = e.Id,
                EmployeeCode = e.EmployeeCode,
                FullName = (e.FirstName + " " + (e.LastName ?? "")).Trim(),
                CompanyId = e.CompanyId,
                BranchId = e.BranchId,
                BranchName = e.Branch != null ? e.Branch.Name : null,
                DepartmentId = e.DepartmentId,
                DepartmentName = e.Department != null ? e.Department.Name : null,
                DesignationId = e.DesignationId,
                DesignationName = e.Designation != null ? e.Designation.Name : null,
                JoiningDate = e.JoiningDate
            }).ToListAsync(ct);

            // A code that is not unique within the tenant is ambiguous: never guess which employee is meant.
            if (string.IsNullOrWhiteSpace(employeeId) && list.Count != 1) return null;
            return list.FirstOrDefault();
        }
    }
}
