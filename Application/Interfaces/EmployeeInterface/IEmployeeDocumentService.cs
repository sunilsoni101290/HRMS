using Application.DTOs.Employee;
using Application.DTOs.EmployeeDocuments;
using static Domain.Enums.EnumExtensions;

namespace Application.Interfaces.EmployeeInterface
{
    public interface IEmployeeDocumentService
    {
        // ---- existing single-record operations (signatures unchanged) ----
        Task<List<EmployeeDocumentDto>> GetAllAsync();

        Task<EmployeeDocumentDto> GetByIdAsync(string id);

        Task<List<EmployeeDocumentDto>> GetByEmployeeAsync(string employeeId);

        Task<List<EmployeeDocumentDto>> GetByDocumentTypeAsync(EmployeeDocumentType documentType);

        /// <summary>Throws InvalidOperationException with a user-facing message when a rule is broken (format, dates, duplicate).</summary>
        Task<EmployeeDocumentDto> CreateAsync(EmployeeDocumentDto dto);

        Task<EmployeeDocumentDto> UpdateAsync(string id, EmployeeDocumentDto dto);

        Task<bool> DeleteAsync(string id);

        Task<bool> VerifyDocumentAsync(string id, string verifiedBy, string? remarks);

        Task<bool> UnVerifyDocumentAsync(string id);

        Task<List<EmployeeDocumentDto>> GetExpiredDocumentsAsync();

        Task<List<EmployeeDocumentDto>> GetExpiringDocumentsAsync(int days);

        Task<bool> DocumentExistsAsync(string employeeId, EmployeeDocumentType documentType);

        // ---- register: server-side search / summary ----
        /// <param name="scopeEmployeeId">When set, only that employee's documents are visible (self-service).</param>
        Task<PagedDocumentsDto> SearchAsync(EmployeeDocumentFilterDto filter, string? tenantId, string? scopeEmployeeId = null, CancellationToken ct = default);

        Task<EmployeeDocumentSummaryDto> GetSummaryAsync(string? tenantId, int expiringDays = 30, CancellationToken ct = default);

        Task<List<EmployeeDocumentListItemDto>> GetByIdsAsync(IEnumerable<string> ids, string? tenantId, CancellationToken ct = default);

        Task<List<DocumentTemplateDto>> GetTemplatesAsync(string? tenantId, int expiringDays = 30, CancellationToken ct = default);

        // ---- bulk operations: every one reports success / failure per record and supports a no-change preview ----
        Task<BulkResultDto> BulkUpdateAsync(BulkDocumentRequestDto request, string? tenantId, string? userId, CancellationToken ct = default);

        Task<BulkResultDto> BulkDeleteAsync(BulkDocumentRequestDto request, string? tenantId, string? userId, CancellationToken ct = default);

        Task<BulkResultDto> SendRemindersAsync(IEnumerable<string> ids, string? tenantId, string? userId, CancellationToken ct = default);

        Task<List<ValidateUploadResultDto>> ValidateUploadAsync(IEnumerable<ValidateUploadItemDto> items, string? tenantId, CancellationToken ct = default);

        Task<List<BulkCreateResultItemDto>> BulkCreateAsync(BulkCreateRequestDto request, string? tenantId, string? userId, CancellationToken ct = default);

        /// <summary>The employee linked to a login (self-service scope). Null when the user is not an employee.</summary>
        Task<string?> GetEmployeeIdForUserAsync(string? userId, CancellationToken ct = default);

        // ---- sensitive access + history ----
        Task<string?> RevealNumberAsync(string id, string? tenantId, string? userId, CancellationToken ct = default);

        Task LogAsync(IEnumerable<string> documentIds, string action, string? details, string? tenantId, string? userId, CancellationToken ct = default);

        Task<List<DocumentAuditDto>> GetAuditAsync(string documentId, string? tenantId, CancellationToken ct = default);
    }
}
