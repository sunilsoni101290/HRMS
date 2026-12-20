using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using System.Security.Claims;
using Application.DTOs.Training;

namespace Application.Interfaces.Training
{
    /// <summary>Phase 3 - attendance, materials, assessments (with results) and feedback.</summary>
    public interface ITrainingOperationsService
    {
        Task<OpsLookups> GetLookupsAsync(ClaimsPrincipal user, CancellationToken ct = default);

        // attendance
        Task<AttendanceBatchDto> AttendanceBatchAsync(ClaimsPrincipal user, string batchId, CancellationToken ct = default);
        Task<AttendanceSheetDto> AttendanceSheetAsync(ClaimsPrincipal user, string sessionId, CancellationToken ct = default);
        Task<TrainingActionResult> SaveAttendanceAsync(ClaimsPrincipal user, string sessionId, AttendanceSaveRequest req, CancellationToken ct = default);

        // materials
        Task<MaterialListResult> MaterialsAsync(ClaimsPrincipal user, MaterialQuery q, CancellationToken ct = default);
        Task<MaterialDto?> GetMaterialAsync(ClaimsPrincipal user, string id, CancellationToken ct = default);
        Task<TrainingActionResult> SaveMaterialAsync(ClaimsPrincipal user, MaterialDto dto, CancellationToken ct = default);
        Task<TrainingActionResult> DeleteMaterialAsync(ClaimsPrincipal user, string id, CancellationToken ct = default);

        // assessments
        Task<AssessmentListResult> AssessmentsAsync(ClaimsPrincipal user, AssessmentQuery q, CancellationToken ct = default);
        Task<List<AssessmentDto>> AssessmentsExportAsync(ClaimsPrincipal user, AssessmentQuery q, CancellationToken ct = default);
        Task<AssessmentDto?> GetAssessmentAsync(ClaimsPrincipal user, string id, CancellationToken ct = default);
        Task<TrainingActionResult> SaveAssessmentAsync(ClaimsPrincipal user, AssessmentDto dto, CancellationToken ct = default);
        Task<TrainingActionResult> DeleteAssessmentAsync(ClaimsPrincipal user, string id, CancellationToken ct = default);
        Task<TrainingActionResult> SaveResultsAsync(ClaimsPrincipal user, string id, AssessmentResultsRequest req, CancellationToken ct = default);
        Task<TrainingActionResult> ChangeAssessmentStatusAsync(ClaimsPrincipal user, string id, AssessmentStatusRequest req, CancellationToken ct = default);

        // feedback
        Task<FeedbackListResult> FeedbackAsync(ClaimsPrincipal user, FeedbackQuery q, CancellationToken ct = default);
        Task<List<FeedbackDto>> FeedbackExportAsync(ClaimsPrincipal user, FeedbackQuery q, CancellationToken ct = default);
        Task<FeedbackDto?> GetFeedbackAsync(ClaimsPrincipal user, string id, CancellationToken ct = default);
        Task<TrainingActionResult> SaveFeedbackAsync(ClaimsPrincipal user, FeedbackDto dto, CancellationToken ct = default);
        Task<TrainingActionResult> DeleteFeedbackAsync(ClaimsPrincipal user, string id, CancellationToken ct = default);
        Task<List<EligibleTraineeItem>> FeedbackTraineesAsync(ClaimsPrincipal user, string batchId, CancellationToken ct = default);

        Task<List<TraineeHistoryItem>> HistoryAsync(ClaimsPrincipal user, string entityType, string entityId, CancellationToken ct = default);
    }
}
