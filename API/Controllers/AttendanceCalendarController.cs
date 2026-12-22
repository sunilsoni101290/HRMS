using Application.DTOs.Ess;
using Application.Interfaces.Attendances;
using Application.Interfaces.Ess;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace API.Controllers
{
    /// <summary>
    /// HR portal attendance calendar for a chosen employee (same data as Employee Self Service, via <see cref="IEssAttendanceService"/>).
    /// HR/admin with ATTENDANCE View may open anyone in the tenant; everyone else may only open their own record.
    /// </summary>
    [ApiController]
    [Route("api/attendance-calendar")]
    [Authorize]
    public class AttendanceCalendarController : ControllerBase
    {
        private readonly IEssAttendanceService _s;
        private readonly IAttendanceService _attendance;
        private readonly IProfileChangeService _profile;
        public AttendanceCalendarController(IEssAttendanceService s, IAttendanceService attendance, IProfileChangeService profile)
        { _s = s; _attendance = attendance; _profile = profile; }

        private string? UserId => User.FindFirst("UserId")?.Value;
        private string? Tenant => User.FindFirst("TenantId")?.Value;

        private async Task<bool> CanOpenAsync(string employeeId, CancellationToken ct)
        {
            if (await _attendance.IsHrOrAdminForAttendanceAsync(UserId)) return true;
            var me = await _profile.ResolveEmployeeIdAsync(UserId ?? string.Empty, ct);
            return !string.IsNullOrEmpty(me) && string.Equals(me, employeeId, StringComparison.Ordinal);
        }

        [HttpGet("{employeeId}")]
        public async Task<IActionResult> Calendar(string employeeId, [FromQuery] int? year, [FromQuery] int? month, CancellationToken ct)
        {
            if (string.IsNullOrEmpty(UserId) || string.IsNullOrEmpty(Tenant)) return Unauthorized();
            if (!await CanOpenAsync(employeeId, ct)) return Forbid();
            var t = DateTime.Today;
            return Ok(await _s.CalendarForEmployeeAsync(employeeId, Tenant, year ?? t.Year, month ?? t.Month, ct));
        }

        [HttpGet("{employeeId}/trend")]
        public async Task<IActionResult> Trend(string employeeId, [FromQuery] int months = 6, CancellationToken ct = default)
        {
            if (string.IsNullOrEmpty(UserId) || string.IsNullOrEmpty(Tenant)) return Unauthorized();
            if (!await CanOpenAsync(employeeId, ct)) return Forbid();
            return Ok(await _s.TrendForEmployeeAsync(employeeId, Tenant, months, ct));
        }
    }
}
