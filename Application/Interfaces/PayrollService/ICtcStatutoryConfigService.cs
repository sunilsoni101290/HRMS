using Application.DTOs.Payroll;

namespace Application.Interfaces.Payroll
{
    public interface ICtcStatutoryConfigService
    {
        Task<List<CtcStatutoryConfigDto>> GetAllAsync();
        Task<CtcStatutoryConfigDto?> GetAsync(string id);
        /// <summary>Create (no Id) or update a Draft. Approved/Inactive configs are immutable: duplicate instead.</summary>
        Task<string> SaveAsync(CtcStatutoryConfigDto dto);
        List<string> Validate(CtcStatutoryConfigDto dto);
        Task ApproveAsync(string id, string userId, string? remarks);
        Task DeactivateAsync(string id, string userId, string? remarks);
        /// <summary>Soft-deletes a Draft or Inactive configuration. An Approved (live) one must be deactivated first.</summary>
        Task DeleteAsync(string id, string userId);
        Task<string> DuplicateAsync(string id, string userId);
        /// <summary>Approved config effective on asOf for the state (state-specific first, then tenant default with no state).</summary>
        Task<CtcStatutorySettings?> ResolveAsync(string? tenantId, string? stateName, DateTime asOf);
        Task<CtcStatutoryResult> PreviewAsync(CtcStatutoryPreviewRequest request);
        Task<CtcStatutoryResult> CalculateAsync(string? tenantId, string? stateName, DateTime asOf, CtcStatutoryInput input);
    }
}
