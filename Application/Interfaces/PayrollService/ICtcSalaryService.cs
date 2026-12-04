using Application.DTOs.Payroll;

namespace Application.Interfaces.Payroll
{
    public interface ICtcSalaryService
    {
        Task<CtcCalculationResult> CalculateAsync(CtcCalculateRequest request, string? tenantId);
        Task<CtcSaveResult> SaveAsync(CtcSaveRequest request);
        Task<CtcCalculationResult?> GetSavedAsync(string salaryStructureId);

        Task<List<CtcSalaryPolicyDto>> GetPoliciesAsync();
        Task<List<CtcPolicyOptionDto>> GetApprovedPolicyOptionsAsync(string? tenantId);
        Task<CtcPolicyDetailDto?> GetPolicyDetailAsync(string id);
        Task<CtcPolicySaveResult> SavePolicyAsync(CtcSalaryPolicyDto dto);
        Task<List<string>> ValidatePolicyAsync(CtcSalaryPolicyDto dto);
        Task<CtcCalculationResult> PreviewPolicyAsync(CtcPolicyPreviewRequest request);
        Task SubmitPolicyAsync(string id, string? userId);
        Task ApprovePolicyAsync(string id, string approvedBy, string? remarks = null);
        Task RejectPolicyAsync(string id, string? userId, string? remarks);
        Task DeactivatePolicyAsync(string id, string? userId, string? remarks);
        Task DeletePolicyAsync(string id, string? userId, string? remarks);
        Task<CtcPolicySaveResult> DuplicatePolicyAsync(string id, string? userId);

        Task<List<CtcStateOption>> GetStatesAsync();
        Task<List<CtcProfessionalTaxRuleDto>> GetPtRulesAsync();
        Task<string> SavePtRuleAsync(CtcProfessionalTaxRuleDto dto);
    }
}
