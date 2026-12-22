using Application.DTOs.Ess;

namespace Application.Interfaces.Ess
{
    /// <summary>Own performance feedback and training history only; the employee comes from the signed-in user.</summary>
    public interface IEssGrowthService
    {
        Task<EssGrowthDto> MyGrowthAsync(string userId, string tenantId, CancellationToken ct = default);
    }
}
