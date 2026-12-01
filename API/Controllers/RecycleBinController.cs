using Application.Interfaces.SoftDelete;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System.Security.Claims;

namespace API.Controllers
{
    /// <summary>Recycle bin: list soft-deleted records and restore them. Admin / HR / System Configurator only.</summary>
    [ApiController]
    [Route("api/recycle-bin")]
    [Authorize]
    public class RecycleBinController : ControllerBase
    {
        private readonly ISoftDeleteService _service;
        public RecycleBinController(ISoftDeleteService service) => _service = service;

        private string? UserId => User.FindFirst("UserId")?.Value;
        private string? TenantId => User.FindFirst("TenantId")?.Value;

        // Same loose role convention the APP uses (admin / hr / configurator). No granular
        // Permission row exists for restore yet - see docs/SoftDelete report.
        private bool CanManage() => User.Claims
            .Where(c => c.Type == ClaimTypes.Role || c.Type == "role" || c.Type == "RoleName")
            .Select(c => c.Value.ToLowerInvariant())
            .Any(r => r.Contains("admin") || r.Contains("hr") || r.Contains("configurator"));

        [HttpGet("entities")]
        public IActionResult Entities() => CanManage() ? Ok(_service.GetRecoverableEntityTypes()) : Forbid();

        [HttpGet("{entityType}")]
        public async Task<IActionResult> List(string entityType, int page = 1, int pageSize = 25)
        {
            if (!CanManage()) return Forbid();
            try { return Ok(await _service.GetDeletedAsync(entityType, TenantId, page, pageSize)); }
            catch (InvalidOperationException ex) { return BadRequest(new { Message = ex.Message }); }
        }

        [HttpPost("{entityType}/{id}/restore")]
        public async Task<IActionResult> Restore(string entityType, string id)
        {
            if (!CanManage()) return Forbid();
            try
            {
                await _service.RestoreAsync(entityType, id, TenantId, UserId);
                return Ok(new { Message = "Record restored." });
            }
            catch (InvalidOperationException ex) { return BadRequest(new { Message = ex.Message }); }
        }

        [HttpGet("audit")]
        public async Task<IActionResult> Audit(string? entityType = null, string? entityId = null, int take = 100)
            => CanManage() ? Ok(await _service.GetAuditAsync(entityType, entityId, TenantId, take)) : Forbid();
    }
}
