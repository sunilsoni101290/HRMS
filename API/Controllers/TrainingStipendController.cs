using Application.DTOs.Training;
using Application.Interfaces.Permissions;
using Application.Interfaces.Training;
using Domain.Helper;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace API.Controllers
{
    /// <summary>Trainee stipend: assignments (approved structure per trainee) and monthly runs. Stipend data is restricted per feature.</summary>
    [ApiController]
    [Route("api/training-stipend")]
    [Authorize]
    public class TrainingStipendController : ControllerBase
    {
        private const string Asg = AppFeatureConstants.TRAINING_STIPEND_ASSIGNMENT;
        private const string Run = AppFeatureConstants.TRAINING_STIPEND_RUN;

        private readonly ITrainingStipendService _s;
        private readonly IPermissionService _permissions;
        public TrainingStipendController(ITrainingStipendService s, IPermissionService permissions) { _s = s; _permissions = permissions; }

        private string? UserId => User.FindFirst("UserId")?.Value;
        private Task<bool> Can(string feature, string action) => _permissions.HasPermissionAsync(UserId, feature, action);
        private IActionResult Forbidden() => StatusCode(403, new { Message = "You do not have permission to perform this action.", ErrorCode = "FORBIDDEN" });

        private async Task<IActionResult> Exec(Func<Task<IActionResult>> f)
        {
            if (string.IsNullOrEmpty(User.FindFirst("TenantId")?.Value)) return Unauthorized();
            try { return await f(); }
            catch (InvalidOperationException ex) { return BadRequest(new { Message = ex.Message }); }
            catch (UnauthorizedAccessException ex) { return StatusCode(403, new { Message = ex.Message }); }
        }

        [HttpGet("lookups")]
        public Task<IActionResult> Lookups(CancellationToken ct) => Exec(async () =>
            !(await Can(Asg, Actions.View) || await Can(Asg, Actions.Create) || await Can(Run, Actions.View)) ? Forbidden() : Ok(await _s.GetLookupsAsync(User, ct)));

        // ---------------------------------------------------------------- assignments
        [HttpGet("assignments")]
        public Task<IActionResult> Assignments([FromQuery] StipendAssignmentQuery q, CancellationToken ct) => Exec(async () => !await Can(Asg, Actions.View) ? Forbidden() : Ok(await _s.AssignmentsAsync(User, q, ct)));

        [HttpGet("assignments/export")]
        public Task<IActionResult> AssignmentsExport([FromQuery] StipendAssignmentQuery q, CancellationToken ct) => Exec(async () => !await Can(Asg, Actions.Export) ? Forbidden() : Ok(await _s.AssignmentsExportAsync(User, q, ct)));

        [HttpGet("assignments/{id}")]
        public Task<IActionResult> GetAssignment(string id, CancellationToken ct) => Exec(async () =>
        {
            if (!(await Can(Asg, Actions.View) || await Can(Asg, Actions.Edit))) return Forbidden();
            var r = await _s.GetAssignmentAsync(User, id, ct);
            return r == null ? NotFound(new { Message = "Assignment not found." }) : Ok(r);
        });

        [HttpPost("assignments")]
        public Task<IActionResult> SaveAssignment([FromBody] StipendAssignmentDto dto, CancellationToken ct) => Exec(async () =>
            !await Can(Asg, string.IsNullOrEmpty(dto?.Id) ? Actions.Create : Actions.Edit) ? Forbidden() : Ok(await _s.SaveAssignmentAsync(User, dto!, ct)));

        [HttpPost("assignments/{id}/end")]
        public Task<IActionResult> EndAssignment(string id, [FromBody] StipendAssignmentEndRequest req, CancellationToken ct) => Exec(async () =>
            !await Can(Asg, Actions.Edit) ? Forbidden() : Ok(await _s.EndAssignmentAsync(User, id, req, ct)));

        [HttpPost("assignments/{id}/cancel")]
        public Task<IActionResult> CancelAssignment(string id, [FromBody] StipendReasonRequest req, CancellationToken ct) => Exec(async () =>
            !await Can(Asg, Actions.Delete) ? Forbidden() : Ok(await _s.CancelAssignmentAsync(User, id, req, ct)));

        [HttpGet("assignments/{id}/history")]
        public Task<IActionResult> AssignmentHistory(string id, CancellationToken ct) => Exec(async () => !await Can(Asg, Actions.View) ? Forbidden() : Ok(await _s.HistoryAsync(User, "StipendAssignment", id, ct)));

        // ---------------------------------------------------------------- runs
        [HttpGet("runs")]
        public Task<IActionResult> Runs([FromQuery] StipendRunQuery q, CancellationToken ct) => Exec(async () => !await Can(Run, Actions.View) ? Forbidden() : Ok(await _s.RunsAsync(User, q, ct)));

        [HttpGet("runs/{id}")]
        public Task<IActionResult> GetRun(string id, CancellationToken ct) => Exec(async () =>
        {
            if (!await Can(Run, Actions.View)) return Forbidden();
            var r = await _s.GetRunAsync(User, id, ct);
            return r == null ? NotFound(new { Message = "Stipend run not found." }) : Ok(r);
        });

        [HttpPost("runs")]
        public Task<IActionResult> CreateRun([FromBody] StipendRunCreateRequest req, CancellationToken ct) => Exec(async () => !await Can(Run, Actions.Create) ? Forbidden() : Ok(await _s.CreateRunAsync(User, req, ct)));

        [HttpPost("runs/{id}/recalculate")]
        public Task<IActionResult> Recalculate(string id, CancellationToken ct) => Exec(async () => !await Can(Run, Actions.Edit) ? Forbidden() : Ok(await _s.RecalculateRunAsync(User, id, ct)));

        [HttpPost("runs/lines/{lineId}")]
        public Task<IActionResult> UpdateLine(string lineId, [FromBody] StipendLineUpdateRequest req, CancellationToken ct) => Exec(async () => !await Can(Run, Actions.Edit) ? Forbidden() : Ok(await _s.UpdateLineAsync(User, lineId, req, ct)));

        [HttpPost("runs/{id}/approve")]
        public Task<IActionResult> Approve(string id, [FromBody] StipendRunActionRequest req, CancellationToken ct) => Exec(async () => !await Can(Run, Actions.Approve) ? Forbidden() : Ok(await _s.ApproveRunAsync(User, id, req, ct)));

        [HttpPost("runs/{id}/pay")]
        public Task<IActionResult> Pay(string id, [FromBody] StipendRunActionRequest req, CancellationToken ct) => Exec(async () => !await Can(Run, Actions.Approve) ? Forbidden() : Ok(await _s.PayRunAsync(User, id, req, ct)));

        [HttpPost("runs/{id}/cancel")]
        public Task<IActionResult> CancelRun(string id, [FromBody] StipendRunActionRequest req, CancellationToken ct) => Exec(async () => !await Can(Run, Actions.Edit) ? Forbidden() : Ok(await _s.CancelRunAsync(User, id, req, ct)));

        [HttpGet("runs/{id}/history")]
        public Task<IActionResult> RunHistory(string id, CancellationToken ct) => Exec(async () => !await Can(Run, Actions.View) ? Forbidden() : Ok(await _s.HistoryAsync(User, "StipendRun", id, ct)));
    }
}
