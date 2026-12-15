using API.Filters;
using Application.DTOs.StatutoryReports;
using Application.Interfaces;
using Application.Interfaces.StatutoryReports;
using Domain.Helper;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace API.Controllers
{
    /// <summary>Employee Statutory &amp; Taxation Reports (read-only): PF, ESI, Gratuity and the statutory dashboard.</summary>
    [ApiController]
    [Route("api/statutory-reports")]
    [Authorize]
    public class StatutoryReportController : ControllerBase
    {
        private readonly IStatutoryReportService _service;
        private readonly IBranchEmployeeService _branches;
        public StatutoryReportController(IStatutoryReportService service, IBranchEmployeeService branches) { _service = service; _branches = branches; }

        /// <summary>
        /// Branch authorization for every report: a user who is not allowed "All Branches" is pinned to their own branch
        /// (and department, for Department HR); any other branch / employee in the filter is rejected with 403.
        /// </summary>
        private async Task<IActionResult?> EnforceBranchScopeAsync(StatutoryReportFilter filter)
        {
            var scope = await _branches.GetScopeAsync(User);
            if (scope.AllBranches) return null;
            if (scope.BranchIds.Count == 0) return Forbid();

            if (string.IsNullOrEmpty(filter.BranchId))
            {
                if (scope.BranchIds.Count > 1) return BadRequest(new { Message = "Select a branch." });
                filter.BranchId = scope.BranchIds.First();
            }
            else if (!scope.BranchIds.Contains(filter.BranchId)) return Forbid();

            if (!string.IsNullOrEmpty(scope.DepartmentId))
            {
                if (!string.IsNullOrEmpty(filter.DepartmentId) && filter.DepartmentId != scope.DepartmentId) return Forbid();
                filter.DepartmentId = scope.DepartmentId;
            }
            if (!string.IsNullOrEmpty(filter.EmployeeId) && !await _branches.CanAccessEmployeeAsync(User, filter.EmployeeId)) return Forbid();
            return null;
        }
        private string TenantId => User.FindFirst("TenantId")?.Value ?? "";

        [HttpGet("catalog")]
        [PermissionAuthorize(AppFeatureConstants.STATUTORY_REPORTS, Actions.View)]
        public IActionResult Catalog() => Ok(_service.GetCatalog());

        [HttpGet("run/{reportKey}")]
        [PermissionAuthorize(AppFeatureConstants.STATUTORY_REPORTS, Actions.View)]
        public async Task<IActionResult> Run(string reportKey, [FromQuery] StatutoryReportFilter filter)
        {
            var denied = await EnforceBranchScopeAsync(filter); if (denied != null) return denied;
            try { return Ok(await _service.RunAsync(reportKey, filter, TenantId, export: false)); }
            catch (InvalidOperationException ex) { return BadRequest(new { Message = ex.Message }); }
        }

        /// <summary>Every row, for Excel / PDF / print.</summary>
        [HttpGet("export/{reportKey}")]
        [PermissionAuthorize(AppFeatureConstants.STATUTORY_REPORTS, Actions.Export)]
        public async Task<IActionResult> Export(string reportKey, [FromQuery] StatutoryReportFilter filter)
        {
            var denied = await EnforceBranchScopeAsync(filter); if (denied != null) return denied;
            try { return Ok(await _service.RunAsync(reportKey, filter, TenantId, export: true)); }
            catch (InvalidOperationException ex) { return BadRequest(new { Message = ex.Message }); }
        }

        [HttpGet("dashboard")]
        [PermissionAuthorize(AppFeatureConstants.STATUTORY_DASHBOARD, Actions.View)]
        public async Task<IActionResult> Dashboard([FromQuery] StatutoryReportFilter filter)
        {
            var denied = await EnforceBranchScopeAsync(filter); if (denied != null) return denied;
            return Ok(await _service.GetDashboardAsync(filter, TenantId));
        }
    }
}
