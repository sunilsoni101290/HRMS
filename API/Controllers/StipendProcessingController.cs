using Application.DTOs.Payroll;
using Application.Interfaces.Payroll;
using API.Filters;
using Domain.Helper;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace API.Controllers
{
    /// <summary>
    /// Stipend Processing API (monthly runs). Gated on STIPEND_PROCESSING, tenant-scoped from the JWT.
    /// Approve permission = approve / reject / process / pay / cancel / reverse.
    /// </summary>
    [ApiController]
    [Route("api/stipend-processing")]
    [Authorize]
    public class StipendProcessingController : ControllerBase
    {
        private const string F = AppFeatureConstants.STIPEND_PROCESSING;
        private readonly IStipendProcessingService _service;
        public StipendProcessingController(IStipendProcessingService service) { _service = service; }

        private string Tenant => User.FindFirst("TenantId")?.Value ?? "";
        private string? UserId => User.FindFirst("UserId")?.Value;

        private async Task<IActionResult> Run(Func<Task<IActionResult>> f)
        {
            if (string.IsNullOrEmpty(Tenant)) return Unauthorized();
            try { return await f(); }
            catch (InvalidOperationException ex) { return BadRequest(new { Message = ex.Message }); }
            catch (Microsoft.EntityFrameworkCore.DbUpdateException) { return BadRequest(new { Message = "Could not save. An employee may already be included in another stipend run for this month." }); }
        }

        [HttpGet, PermissionAuthorize(F, Actions.View)]
        public Task<IActionResult> List([FromQuery] StipendProcessingQuery q) => Run(async () => Ok(await _service.ListAsync(Tenant, q)));

        [HttpGet("{id}"), PermissionAuthorize(F, Actions.View)]
        public Task<IActionResult> Get(string id) => Run(async () =>
        {
            var r = await _service.GetAsync(Tenant, id);
            return r == null ? NotFound(new { Message = "Stipend run not found." }) : Ok(r);
        });

        [HttpPost, PermissionAuthorize(F, Actions.Create)]
        public Task<IActionResult> Create([FromBody] StipendProcessingCreateRequest r) => Run(async () => Ok(await _service.CreateAsync(Tenant, UserId, r)));

        [HttpPost("{id}/recalculate"), PermissionAuthorize(F, Actions.Edit)]
        public Task<IActionResult> Recalculate(string id) => Run(async () => Ok(await _service.RecalculateAsync(Tenant, UserId, id)));

        [HttpPost("lines/{lineId}"), PermissionAuthorize(F, Actions.Edit)]
        public Task<IActionResult> UpdateLine(string lineId, [FromBody] StipendLineUpdate u) => Run(async () => { await _service.UpdateLineAsync(Tenant, UserId, lineId, u); return Ok(new { Message = "Line updated." }); });

        [HttpPost("{id}/submit"), PermissionAuthorize(F, Actions.Edit)]
        public Task<IActionResult> Submit(string id, [FromBody] StipendActionRequest? b) => Run(async () => { await _service.SubmitAsync(Tenant, UserId, id, b?.Remarks); return Ok(new { Message = "Submitted for approval." }); });

        [HttpPost("{id}/approve"), PermissionAuthorize(F, Actions.Approve)]
        public Task<IActionResult> Approve(string id, [FromBody] StipendActionRequest? b) => Run(async () => { await _service.ApproveAsync(Tenant, UserId, id, b?.Remarks); return Ok(new { Message = "Run approved." }); });

        [HttpPost("{id}/reject"), PermissionAuthorize(F, Actions.Approve)]
        public Task<IActionResult> Reject(string id, [FromBody] StipendActionRequest? b) => Run(async () => { await _service.RejectAsync(Tenant, UserId, id, b?.Remarks); return Ok(new { Message = "Run rejected." }); });

        [HttpPost("{id}/process"), PermissionAuthorize(F, Actions.Approve)]
        public Task<IActionResult> Process(string id, [FromBody] StipendActionRequest? b) => Run(async () => { await _service.ProcessAsync(Tenant, UserId, id, b?.Remarks); return Ok(new { Message = "Run processed and locked." }); });

        [HttpPost("{id}/pay"), PermissionAuthorize(F, Actions.Approve)]
        public Task<IActionResult> Pay(string id, [FromBody] StipendPayRequest r) => Run(async () => { await _service.PayAsync(Tenant, UserId, id, r); return Ok(new { Message = "Run marked as paid." }); });

        [HttpPost("{id}/cancel"), PermissionAuthorize(F, Actions.Approve)]
        public Task<IActionResult> Cancel(string id, [FromBody] StipendActionRequest? b) => Run(async () => { await _service.CancelAsync(Tenant, UserId, id, b?.Remarks); return Ok(new { Message = "Run cancelled." }); });

        [HttpPost("{id}/reverse"), PermissionAuthorize(F, Actions.Approve)]
        public Task<IActionResult> Reverse(string id, [FromBody] StipendActionRequest? b) => Run(async () => { await _service.ReverseAsync(Tenant, UserId, id, b?.Remarks); return Ok(new { Message = "Run reversed. The month can be processed again." }); });
    }
}
