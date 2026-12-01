using APP.Attributes;
using APP.Services.Interfaces;
using Microsoft.AspNetCore.Mvc;
using Newtonsoft.Json.Linq;

namespace APP.Controllers
{
    /// <summary>
    /// Browser-facing proxy for the global searchable dropdown (/DropdownSearch/Search?type=employees&amp;search=26011).
    /// Only a fixed whitelist of types is forwarded and every value is URL-encoded; tenant scoping happens in the API.
    /// </summary>
    [JwtAuthorize]
    public class DropdownSearchController : Controller
    {
        private static readonly HashSet<string> Types = new(StringComparer.OrdinalIgnoreCase)
            { "employees", "departments", "designations", "branches", "companies" };

        private readonly IApiService _api;
        public DropdownSearchController(IApiService api) { _api = api; }

        [HttpGet]
        public async Task<IActionResult> Search(string type, string? search, int page = 1, int pageSize = 20,
            string? companyId = null, string? branchId = null, string? departmentId = null, string? designationId = null)
        {
            if (!Types.Contains(type ?? "")) return BadRequest();
            // employee lists are for admin/manager roles only (ESS users never get the global employee picker)
            if (string.Equals(type, "employees", StringComparison.OrdinalIgnoreCase) && !APP.Helpers.SessionHelper.IsAdminRole())
                return Forbid();
            string e(string? v) => Uri.EscapeDataString(v ?? "");
            var url = $"dropdown-search/{type!.ToLowerInvariant()}?search={e(search)}&page={page}&pageSize={pageSize}"
                    + $"&companyId={e(companyId)}&branchId={e(branchId)}&departmentId={e(departmentId)}&designationId={e(designationId)}";
            try
            {
                var r = await _api.GetAsync<JObject>(url);
                return Content((r ?? new JObject { ["items"] = new JArray(), ["hasMore"] = false }).ToString(), "application/json");
            }
            catch
            {
                return StatusCode(502, new { items = new object[0], hasMore = false });
            }
        }

        [HttpGet]
        public async Task<IActionResult> EmployeeRelated(string? employeeId, string? employeeCode)
        {
            if (!APP.Helpers.SessionHelper.IsAdminRole()) return Forbid();
            string e(string? v) => Uri.EscapeDataString(v ?? "");
            try
            {
                var r = await _api.GetAsync<JObject>($"dropdown-search/employee-related?employeeId={e(employeeId)}&employeeCode={e(employeeCode)}");
                return r == null ? NotFound() : Content(r.ToString(), "application/json");
            }
            catch { return NotFound(); }
        }
    }
}
