using Application.DTOs.Training;
using Application.Interfaces.Permissions;
using Application.Interfaces.Training;
using Domain.Helper;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace API.Controllers
{
    /// <summary>Training completion evaluation, certificates and trainee -> employee conversion.</summary>
    [ApiController]
    [Route("api/training-completion")]
    [Authorize]
    public class TrainingCompletionController : ControllerBase
    {
        private const string Cmp = AppFeatureConstants.TRAINING_COMPLETION;
        private const string Crt = AppFeatureConstants.TRAINING_CERTIFICATE;
        private const string Ver = AppFeatureConstants.TRAINING_CERT_VERIFY;
        private const string Cnv = AppFeatureConstants.TRAINING_CONVERSION;

        private readonly ITrainingCompletionService _s;
        private readonly IPermissionService _permissions;
        public TrainingCompletionController(ITrainingCompletionService s, IPermissionService permissions) { _s = s; _permissions = permissions; }

        private string? UserId => User.FindFirst("UserId")?.Value;
        private Task<bool> Can(string feature, string action) => _permissions.HasPermissionAsync(UserId, feature, action);
        private IActionResult Forbidden() => StatusCode(403, new { Message = "You do not have permission to perform this action.", ErrorCode = "FORBIDDEN" });

        private async Task<IActionResult> Exec(Func<Task<IActionResult>> f)
        {
            if (string.IsNullOrEmpty(User.FindFirst("TenantId")?.Value)) return Unauthorized();
            try { return await f(); }
            catch (InvalidOperationException ex) { return BadRequest(new { Message = ex.Message }); }
            catch (UnauthorizedAccessException ex) { return StatusCode(403, new { Message = ex.Message }); }
        }

        [HttpGet("lookups")]
        public Task<IActionResult> Lookups(CancellationToken ct) => Exec(async () =>
            !(await Can(Cmp, Actions.View) || await Can(Crt, Actions.View) || await Can(Cnv, Actions.View)) ? Forbidden() : Ok(await _s.GetLookupsAsync(User, ct)));

        // ---------------------------------------------------------------- completion
        [HttpGet("batch/{batchId}")]
        public Task<IActionResult> Batch(string batchId, CancellationToken ct) => Exec(async () => !await Can(Cmp, Actions.View) ? Forbidden() : Ok(await _s.BatchAsync(User, batchId, ct)));

        [HttpPost("batch/{batchId}/evaluate")]
        public Task<IActionResult> Evaluate(string batchId, CancellationToken ct) => Exec(async () => !await Can(Cmp, Actions.Edit) ? Forbidden() : Ok(await _s.EvaluateAsync(User, batchId, ct)));

        [HttpPost("{id}/trainer-approval")]
        public Task<IActionResult> Trainer(string id, [FromBody] CompletionTrainerRequest req, CancellationToken ct) => Exec(async () => !await Can(Cmp, Actions.Edit) ? Forbidden() : Ok(await _s.TrainerApprovalAsync(User, id, req, ct)));

        [HttpPost("{id}/decision")]
        public Task<IActionResult> Decide(string id, [FromBody] CompletionDecisionRequest req, CancellationToken ct) => Exec(async () => !await Can(Cmp, Actions.Approve) ? Forbidden() : Ok(await _s.DecideAsync(User, id, req, ct)));

        [HttpGet("history/{entityType}/{entityId}")]
        public Task<IActionResult> History(string entityType, string entityId, CancellationToken ct) => Exec(async () =>
        {
            var f = entityType switch { "TrainingCompletion" => Cmp, "TrainingCertificate" => Crt, "TrainingConversion" => Cnv, _ => "" };
            return f == "" || !await Can(f, Actions.View) ? Forbidden() : Ok(await _s.HistoryAsync(User, entityType, entityId, ct));
        });

        // ---------------------------------------------------------------- certificates
        [HttpGet("certificates")]
        public Task<IActionResult> Certificates([FromQuery] CertificateQuery q, CancellationToken ct) => Exec(async () => !await Can(Crt, Actions.View) ? Forbidden() : Ok(await _s.CertificatesAsync(User, q, ct)));

        [HttpGet("certificates/export")]
        public Task<IActionResult> CertificatesExport([FromQuery] CertificateQuery q, CancellationToken ct) => Exec(async () => !await Can(Crt, Actions.Export) ? Forbidden() : Ok(await _s.CertificatesExportAsync(User, q, ct)));

        [HttpGet("certificates/{id}")]
        public Task<IActionResult> GetCertificate(string id, CancellationToken ct) => Exec(async () =>
        {
            if (!await Can(Crt, Actions.View)) return Forbidden();
            var r = await _s.GetCertificateAsync(User, id, ct);
            return r == null ? NotFound(new { Message = "Certificate not found." }) : Ok(r);
        });

        [HttpGet("certificates/verify")]
        public Task<IActionResult> Verify([FromQuery] string? code, CancellationToken ct) => Exec(async () =>
        {
            if (!await Can(Ver, Actions.View)) return Forbidden();
            var r = await _s.VerifyAsync(User, code, ct);
            return r == null ? NotFound(new { Message = "No certificate matches this number or verification code." }) : Ok(r);
        });

        [HttpPost("certificates")]
        public Task<IActionResult> Issue([FromBody] CertificateIssueRequest req, CancellationToken ct) => Exec(async () => !await Can(Crt, Actions.Create) ? Forbidden() : Ok(await _s.IssueCertificateAsync(User, req, ct)));

        [HttpPost("certificates/{id}/cancel")]
        public Task<IActionResult> CancelCert(string id, [FromBody] CertificateReasonRequest req, CancellationToken ct) => Exec(async () => !await Can(Crt, Actions.Approve) ? Forbidden() : Ok(await _s.CancelCertificateAsync(User, id, req, ct)));

        [HttpPost("certificates/{id}/reissue")]
        public Task<IActionResult> Reissue(string id, [FromBody] CertificateReasonRequest req, CancellationToken ct) => Exec(async () => !await Can(Crt, Actions.Approve) ? Forbidden() : Ok(await _s.ReissueCertificateAsync(User, id, req, ct)));

        // ---------------------------------------------------------------- conversion
        [HttpGet("conversions/lookups")]
        public Task<IActionResult> ConvLookups(CancellationToken ct) => Exec(async () => !(await Can(Cnv, Actions.View) || await Can(Cnv, Actions.Create)) ? Forbidden() : Ok(await _s.ConversionLookupsAsync(User, ct)));

        [HttpGet("conversions")]
        public Task<IActionResult> Conversions([FromQuery] ConversionQuery q, CancellationToken ct) => Exec(async () => !await Can(Cnv, Actions.View) ? Forbidden() : Ok(await _s.ConversionsAsync(User, q, ct)));

        [HttpGet("conversions/preview/{traineeId}")]
        public Task<IActionResult> Preview(string traineeId, CancellationToken ct) => Exec(async () =>
        {
            if (!await Can(Cnv, Actions.Create)) return Forbidden();
            var r = await _s.PreviewConversionAsync(User, traineeId, ct);
            return r == null ? NotFound(new { Message = "Trainee not found." }) : Ok(r);
        });

        [HttpGet("conversions/{id}")]
        public Task<IActionResult> GetConversion(string id, CancellationToken ct) => Exec(async () =>
        {
            if (!await Can(Cnv, Actions.View)) return Forbidden();
            var r = await _s.GetConversionAsync(User, id, ct);
            return r == null ? NotFound(new { Message = "Conversion not found." }) : Ok(r);
        });

        [HttpPost("conversions")]
        public Task<IActionResult> Initiate([FromBody] ConversionDto dto, CancellationToken ct) => Exec(async () => !await Can(Cnv, Actions.Create) ? Forbidden() : Ok(await _s.InitiateConversionAsync(User, dto, ct)));

        [HttpPost("conversions/{id}/link")]
        public Task<IActionResult> Link(string id, [FromBody] ConversionLinkRequest req, CancellationToken ct) => Exec(async () => !await Can(Cnv, Actions.Approve) ? Forbidden() : Ok(await _s.LinkEmployeeAsync(User, id, req, ct)));

        [HttpPost("conversions/{id}/cancel")]
        public Task<IActionResult> CancelConv(string id, [FromBody] CertificateReasonRequest req, CancellationToken ct) => Exec(async () => !await Can(Cnv, Actions.Approve) ? Forbidden() : Ok(await _s.CancelConversionAsync(User, id, req, ct)));
    }
}
