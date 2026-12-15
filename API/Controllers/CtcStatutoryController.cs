using Application.DTOs.Payroll;
using Application.Interfaces.Payroll;
using API.Filters;
using Domain.Helper;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace API.Controllers
{
    /// <summary>Effective-dated statutory configuration (PF/ESI/LWF/PT/gratuity/bonus/minimum wage). Gated on the CTC_POLICY feature.</summary>
    [ApiController]
    [Route("api/ctc-statutory")]
    [Authorize]
    public class CtcStatutoryController : ControllerBase
    {
        private readonly ICtcStatutoryConfigService _service;
        public CtcStatutoryController(ICtcStatutoryConfigService service) => _service = service;
        private string UserId => User.FindFirst("UserId")?.Value ?? "";
        private string? TenantId => User.FindFirst("TenantId")?.Value;

        [HttpGet]
        [PermissionAuthorize(AppFeatureConstants.CTC_POLICY, Actions.View)]
        public async Task<IActionResult> List() => Ok(await _service.GetAllAsync());

        [HttpGet("{id}")]
        [PermissionAuthorize(AppFeatureConstants.CTC_POLICY, Actions.View)]
        public async Task<IActionResult> Get(string id)
        {
            var r = await _service.GetAsync(id);
            return r == null ? NotFound(new { Message = "Configuration not found." }) : Ok(r);
        }

        [HttpPost]
        [PermissionAuthorize(AppFeatureConstants.CTC_POLICY, Actions.Edit)]
        public async Task<IActionResult> Save([FromBody] CtcStatutoryConfigDto dto)
        {
            dto.TenantId = TenantId; dto.CreatedBy = UserId; dto.ModifiedBy = UserId;
            try { return Ok(new { Id = await _service.SaveAsync(dto) }); }
            catch (InvalidOperationException ex) { return BadRequest(new { Message = ex.Message }); }
        }

        [HttpPost("validate")]
        [PermissionAuthorize(AppFeatureConstants.CTC_POLICY, Actions.View)]
        public IActionResult Validate([FromBody] CtcStatutoryConfigDto dto) => Ok(_service.Validate(dto));

        [HttpPost("preview")]
        [PermissionAuthorize(AppFeatureConstants.CTC_POLICY, Actions.View)]
        public async Task<IActionResult> Preview([FromBody] CtcStatutoryPreviewRequest request) => Ok(await _service.PreviewAsync(request));

        [HttpPost("{id}/approve")]
        [PermissionAuthorize(AppFeatureConstants.CTC_POLICY, Actions.Approve)]
        public async Task<IActionResult> Approve(string id, [FromBody] CtcStatutoryActionRequest? r)
        {
            try { await _service.ApproveAsync(id, UserId, r?.Remarks); return Ok(new { Message = "Approved." }); }
            catch (InvalidOperationException ex) { return BadRequest(new { Message = ex.Message }); }
        }

        [HttpPost("{id}/deactivate")]
        [PermissionAuthorize(AppFeatureConstants.CTC_POLICY, Actions.Delete)]
        public async Task<IActionResult> Deactivate(string id, [FromBody] CtcStatutoryActionRequest? r)
        {
            try { await _service.DeactivateAsync(id, UserId, r?.Remarks); return Ok(new { Message = "Deactivated." }); }
            catch (InvalidOperationException ex) { return BadRequest(new { Message = ex.Message }); }
        }

        [HttpDelete("{id}")]
        [PermissionAuthorize(AppFeatureConstants.CTC_POLICY, Actions.Delete)]
        public async Task<IActionResult> Delete(string id)
        {
            try { await _service.DeleteAsync(id, UserId); return Ok(new { Message = "Deleted." }); }
            catch (InvalidOperationException ex) { return BadRequest(new { Message = ex.Message }); }
        }

        [HttpPost("{id}/duplicate")]
        [PermissionAuthorize(AppFeatureConstants.CTC_POLICY, Actions.Create)]
        public async Task<IActionResult> Duplicate(string id)
        {
            try { return Ok(new { Id = await _service.DuplicateAsync(id, UserId) }); }
            catch (InvalidOperationException ex) { return BadRequest(new { Message = ex.Message }); }
        }

        /// <summary>Server-side calculation from the approved configuration effective on the date (used by the Structure Builder).</summary>
        [HttpPost("calculate")]
        public async Task<IActionResult> Calculate([FromBody] CtcStatutoryCalcRequest request)
            => Ok(await _service.CalculateAsync(TenantId, request.StateName, request.AsOf ?? DateTime.Today, request.Input));
    }

    public class CtcStatutoryCalcRequest
    {
        public string? StateName { get; set; }
        public DateTime? AsOf { get; set; }
        public CtcStatutoryInput Input { get; set; } = new();
    }
}
