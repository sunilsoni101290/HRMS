using Application.DTOs.Payroll;

namespace Application.Interfaces.Payroll
{
    // Return convention for the mutating methods: a string that starts with
    // "ERROR:" (Create/Update/Duplicate) or a non-empty string (the other
    // actions) is a user-facing failure message; success is the new Id or "".
    public interface ISalaryTemplateService
    {
        Task<List<SalaryTemplateListDto>> GetAllAsync();
        Task<SalaryTemplateSummaryDto> GetSummaryAsync();
        Task<SalaryTemplateDto?> GetByIdAsync(string id);

        // canApprove = caller holds SalaryTemplate Approve. Only then may a
        // structure be saved directly as Active; otherwise it is a Draft.
        Task<string> CreateAsync(SalaryTemplateDto dto, bool canApprove);
        Task<string> UpdateAsync(string id, SalaryTemplateDto dto, bool canApprove);
        Task<string> DuplicateAsync(string id, string? userId, string? tenantId);

        Task<string> ActivateAsync(string id, string? userId, string? remarks);
        Task<string> DeactivateAsync(string id, string? userId, string? remarks);
        Task<string> ArchiveAsync(string id, string? userId, string? remarks);

        Task<SalaryTemplateDeleteCheckDto?> GetDeleteCheckAsync(string id);
        Task<string> DeleteAsync(string id, string? userId);

        Task<SalaryTemplateAssignResultDto> AssignAsync(SalaryTemplateAssignDto dto);
        Task<List<SalaryTemplateAssignmentDto>> GetAssignmentsAsync(string? templateId, string? employeeId, string? search);
        Task<List<SalaryTemplateAuditDto>> GetAuditAsync(string id);
    }
}
