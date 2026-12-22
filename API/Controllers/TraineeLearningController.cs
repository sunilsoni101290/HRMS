using Application.DTOs.Training;
using Application.Interfaces.Permissions;
using Application.Interfaces.Training;
using Domain.Helper;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace API.Controllers
{
    /// <summary>Trainee Self Service Portal Phase 3 - my programs, calendar, attendance and correction requests. The trainee id is resolved from the login; none is accepted from the client.</summary>
    [ApiController]
    [Route("api/trainee-portal")]
    [Authorize]
    public class TraineeLearningController : ControllerBase
    {
        private readonly ITraineePortalService _portal;
        private readonly ITraineeLearningService _service;
        public TraineeLearningController(ITraineePortalService portal, ITraineeLearningService service) { _portal = portal; _service = service; }

        private async Task<IActionResult> Run(Func<string, string, string, Task<IActionResult>> f, CancellationToken ct)
        {
            var user = User.FindFirst("UserId")?.Value; var tenant = User.FindFirst("TenantId")?.Value;
            if (string.IsNullOrEmpty(user) || string.IsNullOrEmpty(tenant)) return Unauthorized();
            var traineeId = await _portal.ResolveTraineeIdAsync(user, tenant, ct);
            if (traineeId == null) return StatusCode(403, new { Message = "This login is not linked to an active trainee.", ErrorCode = "NOT_A_TRAINEE" });
            try { return await f(traineeId, tenant, user); }
            catch (InvalidOperationException ex) { return BadRequest(new { Message = ex.Message }); }
        }

        [HttpGet("learning")]
        public Task<IActionResult> Batches(CancellationToken ct) => Run(async (t, tn, u) => Ok(await _service.MyBatchesAsync(t, tn, ct)), ct);

        [HttpGet("learning/{batchId}")]
        public Task<IActionResult> Batch(string batchId, CancellationToken ct) => Run(async (t, tn, u) => Ok(await _service.BatchDetailAsync(t, tn, batchId, ct)), ct);

        [HttpGet("calendar")]
        public Task<IActionResult> Calendar([FromQuery] int year, [FromQuery] int month, CancellationToken ct) => Run(async (t, tn, u) => Ok(await _service.CalendarAsync(t, tn, year, month, ct)), ct);

        [HttpGet("attendance")]
        public Task<IActionResult> Attendance([FromQuery] string? batchId, [FromQuery] DateTime? from, [FromQuery] DateTime? to, CancellationToken ct) =>
            Run(async (t, tn, u) => Ok(await _service.AttendanceAsync(t, tn, batchId, from, to, ct)), ct);

        [HttpPost("attendance-corrections")]
        public Task<IActionResult> RequestCorrection([FromBody] AttendanceCorrectionCreate req, CancellationToken ct) =>
            Run(async (t, tn, u) => Ok(new { Id = await _service.RequestCorrectionAsync(t, tn, u, req, ct), Message = "Correction request submitted for HR approval." }), ct);

        [HttpPost("attendance-corrections/{id}/cancel")]
        public Task<IActionResult> CancelCorrection(string id, CancellationToken ct) =>
            Run(async (t, tn, u) => { await _service.CancelCorrectionAsync(t, tn, u, id, ct); return Ok(new { Message = "Request cancelled." }); }, ct);
    }

    /// <summary>HR / Training Manager: review attendance corrections. Gated by the Training Attendance feature (View to list, Edit to decide).</summary>
    [ApiController]
    [Route("api/trainee-attendance-corrections")]
    [Authorize]
    public class TraineeAttendanceCorrectionAdminController : ControllerBase
    {
        private const string F = AppFeatureConstants.TRAINING_ATTENDANCE;
        private readonly ITraineeAttendanceCorrectionAdminService _service;
        private readonly IPermissionService _permissions;
        public TraineeAttendanceCorrectionAdminController(ITraineeAttendanceCorrectionAdminService service, IPermissionService permissions) { _service = service; _permissions = permissions; }

        private string? UserId => User.FindFirst("UserId")?.Value;
        private IActionResult Forbidden() => StatusCode(403, new { Message = "You do not have permission to perform this action.", ErrorCode = "FORBIDDEN" });

        private async Task<IActionResult> Run(string action, Func<Task<IActionResult>> f)
        {
            if (string.IsNullOrEmpty(User.FindFirst("TenantId")?.Value)) return Unauthorized();
            if (!await _permissions.HasPermissionAsync(UserId, F, action)) return Forbidden();
            try { return await f(); }
            catch (InvalidOperationException ex) { return BadRequest(new { Message = ex.Message }); }
            catch (UnauthorizedAccessException ex) { return StatusCode(403, new { Message = ex.Message }); }
        }

        [HttpGet]
        public Task<IActionResult> List([FromQuery] EnrollmentRequestQuery q, CancellationToken ct) => Run(Actions.View, async () => Ok(await _service.ListAsync(User, q, ct)));

        [HttpPost("approve")]
        public Task<IActionResult> Approve([FromBody] EnrollmentRequestDecision req, CancellationToken ct) => Run(Actions.Edit, async () => { await _service.ApproveAsync(User, req, ct); return Ok(new { Message = "Correction approved and attendance updated." }); });

        [HttpPost("reject")]
        public Task<IActionResult> Reject([FromBody] EnrollmentRequestDecision req, CancellationToken ct) => Run(Actions.Edit, async () => { await _service.RejectAsync(User, req, ct); return Ok(new { Message = "Correction rejected." }); });
    }
}
