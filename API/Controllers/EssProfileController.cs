using Application.DTOs.Ess;
using Application.Interfaces.Ess;
using Application.Interfaces.Permissions;
using Domain.Helper;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace API.Controllers
{
    /// <summary>
    /// Employee Self Service - the signed-in employee's own profile. There is deliberately NO employee-id parameter anywhere in this
    /// controller: the employee is resolved from the JWT user, so one employee can never read or request changes for another.
    /// </summary>
    [ApiController]
    [Route("api/ess/profile")]
    [Authorize]
    public class EssProfileController : ControllerBase
    {
        private readonly IProfileChangeService _s;
        public EssProfileController(IProfileChangeService s) { _s = s; }

        private string? UserId => User.FindFirst("UserId")?.Value;
        private string? Tenant => User.FindFirst("TenantId")?.Value;

        private async Task<IActionResult> Exec(Func<string, string, Task<IActionResult>> f)
        {
            if (string.IsNullOrEmpty(UserId) || string.IsNullOrEmpty(Tenant)) return Unauthorized();
            try { return await f(UserId, Tenant); }
            catch (InvalidOperationException ex) { return BadRequest(new { Message = ex.Message }); }
        }

        [HttpGet("me")]
        public Task<IActionResult> Me(CancellationToken ct) => Exec(async (u, t) => Ok(await _s.MyProfileAsync(u, t, ct)));

        [HttpPost("requests")]
        public Task<IActionResult> Submit([FromBody] ProfileChangeSubmit req, CancellationToken ct) => Exec(async (u, t) => Ok(await _s.SubmitAsync(u, t, req, ct)));

        [HttpGet("requests")]
        public Task<IActionResult> MyRequests([FromQuery] ProfileChangeQuery q, CancellationToken ct) => Exec(async (u, t) => Ok(await _s.MyRequestsAsync(u, t, q, ct)));

        [HttpGet("requests/{id}")]
        public Task<IActionResult> MyRequest(string id, CancellationToken ct) => Exec(async (u, t) =>
        {
            var d = await _s.MyRequestAsync(u, t, id, ct);
            return d == null ? NotFound(new { Message = "Request not found." }) : Ok(d);
        });

        [HttpPost("requests/{id}/cancel")]
        public Task<IActionResult> Cancel(string id, CancellationToken ct) => Exec(async (u, t) => Ok(await _s.CancelAsync(u, t, id, ct)));
    }

    /// <summary>HR / approver side of profile change requests (permission PROFILE_CHANGE_REQUESTS).</summary>
    [ApiController]
    [Route("api/profile-change-requests")]
    [Authorize]
    public class ProfileChangeRequestsController : ControllerBase
    {
        private const string F = AppFeatureConstants.PROFILE_CHANGE_REQUESTS;
        private readonly IProfileChangeService _s;
        private readonly IPermissionService _perm;
        public ProfileChangeRequestsController(IProfileChangeService s, IPermissionService perm) { _s = s; _perm = perm; }

        private string? UserId => User.FindFirst("UserId")?.Value;
        private string? Tenant => User.FindFirst("TenantId")?.Value;
        private Task<bool> Can(string action) => _perm.HasPermissionAsync(UserId, F, action);
        private IActionResult Forbidden() => StatusCode(403, new { Message = "You do not have permission to perform this action.", ErrorCode = "FORBIDDEN" });

        private async Task<IActionResult> Exec(string action, Func<string, string, Task<IActionResult>> f)
        {
            if (string.IsNullOrEmpty(UserId) || string.IsNullOrEmpty(Tenant)) return Unauthorized();
            if (!await Can(action)) return Forbidden();
            try { return await f(UserId, Tenant); }
            catch (InvalidOperationException ex) { return BadRequest(new { Message = ex.Message }); }
        }

        [HttpGet]
        public Task<IActionResult> List([FromQuery] ProfileChangeQuery q, CancellationToken ct) => Exec(Actions.View, async (u, t) => Ok(await _s.ListAsync(t, q, ct)));

        [HttpGet("{id}")]
        public Task<IActionResult> Get(string id, CancellationToken ct) => Exec(Actions.View, async (u, t) =>
        {
            var d = await _s.GetAsync(u, t, id, ct);
            if (d == null) return NotFound(new { Message = "Request not found." });
            d.CanReview = d.CanReview && await Can(Actions.Approve);
            return Ok(d);
        });

        [HttpPost("{id}/review")]
        public Task<IActionResult> Review(string id, [FromBody] ProfileChangeReview r, CancellationToken ct) => Exec(Actions.Approve, async (u, t) => Ok(await _s.ReviewAsync(u, t, id, r, ct)));
    }
}
