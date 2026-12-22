using Application.DTOs.Ess;

namespace Application.Interfaces.Ess
{
    /// <summary>One tracker for the signed-in employee's own requests across leave, attendance, WFH, on-duty, short leave, overtime, payslip, profile change and helpdesk.</summary>
    public interface IEssRequestsService
    {
        Task<EssRequestsDto> MyRequestsAsync(string userId, string tenantId, CancellationToken ct = default);
    }
}
