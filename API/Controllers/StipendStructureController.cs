using Application.DTOs.Payroll;
using Application.Interfaces.Payroll;
using API.Filters;
using Domain.Helper;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace API.Controllers
{
    /// <summary>
    /// Stipend Salary Structure API. Every endpoint is gated server-side on the STIPEND_STRUCTURE feature and
    /// scoped to the caller's tenant (taken from the JWT, never from the request).
    /// </summary>
    [ApiController]
    [Route("api/stipend-structures")]
    [Authorize]
    public class StipendStructureController : ControllerBase
    {
        private const string F = AppFeatureConstants.STIPEND_STRUCTURE;
        private readonly IStipendStructureService _service;
        public StipendStructureController(IStipendStructureService service) => _service = service;

        private string Tenant => User.FindFirst("TenantId")?.Value ?? "";
        private string? UserId => User.FindFirst("UserId")?.Value;

        private async Task<IActionResult> Run(Func<Task<IActionResult>> f)
        {
            if (string.IsNullOrEmpty(Tenant)) return Unauthorized();
            try { return await f(); }
            catch (InvalidOperationException ex) { return BadRequest(new { Message = ex.Message }); }
        }

        [HttpGet]
        [PermissionAuthorize(F, Actions.View)]
        public Task<IActionResult> List([FromQuery] StipendListQuery q) => Run(async () => Ok(await _service.ListAsync(Tenant, q)));

        [HttpGet("{id}")]
        [PermissionAuthorize(F, Actions.View)]
        public Task<IActionResult> Get(string id) => Run(async () =>
        {
            var r = await _service.GetAsync(Tenant, id);
            return r == null ? NotFound(new { Message = "Stipend structure not found." }) : Ok(r);
        });

        [HttpPost("validate")]
        [PermissionAuthorize(F, Actions.View)]
        public Task<IActionResult> Validate([FromBody] StipendStructureDto dto) => Run(async () => Ok(await _service.ValidateAsync(Tenant, dto)));

        /// <summary>Create (no Id) or save. Saving an approved structure creates a new draft version.</summary>
        [HttpPost]
        [PermissionAuthorize(F, Actions.Edit)]
        public Task<IActionResult> Save([FromBody] StipendStructureDto dto) => Run(async () => Ok(await _service.SaveAsync(Tenant, UserId, dto)));

        [HttpPost("{id}/submit")]
        [PermissionAuthorize(F, Actions.Edit)]
        public Task<IActionResult> Submit(string id) => Run(async () => { await _service.SubmitAsync(Tenant, id, UserId); return Ok(new { Message = "Structure submitted." }); });

        [HttpPost("{id}/approve")]
        [PermissionAuthorize(F, Actions.Approve)]
        public Task<IActionResult> Approve(string id, [FromBody] StipendActionRequest? body) => Run(async () =>
        { await _service.ApproveAsync(Tenant, id, UserId ?? "", body?.Remarks); return Ok(new { Message = "Structure approved." }); });

        [HttpPost("{id}/reject")]
        [PermissionAuthorize(F, Actions.Approve)]
        public Task<IActionResult> Reject(string id, [FromBody] StipendActionRequest? body) => Run(async () =>
        { await _service.RejectAsync(Tenant, id, UserId, body?.Remarks); return Ok(new { Message = "Structure rejected." }); });

        [HttpPost("{id}/deactivate")]
        [PermissionAuthorize(F, Actions.Delete)]
        public Task<IActionResult> Deactivate(string id, [FromBody] StipendActionRequest? body) => Run(async () =>
        { await _service.DeactivateAsync(Tenant, id, UserId, body?.Remarks); return Ok(new { Message = "Structure deactivated." }); });

        [HttpPost("{id}/activate")]
        [PermissionAuthorize(F, Actions.Approve)]
        public Task<IActionResult> Activate(string id, [FromBody] StipendActionRequest? body) => Run(async () =>
        { await _service.ActivateAsync(Tenant, id, UserId, body?.Remarks); return Ok(new { Message = "Structure activated." }); });

        [HttpPost("{id}/duplicate")]
        [PermissionAuthorize(F, Actions.Create)]
        public Task<IActionResult> Duplicate(string id) => Run(async () => Ok(await _service.DuplicateAsync(Tenant, id, UserId)));

        [HttpPost("{id}/delete")]
        [PermissionAuthorize(F, Actions.Delete)]
        public Task<IActionResult> Delete(string id) => Run(async () => { await _service.DeleteDraftAsync(Tenant, id, UserId); return Ok(new { Message = "Draft deleted." }); });
    }
}
