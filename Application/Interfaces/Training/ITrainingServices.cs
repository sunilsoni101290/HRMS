using System.Collections.Generic;
using System.Security.Claims;
using System.Threading;
using System.Threading.Tasks;
using Application.DTOs.Training;

namespace Application.Interfaces.Training
{
    /// <summary>Training & Development masters: Category, Type, Skill, Location, Trainer. All calls are tenant scoped.</summary>
    public interface ITrainingMasterService
    {
        Task<TrainingPagedResult<TrainingMasterDto>> ListAsync(string tenantId, string kind, TrainingMasterQuery query, CancellationToken ct = default);
        Task<TrainingMasterDto?> GetAsync(string tenantId, string kind, string id, CancellationToken ct = default);
        /// <summary>Create (no Id) or update. Throws InvalidOperationException with a user-readable message on validation errors.</summary>
        Task<TrainingMasterDto> SaveAsync(string tenantId, string? userId, string kind, TrainingMasterDto dto, CancellationToken ct = default);
        /// <summary>Soft delete. Refused while other records still use the master.</summary>
        Task DeleteAsync(string tenantId, string? userId, string kind, string id, CancellationToken ct = default);
        Task<TrainingLookups> GetLookupsAsync(string tenantId, CancellationToken ct = default);
    }

    /// <summary>Trainee registration, profile, documents and status management. Branch scope comes from the caller's claims.</summary>
    public interface ITraineeService
    {
        Task<TraineeListResult> ListAsync(ClaimsPrincipal user, TraineeListQuery query, CancellationToken ct = default);
        /// <summary>Same filters, no paging (capped) - used by the Excel export.</summary>
        Task<List<TraineeListItem>> ExportAsync(ClaimsPrincipal user, TraineeListQuery query, CancellationToken ct = default);
        Task<TraineeDto?> GetAsync(ClaimsPrincipal user, string id, CancellationToken ct = default);
        Task<TrainingActionResult> SaveAsync(ClaimsPrincipal user, TraineeDto dto, CancellationToken ct = default);
        Task DeleteAsync(ClaimsPrincipal user, string id, CancellationToken ct = default);
        Task ChangeStatusAsync(ClaimsPrincipal user, string id, TraineeStatusChangeRequest request, CancellationToken ct = default);
        Task<List<TraineeHistoryItem>> GetHistoryAsync(ClaimsPrincipal user, string id, CancellationToken ct = default);

        Task<TraineeDocumentDto> AddDocumentAsync(ClaimsPrincipal user, string traineeId, TraineeDocumentDto doc, CancellationToken ct = default);
        /// <summary>Document metadata including its private StoredPath - for the authorised download action only.</summary>
        Task<TraineeDocumentDto?> GetDocumentAsync(ClaimsPrincipal user, string traineeId, string documentId, CancellationToken ct = default);
        /// <summary>Soft deletes the document record. The stored file is kept (evidence / audit).</summary>
        Task DeleteDocumentAsync(ClaimsPrincipal user, string traineeId, string documentId, CancellationToken ct = default);
    }
}
