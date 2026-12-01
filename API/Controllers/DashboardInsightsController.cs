using Application.Interfaces.Dashboard;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace API.Controllers
{
    // HRMS dashboard widgets. One endpoint per widget so a slow or denied
    // widget never blocks the rest of the page. Tenant and user always come
    // from the validated JWT; each widget is authorized by the central
    // Feature+Action engine inside DashboardInsightsService (no role names),
    // and a widget the caller may not see returns 403 here - hiding it in
    // the UI is never the only control.
    [ApiController]
    [Route("api/dashboard-insights")]
    [Authorize]
    public class DashboardInsightsController : ControllerBase
    {
        private readonly IDashboardInsightsService _service;

        public DashboardInsightsController(IDashboardInsightsService service) => _service = service;

        private string TenantId => User.FindFirst("TenantId")?.Value ?? string.Empty;
        private string UserId => User.FindFirst("UserId")?.Value ?? string.Empty;

        private IActionResult Forbidden() => StatusCode(403, new { Message = "You do not have access to this dashboard widget.", ErrorCode = "FORBIDDEN" });

        private IActionResult OrForbid<T>(T? data) where T : class => data == null ? Forbidden() : Ok(data);

        // Self-diagnosis of the signed-in user's own dashboard access.
        [HttpGet("access")]
        public async Task<IActionResult> Access() => Ok(await _service.GetAccessDiagnosticsAsync(UserId));

        [HttpGet("kpis")]
        public async Task<IActionResult> Kpis() => Ok(await _service.GetKpisAsync(TenantId, UserId));

        [HttpGet("employee-trend")]
        public async Task<IActionResult> EmployeeTrend([FromQuery] int? year)
            => OrForbid(await _service.GetEmployeeTrendAsync(TenantId, UserId, year));

        [HttpGet("departments")]
        public async Task<IActionResult> Departments()
            => OrForbid(await _service.GetDepartmentDistributionAsync(TenantId, UserId));

        [HttpGet("attendance")]
        public async Task<IActionResult> Attendance([FromQuery] DateTime? from, [FromQuery] DateTime? to)
            => OrForbid(await _service.GetAttendanceOverviewAsync(TenantId, UserId, from, to));

        [HttpGet("activities")]
        public async Task<IActionResult> Activities([FromQuery] int page = 1, [FromQuery] int pageSize = 6)
            => Ok(await _service.GetRecentActivitiesAsync(TenantId, UserId, page, pageSize));

        [HttpGet("pending-approvals")]
        public async Task<IActionResult> PendingApprovals() => Ok(await _service.GetPendingApprovalsAsync(TenantId, UserId));

        [HttpGet("leave-today")]
        public async Task<IActionResult> LeaveToday() => OrForbid(await _service.GetLeaveTodayAsync(TenantId, UserId));

        [HttpGet("birthdays")]
        public async Task<IActionResult> Birthdays([FromQuery] int days = 30)
            => OrForbid(await _service.GetUpcomingBirthdaysAsync(TenantId, UserId, days));

        [HttpGet("announcements")]
        public async Task<IActionResult> Announcements([FromQuery] int take = 4)
            => OrForbid(await _service.GetAnnouncementsAsync(TenantId, UserId, take));
    }
}
