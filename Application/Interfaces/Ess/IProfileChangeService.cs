using Application.DTOs.Ess;

namespace Application.Interfaces.Ess
{
    public interface IProfileChangeService
    {
        /// <summary>Employee linked to the signed-in user. The only source of "who am I" for ESS - never a request parameter.</summary>
        Task<string?> ResolveEmployeeIdAsync(string userId, CancellationToken ct = default);

        Task<EssProfileDto> MyProfileAsync(string userId, string tenantId, CancellationToken ct = default);
        Task<EssResult> SubmitAsync(string userId, string tenantId, ProfileChangeSubmit req, CancellationToken ct = default);
        Task<ProfileChangePage> MyRequestsAsync(string userId, string tenantId, ProfileChangeQuery q, CancellationToken ct = default);
        Task<ProfileChangeDetailDto?> MyRequestAsync(string userId, string tenantId, string id, CancellationToken ct = default);
        Task<EssResult> CancelAsync(string userId, string tenantId, string id, CancellationToken ct = default);

        // HR side (caller must hold the approval permission - checked in the API layer)
        Task<ProfileChangePage> ListAsync(string tenantId, ProfileChangeQuery q, CancellationToken ct = default);
        Task<ProfileChangeDetailDto?> GetAsync(string userId, string tenantId, string id, CancellationToken ct = default);
        Task<EssResult> ReviewAsync(string userId, string tenantId, string id, ProfileChangeReview r, CancellationToken ct = default);
    }
}
