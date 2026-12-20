using Application.DTOs.Training;
using Application.Interfaces.Permissions;
using Application.Interfaces.Training;
using Domain.Helper;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace API.Controllers
{
    /// <summary>
    /// Training programs, batches (enrolment) and session schedule. Each area has its own feature, checked here per action;
    /// tenant, user and branch scope always come from the JWT.
    /// </summary>
    [ApiController]
    [Route("api/training-planning")]
    [Authorize]
    public class TrainingPlanningController : ControllerBase
    {
        private const string Prog = AppFeatureConstants.TRAINING_PROGRAM;
        private const string Batch = AppFeatureConstants.TRAINING_BATCH;
        private const string Sched = AppFeatureConstants.TRAINING_SCHEDULE;

        private readonly ITrainingPlanningService _s;
        private readonly IPermissionService _permissions;
        public TrainingPlanningController(ITrainingPlanningService s, IPermissionService permissions) { _s = s; _permissions = permissions; }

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
            !await CanAny((Prog, Actions.View), (Batch, Actions.View), (Sched, Actions.View), (Batch, Actions.Create), (Sched, Actions.Create)) ? Forbidden() : Ok(await _s.GetLookupsAsync(User, ct)));

        // ---------------------------------------------------------------- programs
        [HttpGet("programs")]
        public Task<IActionResult> Programs([FromQuery] ProgramQuery q, CancellationToken ct) => Run(async () => !await Can(Prog, Actions.View) ? Forbidden() : Ok(await _s.ProgramsAsync(User, q, ct)));

        [HttpGet("programs/export")]
        public Task<IActionResult> ProgramsExport([FromQuery] ProgramQuery q, CancellationToken ct) => Run(async () => !await Can(Prog, Actions.Export) ? Forbidden() : Ok(await _s.ProgramsExportAsync(User, q, ct)));

        [HttpGet("programs/{id}")]
        public Task<IActionResult> Program(string id, CancellationToken ct) => Run(async () =>
        {
            if (!await CanAny((Prog, Actions.View), (Prog, Actions.Edit))) return Forbidden();
            var r = await _s.GetProgramAsync(User, id, ct);
            return r == null ? NotFound(new { Message = "Program not found." }) : Ok(r);
        });

        [HttpPost("programs")]
        public Task<IActionResult> SaveProgram([FromBody] ProgramDto dto, CancellationToken ct) => Run(async () =>
            !await Can(Prog, string.IsNullOrEmpty(dto?.Id) ? Actions.Create : Actions.Edit) ? Forbidden() : Ok(await _s.SaveProgramAsync(User, dto!, ct)));

        [HttpPost("programs/{id}/delete")]
        public Task<IActionResult> DeleteProgram(string id, CancellationToken ct) => Run(async () =>
        { if (!await Can(Prog, Actions.Delete)) return Forbidden(); await _s.DeleteProgramAsync(User, id, ct); return Ok(new { Message = "Program deleted." }); });

        [HttpGet("programs/{id}/history")]
        public Task<IActionResult> ProgramHistory(string id, CancellationToken ct) => Run(async () => !await Can(Prog, Actions.View) ? Forbidden() : Ok(await _s.HistoryAsync(User, "Program", id, ct)));

        // ---------------------------------------------------------------- batches
        [HttpGet("batches")]
        public Task<IActionResult> Batches([FromQuery] BatchQuery q, CancellationToken ct) => Run(async () => !await Can(Batch, Actions.View) ? Forbidden() : Ok(await _s.BatchesAsync(User, q, ct)));

        [HttpGet("batches/export")]
        public Task<IActionResult> BatchesExport([FromQuery] BatchQuery q, CancellationToken ct) => Run(async () => !await Can(Batch, Actions.Export) ? Forbidden() : Ok(await _s.BatchesExportAsync(User, q, ct)));

        [HttpGet("batches/{id}")]
        public Task<IActionResult> GetBatch(string id, CancellationToken ct) => Run(async () =>
        {
            if (!await CanAny((Batch, Actions.View), (Batch, Actions.Edit))) return Forbidden();
            var r = await _s.GetBatchAsync(User, id, ct);
            return r == null ? NotFound(new { Message = "Batch not found." }) : Ok(r);
        });

        [HttpPost("batches")]
        public Task<IActionResult> SaveBatch([FromBody] BatchDto dto, CancellationToken ct) => Run(async () =>
            !await Can(Batch, string.IsNullOrEmpty(dto?.Id) ? Actions.Create : Actions.Edit) ? Forbidden() : Ok(await _s.SaveBatchAsync(User, dto!, ct)));

        [HttpPost("batches/{id}/delete")]
        public Task<IActionResult> DeleteBatch(string id, CancellationToken ct) => Run(async () =>
        { if (!await Can(Batch, Actions.Delete)) return Forbidden(); await _s.DeleteBatchAsync(User, id, ct); return Ok(new { Message = "Batch deleted." }); });

        [HttpPost("batches/{id}/status")]
        public Task<IActionResult> BatchStatus(string id, [FromBody] BatchStatusRequest req, CancellationToken ct) => Run(async () =>
        { if (!await Can(Batch, Actions.Edit)) return Forbidden(); await _s.ChangeBatchStatusAsync(User, id, req, ct); return Ok(new { Message = "Batch status updated." }); });

        [HttpPost("batches/{id}/enroll")]
        public Task<IActionResult> Enroll(string id, [FromBody] BatchEnrollRequest req, CancellationToken ct) => Run(async () =>
            !await Can(Batch, Actions.Edit) ? Forbidden() : Ok(await _s.EnrollAsync(User, id, req, ct)));

        [HttpPost("batches/{id}/trainees/{traineeId}/remove")]
        public Task<IActionResult> RemoveTrainee(string id, string traineeId, [FromBody] BatchRemoveTraineeRequest req, CancellationToken ct) => Run(async () =>
        { if (!await Can(Batch, Actions.Edit)) return Forbidden(); await _s.RemoveTraineeAsync(User, id, traineeId, req ?? new(), ct); return Ok(new { Message = "Trainee removed from the batch." }); });

        [HttpGet("batches/{id}/eligible-trainees")]
        public Task<IActionResult> Eligible(string id, [FromQuery] string? search, [FromQuery] int page = 1, CancellationToken ct = default) => Run(async () =>
            !await Can(Batch, Actions.Edit) ? Forbidden() : Ok(await _s.EligibleTraineesAsync(User, id, search, page, ct)));

        [HttpGet("batches/{id}/history")]
        public Task<IActionResult> BatchHistory(string id, CancellationToken ct) => Run(async () => !await Can(Batch, Actions.View) ? Forbidden() : Ok(await _s.HistoryAsync(User, "Batch", id, ct)));

        // ---------------------------------------------------------------- sessions
        [HttpGet("sessions")]
        public Task<IActionResult> Sessions([FromQuery] SessionQuery q, CancellationToken ct) => Run(async () => !await Can(Sched, Actions.View) ? Forbidden() : Ok(await _s.SessionsAsync(User, q, ct)));

        [HttpGet("sessions/export")]
        public Task<IActionResult> SessionsExport([FromQuery] SessionQuery q, CancellationToken ct) => Run(async () => !await Can(Sched, Actions.Export) ? Forbidden() : Ok(await _s.SessionsExportAsync(User, q, ct)));

        [HttpGet("sessions/{id}")]
        public Task<IActionResult> GetSession(string id, CancellationToken ct) => Run(async () =>
        {
            if (!await CanAny((Sched, Actions.View), (Sched, Actions.Edit))) return Forbidden();
            var r = await _s.GetSessionAsync(User, id, ct);
            return r == null ? NotFound(new { Message = "Session not found." }) : Ok(r);
        });

        [HttpPost("sessions")]
        public Task<IActionResult> SaveSession([FromBody] SessionDto dto, CancellationToken ct) => Run(async () =>
            !await Can(Sched, string.IsNullOrEmpty(dto?.Id) ? Actions.Create : Actions.Edit) ? Forbidden() : Ok(await _s.SaveSessionAsync(User, dto!, ct)));

        [HttpPost("sessions/{id}/delete")]
        public Task<IActionResult> DeleteSession(string id, CancellationToken ct) => Run(async () =>
        { if (!await Can(Sched, Actions.Delete)) return Forbidden(); await _s.DeleteSessionAsync(User, id, ct); return Ok(new { Message = "Session deleted." }); });

        [HttpPost("sessions/{id}/status")]
        public Task<IActionResult> SessionStatus(string id, [FromBody] SessionStatusRequest req, CancellationToken ct) => Run(async () =>
        { if (!await Can(Sched, Actions.Edit)) return Forbidden(); await _s.ChangeSessionStatusAsync(User, id, req, ct); return Ok(new { Message = "Session status updated." }); });

        [HttpGet("sessions/{id}/history")]
        public Task<IActionResult> SessionHistory(string id, CancellationToken ct) => Run(async () => !await Can(Sched, Actions.View) ? Forbidden() : Ok(await _s.HistoryAsync(User, "Session", id, ct)));
    }
}
