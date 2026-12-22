using Application.DTOs.Training;
using Application.Interfaces.Permissions;
using Application.Interfaces.Training;
using Domain.Helper;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace API.Controllers
{
    /// <summary>
    /// Training & Development masters (Category, Type, Skill, Location, Trainer). Each master has its own feature code, so the
    /// Feature + Action gate is evaluated per master (IPermissionService) rather than with a single attribute. Tenant comes from the JWT.
    /// </summary>
    [ApiController]
    [Route("api/training")]
    [Authorize]
    public class TrainingMastersController : ControllerBase
    {
        private readonly ITrainingMasterService _service;
        private readonly IPermissionService _permissions;
        public TrainingMastersController(ITrainingMasterService service, IPermissionService permissions)
        { _service = service; _permissions = permissions; }

        private string Tenant => User.FindFirst("TenantId")?.Value ?? "";
        private string? UserId => User.FindFirst("UserId")?.Value;

        private static string? Feature(string kind) => (kind ?? "").ToLowerInvariant() switch
        {
            TrainingMasterKinds.Categories => AppFeatureConstants.TRAINING_CATEGORY,
            TrainingMasterKinds.Types => AppFeatureConstants.TRAINING_TYPE,
            TrainingMasterKinds.Skills => AppFeatureConstants.TRAINING_SKILL,
            TrainingMasterKinds.Locations => AppFeatureConstants.TRAINING_LOCATION,
            TrainingMasterKinds.Trainers => AppFeatureConstants.TRAINING_TRAINER,
            _ => null
        };

        private async Task<IActionResult> Run(string kind, string action, Func<Task<IActionResult>> f)
        {
            if (string.IsNullOrEmpty(Tenant)) return Unauthorized();
            var feature = Feature(kind);
            if (feature == null) return NotFound(new { Message = "Unknown master." });
            if (!await _permissions.HasPermissionAsync(UserId, feature, action))
                return StatusCode(403, new { Message = "You do not have permission to perform this action.", ErrorCode = "FORBIDDEN", Feature = feature, Action = action });
            try { return await f(); }
            catch (InvalidOperationException ex) { return BadRequest(new { Message = ex.Message }); }
        }

        [HttpGet("masters/{kind}")]
        public Task<IActionResult> List(string kind, [FromQuery] TrainingMasterQuery q, CancellationToken ct) =>
            Run(kind, Actions.View, async () => Ok(await _service.ListAsync(Tenant, kind, q, ct)));

        [HttpGet("masters/{kind}/{id}")]
        public Task<IActionResult> Get(string kind, string id, CancellationToken ct) =>
            Run(kind, Actions.View, async () =>
            {
                var r = await _service.GetAsync(Tenant, kind, id, ct);
                return r == null ? NotFound(new { Message = "Record not found." }) : Ok(r);
            });

        /// <summary>Create (no Id) or update. Create needs the Create action, update the Edit action.</summary>
        [HttpPost("masters/{kind}")]
        public Task<IActionResult> Save(string kind, [FromBody] TrainingMasterDto dto, CancellationToken ct) =>
            Run(kind, string.IsNullOrEmpty(dto?.Id) ? Actions.Create : Actions.Edit,
                async () => Ok(await _service.SaveAsync(Tenant, UserId, kind, dto!, ct)));

        [HttpPost("masters/{kind}/{id}/delete")]
        public Task<IActionResult> Delete(string kind, string id, CancellationToken ct) =>
            Run(kind, Actions.Delete, async () => { await _service.DeleteAsync(Tenant, UserId, kind, id, ct); return Ok(new { Message = "Deleted." }); });

        /// <summary>Active master records for dropdowns (names only, no sensitive data).</summary>
        [HttpGet("lookups")]
        public async Task<IActionResult> Lookups(CancellationToken ct)
        {
            if (string.IsNullOrEmpty(Tenant)) return Unauthorized();
            return Ok(await _service.GetLookupsAsync(Tenant, ct));
        }
    }
}
