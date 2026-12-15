using Application.DTOs.Payroll;

namespace Application.Interfaces.Payroll
{
    /// <summary>Salary Structure Builder: calculation preview, Save as Template, Save and Apply. Reuses SalaryTemplate + payroll; adds no second engine.</summary>
    public interface ICtcBuilderService
    {
        Task<CtcStatutoryResult> CalculateAsync(string? tenantId, CtcBuilderRequest request);
        /// <summary>Creates any missing standard components (BASIC, HRA, ..., GRATUITY, BONUS) in the component master. Existing codes are never changed.</summary>
        Task<CtcEnsureResult> EnsureStandardComponentsAsync(string? tenantId, string? userId);
        Task<CtcBuilderSaveResult> SaveAsTemplateAsync(string? tenantId, string? userId, bool canApprove, CtcBuilderRequest request);
        /// <summary>Salary revision history of one employee: every dated structure, oldest first. Read-only.</summary>
        Task<List<CtcHistoryRow>> GetHistoryAsync(string? tenantId, string employeeId);
        /// <summary>Bulk Excel import: each row is calculated by the server engine; rows sharing the same inputs share one template. DryRun saves nothing.</summary>
        Task<CtcImportResult> ImportAsync(string? tenantId, string? userId, bool canApprove, CtcImportRequest request);
        /// <summary>Structures in force on asOf (default today), one per employee, for export.</summary>
        Task<List<CtcStructureExportRow>> GetStructuresAsync(string? tenantId, DateTime? asOf);
        Task<CtcBuilderSaveResult> SaveAndApplyAsync(string? tenantId, string? userId, bool canApprove, CtcBuilderRequest request);
    }
}
