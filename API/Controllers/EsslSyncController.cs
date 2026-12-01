using API.Filters;
using Application.Common.Responses;
using Application.DTOs.Attendances;
using Application.Interfaces.Attendances;
using Domain.Helper;
using Infrastructure.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace API.Controllers
{
    /// <summary>
    /// Thin endpoints for the "Attendance -> eSSL Sync" page. Contains no sync
    /// logic: status comes from IEsslSyncStatusService, "Sync Now" reuses the
    /// existing lock claim + IEsslSyncJobQueue (the same engine and background
    /// consumer used by the automatic sync), and logs reuse GetSyncHistoryAsync.
    /// Every call is tenant-scoped from the JWT and gated by Feature + Action.
    /// </summary>
    [Route("api/[controller]")]
    [ApiController]
    [Authorize]
    public class EsslSyncController : ControllerBase
    {
        private readonly IEsslSyncStatusService _status;
        private readonly IEsslAttendanceSyncService _syncService;
        private readonly IEsslSyncJobQueue _jobQueue;
        private readonly ITenantService _tenantService;
        private readonly ILogger<EsslSyncController> _logger;

        public EsslSyncController(
            IEsslSyncStatusService status,
            IEsslAttendanceSyncService syncService,
            IEsslSyncJobQueue jobQueue,
            ITenantService tenantService,
            ILogger<EsslSyncController> logger)
        {
            _status = status;
            _syncService = syncService;
            _jobQueue = jobQueue;
            _tenantService = tenantService;
            _logger = logger;
        }

        [HttpGet("status")]
        [PermissionAuthorize(AppFeatureConstants.ESSL_SYNC, Actions.View)]
        public async Task<IActionResult> GetStatus()
        {
            var dto = await _status.GetStatusAsync(_tenantService.GetTenantId());
            return Ok(new ApiResponse<EsslSyncStatusDto> { Success = true, Data = dto });
        }

        // Same payload as status; kept as a separate route for clients that
        // want the summary wording.
        [HttpGet("summary")]
        [PermissionAuthorize(AppFeatureConstants.ESSL_SYNC, Actions.View)]
        public Task<IActionResult> GetSummary() => GetStatus();

        [HttpPost("sync-now")]
        [PermissionAuthorize(AppFeatureConstants.ESSL_SYNC, Actions.Sync)]
        public async Task<IActionResult> SyncNow()
        {
            var tenantId = _tenantService.GetTenantId();
            var triggeredBy = User?.Identity?.Name ?? "Unknown";

            // Duplicate-run protection: the same atomic DB lock claim the
            // automatic sync and the existing eSSL settings page use.
            var (claimed, message) = await _syncService.ClaimSyncLockAsync(tenantId);
            if (!claimed)
            {
                return Ok(new ApiResponse<object>
                {
                    Success = false,
                    Message = string.IsNullOrWhiteSpace(message)
                        ? "A synchronization is already running. Please wait for it to finish."
                        : message
                });
            }

            var jobId = Guid.NewGuid().ToString("N");
            _jobQueue.Enqueue(new EsslSyncJobRequest
            {
                JobId = jobId,
                TenantId = tenantId,
                Request = new EsslSyncRequestDto(), // automatic incremental mode
                TriggeredBy = triggeredBy
            });

            _logger.LogInformation("eSSL Sync page: queued job {JobId} for tenant {TenantId} by {User}.",
                jobId, tenantId, triggeredBy);

            return Ok(new ApiResponse<object> { Success = true, Message = "Synchronization started." });
        }

        [HttpGet("logs")]
        [PermissionAuthorize(AppFeatureConstants.ESSL_SYNC, Actions.View)]
        public async Task<IActionResult> GetLogs([FromQuery] EsslSyncHistoryFilterDto filter)
        {
            var result = await _syncService.GetSyncHistoryAsync(filter ?? new EsslSyncHistoryFilterDto(), _tenantService.GetTenantId());

            // Raw error text never reaches this page; the technical detail
            // stays in ErrorLog.
            if (result?.Data != null)
            {
                foreach (var row in result.Data)
                {
                    if (!string.IsNullOrWhiteSpace(row.ErrorMessage))
                        row.ErrorMessage = "Synchronization reported an error. See Error Logs for details.";
                }
            }

            return Ok(new ApiResponse<Application.DTOs.Employee.PagedResult<EsslSyncHistoryDto>> { Success = true, Data = result });
        }
    }
}
