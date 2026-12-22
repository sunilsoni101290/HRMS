using Application.DTOs.Ess;
using Application.DTOs.Performance;

namespace Application.Interfaces.Performance
{
    /// <summary>
    /// Goals / KRA, appraisal cycles, skills, 360 feedback and training nominations. The acting employee is always resolved from the signed-in user;
    /// no method accepts "who am I". Manager rights come from Employee.ReportingManagerId, HR rights from the PERFORMANCE_ADMIN Approve permission.
    /// </summary>
    public interface IPerformanceService
    {
        Task<PerformanceAccessDto> AccessAsync(string userId, string tenantId, CancellationToken ct = default);

        // goals
        Task<MyGoalsDto> MyGoalsAsync(string userId, string tenantId, CancellationToken ct = default);
        Task<GoalSaveDto?> GetMyGoalAsync(string userId, string tenantId, string id, CancellationToken ct = default);
        Task<EssResult> SaveGoalAsync(string userId, string tenantId, GoalSaveDto dto, CancellationToken ct = default);
        Task<EssResult> SubmitGoalAsync(string userId, string tenantId, string id, CancellationToken ct = default);
        Task<EssResult> UpdateProgressAsync(string userId, string tenantId, string id, int progress, string? note, CancellationToken ct = default);
        Task<List<GoalDto>> TeamGoalsAsync(string userId, string tenantId, CancellationToken ct = default);
        Task<EssResult> DecideGoalAsync(string userId, string tenantId, string id, bool approve, string? remarks, CancellationToken ct = default);

        // appraisal
        Task<MyAppraisalsDto> MyAppraisalsAsync(string userId, string tenantId, CancellationToken ct = default);
        Task<AppraisalDto?> GetAppraisalAsync(string userId, string tenantId, string id, CancellationToken ct = default);
        Task<EssResult> SubmitSelfAsync(string userId, string tenantId, string id, int rating, string? comments, CancellationToken ct = default);
        Task<List<AppraisalDto>> TeamAppraisalsAsync(string userId, string tenantId, CancellationToken ct = default);
        Task<EssResult> SubmitManagerAsync(string userId, string tenantId, string id, int rating, string? comments, CancellationToken ct = default);
        Task<List<CycleDto>> CyclesAsync(string userId, string tenantId, CancellationToken ct = default);
        Task<EssResult> SaveCycleAsync(string userId, string tenantId, CycleSaveDto dto, CancellationToken ct = default);
        Task<EssResult> OpenCycleAsync(string userId, string tenantId, string id, CancellationToken ct = default);
        Task<EssResult> CloseCycleAsync(string userId, string tenantId, string id, CancellationToken ct = default);
        Task<List<AppraisalDto>> CycleAppraisalsAsync(string userId, string tenantId, string cycleId, CancellationToken ct = default);
        Task<EssResult> FinalizeAsync(string userId, string tenantId, string id, int rating, string? remarks, CancellationToken ct = default);

        // skills
        Task<List<SkillDto>> SkillMasterAsync(string tenantId, CancellationToken ct = default);
        Task<EssResult> SaveSkillAsync(string userId, string tenantId, string? id, string name, string? category, CancellationToken ct = default);
        Task<MySkillsDto> MySkillsAsync(string userId, string tenantId, CancellationToken ct = default);
        Task<EssResult> SaveMySkillAsync(string userId, string tenantId, string skillId, int current, int? target, CancellationToken ct = default);
        Task<List<TeamSkillsDto>> TeamSkillsAsync(string userId, string tenantId, CancellationToken ct = default);
        Task<EssResult> SaveTeamSkillAsync(string userId, string tenantId, string employeeId, string skillId, int current, int? target, CancellationToken ct = default);

        // 360
        Task<EssResult> Create360Async(string userId, string tenantId, string subjectEmployeeId, List<string> reviewerIds, string relationship, CancellationToken ct = default);
        Task<List<Feedback360TaskDto>> Pending360Async(string userId, string tenantId, CancellationToken ct = default);
        Task<EssResult> Submit360Async(string userId, string tenantId, string id, int rating, string? strengths, string? improvements, CancellationToken ct = default);
        Task<Feedback360ResultDto> My360ResultAsync(string userId, string tenantId, CancellationToken ct = default);
        Task<List<Feedback360AdminRowDto>> Admin360Async(string userId, string tenantId, CancellationToken ct = default);
        Task<List<EmployeeOptionDto>> EmployeeOptionsAsync(string userId, string tenantId, CancellationToken ct = default);

        // training nominations
        Task<List<BatchOptionDto>> UpcomingBatchesAsync(string userId, string tenantId, CancellationToken ct = default);
        Task<EssResult> NominateAsync(string userId, string tenantId, string batchId, string? employeeId, string? remarks, CancellationToken ct = default);
        Task<List<NominationDto>> MyNominationsAsync(string userId, string tenantId, CancellationToken ct = default);
        Task<List<NominationDto>> PendingNominationsAsync(string userId, string tenantId, CancellationToken ct = default);
        Task<EssResult> DecideNominationAsync(string userId, string tenantId, string id, bool approve, string? remarks, CancellationToken ct = default);
        Task<EssResult> CancelNominationAsync(string userId, string tenantId, string id, CancellationToken ct = default);
    }
}
