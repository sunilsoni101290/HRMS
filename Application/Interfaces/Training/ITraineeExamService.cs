using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using System.Security.Claims;
using Application.DTOs.Training;

namespace Application.Interfaces.Training
{
    /// <summary>Trainee side of online exams. The trainee id is always the one resolved from the login.</summary>
    public interface ITraineeExamService
    {
        Task<TraineeExamsPage> OverviewAsync(string traineeId, string tenantId, CancellationToken ct = default);
        Task<ExamSession> StartAsync(string traineeId, string tenantId, string userId, string assessmentId, CancellationToken ct = default);
        Task SaveAnswerAsync(string traineeId, string tenantId, string assessmentId, ExamAnswerRequest req, CancellationToken ct = default);
        Task<ExamResultView> SubmitAsync(string traineeId, string tenantId, string userId, string assessmentId, ExamSubmitRequest? req, CancellationToken ct = default);
        Task<ExamResultView> ResultAsync(string traineeId, string tenantId, string assessmentId, CancellationToken ct = default);
    }

    /// <summary>HR / trainer side: questions, exam settings, attempts.</summary>
    public interface ITrainingExamAdminService
    {
        Task<List<ExamAssessmentRow>> AssessmentsAsync(ClaimsPrincipal user, string? search, CancellationToken ct = default);
        Task<ExamAdminDto> GetAsync(ClaimsPrincipal user, string assessmentId, CancellationToken ct = default);
        Task SaveConfigAsync(ClaimsPrincipal user, ExamConfigDto dto, CancellationToken ct = default);
        Task<string> SaveQuestionAsync(ClaimsPrincipal user, ExamQuestionDto dto, CancellationToken ct = default);
        Task DeleteQuestionAsync(ClaimsPrincipal user, string questionId, CancellationToken ct = default);
        Task ResetAttemptAsync(ClaimsPrincipal user, string attemptId, CancellationToken ct = default);
    }
}
