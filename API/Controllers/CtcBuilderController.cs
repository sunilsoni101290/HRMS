using Application.DTOs.Payroll;
using Application.Interfaces.Payroll;
using Application.Interfaces.Permissions;
using API.Filters;
using Domain.Helper;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace API.Controllers
{
    /// <summary>Salary Structure Builder. Calculation always runs here (server engine); the UI only displays.</summary>
    [ApiController]
    [Route("api/ctc-builder")]
    [Authorize]
    public class CtcBuilderController : ControllerBase
    {
        private const string F = AppFeatureConstants.SALARY_TEMPLATE;
        private readonly ICtcBuilderService _service;
        private readonly IPermissionService _permissions;
        public CtcBuilderController(ICtcBuilderService service, IPermissionService permissions) { _service = service; _permissions = permissions; }
        private string? UserId => User.FindFirst("UserId")?.Value;
        private string? TenantId => User.FindFirst("TenantId")?.Value;

        [HttpPost("calculate"), PermissionAuthorize(F, Actions.View)]
        public async Task<IActionResult> Calculate([FromBody] CtcBuilderRequest r) => Ok(await _service.CalculateAsync(TenantId, r));

        [HttpGet("history/{employeeId}"), PermissionAuthorize(F, Actions.View)]
        public async Task<IActionResult> History(string employeeId) => Ok(await _service.GetHistoryAsync(TenantId, employeeId));

        [HttpGet("structures"), PermissionAuthorize(F, Actions.View)]
        public async Task<IActionResult> Structures([FromQuery] DateTime? asOf) => Ok(await _service.GetStructuresAsync(TenantId, asOf));

        /// <summary>Bulk import. A dry run only needs View; a real import needs Create + Assign.</summary>
        [HttpPost("import"), PermissionAuthorize(F, Actions.View)]
        public async Task<IActionResult> Import([FromBody] CtcImportRequest r)
        {
            if (!r.DryRun && (!await _permissions.HasPermissionAsync(UserId, F, Actions.Create) || !await _permissions.HasPermissionAsync(UserId, F, Actions.Assign)))
                return Forbid();
            return Ok(await _service.ImportAsync(TenantId, UserId, await _permissions.HasPermissionAsync(UserId, F, Actions.Approve), r));
        }

        [HttpPost("ensure-components"), PermissionAuthorize(F, Actions.Create)]
        public async Task<IActionResult> Ensure() => Ok(await _service.EnsureStandardComponentsAsync(TenantId, UserId));

        [HttpPost("save-template"), PermissionAuthorize(F, Actions.Create)]
        public async Task<IActionResult> SaveTemplate([FromBody] CtcBuilderRequest r)
        {
            var res = await _service.SaveAsTemplateAsync(TenantId, UserId, await _permissions.HasPermissionAsync(UserId, F, Actions.Approve), r);
            return res.Success ? Ok(res) : BadRequest(res);
        }

        [HttpPost("save-apply"), PermissionAuthorize(F, Actions.Assign)]
        public async Task<IActionResult> SaveApply([FromBody] CtcBuilderRequest r)
        {
            if (!await _permissions.HasPermissionAsync(UserId, F, Actions.Create)) return Forbid();
            var res = await _service.SaveAndApplyAsync(TenantId, UserId, await _permissions.HasPermissionAsync(UserId, F, Actions.Approve), r);
            return res.Success ? Ok(res) : BadRequest(res);
        }
    }
}
