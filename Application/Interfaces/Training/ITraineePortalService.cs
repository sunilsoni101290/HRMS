using System.Collections.Generic;
using System.Security.Claims;
using System.Threading;
using System.Threading.Tasks;
using Application.DTOs.Training;

namespace Application.Interfaces.Training
{
    /// <summary>Trainee Self Service: the signed-in trainee's own data. The trainee is always resolved from the user mapping - never from a request value.</summary>
    public interface ITraineePortalService
    {
        /// <summary>The TraineeId mapped to this login, or null when the login is not an active trainee login.</summary>
        Task<string?> ResolveTraineeIdAsync(string userId, string tenantId, CancellationToken ct = default);
        Task<TraineePortalDashboardDto> DashboardAsync(string userId, string tenantId, CancellationToken ct = default);
    }

    /// <summary>HR side: create / activate / deactivate / reset the login of a trainee.</summary>
    public interface ITraineeAccessService
    {
        Task<List<TraineeAccessItem>> ListAsync(ClaimsPrincipal user, TraineeAccessQuery query, CancellationToken ct = default);
        Task CreateLoginAsync(ClaimsPrincipal user, TraineeLoginCreateRequest req, CancellationToken ct = default);
        Task ResetPasswordAsync(ClaimsPrincipal user, TraineeLoginPasswordRequest req, CancellationToken ct = default);
        Task SetActiveAsync(ClaimsPrincipal user, string traineeId, bool active, string? reason, CancellationToken ct = default);
    }
}
