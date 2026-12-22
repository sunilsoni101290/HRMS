using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Application.DTOs.Training;

namespace Application.Interfaces.Training
{
    /// <summary>Trainee Self Service Portal - Phase 6: own feedback, completion progress and certificates. The trainee id is always the one resolved from the login.</summary>
    public interface ITraineeOutcomeService
    {
        Task<List<TraineeFeedbackItem>> FeedbackAsync(string traineeId, string tenantId, CancellationToken ct = default);
        Task SaveFeedbackAsync(string traineeId, string tenantId, string userId, TraineeFeedbackSave req, CancellationToken ct = default);
        Task<TraineeCertificationPage> CertificationAsync(string traineeId, string tenantId, CancellationToken ct = default);
        Task<CertificateDto> CertificateAsync(string traineeId, string tenantId, string certificateId, CancellationToken ct = default);
    }
}
