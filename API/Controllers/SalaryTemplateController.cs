using API.Filters;
using Application.DTOs.Payroll;
using Application.Interfaces.Payroll;
using Application.Interfaces.Permissions;
using Domain.Helper;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace API.Controllers
{
    #region Salary Template (reusable master / "Salary Structure") API

    /// <summary>
    /// Multiple salary structures: create, edit (versioned), duplicate, activate, deactivate, archive, assign and
    /// dependency-checked delete. Every endpoint is gated server-side on the SALARY_TEMPLATE feature
    /// (View / Create / Edit / Delete / Duplicate / Assign / Approve / Deactivate).
    /// </summary>
    [ApiController]
    [Route("api/salary-template")]
    [Authorize]
    public class SalaryTemplateController : ControllerBase
    {
        private const string F = AppFeatureConstants.SALARY_TEMPLATE;

        private readonly ISalaryTemplateService _service;
        private readonly IPermissionService _permissions;

        public SalaryTemplateController(ISalaryTemplateService service, IPermissionService permissions)
        {
            _service = service;
            _permissions = permissions;
        }

        private string? UserId => User.FindFirst("UserId")?.Value;
        private string? Tenant => User.FindFirst("TenantId")?.Value;

        private IActionResult Fail(string message) => BadRequest(new { Message = message });

        [HttpGet]
        [PermissionAuthorize(F, Actions.View)]
        public async Task<IActionResult> GetAll() => Ok(await _service.GetAllAsync());

        [HttpGet("summary")]
        [PermissionAuthorize(F, Actions.View)]
        public async Task<IActionResult> Summary() => Ok(await _service.GetSummaryAsync());

        // Assignment history. Optional filters: templateId, employeeId, search (employee code / name).
        [HttpGet("assignments")]
        [PermissionAuthorize(F, Actions.View)]
        public async Task<IActionResult> Assignments([FromQuery] string? templateId, [FromQuery] string? employeeId, [FromQuery] string? search)
            => Ok(await _service.GetAssignmentsAsync(templateId, employeeId, search));

        [HttpGet("{id}")]
        [PermissionAuthorize(F, Actions.View)]
        public async Task<IActionResult> GetById(string id)
        {
            var data = await _service.GetByIdAsync(id);
            if (data == null) return NotFound();
            return Ok(data);
        }

        [HttpGet("{id}/audit")]
        [PermissionAuthorize(F, Actions.View)]
        public async Task<IActionResult> Audit(string id) => Ok(await _service.GetAuditAsync(id));

        // What deleting would do, and why it may be blocked. Read-only.
        [HttpGet("{id}/delete-check")]
        [PermissionAuthorize(F, Actions.Delete)]
        public async Task<IActionResult> DeleteCheck(string id)
        {
            var check = await _service.GetDeleteCheckAsync(id);
            if (check == null) return NotFound(new { Message = "Salary Structure not found." });
            return Ok(check);
        }

        [HttpPost]
        [PermissionAuthorize(F, Actions.Create)]
        public async Task<IActionResult> Create([FromBody] SalaryTemplateDto dto)
        {
            dto.CreatedBy = UserId ?? dto.CreatedBy;
            if (!string.IsNullOrEmpty(Tenant)) dto.TenantId = Tenant;

            var canApprove = await _permissions.HasPermissionAsync(UserId, F, Actions.Approve);
            var result = await _service.CreateAsync(dto, canApprove);

            if (result != null && result.StartsWith("ERROR:"))
                return Fail(result.Substring("ERROR:".Length));

            return Ok(new { Message = "Salary Structure created successfully.", Id = result });
        }

        [HttpPut("{id}")]
        [PermissionAuthorize(F, Actions.Edit)]
        public async Task<IActionResult> Update(string id, [FromBody] SalaryTemplateDto dto)
        {
            dto.ModifiedBy = UserId ?? dto.ModifiedBy;
            if (!string.IsNullOrEmpty(Tenant)) dto.TenantId = Tenant;

            var canApprove = await _permissions.HasPermissionAsync(UserId, F, Actions.Approve);
            var result = await _service.UpdateAsync(id, dto, canApprove);

            if (result != null && result.StartsWith("ERROR:"))
                return Fail(result.Substring("ERROR:".Length));

            return Ok(new { Message = "Salary Structure updated successfully.", Id = result });
        }

        [HttpPost("{id}/duplicate")]
        [PermissionAuthorize(F, Actions.Duplicate)]
        public async Task<IActionResult> Duplicate(string id)
        {
            var result = await _service.DuplicateAsync(id, UserId, Tenant);

            if (result != null && result.StartsWith("ERROR:"))
                return Fail(result.Substring("ERROR:".Length));

            return Ok(new { Message = "Salary Structure duplicated as a draft.", Id = result });
        }

        // Draft/Inactive/Archived -> Active. Activation is the approval step.
        [HttpPost("{id}/activate")]
        [PermissionAuthorize(F, Actions.Approve)]
        public async Task<IActionResult> Activate(string id, [FromBody] SalaryTemplateActionRequest? body)
        {
            var error = await _service.ActivateAsync(id, UserId, body?.Remarks);
            return string.IsNullOrEmpty(error) ? Ok(new { Message = "Salary Structure activated." }) : Fail(error);
        }

        [HttpPost("{id}/deactivate")]
        [PermissionAuthorize(F, Actions.Deactivate)]
        public async Task<IActionResult> Deactivate(string id, [FromBody] SalaryTemplateActionRequest? body)
        {
            var error = await _service.DeactivateAsync(id, UserId, body?.Remarks);
            return string.IsNullOrEmpty(error) ? Ok(new { Message = "Salary Structure deactivated." }) : Fail(error);
        }

        [HttpPost("{id}/archive")]
        [PermissionAuthorize(F, Actions.Deactivate)]
        public async Task<IActionResult> Archive(string id, [FromBody] SalaryTemplateActionRequest? body)
        {
            var error = await _service.ArchiveAsync(id, UserId, body?.Remarks);
            return string.IsNullOrEmpty(error) ? Ok(new { Message = "Salary Structure archived." }) : Fail(error);
        }

        [HttpDelete("{id}")]
        [PermissionAuthorize(F, Actions.Delete)]
        public async Task<IActionResult> Delete(string id)
        {
            var error = await _service.DeleteAsync(id, UserId);

            if (!string.IsNullOrEmpty(error))
                return Fail(error);

            return Ok(new { Message = "Salary Structure deleted successfully." });
        }

        // Bulk "Assign Salary Structure" - applies this template to every
        // employee in dto.EmployeeIds as of dto.EffectiveFrom. Always
        // returns 200 with a per-employee result breakdown (applied vs
        // skipped, and why) rather than failing the whole call for a
        // partial/business-rule skip - see SalaryTemplateService.AssignAsync's remarks.
        [HttpPost("assign")]
        [PermissionAuthorize(F, Actions.Assign)]
        public async Task<IActionResult> Assign([FromBody] SalaryTemplateAssignDto dto)
        {
            dto.CreatedBy = UserId ?? dto.CreatedBy;
            if (!string.IsNullOrEmpty(Tenant)) dto.TenantId = Tenant;

            var result = await _service.AssignAsync(dto);
            return Ok(result);
        }
    }

    #endregion
}
