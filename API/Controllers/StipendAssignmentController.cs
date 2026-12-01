using Application.DTOs.Payroll;
using Application.Interfaces.Payroll;
using Application.Interfaces.Permissions;
using API.Filters;
using Domain.Helper;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace API.Controllers
{
    /// <summary>
    /// Stipend Assignment API. Gated server-side on STIPEND_ASSIGNMENT and tenant-scoped from the JWT.
    /// A rule override (overlap / eligibility) is honoured only when the caller holds the Approve permission.
    /// </summary>
    [ApiController]
    [Route("api/stipend-assignments")]
    [Authorize]
    public class StipendAssignmentController : ControllerBase
    {
        private const string F = AppFeatureConstants.STIPEND_ASSIGNMENT;
        private readonly IStipendAssignmentService _service;
        private readonly IPermissionService _permissions;
        public StipendAssignmentController(IStipendAssignmentService service, IPermissionService permissions) { _service = service; _permissions = permissions; }

        private string Tenant => User.FindFirst("TenantId")?.Value ?? "";
        private string? UserId => User.FindFirst("UserId")?.Value;

        private async Task<IActionResult> Run(Func<Task<IActionResult>> f)
        {
            if (string.IsNullOrEmpty(Tenant)) return Unauthorized();
            try { return await f(); }
            catch (InvalidOperationException ex) { return BadRequest(new { Message = ex.Message }); }
        }
        private Task<bool> CanOverride() => _permissions.HasPermissionAsync(UserId, F, Actions.Approve);

        [HttpGet]
        [PermissionAuthorize(F, Actions.View)]
        public Task<IActionResult> List([FromQuery] StipendAssignmentQuery q) => Run(async () => Ok(await _service.ListAsync(Tenant, q)));

        [HttpGet("{id}")]
        [PermissionAuthorize(F, Actions.View)]
        public Task<IActionResult> Get(string id) => Run(async () =>
        {
            var r = await _service.GetAsync(Tenant, id);
            return r == null ? NotFound(new { Message = "Stipend assignment not found." }) : Ok(r);
        });

        [HttpGet("employee/{employeeId}")]
        [PermissionAuthorize(F, Actions.View)]
        public Task<IActionResult> EmployeeInfo(string employeeId) => Run(async () =>
        {
            var r = await _service.GetEmployeeInfoAsync(Tenant, employeeId);
            return r == null ? NotFound(new { Message = "Employee not found." }) : Ok(r);
        });

        [HttpGet("structures")]
        [PermissionAuthorize(F, Actions.View)]
        public Task<IActionResult> Structures([FromQuery] DateTime? asOf) => Run(async () => Ok(await _service.GetAvailableStructuresAsync(Tenant, asOf)));

        [HttpPost]
        [PermissionAuthorize(F, Actions.Create)]
        public Task<IActionResult> Create([FromBody] StipendAssignmentDto dto) => Run(async () => Ok(await _service.CreateAsync(Tenant, UserId, dto, await CanOverride())));

        [HttpPost("{id}/revise")]
        [PermissionAuthorize(F, Actions.Edit)]
        public Task<IActionResult> Revise(string id, [FromBody] StipendReviseRequest r) => Run(async () => Ok(await _service.ReviseAsync(Tenant, UserId, id, r, await CanOverride())));

        [HttpPost("{id}/details")]
        [PermissionAuthorize(F, Actions.Edit)]
        public Task<IActionResult> Details(string id, [FromBody] StipendDetailsUpdate u) => Run(async () => { await _service.UpdateDetailsAsync(Tenant, UserId, id, u); return Ok(new { Message = "Assignment updated." }); });

        [HttpPost("{id}/end")]
        [PermissionAuthorize(F, Actions.Edit)]
        public Task<IActionResult> End(string id, [FromBody] StipendEndRequest r) => Run(async () => { await _service.EndAsync(Tenant, UserId, id, r); return Ok(new { Message = "Assignment ended." }); });

        [HttpPost("{id}/cancel")]
        [PermissionAuthorize(F, Actions.Approve)]
        public Task<IActionResult> Cancel(string id, [FromBody] StipendActionRequest? body) => Run(async () => { await _service.CancelAsync(Tenant, UserId, id, body?.Remarks); return Ok(new { Message = "Assignment cancelled." }); });
    }
}
