using API.Filters;
using Application.DTOs.EmployeeProfile;
using Application.Interfaces.EmployeeInterface;
using Application.Interfaces.Permissions;
using Domain.Helper;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace API.Controllers
{
    /// <summary>
    /// Employee Profile dashboard data, one small endpoint per tab. Gated per section: EMPLOYEE (View / Edit) for the header, personal, contact,
    /// KYC and history; SALARY_STRUCTURE (View) for payroll; ATTENDANCE (View) for attendance. Full Aadhaar / PAN need Edit and are audited.
    /// </summary>
    [ApiController]
    [Route("api/employee-profile")]
    [Authorize]
    public class EmployeeProfileController : ControllerBase
    {
        private const string F = AppFeatureConstants.EMPLOYEE;
        private readonly IEmployeeProfileService _service;
        private readonly IPermissionService _permissions;

        public EmployeeProfileController(IEmployeeProfileService service, IPermissionService permissions)
        {
            _service = service;
            _permissions = permissions;
        }

        private string? UserId => User.FindFirst("UserId")?.Value;
        private string? Tenant => User.FindFirst("TenantId")?.Value;
        private IActionResult Fail(string m) => BadRequest(new { Message = m });
        private Task<bool> Can(string feature, string action) => _permissions.HasPermissionAsync(UserId, feature, action);

        [HttpGet("{id}/summary")]
        [PermissionAuthorize(F, Actions.View)]
        public async Task<IActionResult> Summary(string id, CancellationToken ct)
        {
            var s = await _service.GetSummaryAsync(id, Tenant, ct);
            if (s == null) return NotFound(new { Message = "Employee not found." });
            s.CanChangeStatus = await Can(F, Actions.Edit);
            return Ok(s);
        }

        [HttpGet("{id}/extras")]
        [PermissionAuthorize(F, Actions.View)]
        public async Task<IActionResult> Extras(string id, CancellationToken ct)
        {
            var mask = !await Can(F, Actions.Edit);
            var r = await _service.GetExtrasAsync(id, Tenant, mask, ct);
            return r == null ? NotFound(new { Message = "Employee not found." }) : Ok(r);
        }

        [HttpPut("{id}/personal")]
        [PermissionAuthorize(F, Actions.Edit)]
        public async Task<IActionResult> SavePersonal(string id, [FromBody] ProfilePersonalDto dto, CancellationToken ct)
        {
            try { await _service.SavePersonalAsync(id, dto, Tenant, UserId, ct); return Ok(new { Success = true }); }
            catch (InvalidOperationException ex) { return Fail(ex.Message); }
        }

        [HttpPut("{id}/contact")]
        [PermissionAuthorize(F, Actions.Edit)]
        public async Task<IActionResult> SaveContact(string id, [FromBody] ProfileContactDto dto, CancellationToken ct)
        {
            try { await _service.SaveContactAsync(id, dto, Tenant, UserId, ct); return Ok(new { Success = true }); }
            catch (InvalidOperationException ex) { return Fail(ex.Message); }
        }

        [HttpPost("{id}/status")]
        [PermissionAuthorize(F, Actions.Edit)]
        public async Task<IActionResult> ChangeStatus(string id, [FromBody] ChangeStatusRequest dto, CancellationToken ct)
        {
            try { await _service.ChangeStatusAsync(id, dto, Tenant, UserId, ct); return Ok(new { Success = true }); }
            catch (InvalidOperationException ex) { return Fail(ex.Message); }
        }

        [HttpGet("{id}/kyc")]
        [PermissionAuthorize(F, Actions.View)]
        public async Task<IActionResult> Kyc(string id, CancellationToken ct) => Ok(await _service.GetKycAsync(id, Tenant, ct));

        [HttpPost("{id}/kyc/{key}/reveal")]
        [PermissionAuthorize(F, Actions.Edit)]
        public async Task<IActionResult> RevealKyc(string id, string key, CancellationToken ct)
        {
            var v = await _service.RevealKycAsync(id, key, Tenant, UserId, ct);
            return v == null ? NotFound(new { Message = "No value on file." }) : Ok(new { Number = v });
        }

        [HttpGet("{id}/attendance")]
        [PermissionAuthorize(AppFeatureConstants.ATTENDANCE, Actions.View)]
        public async Task<IActionResult> Attendance(string id, [FromQuery] int? year, [FromQuery] int? month, CancellationToken ct)
            => Ok(await _service.GetAttendanceAsync(id, Tenant, year ?? DateTime.Today.Year, month ?? DateTime.Today.Month, ct));

        [HttpGet("{id}/payroll")]
        [PermissionAuthorize(AppFeatureConstants.SALARY_STRUCTURE, Actions.View)]
        public async Task<IActionResult> Payroll(string id, CancellationToken ct) => Ok(await _service.GetPayrollAsync(id, Tenant, ct));

        [HttpGet("{id}/history")]
        [PermissionAuthorize(F, Actions.View)]
        public async Task<IActionResult> History(string id, [FromQuery] int take = 100, CancellationToken ct = default)
            => Ok(await _service.GetHistoryAsync(id, Tenant, take, ct));
    }
}
