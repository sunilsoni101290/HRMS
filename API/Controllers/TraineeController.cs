using Application.DTOs.Training;
using Application.Interfaces.Permissions;
using Application.Interfaces.Training;
using Domain.Helper;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace API.Controllers
{
    /// <summary>
    /// Trainee registration API. Gated server-side per action (registration / list / status / documents are separate
    /// features); tenant, user and branch scope always come from the JWT, never from the request.
    /// </summary>
    [ApiController]
    [Route("api/trainees")]
    [Authorize]
    public class TraineeController : ControllerBase
    {
        private const string Reg = AppFeatureConstants.TRAINEE_REGISTRATION;
        private const string List_ = AppFeatureConstants.TRAINEE_LIST;
        private const string Status = AppFeatureConstants.TRAINEE_STATUS;
        private const string Docs = AppFeatureConstants.TRAINEE_DOCUMENTS;

        private readonly ITraineeService _service;
        private readonly IPermissionService _permissions;
        public TraineeController(ITraineeService service, IPermissionService permissions) { _service = service; _permissions = permissions; }

        private string? UserId => User.FindFirst("UserId")?.Value;
        private Task<bool> Can(string feature, string action) => _permissions.HasPermissionAsync(UserId, feature, action);
        private async Task<bool> CanAny(params (string Feature, string Action)[] options)
        {
            foreach (var o in options) if (await Can(o.Feature, o.Action)) return true;
            return false;
        }
        private IActionResult Forbidden() => StatusCode(403, new { Message = "You do not have permission to perform this action.", ErrorCode = "FORBIDDEN" });

        private async Task<IActionResult> Run(Func<Task<IActionResult>> f)
        {
            if (string.IsNullOrEmpty(User.FindFirst("TenantId")?.Value)) return Unauthorized();
            try { return await f(); }
            catch (InvalidOperationException ex) { return BadRequest(new { Message = ex.Message }); }
            catch (UnauthorizedAccessException ex) { return StatusCode(403, new { Message = ex.Message }); }
        }

        [HttpGet]
        public Task<IActionResult> List([FromQuery] TraineeListQuery q, CancellationToken ct) => Run(async () =>
            !await CanAny((List_, Actions.View), (Status, Actions.View)) ? Forbidden() : Ok(await _service.ListAsync(User, q, ct)));

        [HttpGet("export")]
        public Task<IActionResult> Export([FromQuery] TraineeListQuery q, CancellationToken ct) => Run(async () =>
            !await Can(List_, Actions.Export) ? Forbidden() : Ok(await _service.ExportAsync(User, q, ct)));

        [HttpGet("{id}")]
        public Task<IActionResult> Get(string id, CancellationToken ct) => Run(async () =>
        {
            if (!await CanAny((List_, Actions.View), (Status, Actions.View), (Reg, Actions.Create))) return Forbidden();
            var r = await _service.GetAsync(User, id, ct);
            if (r == null) return NotFound(new { Message = "Trainee not found." });
            if (!await Can(Docs, Actions.View)) r.Documents = new();   // document list is sensitive: own permission
            return Ok(r);
        });

        /// <summary>Create (no Id; Trainee Registration > Create) or update (Trainee List > Edit).</summary>
        [HttpPost]
        public Task<IActionResult> Save([FromBody] TraineeDto dto, CancellationToken ct) => Run(async () =>
        {
            bool isNew = string.IsNullOrEmpty(dto?.Id);
            if (!await Can(isNew ? Reg : List_, isNew ? Actions.Create : Actions.Edit)) return Forbidden();
            return Ok(await _service.SaveAsync(User, dto!, ct));
        });

        [HttpPost("{id}/delete")]
        public Task<IActionResult> Delete(string id, CancellationToken ct) => Run(async () =>
        {
            if (!await Can(List_, Actions.Delete)) return Forbidden();
            await _service.DeleteAsync(User, id, ct);
            return Ok(new { Message = "Trainee deleted." });
        });

        [HttpPost("{id}/status")]
        public Task<IActionResult> ChangeStatus(string id, [FromBody] TraineeStatusChangeRequest body, CancellationToken ct) => Run(async () =>
        {
            if (!await Can(Status, Actions.Edit)) return Forbidden();
            await _service.ChangeStatusAsync(User, id, body, ct);
            return Ok(new { Message = "Status updated." });
        });

        [HttpGet("{id}/history")]
        public Task<IActionResult> History(string id, CancellationToken ct) => Run(async () =>
            !await CanAny((List_, Actions.View), (Status, Actions.View)) ? Forbidden() : Ok(await _service.GetHistoryAsync(User, id, ct)));

        // ---------------------------------------------------------------- documents (sensitive: own feature)

        [HttpPost("{id}/documents")]
        public Task<IActionResult> AddDocument(string id, [FromBody] TraineeDocumentDto doc, CancellationToken ct) => Run(async () =>
        {
            if (!await CanAny((Docs, Actions.Create), (Reg, Actions.Create))) return Forbidden();
            return Ok(await _service.AddDocumentAsync(User, id, doc, ct));
        });

        [HttpGet("{id}/documents/{documentId}")]
        public Task<IActionResult> GetDocument(string id, string documentId, CancellationToken ct) => Run(async () =>
        {
            if (!await Can(Docs, Actions.View)) return Forbidden();
            var d = await _service.GetDocumentAsync(User, id, documentId, ct);
            return d == null ? NotFound(new { Message = "Document not found." }) : Ok(d);
        });

        [HttpPost("{id}/documents/{documentId}/delete")]
        public Task<IActionResult> DeleteDocument(string id, string documentId, CancellationToken ct) => Run(async () =>
        {
            if (!await Can(Docs, Actions.Delete)) return Forbidden();
            await _service.DeleteDocumentAsync(User, id, documentId, ct);
            return Ok(new { Message = "Document deleted." });
        });
    }
}
