using Application.DTOs.Dropdown;
using System.Threading;
using System.Threading.Tasks;

namespace Application.Interfaces
{
    /// <summary>Centralised server-side search for the global searchable dropdown. All reads are tenant-scoped.</summary>
    public interface IDropdownSearchService
    {
        Task<SearchDropdownResult> SearchEmployeesAsync(string tenantId, DropdownSearchQuery q, CancellationToken ct = default);
        Task<SearchDropdownResult> SearchDepartmentsAsync(string tenantId, DropdownSearchQuery q, CancellationToken ct = default);
        Task<SearchDropdownResult> SearchDesignationsAsync(string tenantId, DropdownSearchQuery q, CancellationToken ct = default);
        Task<SearchDropdownResult> SearchBranchesAsync(string tenantId, DropdownSearchQuery q, CancellationToken ct = default);
        Task<SearchDropdownResult> SearchCompaniesAsync(string tenantId, DropdownSearchQuery q, CancellationToken ct = default);
        Task<EmployeeRelatedDataDto?> GetEmployeeRelatedDataAsync(string tenantId, string? employeeId, string? employeeCode, CancellationToken ct = default);
    }
}
