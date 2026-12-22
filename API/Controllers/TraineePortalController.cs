using Application.DTOs.Training;
using Application.Interfaces.Permissions;
using Application.Interfaces.Training;
using Domain.Helper;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace API.Controllers
{
    /// <summary>
    /// Trainee Self Service Portal - the signed-in trainee's own data. There is deliberately NO trainee-id parameter anywhere in
    /// this controller: the trainee is resolved on the server from the JWT user through TraineeUserMappings, so one trainee can
    /// never read another trainee's records, and a login that is not an active trainee login gets 403.
    /// </summary>
    [ApiController]
    [Route("api/trainee-portal")]
    [Authorize]
    public class TraineePortalController : ControllerBase
    {
        private readonly ITraineePortalService _service;
        public TraineePortalController(ITraineePortalService service) { _service = service; }

        private string? UserId => User.FindFirst("UserId")?.Value;
        private string? Tenant => User.FindFirst("TenantId")?.Value;

        private async Task<IActionResult> Run(Func<string, string, Task<IActionResult>> f, CancellationToken ct)
        {
            if (string.IsNullOrEmpty(UserId) || string.IsNullOrEmpty(Tenant)) return Unauthorized();
            if (await _service.ResolveTraineeIdAsync(UserId, Tenant, ct) == null)
                return StatusCode(403, new { Message = "This login is not linked to an active trainee.", ErrorCode = "NOT_A_TRAINEE" });
            try { return await f(UserId, Tenant); }
            catch (InvalidOperationException ex) { return BadRequest(new { Message = ex.Message }); }
        }

        /// <summary>True when the signed-in user is an active trainee login (used by the portal to decide the landing page).</summary>
        [HttpGet("is-trainee")]
        public async Task<IActionResult> IsTrainee(CancellationToken ct)
        {
            if (string.IsNullOrEmpty(UserId) || string.IsNullOrEmpty(Tenant)) return Unauthorized();
            return Ok(new { IsTrainee = await _service.ResolveTraineeIdAsync(UserId, Tenant, ct) != null });
        }

        [HttpGet("dashboard")]
        public Task<IActionResult> Dashboard(CancellationToken ct) => Run(async (u, t) => Ok(await _service.DashboardAsync(u, t, ct)), ct);
    }

    /// <summary>HR / Training Manager: create, activate, deactivate and reset the portal login of a trainee. Gated by the Trainee List feature.</summary>
    [ApiController]
    [Route("api/trainee-access")]
    [Authorize]
    public class TraineeAccessController : ControllerBase
    {
        private const string F = AppFeatureConstants.TRAINEE_LIST;
        private readonly ITraineeAccessService _service;
        private readonly IPermissionService _permissions;
        public TraineeAccessController(ITraineeAccessService service, IPermissionService permissions) { _service = service; _permissions = permissions; }

        private string? UserId => User.FindFirst("UserId")?.Value;
        private Task<bool> Can(string action) => _permissions.HasPermissionAsync(UserId, F, action);
        private IActionResult Forbidden() => StatusCode(403, new { Message = "You do not have permission to perform this action.", ErrorCode = "FORBIDDEN" });

        private async Task<IActionResult> Run(string action, Func<Task<IActionResult>> f)
        {
            if (string.IsNullOrEmpty(User.FindFirst("TenantId")?.Value)) return Unauthorized();
            if (!await Can(action)) return Forbidden();
            try { return await f(); }
            catch (InvalidOperationException ex) { return BadRequest(new { Message = ex.Message }); }
            catch (UnauthorizedAccessException ex) { return StatusCode(403, new { Message = ex.Message }); }
        }

        [HttpGet]
        public Task<IActionResult> List([FromQuery] TraineeAccessQuery q, CancellationToken ct) => Run(Actions.View, async () => Ok(await _service.ListAsync(User, q, ct)));

        [HttpPost("create")]
        public Task<IActionResult> Create([FromBody] TraineeLoginCreateRequest req, CancellationToken ct) => Run(Actions.Edit, async () => { await _service.CreateLoginAsync(User, req, ct); return Ok(new { Message = "Trainee login created." }); });

        [HttpPost("reset-password")]
        public Task<IActionResult> Reset([FromBody] TraineeLoginPasswordRequest req, CancellationToken ct) => Run(Actions.Edit, async () => { await _service.ResetPasswordAsync(User, req, ct); return Ok(new { Message = "Password reset." }); });

        [HttpPost("deactivate")]
        public Task<IActionResult> Deactivate([FromBody] TraineeLoginDeactivateRequest req, CancellationToken ct) => Run(Actions.Edit, async () => { await _service.SetActiveAsync(User, req?.TraineeId ?? "", false, req?.Reason, ct); return Ok(new { Message = "Login deactivated." }); });

        [HttpPost("activate")]
        public Task<IActionResult> Activate([FromBody] TraineeLoginDeactivateRequest req, CancellationToken ct) => Run(Actions.Edit, async () => { await _service.SetActiveAsync(User, req?.TraineeId ?? "", true, null, ct); return Ok(new { Message = "Login activated." }); });
    }
}
