using Application.DTOs.Attendances;

namespace Application.Interfaces.Attendances
{
    /// <summary>
    /// Read-only status/summary for the eSSL Sync page. Composes the
    /// existing IEsslAttendanceSyncService (settings/config), the latest
    /// BiometricSyncLog row and the background service's runtime state -
    /// it never runs, changes or duplicates the sync engine.
    /// </summary>
    public interface IEsslSyncStatusService
    {
        Task<EsslSyncStatusDto> GetStatusAsync(string tenantId);
    }
}
