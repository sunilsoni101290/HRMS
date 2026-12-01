using Application.DTOs.Payroll;

namespace Application.Interfaces.Payroll
{
    public interface IStipendStructureService
    {
        Task<StipendListResult> ListAsync(string tenantId, StipendListQuery q);
        Task<StipendDetailDto?> GetAsync(string tenantId, string id);
        Task<StipendValidationResult> ValidateAsync(string tenantId, StipendStructureDto d);
        Task<StipendSaveResult> SaveAsync(string tenantId, string? userId, StipendStructureDto d);
        Task SubmitAsync(string tenantId, string id, string? userId);
        Task ApproveAsync(string tenantId, string id, string userId, string? remarks);
        Task RejectAsync(string tenantId, string id, string? userId, string? remarks);
        Task DeactivateAsync(string tenantId, string id, string? userId, string? remarks);
        Task ActivateAsync(string tenantId, string id, string? userId, string? remarks);
        Task<StipendSaveResult> DuplicateAsync(string tenantId, string id, string? userId);
        Task DeleteDraftAsync(string tenantId, string id, string? userId);
    }
}
