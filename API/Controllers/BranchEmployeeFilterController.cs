using Application.DTOs.Dropdown;
using Application.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System;
using System.Threading;
using System.Threading.Tasks;

namespace API.Controllers
{
    /// <summary>
    /// Backend of the reusable BranchEmployeeFilter component. Tenant and branch access always come from the
    /// caller's JWT (never from the request); a branch outside the caller's scope is rejected with 403.
    /// </summary>
    [ApiController]
    [Route("api/branch-employee-filter")]
    [Authorize]
    public class BranchEmployeeFilterController : ControllerBase
    {
        private readonly IBranchEmployeeService _service;
        public BranchEmployeeFilterController(IBranchEmployeeService service) { _service = service; }

        [HttpGet("branches")]
        public async Task<IActionResult> Branches([FromQuery] string? search, CancellationToken ct)
            => Ok(await _service.GetBranchesAsync(User, search, ct));

        [HttpGet("departments")]
        public async Task<IActionResult> Departments([FromQuery] BranchEmployeeFilterDto f, CancellationToken ct)
        {
            try { return Ok(await _service.GetDepartmentsAsync(User, f, ct)); }
            catch (UnauthorizedAccessException) { return Forbid(); }
        }

        [HttpGet("employees")]
        public async Task<IActionResult> Employees([FromQuery] BranchEmployeeFilterDto f, CancellationToken ct)
        {
            try { return Ok(await _service.SearchEmployeesAsync(User, f, ct)); }
            catch (UnauthorizedAccessException) { return Forbid(); }
        }
    }
}
