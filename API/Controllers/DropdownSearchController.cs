using Application.DTOs.Dropdown;
using Application.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System.Threading;
using System.Threading.Tasks;

namespace API.Controllers
{
    /// <summary>
    /// Server-side search endpoints for the global searchable dropdown component. The tenant always comes from the
    /// caller's JWT, never from the request, so one tenant can never read another tenant's employees.
    /// </summary>
    [ApiController]
    [Route("api/dropdown-search")]
    [Authorize]
    public class DropdownSearchController : ControllerBase
    {
        private readonly IDropdownSearchService _service;
        public DropdownSearchController(IDropdownSearchService service) { _service = service; }

        private string Tenant => User.FindFirst("TenantId")?.Value ?? "";

        [HttpGet("employees")]
        public async Task<IActionResult> Employees([FromQuery] DropdownSearchQuery q, CancellationToken ct)
            => string.IsNullOrEmpty(Tenant) ? Unauthorized() : Ok(await _service.SearchEmployeesAsync(Tenant, q, ct));

        [HttpGet("departments")]
        public async Task<IActionResult> Departments([FromQuery] DropdownSearchQuery q, CancellationToken ct)
            => string.IsNullOrEmpty(Tenant) ? Unauthorized() : Ok(await _service.SearchDepartmentsAsync(Tenant, q, ct));

        [HttpGet("designations")]
        public async Task<IActionResult> Designations([FromQuery] DropdownSearchQuery q, CancellationToken ct)
            => string.IsNullOrEmpty(Tenant) ? Unauthorized() : Ok(await _service.SearchDesignationsAsync(Tenant, q, ct));

        [HttpGet("branches")]
        public async Task<IActionResult> Branches([FromQuery] DropdownSearchQuery q, CancellationToken ct)
            => string.IsNullOrEmpty(Tenant) ? Unauthorized() : Ok(await _service.SearchBranchesAsync(Tenant, q, ct));

        [HttpGet("companies")]
        public async Task<IActionResult> Companies([FromQuery] DropdownSearchQuery q, CancellationToken ct)
            => string.IsNullOrEmpty(Tenant) ? Unauthorized() : Ok(await _service.SearchCompaniesAsync(Tenant, q, ct));

        /// <summary>Employee-specific data for a selected employee (by real EmployeeId, or an unambiguous code).</summary>
        [HttpGet("employee-related")]
        public async Task<IActionResult> EmployeeRelated([FromQuery] string? employeeId, [FromQuery] string? employeeCode, CancellationToken ct)
        {
            if (string.IsNullOrEmpty(Tenant)) return Unauthorized();
            var r = await _service.GetEmployeeRelatedDataAsync(Tenant, employeeId, employeeCode, ct);
            return r == null ? NotFound() : Ok(r);
        }
    }
}
