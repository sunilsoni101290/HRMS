using System.Collections.Generic;
using System.Security.Claims;
using System.Threading;
using System.Threading.Tasks;
using Application.DTOs.Training;

namespace Application.Interfaces.Training
{
    public interface ITrainingCompletionService
    {
        Task<OpsLookups> GetLookupsAsync(ClaimsPrincipal user, CancellationToken ct = default);

        Task<CompletionBatchDto> BatchAsync(ClaimsPrincipal user, string batchId, CancellationToken ct = default);
        Task<TrainingActionResult> EvaluateAsync(ClaimsPrincipal user, string batchId, CancellationToken ct = default);
        Task<TrainingActionResult> TrainerApprovalAsync(ClaimsPrincipal user, string completionId, CompletionTrainerRequest req, CancellationToken ct = default);
        Task<TrainingActionResult> DecideAsync(ClaimsPrincipal user, string completionId, CompletionDecisionRequest req, CancellationToken ct = default);

        Task<CertificateListResult> CertificatesAsync(ClaimsPrincipal user, CertificateQuery q, CancellationToken ct = default);
        Task<List<CertificateDto>> CertificatesExportAsync(ClaimsPrincipal user, CertificateQuery q, CancellationToken ct = default);
        Task<CertificateDto?> GetCertificateAsync(ClaimsPrincipal user, string id, CancellationToken ct = default);
        Task<CertificateDto?> VerifyAsync(ClaimsPrincipal user, string? numberOrCode, CancellationToken ct = default);
        Task<TrainingActionResult> IssueCertificateAsync(ClaimsPrincipal user, CertificateIssueRequest req, CancellationToken ct = default);
        Task<TrainingActionResult> CancelCertificateAsync(ClaimsPrincipal user, string id, CertificateReasonRequest req, CancellationToken ct = default);
        Task<TrainingActionResult> ReissueCertificateAsync(ClaimsPrincipal user, string id, CertificateReasonRequest req, CancellationToken ct = default);

        Task<ConversionLookups> ConversionLookupsAsync(ClaimsPrincipal user, CancellationToken ct = default);
        Task<ConversionListResult> ConversionsAsync(ClaimsPrincipal user, ConversionQuery q, CancellationToken ct = default);
        Task<ConversionDto?> GetConversionAsync(ClaimsPrincipal user, string id, CancellationToken ct = default);
        Task<ConversionDto?> PreviewConversionAsync(ClaimsPrincipal user, string traineeId, CancellationToken ct = default);
        Task<TrainingActionResult> InitiateConversionAsync(ClaimsPrincipal user, ConversionDto dto, CancellationToken ct = default);
        Task<TrainingActionResult> LinkEmployeeAsync(ClaimsPrincipal user, string id, ConversionLinkRequest req, CancellationToken ct = default);
        Task<TrainingActionResult> CancelConversionAsync(ClaimsPrincipal user, string id, CertificateReasonRequest req, CancellationToken ct = default);
        Task<List<TraineeHistoryItem>> HistoryAsync(ClaimsPrincipal user, string entityType, string entityId, CancellationToken ct = default);
    }
}
