using API.Filters;
using Application.DTOs.Dropdown;
using Application.DTOs.Payroll;
using Application.Interfaces;
using Application.Interfaces.Payroll;
using Domain.Helper;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace API.Controllers
{
    /// <summary>Employee-wise CTC &amp; Salary Component Matrix (read-only). Branch / department / employee / status go through the shared branch scope.</summary>
    [ApiController]
    [Route("api/payroll-matrix")]
    [Authorize]
    public class PayrollMatrixReportController : ControllerBase
    {
        private const string F = AppFeatureConstants.PAYROLL_MATRIX;
        private readonly IPayrollMatrixReportService _service;
        private readonly IBranchEmployeeService _branches;
        public PayrollMatrixReportController(IPayrollMatrixReportService service, IBranchEmployeeService branches) { _service = service; _branches = branches; }
        private string TenantId => User.FindFirst("TenantId")?.Value ?? "";

        [HttpGet("lookups"), PermissionAuthorize(F, Actions.View)]
        public async Task<IActionResult> Lookups() => Ok(await _service.GetLookupsAsync(TenantId));

        [HttpGet, PermissionAuthorize(F, Actions.View)]
        public Task<IActionResult> Run([FromQuery] PayrollMatrixFilter filter) => RunInternal(filter, all: false);

        /// <summary>Every filtered employee (no paging) for Excel / PDF / Print.</summary>
        [HttpGet("export"), PermissionAuthorize(F, Actions.Export)]
        public Task<IActionResult> Export([FromQuery] PayrollMatrixFilter filter) => RunInternal(filter, all: true);

        private async Task<IActionResult> RunInternal(PayrollMatrixFilter filter, bool all)
        {
            filter ??= new PayrollMatrixFilter();
            if (all) filter.PageSize = 0;
            try
            {
                var ids = await _branches.GetEmployeeIdsAsync(User, new BranchEmployeeFilterDto
                {
                    BranchIds = filter.BranchIds, DepartmentId = filter.DepartmentId, EmployeeId = filter.EmployeeId,
                    EmploymentStatus = string.IsNullOrWhiteSpace(filter.EmploymentStatus) ? "active" : filter.EmploymentStatus
                });
                return Ok(await _service.GetAsync(TenantId, filter, ids));
            }
            catch (UnauthorizedAccessException ex) { return StatusCode(403, new { Message = ex.Message }); }
        }
    }
}
