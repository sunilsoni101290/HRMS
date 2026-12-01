using Application.DTOs.Payroll;

namespace Application.Interfaces.Payroll
{
    public interface IStipendProcessingService
    {
        Task<StipendProcessingListResult> ListAsync(string tenantId, StipendProcessingQuery q);
        Task<StipendProcessingDetailDto?> GetAsync(string tenantId, string id);
        Task<StipendProcessingSaveResult> CreateAsync(string tenantId, string? userId, StipendProcessingCreateRequest r);
        Task<StipendProcessingSaveResult> RecalculateAsync(string tenantId, string? userId, string id);
        Task UpdateLineAsync(string tenantId, string? userId, string lineId, StipendLineUpdate u);
        Task SubmitAsync(string tenantId, string? userId, string id, string? remarks);
        Task ApproveAsync(string tenantId, string? userId, string id, string? remarks);
        Task RejectAsync(string tenantId, string? userId, string id, string? remarks);
        Task ProcessAsync(string tenantId, string? userId, string id, string? remarks);
        Task PayAsync(string tenantId, string? userId, string id, StipendPayRequest r);
        Task CancelAsync(string tenantId, string? userId, string id, string? remarks);
        Task ReverseAsync(string tenantId, string? userId, string id, string? remarks);
    }
}
