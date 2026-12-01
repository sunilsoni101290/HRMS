using Application.DTOs.Attendances;
using Application.Interfaces.Attendances;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace API.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    [Authorize]
    public class AttendanceRegularizationController : ControllerBase
    {
        private readonly IAttendanceRegularizationService _attendanceRegularizationService;

        // Identity always comes from the validated JWT - never from the
        // request body - so a caller cannot act as, or on behalf of, someone
        // else by posting a different user/employee id.
        private string? ActingUserId => User.FindFirst("UserId")?.Value;
        private string? TenantId => User.FindFirst("TenantId")?.Value;

        public AttendanceRegularizationController(IAttendanceRegularizationService attendanceRegularizationService)
        {
            _attendanceRegularizationService = attendanceRegularizationService;
        }

        #region CRUD

        [HttpGet]
        public async Task<IActionResult> GetAll()
        {
            var data = await _attendanceRegularizationService.GetAllAsync();
            return Ok(data);
        }

        [HttpGet("{id}")]
        public async Task<IActionResult> GetById(string id)
        {
            if (!await _attendanceRegularizationService.CanViewRequestAsync(ActingUserId, id))
                return StatusCode(403, new { Message = "You are not allowed to view this request." });

            var data = await _attendanceRegularizationService.GetByIdAsync(id);

            if (data == null)
                return NotFound();

            return Ok(data);
        }

        [HttpPost]
        public async Task<IActionResult> Create([FromBody] RequestRegularizationDto request)
        {
            if (string.IsNullOrEmpty(ActingUserId))
                return Unauthorized();

            request.CreatedBy = ActingUserId;
            request.TenantId = TenantId ?? request.TenantId;

            try
            {
                var result = await _attendanceRegularizationService.CreateAsync(request);

                if (result == null)
                    return BadRequest(new { Message = "Unable to submit regularization request." });

                return Ok(result);
            }
            catch (UnauthorizedAccessException ex)
            {
                return StatusCode(403, new { Message = ex.Message });
            }
            catch (Exception ex)
            {
                // Business-rule rejection (e.g. an already-pending request
                // for this date, or an invalid employee) - surface the real
                // reason instead of a 500.
                return BadRequest(new { Message = ex.Message });
            }
        }

        #endregion

        #region Workflow

        [HttpPost("request")]
        public async Task<IActionResult> Request([FromBody] RequestRegularizationDto request)
        {
            if (string.IsNullOrEmpty(ActingUserId))
                return Unauthorized();

            request.CreatedBy = ActingUserId;
            request.TenantId = TenantId ?? request.TenantId;

            try
            {
                var result =
                    await _attendanceRegularizationService
                        .RequestRegularizationAsync(request);

                return Ok(result);
            }
            catch (UnauthorizedAccessException ex)
            {
                return StatusCode(403, new { Message = ex.Message });
            }
            catch (Exception ex)
            {
                return BadRequest(new { Message = ex.Message });
            }
        }

        [HttpPost("approve")]
        public async Task<IActionResult> Approve([FromBody] ApproveRegularizationRequestDto request)
        {
            request.ApprovedBy = ActingUserId ?? string.Empty;
            request.CreatedBy = ActingUserId;

            try
            {
                var result = await _attendanceRegularizationService.ApproveAsync(request);
                return Ok(result);
            }
            catch (UnauthorizedAccessException ex)
            {
                return StatusCode(403, new { Message = ex.Message });
            }
            catch (Exception ex)
            {
                return BadRequest(new { Message = ex.Message });
            }
        }

        [HttpPost("reject")]
        public async Task<IActionResult> Reject([FromBody] RejectRegularizationRequestDto request)
        {
            request.RejectedBy = ActingUserId ?? string.Empty;

            try
            {
                var result = await _attendanceRegularizationService.RejectAsync(request);
                return Ok(result);
            }
            catch (UnauthorizedAccessException ex)
            {
                return StatusCode(403, new { Message = ex.Message });
            }
            catch (Exception ex)
            {
                return BadRequest(new { Message = ex.Message });
            }
        }

        [HttpPost("send-back")]
        public async Task<IActionResult> SendBack([FromBody] SendBackRegularizationRequestDto request)
        {
            request.ActionBy = ActingUserId ?? string.Empty;

            try
            {
                var result = await _attendanceRegularizationService.SendBackAsync(request);
                return Ok(result);
            }
            catch (UnauthorizedAccessException ex)
            {
                return StatusCode(403, new { Message = ex.Message });
            }
            catch (Exception ex)
            {
                return BadRequest(new { Message = ex.Message });
            }
        }

        [HttpPut("{id}/resubmit")]
        public async Task<IActionResult> Resubmit(string id, [FromQuery] string resubmittedBy, [FromBody] RequestRegularizationDto request)
        {
            try
            {
                resubmittedBy = ActingUserId ?? resubmittedBy;
                var result = await _attendanceRegularizationService.ResubmitAsync(id, request, resubmittedBy);

                if (result == null)
                    return BadRequest(new { Message = "Unable to resubmit regularization request." });

                return Ok(result);
            }
            catch (UnauthorizedAccessException ex)
            {
                return StatusCode(403, new { Message = ex.Message });
            }
            catch (Exception ex)
            {
                return BadRequest(new { Message = ex.Message });
            }
        }

        [HttpPost("cancel")]
        public async Task<IActionResult> Cancel([FromBody] CancelRegularizationRequestDto request)
        {
            request.CancelledBy = ActingUserId ?? string.Empty;

            try
            {
                var result = await _attendanceRegularizationService.CancelAsync(request);
                return Ok(result);
            }
            catch (Exception ex)
            {
                return BadRequest(new { Message = ex.Message });
            }
        }

        #endregion

        #region Queries

        [HttpPost("report")]
        public async Task<IActionResult> Report([FromBody] RegularizationReportRequestDto request)
        {
            // Organisation-wide data: admin/HR only.
            var (_, isPrivileged) = await _attendanceRegularizationService.GetCallerScopeAsync(ActingUserId);

            if (!isPrivileged)
                return StatusCode(403, new { Message = "Only HR/administrators can run regularization reports." });

            return Ok(await _attendanceRegularizationService.GetReportAsync(request));
        }

        [HttpGet("{id}/punch-logs")]
        public async Task<IActionResult> GetPunchLogs(string id)
        {
            if (!await _attendanceRegularizationService.CanViewRequestAsync(ActingUserId, id))
                return StatusCode(403, new { Message = "You are not allowed to view this request." });

            return Ok(await _attendanceRegularizationService.GetPunchLogsAsync(id));
        }

        [HttpGet("employee/{employeeId}")]
        public async Task<IActionResult> GetEmployeeRequests(string employeeId)
        {
            if (!await _attendanceRegularizationService.CanViewEmployeeAsync(ActingUserId, employeeId))
                return StatusCode(403, new { Message = "You are not allowed to view this employee's requests." });

            var data =
                await _attendanceRegularizationService
                    .GetEmployeeRequestsAsync(employeeId);

            return Ok(data);
        }

        [HttpGet("pending")]
        public async Task<IActionResult> GetPending()
        {
            var data =
                await _attendanceRegularizationService
                    .GetPendingAsync();

            return Ok(data);
        }

        [HttpGet("pending-for-approver")]
        public async Task<IActionResult> GetPendingForApprover([FromQuery] string? employeeId, [FromQuery] string? userId)
        {
            // Always the caller's own queue - query-string ids are ignored so
            // nobody can read another approver's pending list.
            var (callerEmployeeId, _) = await _attendanceRegularizationService.GetCallerScopeAsync(ActingUserId);

            var data =
                await _attendanceRegularizationService
                    .GetPendingForApproverAsync(callerEmployeeId, ActingUserId);

            return Ok(data);
        }

        // Cosmetic-only helper for the APP self-service UI (button
        // visibility) - the real Level 3 enforcement always happens inside
        // ApproveAsync/RejectAsync/SendBackAsync via IsAuthorizedForLevelAsync
        // regardless of what this returns.
        [HttpGet("is-hr-approver")]
        public async Task<IActionResult> IsHrApprover([FromQuery] string? userId)
        {
            var result = await _attendanceRegularizationService.IsHrApproverAsync(ActingUserId);
            return Ok(result);
        }

        [HttpGet("approved")]
        public async Task<IActionResult> GetApproved()
        {
            var data =
                await _attendanceRegularizationService
                    .GetApprovedAsync();

            return Ok(data);
        }

        [HttpGet("rejected")]
        public async Task<IActionResult> GetRejected()
        {
            var data =
                await _attendanceRegularizationService
                    .GetRejectedAsync();

            return Ok(data);
        }

        [HttpGet("cancelled")]
        public async Task<IActionResult> GetCancelled()
        {
            var data =
                await _attendanceRegularizationService
                    .GetCancelledAsync();

            return Ok(data);
        }

        [HttpPost("filter")]
        public async Task<IActionResult> Filter([FromBody] AttendanceRegularizationFilterRequestDto request)
        {
            // Non-admin/HR callers can only ever filter their own requests,
            // whatever EmployeeId the body carries.
            var (callerEmployeeId, isPrivileged) = await _attendanceRegularizationService.GetCallerScopeAsync(ActingUserId);

            if (!isPrivileged)
            {
                if (string.IsNullOrEmpty(callerEmployeeId))
                    return Ok(new List<AttendanceRegularizationDto>());

                request.EmployeeId = callerEmployeeId;
            }

            var data =
                await _attendanceRegularizationService
                    .GetFilteredAsync(request);

            return Ok(data);
        }

        #endregion

        #region Approval History Details

        [HttpGet("approval-history")]
        public async Task<IActionResult> GetAllApprovalHistory()
        {
            return Ok(
                await _attendanceRegularizationService
                    .GetAllApprovalHistoryAsync());
        }

        [HttpGet("approval-history/{id}")]
        public async Task<IActionResult> GetApprovalHistoryById(string id)
        {
            return Ok(
                await _attendanceRegularizationService
                    .GetApprovalHistoryByIdAsync(id));
        }

        [HttpGet("{attendanceRegularizationId}/approval-history")]
        public async Task<IActionResult> GetApprovalHistory(string attendanceRegularizationId)
        {
            return Ok(await _attendanceRegularizationService.GetApprovalHistoryAsync(attendanceRegularizationId));
        }

        #endregion
    }
}
