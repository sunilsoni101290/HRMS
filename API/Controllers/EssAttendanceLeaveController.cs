using Application.DTOs.Ess;
using Application.Interfaces.Ess;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace API.Controllers
{
    /// <summary>ESS attendance - the signed-in employee's own calendar. No employee-id parameter exists on purpose.</summary>
    [ApiController]
    [Route("api/ess/attendance")]
    [Authorize]
    public class EssAttendanceController : ControllerBase
    {
        private readonly IEssAttendanceService _s;
        public EssAttendanceController(IEssAttendanceService s) { _s = s; }
        private string? UserId => User.FindFirst("UserId")?.Value;
        private string? Tenant => User.FindFirst("TenantId")?.Value;

        [HttpGet("calendar")]
        public async Task<IActionResult> Calendar([FromQuery] int? year, [FromQuery] int? month, CancellationToken ct)
        {
            if (string.IsNullOrEmpty(UserId) || string.IsNullOrEmpty(Tenant)) return Unauthorized();
            var t = DateTime.Today;
            return Ok(await _s.CalendarAsync(UserId, Tenant, year ?? t.Year, month ?? t.Month, ct));
        }

        [HttpGet("trend")]
        public async Task<IActionResult> Trend([FromQuery] int months = 6, CancellationToken ct = default)
        {
            if (string.IsNullOrEmpty(UserId) || string.IsNullOrEmpty(Tenant)) return Unauthorized();
            return Ok(await _s.TrendAsync(UserId, Tenant, months, ct));
        }
    }

    /// <summary>ESS leave - own balances/requests and self-cancellation.</summary>
    [ApiController]
    [Route("api/ess/leave")]
    [Authorize]
    public class EssLeaveController : ControllerBase
    {
        private readonly IEssLeaveService _s;
        public EssLeaveController(IEssLeaveService s) { _s = s; }
        private string? UserId => User.FindFirst("UserId")?.Value;
        private string? Tenant => User.FindFirst("TenantId")?.Value;

        [HttpGet("me")]
        public async Task<IActionResult> Me([FromQuery] int? year, CancellationToken ct)
        {
            if (string.IsNullOrEmpty(UserId) || string.IsNullOrEmpty(Tenant)) return Unauthorized();
            return Ok(await _s.MyLeaveAsync(UserId, Tenant, year ?? DateTime.Today.Year, ct));
        }

        [HttpPost("{id}/cancel")]
        public async Task<IActionResult> Cancel(string id, CancellationToken ct)
        {
            if (string.IsNullOrEmpty(UserId) || string.IsNullOrEmpty(Tenant)) return Unauthorized();
            try { return Ok(await _s.CancelAsync(UserId, Tenant, id, ct)); }
            catch (InvalidOperationException ex) { return BadRequest(new { Message = ex.Message }); }
        }
    }
}
