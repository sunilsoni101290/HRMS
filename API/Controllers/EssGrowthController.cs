using Application.Interfaces.Ess;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace API.Controllers
{
    /// <summary>ESS performance &amp; development - own feedback and training history only (no employee-id parameter).</summary>
    [ApiController]
    [Route("api/ess/growth")]
    [Authorize]
    public class EssGrowthController : ControllerBase
    {
        private readonly IEssGrowthService _s;
        public EssGrowthController(IEssGrowthService s) { _s = s; }

        [HttpGet("me")]
        public async Task<IActionResult> Me(CancellationToken ct)
        {
            var u = User.FindFirst("UserId")?.Value; var t = User.FindFirst("TenantId")?.Value;
            if (string.IsNullOrEmpty(u) || string.IsNullOrEmpty(t)) return Unauthorized();
            return Ok(await _s.MyGrowthAsync(u, t, ct));
        }
    }
}
