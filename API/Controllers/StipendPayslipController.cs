using Application.DTOs.Payroll;
using Application.Interfaces.Payroll;
using API.Filters;
using Domain.Helper;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace API.Controllers
{
    /// <summary>Stipend payslip API. View for payslip data; Edit to email it. Tenant-scoped from the JWT.</summary>
    [ApiController]
    [Route("api/stipend-payslips")]
    [Authorize]
    public class StipendPayslipController : ControllerBase
    {
        private const string F = AppFeatureConstants.STIPEND_PAYSLIP;
        private readonly IStipendPayslipService _service;
        public StipendPayslipController(IStipendPayslipService service) { _service = service; }
        private string Tenant => User.FindFirst("TenantId")?.Value ?? "";
        private string? UserId => User.FindFirst("UserId")?.Value;
        private const string None = "No stipend payslip is available. The month must be in a processed or paid stipend run.";

        [HttpGet("{detailId}"), PermissionAuthorize(F, Actions.View)]
        public async Task<IActionResult> Get(string detailId)
        {
            if (string.IsNullOrEmpty(Tenant)) return Unauthorized();
            var r = await _service.GetByDetailAsync(Tenant, UserId, detailId);
            return r == null ? NotFound(new { Message = None }) : Ok(r);
        }

        [HttpGet, PermissionAuthorize(F, Actions.View)]
        public async Task<IActionResult> Find([FromQuery] string employeeId, [FromQuery] int year, [FromQuery] int month)
        {
            if (string.IsNullOrEmpty(Tenant)) return Unauthorized();
            var r = await _service.FindAsync(Tenant, UserId, employeeId, year, month);
            return r == null ? NotFound(new { Message = None }) : Ok(r);
        }

        [HttpPost("{detailId}/email"), PermissionAuthorize(F, Actions.Edit)]
        public async Task<IActionResult> Email(string detailId)
        {
            if (string.IsNullOrEmpty(Tenant)) return Unauthorized();
            return Ok(await _service.EmailAsync(Tenant, UserId, detailId));
        }
    }
}
