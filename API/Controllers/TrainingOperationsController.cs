using Application.DTOs.Training;
using Application.Interfaces.Permissions;
using Application.Interfaces.Training;
using Domain.Helper;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace API.Controllers
{
    /// <summary>
    /// Training operations: attendance, learning materials, assessments (with results) and feedback.
    /// Each area has its own feature, checked per action; tenant, user and branch scope always come from the JWT.
    /// </summary>
    [ApiController]
    [Route("api/training-operations")]
    [Authorize]
    public class TrainingOperationsController : ControllerBase
    {
        private const string Att = AppFeatureConstants.TRAINING_ATTENDANCE;
        private const string Mat = AppFeatureConstants.TRAINING_MATERIAL;
        private const string Asm = AppFeatureConstants.TRAINING_ASSESSMENT;
        private const string Fb = AppFeatureConstants.TRAINING_FEEDBACK;

        private readonly ITrainingOperationsService _s;
        private readonly IPermissionService _permissions;
        public TrainingOperationsController(ITrainingOperationsService s, IPermissionService permissions) { _s = s; _permissions = permissions; }

        private string? UserId => User.FindFirst("UserId")?.Value;
        private Task<bool> Can(string feature, string action) => _permissions.HasPermissionAsync(UserId, feature, action);
        private async Task<bool> CanAny(params (string F, string A)[] o) { foreach (var x in o) if (await Can(x.F, x.A)) return true; return false; }
        private IActionResult Forbidden() => StatusCode(403, new { Message = "You do not have permission to perform this action.", ErrorCode = "FORBIDDEN" });

        private async Task<IActionResult> Run(Func<Task<IActionResult>> f)
        {
            if (string.IsNullOrEmpty(User.FindFirst("TenantId")?.Value)) return Unauthorized();
            try { return await f(); }
            catch (InvalidOperationException ex) { return BadRequest(new { Message = ex.Message }); }
            catch (UnauthorizedAccessException ex) { return StatusCode(403, new { Message = ex.Message }); }
        }

        [HttpGet("lookups")]
        public Task<IActionResult> Lookups(CancellationToken ct) => Run(async () =>
            !await CanAny((Att, Actions.View), (Mat, Actions.View), (Mat, Actions.Create), (Asm, Actions.View), (Asm, Actions.Create), (Fb, Actions.View), (Fb, Actions.Create)) ? Forbidden() : Ok(await _s.GetLookupsAsync(User, ct)));

        // ---------------------------------------------------------------- attendance
        [HttpGet("attendance/batch/{batchId}")]
        public Task<IActionResult> AttendanceBatch(string batchId, CancellationToken ct) => Run(async () => !await Can(Att, Actions.View) ? Forbidden() : Ok(await _s.AttendanceBatchAsync(User, batchId, ct)));

        [HttpGet("attendance/session/{sessionId}")]
        public Task<IActionResult> AttendanceSheet(string sessionId, CancellationToken ct) => Run(async () => !await Can(Att, Actions.View) ? Forbidden() : Ok(await _s.AttendanceSheetAsync(User, sessionId, ct)));

        [HttpPost("attendance/session/{sessionId}")]
        public Task<IActionResult> SaveAttendance(string sessionId, [FromBody] AttendanceSaveRequest req, CancellationToken ct) => Run(async () =>
            !await Can(Att, Actions.Edit) ? Forbidden() : Ok(await _s.SaveAttendanceAsync(User, sessionId, req, ct)));

        // ---------------------------------------------------------------- materials
        [HttpGet("materials")]
        public Task<IActionResult> Materials([FromQuery] MaterialQuery q, CancellationToken ct) => Run(async () => !await Can(Mat, Actions.View) ? Forbidden() : Ok(await _s.MaterialsAsync(User, q, ct)));

        [HttpGet("materials/{id}")]
        public Task<IActionResult> GetMaterial(string id, CancellationToken ct) => Run(async () =>
        {
            if (!await CanAny((Mat, Actions.View), (Mat, Actions.Edit))) return Forbidden();
            var r = await _s.GetMaterialAsync(User, id, ct);
            return r == null ? NotFound(new { Message = "Material not found." }) : Ok(r);
        });

        [HttpPost("materials")]
        public Task<IActionResult> SaveMaterial([FromBody] MaterialDto dto, CancellationToken ct) => Run(async () =>
            !await Can(Mat, string.IsNullOrEmpty(dto?.Id) ? Actions.Create : Actions.Edit) ? Forbidden() : Ok(await _s.SaveMaterialAsync(User, dto!, ct)));

        [HttpPost("materials/{id}/delete")]
        public Task<IActionResult> DeleteMaterial(string id, CancellationToken ct) => Run(async () =>
            !await Can(Mat, Actions.Delete) ? Forbidden() : Ok(await _s.DeleteMaterialAsync(User, id, ct)));

        // ---------------------------------------------------------------- assessments
        [HttpGet("assessments")]
        public Task<IActionResult> Assessments([FromQuery] AssessmentQuery q, CancellationToken ct) => Run(async () => !await Can(Asm, Actions.View) ? Forbidden() : Ok(await _s.AssessmentsAsync(User, q, ct)));

        [HttpGet("assessments/export")]
        public Task<IActionResult> AssessmentsExport([FromQuery] AssessmentQuery q, CancellationToken ct) => Run(async () => !await Can(Asm, Actions.Export) ? Forbidden() : Ok(await _s.AssessmentsExportAsync(User, q, ct)));

        [HttpGet("assessments/{id}")]
        public Task<IActionResult> GetAssessment(string id, CancellationToken ct) => Run(async () =>
        {
            if (!await CanAny((Asm, Actions.View), (Asm, Actions.Edit))) return Forbidden();
            var r = await _s.GetAssessmentAsync(User, id, ct);
            return r == null ? NotFound(new { Message = "Assessment not found." }) : Ok(r);
        });

        [HttpPost("assessments")]
        public Task<IActionResult> SaveAssessment([FromBody] AssessmentDto dto, CancellationToken ct) => Run(async () =>
            !await Can(Asm, string.IsNullOrEmpty(dto?.Id) ? Actions.Create : Actions.Edit) ? Forbidden() : Ok(await _s.SaveAssessmentAsync(User, dto!, ct)));

        [HttpPost("assessments/{id}/delete")]
        public Task<IActionResult> DeleteAssessment(string id, CancellationToken ct) => Run(async () =>
            !await Can(Asm, Actions.Delete) ? Forbidden() : Ok(await _s.DeleteAssessmentAsync(User, id, ct)));

        [HttpPost("assessments/{id}/results")]
        public Task<IActionResult> SaveResults(string id, [FromBody] AssessmentResultsRequest req, CancellationToken ct) => Run(async () =>
            !await Can(Asm, Actions.Edit) ? Forbidden() : Ok(await _s.SaveResultsAsync(User, id, req, ct)));

        [HttpPost("assessments/{id}/status")]
        public Task<IActionResult> AssessmentStatus(string id, [FromBody] AssessmentStatusRequest req, CancellationToken ct) => Run(async () =>
            !await Can(Asm, Actions.Edit) ? Forbidden() : Ok(await _s.ChangeAssessmentStatusAsync(User, id, req, ct)));

        [HttpGet("assessments/{id}/history")]
        public Task<IActionResult> AssessmentHistory(string id, CancellationToken ct) => Run(async () => !await Can(Asm, Actions.View) ? Forbidden() : Ok(await _s.HistoryAsync(User, "Assessment", id, ct)));

        // ---------------------------------------------------------------- feedback
        [HttpGet("feedback")]
        public Task<IActionResult> Feedback([FromQuery] FeedbackQuery q, CancellationToken ct) => Run(async () => !await Can(Fb, Actions.View) ? Forbidden() : Ok(await _s.FeedbackAsync(User, q, ct)));

        [HttpGet("feedback/export")]
        public Task<IActionResult> FeedbackExport([FromQuery] FeedbackQuery q, CancellationToken ct) => Run(async () => !await Can(Fb, Actions.Export) ? Forbidden() : Ok(await _s.FeedbackExportAsync(User, q, ct)));

        [HttpGet("feedback/trainees/{batchId}")]
        public Task<IActionResult> FeedbackTrainees(string batchId, CancellationToken ct) => Run(async () => !await Can(Fb, Actions.Create) ? Forbidden() : Ok(await _s.FeedbackTraineesAsync(User, batchId, ct)));

        [HttpGet("feedback/{id}")]
        public Task<IActionResult> GetFeedback(string id, CancellationToken ct) => Run(async () =>
        {
            if (!await CanAny((Fb, Actions.View), (Fb, Actions.Edit))) return Forbidden();
            var r = await _s.GetFeedbackAsync(User, id, ct);
            return r == null ? NotFound(new { Message = "Feedback not found." }) : Ok(r);
        });

        [HttpPost("feedback")]
        public Task<IActionResult> SaveFeedback([FromBody] FeedbackDto dto, CancellationToken ct) => Run(async () =>
            !await Can(Fb, string.IsNullOrEmpty(dto?.Id) ? Actions.Create : Actions.Edit) ? Forbidden() : Ok(await _s.SaveFeedbackAsync(User, dto!, ct)));

        [HttpPost("feedback/{id}/delete")]
        public Task<IActionResult> DeleteFeedback(string id, CancellationToken ct) => Run(async () =>
            !await Can(Fb, Actions.Delete) ? Forbidden() : Ok(await _s.DeleteFeedbackAsync(User, id, ct)));
    }
}
