using API.Filters;
using Application.DTOs.Employee;
using Application.DTOs.EmployeeDocuments;
using Application.Interfaces.EmployeeInterface;
using Application.Interfaces.Permissions;
using Domain.Helper;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using static Domain.Enums.EnumExtensions;

namespace API.Controllers
{
    /// <summary>
    /// Employee documents. Every endpoint is gated on the EMPLOYEE_DOCUMENT feature (View / Create / Edit / Delete / Approve / Export);
    /// self-service users reach only their own documents. Full document numbers are returned only to users who can edit, and
    /// every reveal, download, bulk change and delete is written to the document audit trail.
    /// </summary>
    [Route("api/[controller]")]
    [ApiController]
    [Authorize]
    public class EmployeeDocumentController : ControllerBase
    {
        private const string F = AppFeatureConstants.EMPLOYEE_DOCUMENT;
        private const int MaxBulk = 2000;

        private readonly IEmployeeDocumentService _service;
        private readonly IPermissionService _permissions;

        public EmployeeDocumentController(IEmployeeDocumentService employeeDocumentService, IPermissionService permissions)
        {
            _service = employeeDocumentService;
            _permissions = permissions;
        }

        private string? UserId => User.FindFirst("UserId")?.Value;
        private string? Tenant => User.FindFirst("TenantId")?.Value;
        private Task<bool> Can(string action) => _permissions.HasPermissionAsync(UserId, F, action);
        private IActionResult Fail(string message) => BadRequest(new { Message = message });

        private async Task<bool> IsOwnerAsync(string? employeeId)
        {
            if (string.IsNullOrEmpty(employeeId)) return false;
            return employeeId == await _service.GetEmployeeIdForUserAsync(UserId);
        }

        private async Task<EmployeeDocumentDto> ShapeAsync(EmployeeDocumentDto dto)
        {
            // the full number is for editors and the owner; everyone else sees the masked form
            if (!(await Can(Actions.Edit)) && !(await IsOwnerAsync(dto.EmployeeId)))
                dto.DocumentNumber = dto.DocumentNumberMasked;
            return dto;
        }

        #region Register (server-side)

        [HttpGet("search")]
        [PermissionAuthorize(F, Actions.View)]
        public async Task<IActionResult> Search([FromQuery] EmployeeDocumentFilterDto filter, CancellationToken ct)
            => Ok(await _service.SearchAsync(filter, Tenant, null, ct));

        /// <summary>The caller's own documents (self-service).</summary>
        [HttpGet("my")]
        public async Task<IActionResult> My([FromQuery] EmployeeDocumentFilterDto filter, CancellationToken ct)
        {
            var emp = await _service.GetEmployeeIdForUserAsync(UserId, ct);
            if (string.IsNullOrEmpty(emp)) return Ok(new PagedDocumentsDto());
            return Ok(await _service.SearchAsync(filter, Tenant, emp, ct));
        }

        [HttpGet("summary")]
        [PermissionAuthorize(F, Actions.View)]
        public async Task<IActionResult> Summary([FromQuery] int days = 30, CancellationToken ct = default)
            => Ok(await _service.GetSummaryAsync(Tenant, days, ct));

        [HttpGet("templates")]
        [PermissionAuthorize(F, Actions.View)]
        public async Task<IActionResult> Templates([FromQuery] int days = 30, CancellationToken ct = default)
            => Ok(await _service.GetTemplatesAsync(Tenant, days, ct));

        public class IdsRequest { public List<string> Ids { get; set; } = new(); }

        /// <summary>Rows (masked) for a set of ids: export of selected records, ZIP manifest.</summary>
        [HttpPost("by-ids")]
        [PermissionAuthorize(F, Actions.View)]
        public async Task<IActionResult> ByIds([FromBody] IdsRequest req, CancellationToken ct)
        {
            if (req.Ids.Count == 0) return Fail("No documents selected.");
            if (req.Ids.Count > MaxBulk) return Fail($"Select at most {MaxBulk} documents.");
            return Ok(await _service.GetByIdsAsync(req.Ids, Tenant, ct));
        }

        #endregion

        #region CRUD

        [HttpGet]
        [PermissionAuthorize(F, Actions.View)]
        public async Task<IActionResult> GetAll() => Ok(await _service.GetAllAsync());

        [HttpGet("{id}")]
        public async Task<IActionResult> GetById(string id)
        {
            var result = await _service.GetByIdAsync(id);
            if (result == null) return NotFound();
            if (!(await Can(Actions.View)) && !(await IsOwnerAsync(result.EmployeeId))) return Forbid();
            return Ok(await ShapeAsync(result));
        }

        [HttpGet("employee/{employeeId}")]
        public async Task<IActionResult> GetByEmployee(string employeeId)
        {
            if (!(await Can(Actions.View)) && !(await IsOwnerAsync(employeeId))) return Forbid();
            var list = await _service.GetByEmployeeAsync(employeeId);
            foreach (var d in list) await ShapeAsync(d);
            return Ok(list);
        }

        [HttpGet("document-type/{documentType}")]
        [PermissionAuthorize(F, Actions.View)]
        public async Task<IActionResult> GetByDocumentType(EmployeeDocumentType documentType)
            => Ok(await _service.GetByDocumentTypeAsync(documentType));

        [HttpPost]
        [PermissionAuthorize(F, Actions.Create)]
        public async Task<IActionResult> Create([FromBody] EmployeeDocumentDto dto)
        {
            if (!ModelState.IsValid) return BadRequest(ModelState);
            dto.TenantId = Tenant ?? dto.TenantId;
            dto.CreatedBy = UserId ?? dto.CreatedBy;
            // only an approver may create a document as Verified / Rejected
            if (!await Can(Actions.Approve)) dto.VerificationStatus = null;
            try { return Ok(await _service.CreateAsync(dto)); }
            catch (InvalidOperationException ex) { return Fail(ex.Message); }
        }

        [HttpPut("{id}")]
        [PermissionAuthorize(F, Actions.Edit)]
        public async Task<IActionResult> Update(string id, [FromBody] EmployeeDocumentDto dto)
        {
            if (!ModelState.IsValid) return BadRequest(ModelState);
            dto.ModifiedBy = UserId ?? dto.ModifiedBy;
            if (!await Can(Actions.Approve)) dto.VerificationStatus = null;
            try
            {
                var r = await _service.UpdateAsync(id, dto);
                return r == null ? NotFound() : Ok(r);
            }
            catch (InvalidOperationException ex) { return Fail(ex.Message); }
        }

        [HttpDelete("{id}")]
        [PermissionAuthorize(F, Actions.Delete)]
        public async Task<IActionResult> Delete(string id)
        {
            var result = await _service.DeleteAsync(id);
            return result ? Ok(result) : NotFound();
        }

        #endregion

        #region Verification

        [HttpPost("{id}/verify")]
        [PermissionAuthorize(F, Actions.Approve)]
        public async Task<IActionResult> Verify(string id, [FromQuery] string? verifiedBy, [FromQuery] string? remarks)
            => Ok(await _service.VerifyDocumentAsync(id, UserId ?? verifiedBy ?? "", remarks));

        [HttpPost("{id}/unverify")]
        [PermissionAuthorize(F, Actions.Approve)]
        public async Task<IActionResult> UnVerify(string id) => Ok(await _service.UnVerifyDocumentAsync(id));

        #endregion

        #region Expiry

        [HttpGet("expired")]
        [PermissionAuthorize(F, Actions.View)]
        public async Task<IActionResult> GetExpiredDocuments() => Ok(await _service.GetExpiredDocumentsAsync());

        [HttpGet("expiring/{days}")]
        [PermissionAuthorize(F, Actions.View)]
        public async Task<IActionResult> GetExpiringDocuments(int days) => Ok(await _service.GetExpiringDocumentsAsync(days));

        [HttpGet("exists")]
        [PermissionAuthorize(F, Actions.View)]
        public async Task<IActionResult> DocumentExists(string employeeId, EmployeeDocumentType documentType)
            => Ok(await _service.DocumentExistsAsync(employeeId, documentType));

        #endregion

        #region Bulk operations

        private IActionResult? CheckIds(List<string>? ids)
        {
            if (ids == null || ids.Count == 0) return Fail("No documents selected.");
            if (ids.Count > MaxBulk) return Fail($"Select at most {MaxBulk} documents per operation.");
            return null;
        }

        [HttpPost("bulk/update")]
        [PermissionAuthorize(F, Actions.Edit)]
        public async Task<IActionResult> BulkUpdate([FromBody] BulkDocumentRequestDto req, CancellationToken ct)
        {
            if (CheckIds(req.Ids) is { } bad) return bad;
            // verification is an approval decision, not a field edit
            if (!string.IsNullOrWhiteSpace(req.Fields?.VerificationStatus) && !await Can(Actions.Approve))
                return StatusCode(403, new { Message = "You do not have permission to change verification status." });
            try { return Ok(await _service.BulkUpdateAsync(req, Tenant, UserId, ct)); }
            catch (InvalidOperationException ex) { return Fail(ex.Message); }
        }

        [HttpPost("bulk/delete")]
        [PermissionAuthorize(F, Actions.Delete)]
        public async Task<IActionResult> BulkDelete([FromBody] BulkDocumentRequestDto req, CancellationToken ct)
        {
            if (CheckIds(req.Ids) is { } bad) return bad;
            return Ok(await _service.BulkDeleteAsync(req, Tenant, UserId, ct));
        }

        [HttpPost("bulk/reminders")]
        [PermissionAuthorize(F, Actions.Edit)]
        public async Task<IActionResult> Reminders([FromBody] IdsRequest req, CancellationToken ct)
        {
            if (CheckIds(req.Ids) is { } bad) return bad;
            try { return Ok(await _service.SendRemindersAsync(req.Ids, Tenant, UserId, ct)); }
            catch (InvalidOperationException ex) { return Fail(ex.Message); }
        }

        public class ValidateUploadRequest { public List<ValidateUploadItemDto> Items { get; set; } = new(); }

        [HttpPost("bulk/validate-upload")]
        [PermissionAuthorize(F, Actions.Create)]
        public async Task<IActionResult> ValidateUpload([FromBody] ValidateUploadRequest req, CancellationToken ct)
        {
            if (req.Items.Count == 0) return Fail("Nothing to validate.");
            if (req.Items.Count > MaxBulk) return Fail($"At most {MaxBulk} files per upload.");
            return Ok(await _service.ValidateUploadAsync(req.Items, Tenant, ct));
        }

        [HttpPost("bulk/create")]
        [PermissionAuthorize(F, Actions.Create)]
        public async Task<IActionResult> BulkCreate([FromBody] BulkCreateRequestDto req, CancellationToken ct)
        {
            if (req.Items.Count == 0) return Fail("Nothing to create.");
            if (req.Items.Count > 100) return Fail("At most 100 files per request.");
            var canApprove = await Can(Actions.Approve);
            if (!canApprove) foreach (var i in req.Items) i.VerificationStatus = null;
            return Ok(await _service.BulkCreateAsync(req, Tenant, UserId, ct));
        }

        #endregion

        #region Sensitive access / audit

        /// <summary>The full document number. Edit permission required; the access is written to the audit trail.</summary>
        [HttpPost("{id}/reveal")]
        [PermissionAuthorize(F, Actions.Edit)]
        public async Task<IActionResult> Reveal(string id, CancellationToken ct)
        {
            var number = await _service.RevealNumberAsync(id, Tenant, UserId, ct);
            return number == null ? NotFound() : Ok(new { Number = number });
        }

        public class LogRequest
        {
            public List<string> Ids { get; set; } = new();
            public string Action { get; set; } = "";
            public string? Details { get; set; }
        }

        private static readonly HashSet<string> LoggableActions = new(StringComparer.Ordinal) { "Viewed", "Downloaded", "BulkDownloaded" };

        [HttpPost("log")]
        public async Task<IActionResult> Log([FromBody] LogRequest req, CancellationToken ct)
        {
            if (!LoggableActions.Contains(req.Action)) return Fail("Unsupported action.");
            if (req.Ids.Count == 0 || req.Ids.Count > MaxBulk) return Fail("Invalid selection.");
            if (req.Action == "BulkDownloaded" && !await Can(Actions.Export)) return StatusCode(403, new { Message = "Export permission required." });
            if (req.Action != "BulkDownloaded" && !await Can(Actions.View))
            {
                // self-service: allowed only for the caller's own documents
                var emp = await _service.GetEmployeeIdForUserAsync(UserId, ct);
                var mine = (await _service.GetByIdsAsync(req.Ids, Tenant, ct)).All(d => d.EmployeeId == emp);
                if (!mine) return Forbid();
            }
            await _service.LogAsync(req.Ids, req.Action, req.Details, Tenant, UserId, ct);
            return Ok(new { Logged = req.Ids.Count });
        }

        [HttpGet("{id}/audit")]
        [PermissionAuthorize(F, Actions.View)]
        public async Task<IActionResult> Audit(string id, CancellationToken ct) => Ok(await _service.GetAuditAsync(id, Tenant, ct));

        #endregion
    }
}
