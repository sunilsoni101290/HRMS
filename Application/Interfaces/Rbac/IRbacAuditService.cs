using Application.DTOs.Rbac;

namespace Application.Interfaces.Rbac
{
    public interface IRbacAuditService
    {
        // Best-effort: never throws, so an audit failure can never break
        // (or roll back) the security change being recorded.
        Task LogAsync(string entityType, string? entityId, string action,
                      string? oldValue, string? newValue,
                      string? actingUserId, string? tenantId = null);

        Task<List<RbacAuditLogDto>> GetRecentAsync(int take = 100);
    }
}
