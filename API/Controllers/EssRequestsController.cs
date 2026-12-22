using Application.Interfaces.Ess;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace API.Controllers
{
    /// <summary>ESS request tracker - own requests only (no employee-id parameter).</summary>
    [ApiController]
    [Route("api/ess/requests")]
    [Authorize]
    public class EssRequestsController : ControllerBase
    {
        private readonly IEssRequestsService _s;
        public EssRequestsController(IEssRequestsService s) { _s = s; }

        [HttpGet("me")]
        public async Task<IActionResult> Me(CancellationToken ct)
        {
            var u = User.FindFirst("UserId")?.Value; var t = User.FindFirst("TenantId")?.Value;
            if (string.IsNullOrEmpty(u) || string.IsNullOrEmpty(t)) return Unauthorized();
            return Ok(await _s.MyRequestsAsync(u, t, ct));
        }
    }
}
