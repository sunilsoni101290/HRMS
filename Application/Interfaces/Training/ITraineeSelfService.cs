using System.Collections.Generic;
using System.Security.Claims;
using System.Threading;
using System.Threading.Tasks;
using Application.DTOs.Training;

namespace Application.Interfaces.Training
{
    /// <summary>Trainee side: profile, program catalog and enrollment requests. The trainee id is always the one resolved from the login.</summary>
    public interface ITraineeSelfService
    {
        Task<TraineeProfileFullDto> ProfileAsync(string traineeId, string tenantId, CancellationToken ct = default);
        Task UpdateProfileAsync(string traineeId, string tenantId, string userId, TraineeProfileUpdateRequest req, CancellationToken ct = default);
        Task<List<CatalogProgramDto>> CatalogAsync(string traineeId, string tenantId, string? search, CancellationToken ct = default);
        Task<string> RequestEnrollmentAsync(string traineeId, string tenantId, string userId, EnrollmentRequestCreate req, CancellationToken ct = default);
        Task<List<EnrollmentRequestItem>> MyRequestsAsync(string traineeId, string tenantId, CancellationToken ct = default);
        Task CancelRequestAsync(string traineeId, string tenantId, string userId, string requestId, CancellationToken ct = default);
    }

    /// <summary>HR side: review the enrollment requests of trainees (branch scoped) and approve / reject them.</summary>
    public interface ITraineeEnrollmentAdminService
    {
        Task<List<EnrollmentRequestItem>> ListAsync(ClaimsPrincipal user, EnrollmentRequestQuery q, CancellationToken ct = default);
        Task ApproveAsync(ClaimsPrincipal user, EnrollmentRequestDecision req, CancellationToken ct = default);
        Task RejectAsync(ClaimsPrincipal user, EnrollmentRequestDecision req, CancellationToken ct = default);
    }
}
