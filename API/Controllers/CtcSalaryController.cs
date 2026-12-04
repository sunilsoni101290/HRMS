using Application.DTOs.Payroll;
using Application.Interfaces.Payroll;
using API.Filters;
using Domain.Helper;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace API.Controllers
{
    [ApiController]
    [Route("api/ctc-salary")]
    [Authorize]
    public class CtcSalaryController : ControllerBase
    {
        private readonly ICtcSalaryService _service;
        public CtcSalaryController(ICtcSalaryService service) => _service = service;

        private string? UserId => User.FindFirst("UserId")?.Value;
        private string? TenantId => User.FindFirst("TenantId")?.Value;

        /// <summary>Live preview - always recalculated on the server.</summary>
        [HttpPost("calculate")]
        public async Task<IActionResult> Calculate([FromBody] CtcCalculateRequest request)
        {
            try { return Ok(await _service.CalculateAsync(request, TenantId)); }
            catch (InvalidOperationException ex) { return BadRequest(new { Message = ex.Message }); }
        }

        /// <summary>Approved policies for the salary-structure screen's selector (no policy-admin permission needed).</summary>
        [HttpGet("approved-policies")]
        public async Task<IActionResult> ApprovedPolicies() => Ok(await _service.GetApprovedPolicyOptionsAsync(TenantId));

        [HttpPost("save")]
        public async Task<IActionResult> Save([FromBody] CtcSaveRequest request)
        {
            request.TenantId = TenantId;
            request.CreatedBy = UserId;
            try { return Ok(await _service.SaveAsync(request)); }
            catch (InvalidOperationException ex) { return BadRequest(new { Message = ex.Message }); }
        }

        [HttpGet("saved/{salaryStructureId}")]
        public async Task<IActionResult> Saved(string salaryStructureId)
        {
            var r = await _service.GetSavedAsync(salaryStructureId);
            return r == null ? NotFound() : Ok(r);
        }

        // ---------------- CTC salary policies ----------------
        // Every endpoint is gated server-side on the CTC_POLICY feature; hiding buttons is never the control.

        [HttpGet("policies")]
        [PermissionAuthorize(AppFeatureConstants.CTC_POLICY, Actions.View)]
        public async Task<IActionResult> Policies() => Ok(await _service.GetPoliciesAsync());

        [HttpGet("policies/{id}")]
        [PermissionAuthorize(AppFeatureConstants.CTC_POLICY, Actions.View)]
        public async Task<IActionResult> PolicyDetail(string id)
        {
            var r = await _service.GetPolicyDetailAsync(id);
            return r == null ? NotFound(new { Message = "Policy not found." }) : Ok(r);
        }

        /// <summary>Create (no Id) or save. Saving an approved policy creates a new revision.</summary>
        [HttpPost("policies")]
        [PermissionAuthorize(AppFeatureConstants.CTC_POLICY, Actions.Edit)]
        public async Task<IActionResult> SavePolicy([FromBody] CtcSalaryPolicyDto dto)
        {
            dto.TenantId = TenantId; dto.CreatedBy = UserId; dto.ModifiedBy = UserId;
            try { return Ok(await _service.SavePolicyAsync(dto)); }
            catch (InvalidOperationException ex) { return BadRequest(new { Message = ex.Message }); }
        }

        [HttpPost("policies/validate")]
        [PermissionAuthorize(AppFeatureConstants.CTC_POLICY, Actions.View)]
        public async Task<IActionResult> Validate([FromBody] CtcSalaryPolicyDto dto)
            => Ok(new { Errors = await _service.ValidatePolicyAsync(dto) });

        /// <summary>Live preview of UNSAVED policy values using the existing calculation engine.</summary>
        [HttpPost("policies/preview")]
        [PermissionAuthorize(AppFeatureConstants.CTC_POLICY, Actions.View)]
        public async Task<IActionResult> Preview([FromBody] CtcPolicyPreviewRequest request)
        {
            try { return Ok(await _service.PreviewPolicyAsync(request)); }
            catch (InvalidOperationException ex) { return BadRequest(new { Message = ex.Message }); }
        }

        [HttpPost("policies/{id}/submit")]
        [PermissionAuthorize(AppFeatureConstants.CTC_POLICY, Actions.Edit)]
        public async Task<IActionResult> Submit(string id)
        {
            try { await _service.SubmitPolicyAsync(id, UserId); return Ok(new { Message = "Policy submitted for approval." }); }
            catch (InvalidOperationException ex) { return BadRequest(new { Message = ex.Message }); }
        }

        [HttpPost("policies/{id}/approve")]
        [PermissionAuthorize(AppFeatureConstants.CTC_POLICY, Actions.Approve)]
        public async Task<IActionResult> Approve(string id, [FromBody] CtcPolicyActionRequest? body)
        {
            try { await _service.ApprovePolicyAsync(id, UserId ?? "", body?.Remarks); return Ok(new { Message = "Policy approved." }); }
            catch (InvalidOperationException ex) { return BadRequest(new { Message = ex.Message }); }
        }

        [HttpPost("policies/{id}/reject")]
        [PermissionAuthorize(AppFeatureConstants.CTC_POLICY, Actions.Approve)]
        public async Task<IActionResult> Reject(string id, [FromBody] CtcPolicyActionRequest? body)
        {
            try { await _service.RejectPolicyAsync(id, UserId, body?.Remarks); return Ok(new { Message = "Policy rejected." }); }
            catch (InvalidOperationException ex) { return BadRequest(new { Message = ex.Message }); }
        }

        [HttpPost("policies/{id}/deactivate")]
        [PermissionAuthorize(AppFeatureConstants.CTC_POLICY, Actions.Delete)]
        public async Task<IActionResult> Deactivate(string id, [FromBody] CtcPolicyActionRequest? body)
        {
            try { await _service.DeactivatePolicyAsync(id, UserId, body?.Remarks); return Ok(new { Message = "Policy deactivated." }); }
            catch (InvalidOperationException ex) { return BadRequest(new { Message = ex.Message }); }
        }

        [HttpPost("policies/{id}/delete")]
        [PermissionAuthorize(AppFeatureConstants.CTC_POLICY, Actions.Delete)]
        public async Task<IActionResult> DeletePolicy(string id, [FromBody] CtcPolicyActionRequest? body)
        {
            try { await _service.DeletePolicyAsync(id, UserId, body?.Remarks); return Ok(new { Message = "Policy deleted." }); }
            catch (InvalidOperationException ex) { return BadRequest(new { Message = ex.Message }); }
        }

        [HttpPost("policies/{id}/duplicate")]
        [PermissionAuthorize(AppFeatureConstants.CTC_POLICY, Actions.Create)]
        public async Task<IActionResult> Duplicate(string id)
        {
            try { return Ok(await _service.DuplicatePolicyAsync(id, UserId)); }
            catch (InvalidOperationException ex) { return BadRequest(new { Message = ex.Message }); }
        }

        [HttpGet("states")]
        public async Task<IActionResult> States() => Ok(await _service.GetStatesAsync());

        [HttpGet("pt-rules")]
        public async Task<IActionResult> PtRules() => Ok(await _service.GetPtRulesAsync());

        [HttpPost("pt-rules")]
        public async Task<IActionResult> SavePt([FromBody] CtcProfessionalTaxRuleDto dto)
        {
            dto.TenantId = TenantId; dto.CreatedBy = UserId;
            try { return Ok(new { Id = await _service.SavePtRuleAsync(dto) }); }
            catch (InvalidOperationException ex) { return BadRequest(new { Message = ex.Message }); }
        }
    }
}
