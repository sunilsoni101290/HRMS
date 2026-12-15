using Application.DTOs.Payroll;
using Application.Interfaces.Payroll;
using API.Filters;
using Domain.Helper;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace API.Controllers
{
    /// <summary>Advanced salary component master (same SalaryComponents table). Gated on SALARY_COMPONENT.</summary>
    [ApiController]
    [Route("api/component-master")]
    [Authorize]
    public class ComponentMasterController : ControllerBase
    {
        private const string F = AppFeatureConstants.SALARY_COMPONENT;
        private readonly IComponentMasterService _service;
        public ComponentMasterController(IComponentMasterService service) => _service = service;
        private string UserId => User.FindFirst("UserId")?.Value ?? "";
        private string? TenantId => User.FindFirst("TenantId")?.Value;

        [HttpGet, PermissionAuthorize(F, Actions.View)]
        public async Task<IActionResult> List() => Ok(await _service.GetAllAsync());

        [HttpGet("{id}"), PermissionAuthorize(F, Actions.View)]
        public async Task<IActionResult> Get(string id)
        {
            var r = await _service.GetAsync(id);
            return r == null ? NotFound(new { Message = "Component not found." }) : Ok(r);
        }

        [HttpGet("formula-names"), PermissionAuthorize(F, Actions.View)]
        public async Task<IActionResult> Names() => Ok(await _service.FormulaNamesAsync(TenantId));

        [HttpPost, PermissionAuthorize(F, Actions.Edit)]
        public async Task<IActionResult> Save([FromBody] ComponentMasterDto dto)
        {
            dto.TenantId = TenantId; dto.CreatedBy = UserId; dto.ModifiedBy = UserId;
            try { return Ok(new { Id = await _service.SaveAsync(dto) }); }
            catch (InvalidOperationException ex) { return BadRequest(new { Message = ex.Message }); }
        }

        [HttpPost("validate"), PermissionAuthorize(F, Actions.View)]
        public async Task<IActionResult> Validate([FromBody] ComponentMasterDto dto) { dto.TenantId = TenantId; return Ok(await _service.ValidateAsync(dto)); }

        [HttpPost("test-formula"), PermissionAuthorize(F, Actions.View)]
        public async Task<IActionResult> TestFormula([FromBody] FormulaTestRequest r)
        {
            try { return Ok(new { Result = await _service.TestFormulaAsync(r.Formula ?? "", r.Values ?? new()) }); }
            catch (Exception ex) when (ex is FormatException || ex is DivideByZeroException) { return BadRequest(new { Message = ex.Message }); }
        }

        [HttpPost("{id}/active/{active:bool}"), PermissionAuthorize(F, Actions.Edit)]
        public async Task<IActionResult> Active(string id, bool active)
        {
            try { await _service.SetActiveAsync(id, active, UserId); return Ok(new { Message = "Updated." }); }
            catch (InvalidOperationException ex) { return BadRequest(new { Message = ex.Message }); }
        }

        [HttpDelete("{id}"), PermissionAuthorize(F, Actions.Delete)]
        public async Task<IActionResult> Delete(string id)
        {
            try { await _service.DeleteAsync(id, UserId); return Ok(new { Message = "Deleted." }); }
            catch (InvalidOperationException ex) { return BadRequest(new { Message = ex.Message }); }
        }
    }

    public class FormulaTestRequest
    {
        public string? Formula { get; set; }
        public Dictionary<string, decimal>? Values { get; set; }
    }
}
