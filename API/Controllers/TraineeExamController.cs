using Application.DTOs.Training;
using Application.Interfaces.Permissions;
using Application.Interfaces.Training;
using Domain.Helper;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace API.Controllers
{
    /// <summary>Trainee Self Service Portal Phase 5 - online exams and results of the signed-in trainee. The trainee id is resolved from the login; none is accepted from the client.</summary>
    [ApiController]
    [Route("api/trainee-portal/exams")]
    [Authorize]
    public class TraineeExamController : ControllerBase
    {
        private readonly ITraineePortalService _portal;
        private readonly ITraineeExamService _service;
        public TraineeExamController(ITraineePortalService portal, ITraineeExamService service) { _portal = portal; _service = service; }

        private async Task<IActionResult> Run(Func<string, string, string, Task<IActionResult>> f, CancellationToken ct)
        {
            var user = User.FindFirst("UserId")?.Value; var tenant = User.FindFirst("TenantId")?.Value;
            if (string.IsNullOrEmpty(user) || string.IsNullOrEmpty(tenant)) return Unauthorized();
            var traineeId = await _portal.ResolveTraineeIdAsync(user, tenant, ct);
            if (traineeId == null) return StatusCode(403, new { Message = "This login is not linked to an active trainee.", ErrorCode = "NOT_A_TRAINEE" });
            try { return await f(traineeId, tenant, user); }
            catch (InvalidOperationException ex) { return BadRequest(new { Message = ex.Message }); }
        }

        [HttpGet]
        public Task<IActionResult> Overview(CancellationToken ct) => Run(async (t, tn, u) => Ok(await _service.OverviewAsync(t, tn, ct)), ct);

        [HttpPost("{assessmentId}/start")]
        public Task<IActionResult> Start(string assessmentId, CancellationToken ct) => Run(async (t, tn, u) => Ok(await _service.StartAsync(t, tn, u, assessmentId, ct)), ct);

        [HttpPost("{assessmentId}/answer")]
        public Task<IActionResult> Answer(string assessmentId, [FromBody] ExamAnswerRequest req, CancellationToken ct) =>
            Run(async (t, tn, u) => { await _service.SaveAnswerAsync(t, tn, assessmentId, req, ct); return Ok(new { Saved = true }); }, ct);

        [HttpPost("{assessmentId}/submit")]
        public Task<IActionResult> Submit(string assessmentId, [FromBody] ExamSubmitRequest? req, CancellationToken ct) => Run(async (t, tn, u) => Ok(await _service.SubmitAsync(t, tn, u, assessmentId, req, ct)), ct);

        [HttpGet("{assessmentId}/result")]
        public Task<IActionResult> Result(string assessmentId, CancellationToken ct) => Run(async (t, tn, u) => Ok(await _service.ResultAsync(t, tn, assessmentId, ct)), ct);
    }

    /// <summary>HR / trainer: questions, exam settings and attempts. Gated by the Training Assessment feature (View / Create / Edit / Delete).</summary>
    [ApiController]
    [Route("api/training-exams")]
    [Authorize]
    public class TrainingExamsController : ControllerBase
    {
        private const string F = AppFeatureConstants.TRAINING_ASSESSMENT;
        private readonly ITrainingExamAdminService _service;
        private readonly IPermissionService _permissions;
        public TrainingExamsController(ITrainingExamAdminService service, IPermissionService permissions) { _service = service; _permissions = permissions; }

        private string? UserId => User.FindFirst("UserId")?.Value;

        private async Task<IActionResult> Run(string action, Func<Task<IActionResult>> f)
        {
            if (string.IsNullOrEmpty(User.FindFirst("TenantId")?.Value)) return Unauthorized();
            if (!await _permissions.HasPermissionAsync(UserId, F, action)) return StatusCode(403, new { Message = "You do not have permission to perform this action.", ErrorCode = "FORBIDDEN" });
            try { return await f(); }
            catch (InvalidOperationException ex) { return BadRequest(new { Message = ex.Message }); }
            catch (UnauthorizedAccessException ex) { return StatusCode(403, new { Message = ex.Message }); }
        }

        [HttpGet]
        public Task<IActionResult> List([FromQuery] string? search, CancellationToken ct) => Run(Actions.View, async () => Ok(await _service.AssessmentsAsync(User, search, ct)));

        [HttpGet("{assessmentId}")]
        public Task<IActionResult> Get(string assessmentId, CancellationToken ct) => Run(Actions.View, async () => Ok(await _service.GetAsync(User, assessmentId, ct)));

        [HttpPost("config")]
        public Task<IActionResult> Config([FromBody] ExamConfigDto dto, CancellationToken ct) => Run(Actions.Edit, async () => { await _service.SaveConfigAsync(User, dto, ct); return Ok(new { Message = "Exam settings saved." }); });

        [HttpPost("questions")]
        public Task<IActionResult> Question([FromBody] ExamQuestionDto dto, CancellationToken ct) =>
            Run(Actions.Edit, async () => Ok(new { Id = await _service.SaveQuestionAsync(User, dto, ct), Message = "Question saved." }));

        [HttpPost("questions/{id}/delete")]
        public Task<IActionResult> DeleteQuestion(string id, CancellationToken ct) => Run(Actions.Edit, async () => { await _service.DeleteQuestionAsync(User, id, ct); return Ok(new { Message = "Question deleted." }); });

        [HttpPost("attempts/{id}/reset")]
        public Task<IActionResult> Reset(string id, CancellationToken ct) => Run(Actions.Edit, async () => { await _service.ResetAttemptAsync(User, id, ct); return Ok(new { Message = "Attempt reset. The trainee can take the exam again." }); });
    }
}
