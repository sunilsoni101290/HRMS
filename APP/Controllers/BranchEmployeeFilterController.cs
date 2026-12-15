using APP.Attributes;
using APP.Helpers;
using APP.Models;
using APP.Services.Interfaces;
using Microsoft.AspNetCore.Mvc;
using Newtonsoft.Json.Linq;

namespace APP.Controllers
{
    /// <summary>
    /// Browser-facing proxy for the BranchEmployeeFilter component. It only forwards a fixed set of parameters
    /// (URL-encoded); who may see which branch is decided by the API from the caller's JWT, never here.
    /// HR / Admin screens only - Employee Self-Service users never get this picker.
    /// </summary>
    [JwtAuthorize]
    public class BranchEmployeeFilterController : Controller
    {
        private readonly IApiService _api;
        public BranchEmployeeFilterController(IApiService api) { _api = api; }

        private static string E(string? v) => Uri.EscapeDataString(v ?? "");

        private bool Allowed() => SessionHelper.IsAdminRole() || SessionHelper.IsAdminOrHrRole();

        [HttpGet]
        public Task<IActionResult> Branches(string? search)
            => Proxy($"branch-employee-filter/branches?search={E(search)}");

        [HttpGet]
        public Task<IActionResult> Departments(string? branchIds, string? departmentId, string? search, int page = 1, int pageSize = 20)
            => Proxy($"branch-employee-filter/departments?branchIds={E(branchIds)}&departmentId={E(departmentId)}&search={E(search)}&page={page}&pageSize={pageSize}");

        [HttpGet]
        public Task<IActionResult> Employees(string? branchIds, string? departmentId, string? employeeId, string? status,
            string? search, int page = 1, int pageSize = 20)
            => Proxy($"branch-employee-filter/employees?branchIds={E(branchIds)}&departmentId={E(departmentId)}&employeeId={E(employeeId)}"
                   + $"&employmentStatus={E(status)}&search={E(search)}&page={page}&pageSize={pageSize}");

        private async Task<IActionResult> Proxy(string url)
        {
            if (!Allowed()) return StatusCode(403, new { message = "Access denied." });
            try
            {
                var r = await _api.GetAsync<JObject>(url);
                return Content((r ?? new JObject()).ToString(), "application/json");
            }
            catch (ApiException ae) when (ae.StatusCode == 403) { return StatusCode(403, new { message = "You do not have access to this branch." }); }
            catch (ApiException ae) when (ae.StatusCode == 401) { return StatusCode(401, new { message = "Session expired." }); }
            catch (UnauthorizedAccessException) { return StatusCode(401, new { message = "Session expired." }); }
            catch { return StatusCode(502, new { message = "Could not load filter data." }); }
        }
    }
}
