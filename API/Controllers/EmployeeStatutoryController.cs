using API.Filters;
using Application.DTOs.Statutory;
using Application.Interfaces.Permissions;
using Application.Interfaces.Statutory;
using Domain.Helper;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace API.Controllers
{
    /// <summary>
    /// Employee statutory identification (UAN / PF Member ID / ESIC IP). Gated on the EMPLOYEE_STATUTORY feature:
    /// View = masked data, Edit = reveal plain identifiers + change them, Create = first-time entry, Approve = verify + legacy import,
    /// Export = masked register export. Plain identifiers are never returned by list/report/payroll endpoints.
    /// </summary>
    [ApiController]
    [Route("api/employee-statutory")]
    [Authorize]
    public class EmployeeStatutoryController : ControllerBase
    {
        private const string F = AppFeatureConstants.EMPLOYEE_STATUTORY;

        private readonly IEmployeeStatutoryService _service;
        private readonly IPermissionService _permissions;

        public EmployeeStatutoryController(IEmployeeStatutoryService service, IPermissionService permissions)
        {
            _service = service;
            _permissions = permissions;
        }

        private string? UserId => User.FindFirst("UserId")?.Value;
        private string? Tenant => User.FindFirst("TenantId")?.Value;

        private IActionResult Fail(string message) => BadRequest(new { Message = message });

        private Task<bool> Can(string action) => _permissions.HasPermissionAsync(UserId, F, action);

        // ---- one employee ----

        [HttpGet("{employeeId}")]
        [PermissionAuthorize(F, Actions.View)]
        public async Task<IActionResult> Get(string employeeId, [FromQuery] bool reveal = false)
        {
            // Only a user who may edit statutory data can see the plain identifiers.
            var allowReveal = reveal && await Can(Actions.Edit);
            if (allowReveal) await _service.LogRevealAsync(employeeId, Tenant, UserId);
            return Ok(await _service.GetAsync(employeeId, allowReveal));
        }

        [HttpGet("{employeeId}/pf-history")]
        [PermissionAuthorize(F, Actions.View)]
        public async Task<IActionResult> PfHistory(string employeeId, [FromQuery] bool reveal = false)
        {
            var allowReveal = reveal && await Can(Actions.Edit);
            return Ok(await _service.GetPFHistoryAsync(employeeId, allowReveal));
        }

        [HttpGet("{employeeId}/audit")]
        [PermissionAuthorize(F, Actions.View)]
        public async Task<IActionResult> Audit(string employeeId) => Ok(await _service.GetAuditAsync(employeeId));

        public class ValidateRequest
        {
            public string? EmployeeId { get; set; }
            public EmployeeStatutoryInputDto Input { get; set; } = new();
        }

        /// <summary>Dry-run of every rule (format, uniqueness, dates) - lets the Employee form reject bad data BEFORE the employee is saved.</summary>
        [HttpPost("validate")]
        [Authorize]
        public async Task<IActionResult> Validate([FromBody] ValidateRequest request)
        {
            if (!await Can(Actions.Create) && !await Can(Actions.Edit)) return Forbid();
            var errors = await _service.ValidateAsync(request.EmployeeId, Tenant, request.Input, await Can(Actions.Approve));
            return Ok(errors);
        }

        [HttpPut("{employeeId}")]
        [Authorize]
        public async Task<IActionResult> Save(string employeeId, [FromBody] EmployeeStatutoryInputDto input)
        {
            var existing = await _service.GetAsync(employeeId, reveal: false);
            // first entry needs Create, changing an existing record needs Edit
            if (!await Can(existing.Exists ? Actions.Edit : Actions.Create)) return Forbid();

            try
            {
                var saved = await _service.SaveAsync(employeeId, Tenant, UserId ?? "system", input, await Can(Actions.Approve));
                return Ok(saved);
            }
            catch (InvalidOperationException ex)
            {
                return Fail(ex.Message);
            }
        }

        // ---- register / compliance ----

        [HttpGet("report")]
        [PermissionAuthorize(F, Actions.View)]
        public async Task<IActionResult> Report([FromQuery] EmployeeStatutoryFilterDto filter) =>
            Ok(await _service.SearchAsync(Tenant, filter));

        [HttpGet("summary")]
        [PermissionAuthorize(F, Actions.View)]
        public async Task<IActionResult> Summary() => Ok(await _service.GetSummaryAsync(Tenant));

        /// <summary>
        /// Eligibility / identification reference for payroll, PF, ESIC and compliance reports (comma-separated employee ids, as-of date).
        /// Masked identifiers only. It states whether PF / ESIC is explicitly applicable - it does not calculate any contribution.
        /// </summary>
        [HttpGet("payroll-reference")]
        [PermissionAuthorize(F, Actions.View)]
        public async Task<IActionResult> PayrollReference([FromQuery] string employeeIds, [FromQuery] DateTime? asOf)
        {
            var ids = (employeeIds ?? string.Empty).Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            if (ids.Length == 0) return Fail("employeeIds is required.");
            if (ids.Length > 2000) return Fail("Too many employees in one request (max 2000).");
            var map = await _service.GetPayrollReferencesAsync(ids, asOf ?? DateTime.Today, includePlainIdentifiers: false);
            return Ok(map.Values);
        }

        /// <summary>Copies existing PF / ESIC numbers into the new statutory records. commit=false previews only.</summary>
        [HttpPost("backfill-legacy")]
        [PermissionAuthorize(F, Actions.Approve)]
        public async Task<IActionResult> BackfillLegacy([FromQuery] bool commit = false) =>
            Ok(await _service.BackfillFromLegacyAsync(Tenant, UserId ?? "system", commit));
    }
}
