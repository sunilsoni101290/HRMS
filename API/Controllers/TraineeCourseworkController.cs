using Application.DTOs.Training;
using Application.Interfaces.Permissions;
using Application.Interfaces.Training;
using Domain.Helper;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace API.Controllers
{
    /// <summary>Trainee Self Service Portal Phase 4 - learning materials and assignments of the signed-in trainee. The trainee id is resolved from the login; none is accepted from the client.</summary>
    [ApiController]
    [Route("api/trainee-portal")]
    [Authorize]
    public class TraineeCourseworkController : ControllerBase
    {
        private readonly ITraineePortalService _portal;
        private readonly ITraineeCourseworkService _service;
        public TraineeCourseworkController(ITraineePortalService portal, ITraineeCourseworkService service) { _portal = portal; _service = service; }

        private async Task<IActionResult> Run(Func<string, string, string, Task<IActionResult>> f, CancellationToken ct)
        {
            var user = User.FindFirst("UserId")?.Value; var tenant = User.FindFirst("TenantId")?.Value;
            if (string.IsNullOrEmpty(user) || string.IsNullOrEmpty(tenant)) return Unauthorized();
            var traineeId = await _portal.ResolveTraineeIdAsync(user, tenant, ct);
            if (traineeId == null) return StatusCode(403, new { Message = "This login is not linked to an active trainee.", ErrorCode = "NOT_A_TRAINEE" });
            try { return await f(traineeId, tenant, user); }
            catch (InvalidOperationException ex) { return BadRequest(new { Message = ex.Message }); }
        }

        [HttpGet("materials")]
        public Task<IActionResult> Materials([FromQuery] string? batchId, [FromQuery] string? search, [FromQuery] string? type, CancellationToken ct) =>
            Run(async (t, tn, u) => Ok(await _service.MaterialsAsync(t, tn, batchId, search, type, ct)), ct);

        [HttpGet("materials/{id}/file")]
        public Task<IActionResult> MaterialFile(string id, CancellationToken ct) => Run(async (t, tn, u) => Ok(await _service.MaterialFileAsync(t, tn, id, ct)), ct);

        [HttpGet("assignments")]
        public Task<IActionResult> Assignments(CancellationToken ct) => Run(async (t, tn, u) => Ok(await _service.AssignmentsAsync(t, tn, ct)), ct);

        [HttpGet("assignments/{id}")]
        public Task<IActionResult> Assignment(string id, CancellationToken ct) => Run(async (t, tn, u) => Ok(await _service.AssignmentAsync(t, tn, id, ct)), ct);

        [HttpGet("assignments/{id}/file")]
        public Task<IActionResult> AssignmentFile(string id, [FromQuery] bool mine, CancellationToken ct) => Run(async (t, tn, u) => Ok(await _service.AssignmentFileAsync(t, tn, id, mine, ct)), ct);

        [HttpPost("assignments/{id}/submit")]
        public Task<IActionResult> Submit(string id, [FromBody] AssignmentSubmitPayload req, CancellationToken ct) => Run(async (t, tn, u) => Ok(await _service.SubmitAsync(t, tn, u, id, req, ct)), ct);
    }

    /// <summary>HR / trainer: manage assignments and grade submissions. Gated by the Training Assessment feature (View / Create / Edit / Delete).</summary>
    [ApiController]
    [Route("api/training-assignments")]
    [Authorize]
    public class TrainingAssignmentsController : ControllerBase
    {
        private const string F = AppFeatureConstants.TRAINING_ASSESSMENT;
        private readonly ITrainingAssignmentAdminService _service;
        private readonly IPermissionService _permissions;
        public TrainingAssignmentsController(ITrainingAssignmentAdminService service, IPermissionService permissions) { _service = service; _permissions = permissions; }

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

        [HttpGet("batches")]
        public Task<IActionResult> Batches(CancellationToken ct) => Run(Actions.View, async () => Ok(await _service.BatchOptionsAsync(User, ct)));

        [HttpGet]
        public Task<IActionResult> List([FromQuery] AssignmentQuery q, CancellationToken ct) => Run(Actions.View, async () => Ok(await _service.ListAsync(User, q, ct)));

        [HttpGet("{id}")]
        public Task<IActionResult> Get(string id, CancellationToken ct) => Run(Actions.View, async () => { var r = await _service.GetAsync(User, id, ct); return r == null ? NotFound(new { Message = "Assignment not found." }) : Ok(r); });

        [HttpPost]
        public Task<IActionResult> Save([FromBody] AssignmentDto dto, CancellationToken ct) =>
            Run(string.IsNullOrEmpty(dto?.Id) ? Actions.Create : Actions.Edit, async () => Ok(new { Id = await _service.SaveAsync(User, dto!, ct), Message = "Assignment saved." }));

        [HttpPost("{id}/delete")]
        public Task<IActionResult> Delete(string id, CancellationToken ct) => Run(Actions.Delete, async () => { await _service.DeleteAsync(User, id, ct); return Ok(new { Message = "Assignment deleted." }); });

        [HttpGet("{id}/submissions")]
        public Task<IActionResult> Submissions(string id, CancellationToken ct) => Run(Actions.View, async () => Ok(await _service.SubmissionsAsync(User, id, ct)));

        [HttpPost("grade")]
        public Task<IActionResult> Grade([FromBody] AssignmentReviewRequest req, CancellationToken ct) => Run(Actions.Edit, async () => { await _service.GradeAsync(User, req, ct); return Ok(new { Message = "Submission graded." }); });

        [HttpPost("return")]
        public Task<IActionResult> Return([FromBody] AssignmentReviewRequest req, CancellationToken ct) => Run(Actions.Edit, async () => { await _service.ReturnAsync(User, req, ct); return Ok(new { Message = "Returned to the trainee for re-submission." }); });

        [HttpGet("submissions/{submissionId}/file")]
        public Task<IActionResult> SubmissionFile(string submissionId, CancellationToken ct) => Run(Actions.View, async () => Ok(await _service.SubmissionFileAsync(User, submissionId, ct)));
    }
}
