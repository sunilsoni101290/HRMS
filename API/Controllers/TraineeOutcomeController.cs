using Application.DTOs.Training;
using Application.Interfaces.Training;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace API.Controllers
{
    /// <summary>Trainee Self Service Portal Phase 6 - feedback, completion progress and certificates of the signed-in trainee. The trainee id is resolved from the login; none is accepted from the client.</summary>
    [ApiController]
    [Route("api/trainee-portal")]
    [Authorize]
    public class TraineeOutcomeController : ControllerBase
    {
        private readonly ITraineePortalService _portal;
        private readonly ITraineeOutcomeService _service;
        public TraineeOutcomeController(ITraineePortalService portal, ITraineeOutcomeService service) { _portal = portal; _service = service; }

        private async Task<IActionResult> Run(Func<string, string, string, Task<IActionResult>> f, CancellationToken ct)
        {
            var user = User.FindFirst("UserId")?.Value; var tenant = User.FindFirst("TenantId")?.Value;
            if (string.IsNullOrEmpty(user) || string.IsNullOrEmpty(tenant)) return Unauthorized();
            var traineeId = await _portal.ResolveTraineeIdAsync(user, tenant, ct);
            if (traineeId == null) return StatusCode(403, new { Message = "This login is not linked to an active trainee.", ErrorCode = "NOT_A_TRAINEE" });
            try { return await f(traineeId, tenant, user); }
            catch (InvalidOperationException ex) { return BadRequest(new { Message = ex.Message }); }
        }

        [HttpGet("feedback")]
        public Task<IActionResult> Feedback(CancellationToken ct) => Run(async (t, tn, u) => Ok(await _service.FeedbackAsync(t, tn, ct)), ct);

        [HttpPost("feedback")]
        public Task<IActionResult> SaveFeedback([FromBody] TraineeFeedbackSave req, CancellationToken ct) =>
            Run(async (t, tn, u) => { await _service.SaveFeedbackAsync(t, tn, u, req, ct); return Ok(new { Message = "Thank you. Your feedback has been saved." }); }, ct);

        [HttpGet("certification")]
        public Task<IActionResult> Certification(CancellationToken ct) => Run(async (t, tn, u) => Ok(await _service.CertificationAsync(t, tn, ct)), ct);

        [HttpGet("certificates/{id}")]
        public Task<IActionResult> Certificate(string id, CancellationToken ct) => Run(async (t, tn, u) => Ok(await _service.CertificateAsync(t, tn, id, ct)), ct);
    }
}
