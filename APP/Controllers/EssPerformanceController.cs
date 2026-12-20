using APP.Attributes;
using APP.Services.Interfaces;
using Application.DTOs.Performance;
using Microsoft.AspNetCore.Mvc;

namespace APP.Controllers
{
    /// <summary>ESS Performance &amp; Development for employees and managers: goals/KRA, appraisal, skills, 360 feedback and training nominations.</summary>
    [JwtAuthorize]
    public class EssPerformanceController : PerformanceControllerBase
    {
        public EssPerformanceController(IApiService api) : base(api) { }

        [HttpGet] public async Task<IActionResult> Index() => View(await Load<PerformanceAccessDto>("access"));

        // ---- goals / KRA
        [HttpGet] public async Task<IActionResult> Goals() => View(await Load<MyGoalsDto>("goals/me"));

        [HttpGet]
        public async Task<IActionResult> GoalEdit(string? id)
        {
            if (string.IsNullOrEmpty(id)) return View(new GoalSaveDto());
            try { return View(await ApiSvc.GetAsync<GoalSaveDto>($"{Api}/goals/{Uri.EscapeDataString(id)}")); }
            catch { TempData["Error"] = "This goal cannot be edited."; return RedirectToAction(nameof(Goals)); }
        }

        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> GoalEdit(GoalSaveDto dto)
        {
            try { await ApiSvc.PostAsync<Application.DTOs.Ess.EssResult>($"{Api}/goals", dto); TempData["Success"] = "Goal saved as draft. Submit it for approval when ready."; return RedirectToAction(nameof(Goals)); }
            catch (Exception ex) { TempData["Error"] = ApiMessage(ex); return View(dto); }
        }

        [HttpPost, ValidateAntiForgeryToken] public Task<IActionResult> GoalSubmit(string id) => Act($"goals/{Uri.EscapeDataString(id)}/submit", new { }, nameof(Goals));
        [HttpPost, ValidateAntiForgeryToken] public Task<IActionResult> GoalProgress(string id, int progress, string? note) => Act($"goals/{Uri.EscapeDataString(id)}/progress", new { Progress = progress, Note = note }, nameof(Goals));
        [HttpGet] public async Task<IActionResult> TeamGoals() => View(await Load<List<GoalDto>>("goals/team"));
        [HttpPost, ValidateAntiForgeryToken] public Task<IActionResult> GoalDecide(string id, bool approve, string? remarks) => Act($"goals/{Uri.EscapeDataString(id)}/decide", new { Approve = approve, Remarks = remarks }, nameof(TeamGoals));

        // ---- appraisal
        [HttpGet] public async Task<IActionResult> Appraisals() => View(await Load<MyAppraisalsDto>("appraisals/me"));

        [HttpGet]
        public async Task<IActionResult> AppraisalDetails(string id)
        {
            try { return View(await ApiSvc.GetAsync<AppraisalDto>($"{Api}/appraisals/{Uri.EscapeDataString(id)}")); }
            catch { TempData["Error"] = "Appraisal not found."; return RedirectToAction(nameof(Appraisals)); }
        }

        [HttpPost, ValidateAntiForgeryToken] public Task<IActionResult> SelfReview(string id, int rating, string? comments) => Act($"appraisals/{Uri.EscapeDataString(id)}/self", new { Rating = rating, Comments = comments }, nameof(AppraisalDetails), new { id });
        [HttpGet] public async Task<IActionResult> TeamAppraisals() => View(await Load<List<AppraisalDto>>("appraisals/team"));
        [HttpPost, ValidateAntiForgeryToken] public Task<IActionResult> ManagerReview(string id, int rating, string? comments) => Act($"appraisals/{Uri.EscapeDataString(id)}/manager", new { Rating = rating, Comments = comments }, nameof(AppraisalDetails), new { id });

        // ---- skills
        [HttpGet] public async Task<IActionResult> Skills() => View(await Load<MySkillsDto>("skills/me"));
        [HttpPost, ValidateAntiForgeryToken] public Task<IActionResult> SkillSave(string skillId, int current, int? target) => Act("skills/me", new { SkillId = skillId, Current = current, Target = target }, nameof(Skills));
        [HttpGet] public async Task<IActionResult> TeamSkills() => View(await Load<List<TeamSkillsDto>>("skills/team"));
        [HttpPost, ValidateAntiForgeryToken] public Task<IActionResult> TeamSkillSave(string employeeId, string skillId, int current, int? target) => Act("skills/team", new { EmployeeId = employeeId, SkillId = skillId, Current = current, Target = target }, nameof(TeamSkills));

        // ---- 360 feedback
        [HttpGet]
        public async Task<IActionResult> Feedback360()
        {
            ViewBag.Result = await Load<Feedback360ResultDto>("feedback360/me");
            return View(await Load<List<Feedback360TaskDto>>("feedback360/pending"));
        }

        [HttpGet]
        public async Task<IActionResult> Feedback360Submit(string id)
        {
            var list = await Load<List<Feedback360TaskDto>>("feedback360/pending");
            var task = list.FirstOrDefault(x => x.Id == id);
            if (task == null) { TempData["Error"] = "This feedback request is not available."; return RedirectToAction(nameof(Feedback360)); }
            return View(task);
        }

        [HttpPost, ValidateAntiForgeryToken] public Task<IActionResult> Feedback360Submit(string id, int rating, string? strengths, string? improvements) => Act($"feedback360/{Uri.EscapeDataString(id)}/submit", new { Rating = rating, Strengths = strengths, Improvements = improvements }, nameof(Feedback360));

        // ---- training nominations
        [HttpGet]
        public async Task<IActionResult> Training()
        {
            ViewBag.Mine = await Load<List<NominationDto>>("training/mine");
            return View(await Load<List<BatchOptionDto>>("training/batches"));
        }

        [HttpPost, ValidateAntiForgeryToken] public Task<IActionResult> Nominate(string batchId, string? remarks) => Act("training/nominate", new { BatchId = batchId, Remarks = remarks }, nameof(Training));
        [HttpPost, ValidateAntiForgeryToken] public Task<IActionResult> NominateReport(string batchId, string employeeId, string? remarks) => Act("training/nominate", new { BatchId = batchId, EmployeeId = employeeId, Remarks = remarks }, nameof(TeamNominations));
        [HttpPost, ValidateAntiForgeryToken] public Task<IActionResult> NominationCancel(string id) => Act($"training/{Uri.EscapeDataString(id)}/cancel", new { }, nameof(Training));

        [HttpGet]
        public async Task<IActionResult> TeamNominations()
        {
            ViewBag.Batches = await Load<List<BatchOptionDto>>("training/batches");
            ViewBag.Team = await Load<List<TeamSkillsDto>>("skills/team");
            return View(await Load<List<NominationDto>>("training/pending"));
        }

        [HttpPost, ValidateAntiForgeryToken] public Task<IActionResult> NominationDecide(string id, bool approve, string? remarks) => Act($"training/{Uri.EscapeDataString(id)}/decide", new { Approve = approve, Remarks = remarks }, nameof(TeamNominations));
    }
}
