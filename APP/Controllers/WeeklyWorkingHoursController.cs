using APP.Attributes;
using APP.Models;
using APP.Services.Interfaces;
using Application.DTOs.Overtime;
using Microsoft.AspNetCore.Mvc;

namespace APP.Controllers
{
    // Weekly Working Hours dashboard (Monday-Sunday, 45h standard by policy).
    // HR/Admin see every employee; a self-service user is scoped to their own
    // record by the API itself.
    [JwtAuthorize]
    public class WeeklyWorkingHoursController : OvertimeControllerBase
    {
        public WeeklyWorkingHoursController(IApiService apiService) : base(apiService) { }

        [HttpGet]
        public async Task<IActionResult> Index(DateTime? date, string? departmentId, string? search, string? employeeId, bool refresh = false)
        {
            var d = (date ?? DateTime.Today).Date;
            var url = $"overtimereport/weekly?date={d:yyyy-MM-dd}&refresh={refresh.ToString().ToLower()}";
            if (!string.IsNullOrWhiteSpace(departmentId)) url += $"&departmentId={Uri.EscapeDataString(departmentId)}";
            if (!string.IsNullOrWhiteSpace(search)) url += $"&search={Uri.EscapeDataString(search)}";
            if (!string.IsNullOrWhiteSpace(employeeId)) url += $"&employeeId={Uri.EscapeDataString(employeeId)}";

            List<OvertimeWeeklyDto>? weeks = null;
            try { weeks = await _apiService.GetAsync<List<OvertimeWeeklyDto>>(url); }
            catch (Exception ex) { TempData["GlobalError"] = GetErrorMessage(ex.Message); }

            return View(new WeeklyHoursViewModel
            {
                Date = d, DepartmentId = departmentId, Search = search, EmployeeId = employeeId,
                IsAdmin = _isAdmin, Refreshed = refresh,
                Weeks = weeks ?? new List<OvertimeWeeklyDto>(),
                Policy = await PolicyAsync(),
                Departments = await DepartmentsAsync(departmentId)
            });
        }
    }
}
