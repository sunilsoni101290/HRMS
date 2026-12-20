using Application.DTOs.Training;
using Application.Interfaces.Permissions;
using Application.Interfaces.Training;
using Domain.Helper;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace API.Controllers
{
    /// <summary>
    /// Trainee Self Service Portal Phase 2 - profile, program catalog and enrollment requests of the signed-in trainee.
    /// No trainee id is ever accepted from the client: it is resolved from the login mapping, so a trainee can only act on their own record.
    /// </summary>
    [ApiController]
    [Route("api/trainee-portal")]
    [Authorize]
    public class TraineeSelfServiceController : ControllerBase
    {
        private readonly ITraineePortalService _portal;
        private readonly ITraineeSelfService _service;
        public TraineeSelfServiceController(ITraineePortalService portal, ITraineeSelfService service) { _portal = portal; _service = service; }

        private async Task<IActionResult> Run(Func<string, string, string, Task<IActionResult>> f, CancellationToken ct)
        {
            var user = User.FindFirst("UserId")?.Value; var tenant = User.FindFirst("TenantId")?.Value;
            if (string.IsNullOrEmpty(user) || string.IsNullOrEmpty(tenant)) return Unauthorized();
            var traineeId = await _portal.ResolveTraineeIdAsync(user, tenant, ct);
            if (traineeId == null) return StatusCode(403, new { Message = "This login is not linked to an active trainee.", ErrorCode = "NOT_A_TRAINEE" });
            try { return await f(traineeId, tenant, user); }
            catch (InvalidOperationException ex) { return BadRequest(new { Message = ex.Message }); }
        }

        [HttpGet("profile")]
        public Task<IActionResult> Profile(CancellationToken ct) => Run(async (t, tn, u) => Ok(await _service.ProfileAsync(t, tn, ct)), ct);

        [HttpPut("profile")]
        public Task<IActionResult> UpdateProfile([FromBody] TraineeProfileUpdateRequest req, CancellationToken ct) =>
            Run(async (t, tn, u) => { await _service.UpdateProfileAsync(t, tn, u, req, ct); return Ok(new { Message = "Profile updated." }); }, ct);

        [HttpGet("catalog")]
        public Task<IActionResult> Catalog([FromQuery] string? search, CancellationToken ct) => Run(async (t, tn, u) => Ok(await _service.CatalogAsync(t, tn, search, ct)), ct);

        [HttpGet("enrollment-requests")]
        public Task<IActionResult> MyRequests(CancellationToken ct) => Run(async (t, tn, u) => Ok(await _service.MyRequestsAsync(t, tn, ct)), ct);

        [HttpPost("enrollment-requests")]
        public Task<IActionResult> Request([FromBody] EnrollmentRequestCreate req, CancellationToken ct) =>
            Run(async (t, tn, u) => Ok(new { Id = await _service.RequestEnrollmentAsync(t, tn, u, req, ct), Message = "Enrollment request submitted for HR approval." }), ct);

        [HttpPost("enrollment-requests/{id}/cancel")]
        public Task<IActionResult> Cancel(string id, CancellationToken ct) =>
            Run(async (t, tn, u) => { await _service.CancelRequestAsync(t, tn, u, id, ct); return Ok(new { Message = "Request cancelled." }); }, ct);
    }

    /// <summary>HR / Training Manager: review trainee enrollment requests. Gated by the Training Batch feature (View to list, Edit to decide).</summary>
    [ApiController]
    [Route("api/trainee-enrollment-requests")]
    [Authorize]
    public class TraineeEnrollmentAdminController : ControllerBase
    {
        private const string F = AppFeatureConstants.TRAINING_BATCH;
        private readonly ITraineeEnrollmentAdminService _service;
        private readonly IPermissionService _permissions;
        public TraineeEnrollmentAdminController(ITraineeEnrollmentAdminService service, IPermissionService permissions) { _service = service; _permissions = permissions; }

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
        public Task<IActionResult> Approve([FromBody] EnrollmentRequestDecision req, CancellationToken ct) => Run(Actions.Edit, async () => { await _service.ApproveAsync(User, req, ct); return Ok(new { Message = "Request approved and trainee enrolled." }); });

        [HttpPost("reject")]
        public Task<IActionResult> Reject([FromBody] EnrollmentRequestDecision req, CancellationToken ct) => Run(Actions.Edit, async () => { await _service.RejectAsync(User, req, ct); return Ok(new { Message = "Request rejected." }); });
    }
}
