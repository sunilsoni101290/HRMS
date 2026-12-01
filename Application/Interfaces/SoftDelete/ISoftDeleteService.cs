using Application.DTOs.SoftDelete;

namespace Application.Interfaces.SoftDelete
{
    /// <summary>Recycle-bin operations on top of the central soft delete (list deleted rows, restore, audit).</summary>
    public interface ISoftDeleteService
    {
        List<string> GetRecoverableEntityTypes();
        Task<DeletedRecordPageDto> GetDeletedAsync(string entityType, string? tenantId, int page, int pageSize);
        Task RestoreAsync(string entityType, string id, string? tenantId, string? userId);
        Task<List<SoftDeleteAuditDto>> GetAuditAsync(string? entityType, string? entityId, string? tenantId, int take);
    }
}
