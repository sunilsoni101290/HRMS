using Application.DTOs.Training;
using Application.Interfaces.Permissions;
using Application.Interfaces.Training;
using Domain.Helper;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace API.Controllers
{
    /// <summary>Training dashboard + reports. Stipend / cost data is returned only to callers who hold the stipend permission.</summary>
    [ApiController]
    [Route("api/training-reports")]
    [Authorize]
    public class TrainingReportsController : ControllerBase
    {
        private const string Dash = AppFeatureConstants.TRAINING_DASHBOARD;
        private const string Rep = AppFeatureConstants.TRAINING_REPORTS;
        private const string Run = AppFeatureConstants.TRAINING_STIPEND_RUN;

        private readonly ITrainingReportService _s;
        private readonly IPermissionService _permissions;
        public TrainingReportsController(ITrainingReportService s, IPermissionService permissions) { _s = s; _permissions = permissions; }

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

        [HttpGet("dashboard")]
        public Task<IActionResult> Dashboard(CancellationToken ct) => Exec(async () =>
            !await Can(Dash, Actions.View) ? Forbidden() : Ok(await _s.DashboardAsync(User, await Can(Run, Actions.View), ct)));

        [HttpGet("lookups")]
        public Task<IActionResult> Lookups(CancellationToken ct) => Exec(async () =>
            !await Can(Rep, Actions.View) ? Forbidden() : Ok(await _s.LookupsAsync(User, await Can(Run, Actions.View), ct)));

        [HttpGet("run")]
        public Task<IActionResult> RunReport([FromQuery] ReportQuery q, CancellationToken ct) => Exec(async () =>
            !await Can(Rep, Actions.View) ? Forbidden() : Ok(await _s.RunAsync(User, q, await Can(Run, Actions.View), ct)));
    }
}
