using API.Filters;
using Application.Common.Exceptions;
using Application.DTOs.Permissions;
using Application.Interfaces.Permissions;
using Domain.Helper;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace API.Controllers
{
    // Permission master (UI-driven). System Configurator ONLY, enforced three
    // ways: the role claim here, the central Feature+Action filter on every
    // action, and the service's own EnsurePermissionAsync. The acting user
    // always comes from the validated JWT, never from the request.
    [ApiController]
    [Route("api/permission")]
    [Authorize(Roles = "System Configurator")]
    public class PermissionController : ControllerBase
    {
        private readonly IPermissionService _service;

        public PermissionController(IPermissionService service)
        {
            _service = service;
        }

        private string ActingUserId => User.FindFirst("UserId")?.Value ?? string.Empty;

        [HttpGet]
        [PermissionAuthorize(AppFeatureConstants.PERMISSION, Actions.View)]
        public Task<IActionResult> GetAll() => Run(async () => Ok(await _service.GetAllAsync(ActingUserId)));

        [HttpGet("{id}")]
        [PermissionAuthorize(AppFeatureConstants.PERMISSION, Actions.View)]
        public Task<IActionResult> GetById(string id) => Run(async () =>
        {
            var r = await _service.GetByIdAsync(id, ActingUserId);
            return r == null ? NotFound(new { Message = "Permission not found." }) : Ok(r);
        });

        // Feature dropdown source (AppFeatures) - features are never copied
        // into the Permission table.
        [HttpGet("features")]
        [PermissionAuthorize(AppFeatureConstants.PERMISSION, Actions.View)]
        public Task<IActionResult> Features() => Run(async () => Ok(await _service.GetFeatureLookupAsync(ActingUserId)));

        // Action dropdown source: the application's central Actions catalog.
        [HttpGet("actions")]
        [PermissionAuthorize(AppFeatureConstants.PERMISSION, Actions.View)]
        public IActionResult ActionList() => Ok(Actions.All);

        [HttpPost]
        [PermissionAuthorize(AppFeatureConstants.PERMISSION, Actions.Create)]
        public Task<IActionResult> Create([FromBody] PermissionDto dto) => Run(async () =>
            Ok(new { Id = await _service.CreateAsync(dto, ActingUserId), Message = "Permission created successfully." }));

        // Bulk create: one feature + many actions, all-or-nothing.
        [HttpPost("bulk")]
        [PermissionAuthorize(AppFeatureConstants.PERMISSION, Actions.Create)]
        public Task<IActionResult> CreateBulk([FromBody] CreatePermissionsBulkRequestDto request) => Run(async () =>
        {
            var result = await _service.CreateBulkAsync(request, ActingUserId);
            return Ok(new { result.Created, result.Permissions, Message = $"{result.Created} permission(s) created successfully." });
        });

        // Bulk create: many features x many actions; existing combinations are skipped.
        [HttpPost("bulk-matrix")]
        [PermissionAuthorize(AppFeatureConstants.PERMISSION, Actions.Create)]
        public Task<IActionResult> CreateMatrix([FromBody] CreatePermissionsMatrixRequestDto request) => Run(async () =>
        {
            var r = await _service.CreateMatrixAsync(request, ActingUserId);
            return Ok(new { r.Candidates, r.Created, r.SkippedExisting, r.Failed, Message = $"{r.Created} permission(s) created, {r.SkippedExisting} already existed." });
        });

        [HttpPut("{id}")]
        [PermissionAuthorize(AppFeatureConstants.PERMISSION, Actions.Edit)]
        public Task<IActionResult> Update(string id, [FromBody] PermissionDto dto) => Run(async () =>
            Ok(new { Id = await _service.UpdateAsync(id, dto, ActingUserId), Message = "Permission updated successfully." }));

        [HttpPut("{id}/active")]
        [PermissionAuthorize(AppFeatureConstants.PERMISSION, Actions.Edit)]
        public Task<IActionResult> SetActive(string id, [FromQuery] bool value) => Run(async () =>
        {
            await _service.SetActiveAsync(id, value, ActingUserId);
            return Ok(new { Message = value ? "Permission activated." : "Permission deactivated." });
        });

        [HttpDelete("{id}")]
        [PermissionAuthorize(AppFeatureConstants.PERMISSION, Actions.Delete)]
        public Task<IActionResult> Delete(string id) => Run(async () =>
        {
            await _service.DeleteAsync(id, ActingUserId);
            return Ok(new { Message = "Permission deleted successfully." });
        });

        private async Task<IActionResult> Run(Func<Task<IActionResult>> call)
        {
            try { return await call(); }
            catch (PermissionBulkException ex) { return BadRequest(new { Message = ex.Message, ErrorCode = ex.ErrorCode, Errors = ex.Errors }); }
            catch (BadRequestException ex) { return BadRequest(new { Message = ex.Message, ErrorCode = ex.ErrorCode }); }
            catch (NotFoundException ex) { return NotFound(new { Message = ex.Message, ErrorCode = ex.ErrorCode }); }
            catch (UnauthorizedException ex) { return StatusCode(403, new { Message = ex.Message, ErrorCode = ex.ErrorCode }); }
        }
    }
}
