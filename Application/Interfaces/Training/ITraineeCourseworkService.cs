using System.Collections.Generic;
using System.Security.Claims;
using System.Threading;
using System.Threading.Tasks;
using Application.DTOs.Training;

namespace Application.Interfaces.Training
{
    /// <summary>Trainee side: learning materials and assignments of the batches the trainee is enrolled in.</summary>
    public interface ITraineeCourseworkService
    {
        Task<List<TraineeMaterialItem>> MaterialsAsync(string traineeId, string tenantId, string? batchId, string? search, string? type, CancellationToken ct = default);
        Task<StoredFileInfo> MaterialFileAsync(string traineeId, string tenantId, string materialId, CancellationToken ct = default);
        Task<List<TraineeAssignmentItem>> AssignmentsAsync(string traineeId, string tenantId, CancellationToken ct = default);
        Task<TraineeAssignmentDetail> AssignmentAsync(string traineeId, string tenantId, string assignmentId, CancellationToken ct = default);
        Task<StoredFileInfo> AssignmentFileAsync(string traineeId, string tenantId, string assignmentId, bool mine, CancellationToken ct = default);
        Task<AssignmentSubmitResult> SubmitAsync(string traineeId, string tenantId, string userId, string assignmentId, AssignmentSubmitPayload req, CancellationToken ct = default);
    }

    /// <summary>HR / trainer side: create and publish assignments for a batch, see who submitted, grade or return submissions. Branch scoped.</summary>
    public interface ITrainingAssignmentAdminService
    {
        Task<List<AssignmentBatchOption>> BatchOptionsAsync(ClaimsPrincipal user, CancellationToken ct = default);
        Task<List<AssignmentListItem>> ListAsync(ClaimsPrincipal user, AssignmentQuery q, CancellationToken ct = default);
        Task<AssignmentDto?> GetAsync(ClaimsPrincipal user, string id, CancellationToken ct = default);
        Task<string> SaveAsync(ClaimsPrincipal user, AssignmentDto dto, CancellationToken ct = default);
        Task DeleteAsync(ClaimsPrincipal user, string id, CancellationToken ct = default);
        Task<AssignmentSubmissionsDto> SubmissionsAsync(ClaimsPrincipal user, string assignmentId, CancellationToken ct = default);
        Task GradeAsync(ClaimsPrincipal user, AssignmentReviewRequest req, CancellationToken ct = default);
        Task ReturnAsync(ClaimsPrincipal user, AssignmentReviewRequest req, CancellationToken ct = default);
        Task<StoredFileInfo> SubmissionFileAsync(ClaimsPrincipal user, string submissionId, CancellationToken ct = default);
    }
}
