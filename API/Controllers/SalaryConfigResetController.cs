using API.Filters;
using Application.DTOs.Payroll;
using Application.Interfaces.Payroll;
using Domain.Helper;
using Infrastructure.SoftDelete;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace API.Controllers
{
    /// <summary>Delete-all / reset of salary structure, CTC and statutory configuration. Never touches employees, payroll or payslips.</summary>
    [ApiController]
    [Route("api/salary-config-reset")]
    [Authorize]
    public class SalaryConfigResetController : ControllerBase
    {
        private readonly ISalaryConfigResetService _service;
        public SalaryConfigResetController(ISalaryConfigResetService service) => _service = service;
        private string UserId => User.FindFirst("UserId")?.Value ?? "";
        private string TenantId => User.FindFirst("TenantId")?.Value ?? "";

        [HttpGet("preview")]
        [PermissionAuthorize(AppFeatureConstants.SALARY_CONFIG_RESET, Actions.View)]
        public async Task<IActionResult> Preview() => Ok(await _service.GetPreviewAsync(TenantId));

        [HttpPost("reset")]
        [PermissionAuthorize(AppFeatureConstants.SALARY_CONFIG_RESET, Actions.Delete)]
        public async Task<IActionResult> Reset([FromBody] SalaryConfigResetRequest req)
        {
            try { return Ok(await _service.ResetAsync(req.Scope, req.Confirmation, TenantId, UserId)); }
            catch (InvalidOperationException ex) { return BadRequest(new { Message = ex.Message }); }
        }
    }
}
