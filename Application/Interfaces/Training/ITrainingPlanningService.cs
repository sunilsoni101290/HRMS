using System.Collections.Generic;
using System.Security.Claims;
using System.Threading;
using System.Threading.Tasks;
using Application.DTOs.Training;

namespace Application.Interfaces.Training
{
    /// <summary>Programs, batches (with enrolment) and the session schedule. Tenant and branch scope come from the principal.</summary>
    public interface ITrainingPlanningService
    {
        Task<PlanningLookups> GetLookupsAsync(ClaimsPrincipal user, CancellationToken ct = default);

        Task<ProgramListResult> ProgramsAsync(ClaimsPrincipal user, ProgramQuery q, CancellationToken ct = default);
        Task<List<ProgramListItem>> ProgramsExportAsync(ClaimsPrincipal user, ProgramQuery q, CancellationToken ct = default);
        Task<ProgramDto?> GetProgramAsync(ClaimsPrincipal user, string id, CancellationToken ct = default);
        Task<TrainingActionResult> SaveProgramAsync(ClaimsPrincipal user, ProgramDto dto, CancellationToken ct = default);
        Task DeleteProgramAsync(ClaimsPrincipal user, string id, CancellationToken ct = default);

        Task<BatchListResult> BatchesAsync(ClaimsPrincipal user, BatchQuery q, CancellationToken ct = default);
        Task<List<BatchListItem>> BatchesExportAsync(ClaimsPrincipal user, BatchQuery q, CancellationToken ct = default);
        Task<BatchDto?> GetBatchAsync(ClaimsPrincipal user, string id, CancellationToken ct = default);
        Task<TrainingActionResult> SaveBatchAsync(ClaimsPrincipal user, BatchDto dto, CancellationToken ct = default);
        Task DeleteBatchAsync(ClaimsPrincipal user, string id, CancellationToken ct = default);
        Task ChangeBatchStatusAsync(ClaimsPrincipal user, string id, BatchStatusRequest req, CancellationToken ct = default);
        Task<TrainingActionResult> EnrollAsync(ClaimsPrincipal user, string batchId, BatchEnrollRequest req, CancellationToken ct = default);
        Task RemoveTraineeAsync(ClaimsPrincipal user, string batchId, string traineeId, BatchRemoveTraineeRequest req, CancellationToken ct = default);
        Task<List<EligibleTraineeItem>> EligibleTraineesAsync(ClaimsPrincipal user, string batchId, string? search, int page, CancellationToken ct = default);

        Task<SessionListResult> SessionsAsync(ClaimsPrincipal user, SessionQuery q, CancellationToken ct = default);
        Task<List<SessionListItem>> SessionsExportAsync(ClaimsPrincipal user, SessionQuery q, CancellationToken ct = default);
        Task<SessionDto?> GetSessionAsync(ClaimsPrincipal user, string id, CancellationToken ct = default);
        Task<TrainingActionResult> SaveSessionAsync(ClaimsPrincipal user, SessionDto dto, CancellationToken ct = default);
        Task DeleteSessionAsync(ClaimsPrincipal user, string id, CancellationToken ct = default);
        Task ChangeSessionStatusAsync(ClaimsPrincipal user, string id, SessionStatusRequest req, CancellationToken ct = default);

        /// <summary>Audit trail of a program / batch / session.</summary>
        Task<List<TraineeHistoryItem>> HistoryAsync(ClaimsPrincipal user, string entityType, string entityId, CancellationToken ct = default);
    }
}
