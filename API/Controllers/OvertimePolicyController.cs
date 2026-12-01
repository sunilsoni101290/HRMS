using Application.DTOs.Overtime;
using Application.Interfaces.Overtime;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace API.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    [Authorize]
    public class OvertimePolicyController : ControllerBase
    {
        private readonly IOvertimePolicyService _service;
        public OvertimePolicyController(IOvertimePolicyService service) { _service = service; }

        private string? TenantId => User.FindFirst("TenantId")?.Value;
        private string? ActingUserId => User.FindFirst("UserId")?.Value;

        [HttpGet]
        public async Task<IActionResult> Get([FromQuery] string? companyId)
            => Ok(await _service.GetEffectiveAsync(TenantId!, companyId));

        [HttpPut]
        public async Task<IActionResult> Save([FromBody] OvertimePolicyDto dto)
        {
            try { return Ok(await _service.SaveAsync(dto, TenantId!, ActingUserId!)); }
            catch (UnauthorizedAccessException ex) { return StatusCode(403, new { Message = ex.Message }); }
            catch (Exception ex) { return BadRequest(new { Message = ex.Message }); }
        }
    }
}
