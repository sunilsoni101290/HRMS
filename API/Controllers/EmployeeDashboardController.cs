using Application.Interfaces.Dashboard;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace API.Controllers
{
    #region Employee Dashboard API

    [ApiController]
    [Route("api/employee-dashboard")]
    [Authorize]
    public class EmployeeDashboardController : ControllerBase
    {
        private readonly IEmployeeDashboardService _service;

        public EmployeeDashboardController(IEmployeeDashboardService service)
        {
            _service = service;
        }

        [HttpGet("{userId}")]
        public async Task<IActionResult> Get(string userId, [FromQuery] string? part = null)
        {
            // A dashboard is personal: a signed-in user may only read their own.
            var me = User.FindFirst("UserId")?.Value;
            if (!string.IsNullOrEmpty(me) && !string.Equals(me, userId, StringComparison.Ordinal))
                return Forbid();

            var data = await _service.GetAsync(userId, part ?? "all");
            return Ok(data);
        }
    }

    #endregion
}
