using Application.DTOs.Ess;

namespace Application.Interfaces.Ess
{
    /// <summary>ESS payroll &amp; finance (read side). Every method resolves the employee from the signed-in user - there is no employee-id argument by design.</summary>
    public interface IEssFinanceService
    {
        Task<EssFinanceOverviewDto> OverviewAsync(string userId, string tenantId, CancellationToken ct = default);
        Task<EssPayslipsDto> PayslipsAsync(string userId, string tenantId, int year, CancellationToken ct = default);
        Task<EssSalaryDto> SalaryAsync(string userId, string tenantId, CancellationToken ct = default);
        Task<EssTaxDto> TaxAsync(string userId, string tenantId, CancellationToken ct = default);
        Task<EssLoansDto> LoansAsync(string userId, string tenantId, CancellationToken ct = default);
    }
}
