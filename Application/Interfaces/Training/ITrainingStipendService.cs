using System.Collections.Generic;
using System.Security.Claims;
using System.Threading;
using System.Threading.Tasks;
using Application.DTOs.Training;

namespace Application.Interfaces.Training
{
    public interface ITrainingStipendService
    {
        Task<StipendLookups> GetLookupsAsync(ClaimsPrincipal user, CancellationToken ct = default);

        Task<StipendAssignmentListResult> AssignmentsAsync(ClaimsPrincipal user, StipendAssignmentQuery q, CancellationToken ct = default);
        Task<List<StipendAssignmentDto>> AssignmentsExportAsync(ClaimsPrincipal user, StipendAssignmentQuery q, CancellationToken ct = default);
        Task<StipendAssignmentDto?> GetAssignmentAsync(ClaimsPrincipal user, string id, CancellationToken ct = default);
        Task<TrainingActionResult> SaveAssignmentAsync(ClaimsPrincipal user, StipendAssignmentDto dto, CancellationToken ct = default);
        Task<TrainingActionResult> EndAssignmentAsync(ClaimsPrincipal user, string id, StipendAssignmentEndRequest req, CancellationToken ct = default);
        Task<TrainingActionResult> CancelAssignmentAsync(ClaimsPrincipal user, string id, StipendReasonRequest req, CancellationToken ct = default);

        Task<StipendRunListResult> RunsAsync(ClaimsPrincipal user, StipendRunQuery q, CancellationToken ct = default);
        Task<StipendRunDto?> GetRunAsync(ClaimsPrincipal user, string id, CancellationToken ct = default);
        Task<StipendRunResult> CreateRunAsync(ClaimsPrincipal user, StipendRunCreateRequest req, CancellationToken ct = default);
        Task<StipendRunResult> RecalculateRunAsync(ClaimsPrincipal user, string id, CancellationToken ct = default);
        Task<TrainingActionResult> UpdateLineAsync(ClaimsPrincipal user, string lineId, StipendLineUpdateRequest req, CancellationToken ct = default);
        Task<TrainingActionResult> ApproveRunAsync(ClaimsPrincipal user, string id, StipendRunActionRequest req, CancellationToken ct = default);
        Task<TrainingActionResult> PayRunAsync(ClaimsPrincipal user, string id, StipendRunActionRequest req, CancellationToken ct = default);
        Task<TrainingActionResult> CancelRunAsync(ClaimsPrincipal user, string id, StipendRunActionRequest req, CancellationToken ct = default);
        Task<List<TraineeHistoryItem>> HistoryAsync(ClaimsPrincipal user, string entityType, string entityId, CancellationToken ct = default);
    }
}
