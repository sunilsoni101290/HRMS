using Application.DTOs.Performance;
using Application.Interfaces.Performance;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace API.Controllers
{
    public class ProgressReq { public int Progress { get; set; } public string? Note { get; set; } }
    public class DecideReq { public bool Approve { get; set; } public string? Remarks { get; set; } }
    public class RatingReq { public int Rating { get; set; } public string? Comments { get; set; } public string? Strengths { get; set; } public string? Improvements { get; set; } }
    public class SkillSaveReq { public string? Id { get; set; } public string Name { get; set; } = ""; public string? Category { get; set; } }
    public class SkillLevelReq { public string? EmployeeId { get; set; } public string SkillId { get; set; } = ""; public int Current { get; set; } public int? Target { get; set; } }
    public class Create360Req { public string SubjectEmployeeId { get; set; } = ""; public List<string> ReviewerIds { get; set; } = new(); public string Relationship { get; set; } = "Peer"; }
    public class NominateReq { public string BatchId { get; set; } = ""; public string? EmployeeId { get; set; } public string? Remarks { get; set; } }

    /// <summary>
    /// Performance &amp; development: goals/KRA, appraisal, skills, 360 feedback, training nominations. The caller is always the JWT user; manager / HR rights are
    /// decided inside the service (reporting line and the PERFORMANCE_ADMIN permission), so no endpoint takes "who am I" from the request.
    /// </summary>
    [ApiController]
    [Route("api/performance")]
    [Authorize]
    public class PerformanceController : ControllerBase
    {
        private readonly IPerformanceService _s;
        public PerformanceController(IPerformanceService s) { _s = s; }
        private string? UserId => User.FindFirst("UserId")?.Value;
        private string? Tenant => User.FindFirst("TenantId")?.Value;

        private async Task<IActionResult> Run<T>(Func<string, string, Task<T>> f)
        {
            if (string.IsNullOrEmpty(UserId) || string.IsNullOrEmpty(Tenant)) return Unauthorized();
            try { var r = await f(UserId, Tenant); return r == null ? NotFound(new { Message = "Not found." }) : Ok(r); }
            catch (InvalidOperationException ex) { return BadRequest(new { Message = ex.Message }); }
        }

        [HttpGet("access")] public Task<IActionResult> Access(CancellationToken ct) => Run((u, t) => _s.AccessAsync(u, t, ct));

        // goals
        [HttpGet("goals/me")] public Task<IActionResult> MyGoals(CancellationToken ct) => Run((u, t) => _s.MyGoalsAsync(u, t, ct));
        [HttpGet("goals/team")] public Task<IActionResult> TeamGoals(CancellationToken ct) => Run((u, t) => _s.TeamGoalsAsync(u, t, ct));
        [HttpGet("goals/{id}")] public Task<IActionResult> Goal(string id, CancellationToken ct) => Run((u, t) => _s.GetMyGoalAsync(u, t, id, ct));
        [HttpPost("goals")] public Task<IActionResult> SaveGoal([FromBody] GoalSaveDto dto, CancellationToken ct) => Run((u, t) => _s.SaveGoalAsync(u, t, dto, ct));
        [HttpPost("goals/{id}/submit")] public Task<IActionResult> SubmitGoal(string id, CancellationToken ct) => Run((u, t) => _s.SubmitGoalAsync(u, t, id, ct));
        [HttpPost("goals/{id}/progress")] public Task<IActionResult> Progress(string id, [FromBody] ProgressReq r, CancellationToken ct) => Run((u, t) => _s.UpdateProgressAsync(u, t, id, r.Progress, r.Note, ct));
        [HttpPost("goals/{id}/decide")] public Task<IActionResult> DecideGoal(string id, [FromBody] DecideReq r, CancellationToken ct) => Run((u, t) => _s.DecideGoalAsync(u, t, id, r.Approve, r.Remarks, ct));

        // appraisal
        [HttpGet("appraisals/me")] public Task<IActionResult> MyAppraisals(CancellationToken ct) => Run((u, t) => _s.MyAppraisalsAsync(u, t, ct));
        [HttpGet("appraisals/team")] public Task<IActionResult> TeamAppraisals(CancellationToken ct) => Run((u, t) => _s.TeamAppraisalsAsync(u, t, ct));
        [HttpGet("appraisals/{id}")] public Task<IActionResult> Appraisal(string id, CancellationToken ct) => Run((u, t) => _s.GetAppraisalAsync(u, t, id, ct));
        [HttpPost("appraisals/{id}/self")] public Task<IActionResult> Self(string id, [FromBody] RatingReq r, CancellationToken ct) => Run((u, t) => _s.SubmitSelfAsync(u, t, id, r.Rating, r.Comments, ct));
        [HttpPost("appraisals/{id}/manager")] public Task<IActionResult> Manager(string id, [FromBody] RatingReq r, CancellationToken ct) => Run((u, t) => _s.SubmitManagerAsync(u, t, id, r.Rating, r.Comments, ct));
        [HttpPost("appraisals/{id}/finalize")] public Task<IActionResult> Finalize(string id, [FromBody] RatingReq r, CancellationToken ct) => Run((u, t) => _s.FinalizeAsync(u, t, id, r.Rating, r.Comments, ct));
        [HttpGet("cycles")] public Task<IActionResult> Cycles(CancellationToken ct) => Run((u, t) => _s.CyclesAsync(u, t, ct));
        [HttpPost("cycles")] public Task<IActionResult> SaveCycle([FromBody] CycleSaveDto dto, CancellationToken ct) => Run((u, t) => _s.SaveCycleAsync(u, t, dto, ct));
        [HttpPost("cycles/{id}/open")] public Task<IActionResult> OpenCycle(string id, CancellationToken ct) => Run((u, t) => _s.OpenCycleAsync(u, t, id, ct));
        [HttpPost("cycles/{id}/close")] public Task<IActionResult> CloseCycle(string id, CancellationToken ct) => Run((u, t) => _s.CloseCycleAsync(u, t, id, ct));
        [HttpGet("cycles/{id}/appraisals")] public Task<IActionResult> CycleAppraisals(string id, CancellationToken ct) => Run((u, t) => _s.CycleAppraisalsAsync(u, t, id, ct));

        // skills
        [HttpGet("skills")] public Task<IActionResult> Skills(CancellationToken ct) => Run((u, t) => _s.SkillMasterAsync(t, ct));
        [HttpPost("skills")] public Task<IActionResult> SaveSkill([FromBody] SkillSaveReq r, CancellationToken ct) => Run((u, t) => _s.SaveSkillAsync(u, t, r.Id, r.Name, r.Category, ct));
        [HttpGet("skills/me")] public Task<IActionResult> MySkills(CancellationToken ct) => Run((u, t) => _s.MySkillsAsync(u, t, ct));
        [HttpPost("skills/me")] public Task<IActionResult> SaveMySkill([FromBody] SkillLevelReq r, CancellationToken ct) => Run((u, t) => _s.SaveMySkillAsync(u, t, r.SkillId, r.Current, r.Target, ct));
        [HttpGet("skills/team")] public Task<IActionResult> TeamSkills(CancellationToken ct) => Run((u, t) => _s.TeamSkillsAsync(u, t, ct));
        [HttpPost("skills/team")] public Task<IActionResult> SaveTeamSkill([FromBody] SkillLevelReq r, CancellationToken ct) => Run((u, t) => _s.SaveTeamSkillAsync(u, t, r.EmployeeId ?? "", r.SkillId, r.Current, r.Target, ct));

        // 360
        [HttpGet("employees")] public Task<IActionResult> Employees(CancellationToken ct) => Run((u, t) => _s.EmployeeOptionsAsync(u, t, ct));
        [HttpPost("feedback360")] public Task<IActionResult> Create360([FromBody] Create360Req r, CancellationToken ct) => Run((u, t) => _s.Create360Async(u, t, r.SubjectEmployeeId, r.ReviewerIds, r.Relationship, ct));
        [HttpGet("feedback360/pending")] public Task<IActionResult> Pending360(CancellationToken ct) => Run((u, t) => _s.Pending360Async(u, t, ct));
        [HttpGet("feedback360/me")] public Task<IActionResult> My360(CancellationToken ct) => Run((u, t) => _s.My360ResultAsync(u, t, ct));
        [HttpGet("feedback360/admin")] public Task<IActionResult> Admin360(CancellationToken ct) => Run((u, t) => _s.Admin360Async(u, t, ct));
        [HttpPost("feedback360/{id}/submit")] public Task<IActionResult> Submit360(string id, [FromBody] RatingReq r, CancellationToken ct) => Run((u, t) => _s.Submit360Async(u, t, id, r.Rating, r.Strengths, r.Improvements, ct));

        // training nominations
        [HttpGet("training/batches")] public Task<IActionResult> Batches(CancellationToken ct) => Run((u, t) => _s.UpcomingBatchesAsync(u, t, ct));
        [HttpPost("training/nominate")] public Task<IActionResult> Nominate([FromBody] NominateReq r, CancellationToken ct) => Run((u, t) => _s.NominateAsync(u, t, r.BatchId, r.EmployeeId, r.Remarks, ct));
        [HttpGet("training/mine")] public Task<IActionResult> MyNominations(CancellationToken ct) => Run((u, t) => _s.MyNominationsAsync(u, t, ct));
        [HttpGet("training/pending")] public Task<IActionResult> PendingNominations(CancellationToken ct) => Run((u, t) => _s.PendingNominationsAsync(u, t, ct));
        [HttpPost("training/{id}/decide")] public Task<IActionResult> DecideNomination(string id, [FromBody] DecideReq r, CancellationToken ct) => Run((u, t) => _s.DecideNominationAsync(u, t, id, r.Approve, r.Remarks, ct));
        [HttpPost("training/{id}/cancel")] public Task<IActionResult> CancelNomination(string id, CancellationToken ct) => Run((u, t) => _s.CancelNominationAsync(u, t, id, ct));
    }
}
