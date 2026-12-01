using Application.Interfaces.Overtime;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace API.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    [Authorize]
    public class OvertimeReportController : ControllerBase
    {
        private readonly IOvertimeCalculationService _calc;
        private readonly IOvertimeRequestService _requests;
        public OvertimeReportController(IOvertimeCalculationService calc, IOvertimeRequestService requests) { _calc = calc; _requests = requests; }

        // HR/Admin see everyone; anyone else is limited to their own employee record.
        private async Task<(bool ok, string? employeeId)> ScopeAsync(string? requested)
        {
            if (await _requests.IsHrOrAdminAsync(ActingUserId!)) return (true, requested);
            var own = await _requests.GetActingEmployeeIdAsync(ActingUserId!);
            return string.IsNullOrEmpty(own) ? (false, null) : (true, own);
        }

        private string? TenantId => User.FindFirst("TenantId")?.Value;
        private string? ActingUserId => User.FindFirst("UserId")?.Value;

        // GET api/overtimereport/weekly?date=&departmentId=&search=&employeeId=&refresh=true
        [HttpGet("weekly")]
        public async Task<IActionResult> Weekly([FromQuery] DateTime? date, [FromQuery] string? departmentId,
            [FromQuery] string? search, [FromQuery] string? employeeId, [FromQuery] bool refresh = false)
        {
            try
            {
                var (ok, emp) = await ScopeAsync(employeeId);
                if (!ok) return StatusCode(403, new { Message = "Your login is not linked to an employee profile." });
                var isHr = await _requests.IsHrOrAdminAsync(ActingUserId!);
                return Ok(await _calc.GetWeeklySummaryAsync(TenantId!, date ?? DateTime.Today, isHr ? departmentId : null, isHr ? search : null, emp, refresh && isHr, ActingUserId));
            }
            catch (Exception ex) { return BadRequest(new { Message = ex.Message }); }
        }

        // GET api/overtimereport/daily?fromDate=&toDate=&departmentId=&search=&employeeId=
        [HttpGet("daily")]
        public async Task<IActionResult> Daily([FromQuery] DateTime fromDate, [FromQuery] DateTime toDate,
            [FromQuery] string? departmentId, [FromQuery] string? search, [FromQuery] string? employeeId)
        {
            try
            {
                var (ok, emp) = await ScopeAsync(employeeId);
                if (!ok) return StatusCode(403, new { Message = "Your login is not linked to an employee profile." });
                var isHr = await _requests.IsHrOrAdminAsync(ActingUserId!);
                return Ok(await _calc.GetDailyReportAsync(TenantId!, fromDate, toDate, isHr ? departmentId : null, isHr ? search : null, emp));
            }
            catch (Exception ex) { return BadRequest(new { Message = ex.Message }); }
        }
    }
}
