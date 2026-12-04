using Application.DTOs.Attendances;
using Application.Interfaces.Attendances;
using Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace Application.Services.Attendances
{
    public class EsslSyncStatusService : IEsslSyncStatusService
    {
        private readonly IEsslAttendanceSyncService _sync;
        private readonly IEsslSyncRuntimeState _runtime;
        private readonly ApplicationDbContext _db;

        public EsslSyncStatusService(
            IEsslAttendanceSyncService sync,
            IEsslSyncRuntimeState runtime,
            ApplicationDbContext db)
        {
            _sync = sync;
            _runtime = runtime;
            _db = db;
        }

        public async Task<EsslSyncStatusDto> GetStatusAsync(string tenantId)
        {
            var settings = await _sync.GetSettingsAsync(tenantId);
            var config = await _sync.GetConfigurationAsync(tenantId);
            var runtime = _runtime.GetSnapshot();

            var dto = new EsslSyncStatusDto
            {
                IntegrationEnabled = settings.Enabled,
                IsSyncRunning = settings.IsSyncRunning,
                LiveRead = settings.RecordsRead,
                LiveImported = settings.RecordsImported,
                LiveSkipped = settings.RecordsSkipped,
                LiveFailed = settings.RecordsFailed
            };

            // ---- Last run: newest EsslDbPull row of THIS tenant ----
            // Nullable casts + coalesce: legacy rows can hold NULLs in these
            // columns (see EsslAttendanceSyncService.GetSyncHistoryCoreAsync).
            var last = await _db.BiometricSyncLogs
                .AsNoTracking()
                .Where(x => x.TenantId == tenantId && x.SyncType == "EsslDbPull" && x.EndTime != null)
                .OrderByDescending(x => x.StartTime)
                .Select(x => new
                {
                    x.StartTime,
                    x.EndTime,
                    Fetched = (int?)x.RecordsFetched ?? 0,
                    Failed = (int?)x.RecordsFailed ?? 0,
                    Unmapped = (int?)x.UnmappedCount ?? 0,
                    Inserted = (int?)x.RecordsInserted ?? 0,
                    Duplicates = (int?)x.DuplicateCount ?? 0,
                    AttProcessed = (int?)x.AttendanceProcessedCount ?? 0,
                    Status = x.Status
                })
                .FirstOrDefaultAsync();

            if (last != null)
            {
                dto.HasLastSync = true;
                dto.LastSyncTime = last.EndTime ?? last.StartTime;
                dto.LastSyncStatus = last.Status;
                dto.LastSyncSucceeded = string.Equals(last.Status, "Success", StringComparison.OrdinalIgnoreCase)
                                        || string.Equals(last.Status, "Completed", StringComparison.OrdinalIgnoreCase)
                                        || string.Equals(last.Status, "PartialFailure", StringComparison.OrdinalIgnoreCase);
                dto.Fetched = last.Fetched;
                dto.Failed = last.Failed;
                dto.Unmapped = last.Unmapped;
                dto.Inserted = last.Inserted;
                dto.Duplicates = last.Duplicates;
                dto.AttendancesProcessed = last.AttProcessed;
                dto.Processed = last.AttProcessed;

                var seconds = last.EndTime.HasValue ? Math.Max(0, (last.EndTime.Value - last.StartTime).TotalSeconds) : 0;
                dto.DurationSeconds = seconds;
                dto.Duration = TimeSpan.FromSeconds(Math.Round(seconds)).ToString(@"hh\:mm\:ss");
            }
            else if (settings.LastSyncCompletedAt.HasValue)
            {
                dto.LastSyncTime = settings.LastSyncCompletedAt;
                dto.LastSyncStatus = settings.LastSyncStatus;
            }

            // Never surface raw SQL / stack traces - the technical text is
            // in ErrorLog / BiometricSyncLog.ErrorMessage.
            var lastFailed = string.Equals(settings.LastSyncStatus, "Failed", StringComparison.OrdinalIgnoreCase);
            if (lastFailed)
                dto.LastErrorMessage = "Attendance synchronization failed. Please check Sync Logs.";

            // ---- Schedule ----
            dto.SyncIntervalMinutes = config.SyncIntervalMinutes > 0 ? config.SyncIntervalMinutes : runtime.IntervalMinutes;
            if (settings.Enabled && runtime.IsStarted)
                dto.NextSyncTime = runtime.NextCycleAt;

            // ---- Service status (real state, never faked) ----
            var now = DateTime.Now;
            var overdue = runtime.IsStarted
                          && !runtime.IsCycleRunning
                          && runtime.NextCycleAt.HasValue
                          && now > runtime.NextCycleAt.Value.AddMinutes(Math.Max(5, dto.SyncIntervalMinutes));

            if (!runtime.IsStarted)
            {
                dto.ServiceStatus = "Stopped";
                dto.ServiceMessage = "The background sync service is not running.";
            }
            else if (!settings.Enabled)
            {
                dto.ServiceStatus = "Stopped";
                dto.ServiceMessage = "eSSL integration is disabled in the sync settings.";
            }
            else if (runtime.LastCycleFaulted || overdue || lastFailed)
            {
                dto.ServiceStatus = "Error";
                dto.ServiceMessage = "The last synchronization did not complete. Please check Sync Logs.";
            }
            else
            {
                dto.ServiceStatus = "Running";
                dto.ServiceMessage = null;
            }

            return dto;
        }
    }
}
