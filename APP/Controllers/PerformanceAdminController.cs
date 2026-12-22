using APP.Attributes;
using APP.Services.Interfaces;
using Application.DTOs.Performance;
using Domain.Helper;
using Microsoft.AspNetCore.Mvc;

namespace APP.Controllers
{
    /// <summary>HR side of performance: appraisal cycles, skill master and 360 feedback requests (permission PERFORMANCE_ADMIN; the API re-checks it).</summary>
    [JwtAuthorize]
    [PermissionAuthorize(AppFeatureConstants.PERFORMANCE_ADMIN, Actions.View)]
    public class PerformanceAdminController : PerformanceControllerBase
    {
        public PerformanceAdminController(IApiService api) : base(api) { }

        [HttpGet] public async Task<IActionResult> Cycles() => View(await Load<List<CycleDto>>("cycles"));
        [HttpGet] public IActionResult CycleCreate() => View(new CycleSaveDto());

        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> CycleCreate(CycleSaveDto dto)
        {
            try { await ApiSvc.PostAsync<Application.DTOs.Ess.EssResult>($"{Api}/cycles", dto); TempData["Success"] = "Cycle saved."; return RedirectToAction(nameof(Cycles)); }
            catch (Exception ex) { TempData["Error"] = ApiMessage(ex); return View(dto); }
        }

        [HttpPost, ValidateAntiForgeryToken] public Task<IActionResult> CycleOpen(string id) => Act($"cycles/{Uri.EscapeDataString(id)}/open", new { }, nameof(Cycles));
        [HttpPost, ValidateAntiForgeryToken] public Task<IActionResult> CycleClose(string id) => Act($"cycles/{Uri.EscapeDataString(id)}/close", new { }, nameof(Cycles));

        [HttpGet]
        public async Task<IActionResult> CycleAppraisals(string id)
        {
            ViewBag.CycleId = id;
            return View(await Load<List<AppraisalDto>>($"cycles/{Uri.EscapeDataString(id)}/appraisals"));
        }

        [HttpPost, ValidateAntiForgeryToken] public Task<IActionResult> Finalize(string id, string cycleId, int rating, string? remarks) => Act($"appraisals/{Uri.EscapeDataString(id)}/finalize", new { Rating = rating, Comments = remarks }, nameof(CycleAppraisals), new { id = cycleId });

        [HttpGet] public async Task<IActionResult> Skills() => View(await Load<List<SkillDto>>("skills"));
        [HttpPost, ValidateAntiForgeryToken] public Task<IActionResult> SkillSave(string? id, string name, string? category) => Act("skills", new { Id = id, Name = name, Category = category }, nameof(Skills));

        [HttpGet]
        public async Task<IActionResult> Feedback360()
        {
            ViewBag.Employees = await Load<List<EmployeeOptionDto>>("employees");
            return View(await Load<List<Feedback360AdminRowDto>>("feedback360/admin"));
        }

        [HttpPost, ValidateAntiForgeryToken]
        public Task<IActionResult> Feedback360Create(string subjectEmployeeId, List<string> reviewerIds, string relationship)
            => Act("feedback360", new { SubjectEmployeeId = subjectEmployeeId, ReviewerIds = reviewerIds ?? new List<string>(), Relationship = relationship }, nameof(Feedback360));
    }
}
