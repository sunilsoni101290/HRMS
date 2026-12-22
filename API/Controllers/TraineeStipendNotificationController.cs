using Application.Interfaces.Training;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace API.Controllers
{
    /// <summary>Trainee Self Service Portal Phase 7 - own stipend and notifications. The trainee id is resolved from the login; none is accepted from the client.</summary>
    [ApiController]
    [Route("api/trainee-portal")]
    [Authorize]
    public class TraineeStipendNotificationController : ControllerBase
    {
        private readonly ITraineePortalService _portal;
        private readonly ITraineeStipendService _stipend;
        private readonly ITraineeNotificationService _notes;
        public TraineeStipendNotificationController(ITraineePortalService portal, ITraineeStipendService stipend, ITraineeNotificationService notes) { _portal = portal; _stipend = stipend; _notes = notes; }

        private async Task<IActionResult> Run(Func<string, string, Task<IActionResult>> f, CancellationToken ct)
        {
            var user = User.FindFirst("UserId")?.Value; var tenant = User.FindFirst("TenantId")?.Value;
            if (string.IsNullOrEmpty(user) || string.IsNullOrEmpty(tenant)) return Unauthorized();
            var traineeId = await _portal.ResolveTraineeIdAsync(user, tenant, ct);
            if (traineeId == null) return StatusCode(403, new { Message = "This login is not linked to an active trainee.", ErrorCode = "NOT_A_TRAINEE" });
            try { return await f(traineeId, tenant); }
            catch (InvalidOperationException ex) { return BadRequest(new { Message = ex.Message }); }
        }

        [HttpGet("stipend")]
        public Task<IActionResult> Stipend(CancellationToken ct) => Run(async (t, tn) => Ok(await _stipend.StipendAsync(t, tn, ct)), ct);

        [HttpGet("stipend/payslip/{lineId}")]
        public Task<IActionResult> Payslip(string lineId, CancellationToken ct) => Run(async (t, tn) => Ok(await _stipend.PayslipAsync(t, tn, lineId, ct)), ct);

        [HttpGet("notifications")]
        public Task<IActionResult> Notifications([FromQuery] bool unreadOnly, CancellationToken ct) => Run(async (t, tn) => Ok(await _notes.ListAsync(t, tn, unreadOnly, ct)), ct);

        [HttpGet("notifications/count")]
        public Task<IActionResult> Count(CancellationToken ct) => Run(async (t, tn) => Ok(new { Unread = await _notes.UnreadCountAsync(t, tn, ct) }), ct);

        [HttpPost("notifications/{id}/read")]
        public Task<IActionResult> Read(string id, CancellationToken ct) => Run(async (t, tn) => { await _notes.MarkReadAsync(t, tn, id, ct); return Ok(new { Done = true }); }, ct);

        [HttpPost("notifications/read-all")]
        public Task<IActionResult> ReadAll(CancellationToken ct) => Run(async (t, tn) => { await _notes.MarkAllReadAsync(t, tn, ct); return Ok(new { Done = true }); }, ct);
    }
}
