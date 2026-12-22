using APP.Attributes;
using APP.Helpers;
using APP.Services.Interfaces;
using Application.DTOs.Training;
using Domain.Helper;
using Microsoft.AspNetCore.Mvc;

namespace APP.Controllers
{
    /// <summary>HR / trainer: build the question set and settings of an online exam for an assessment, publish it, view attempts and reset one. Permission: Training Assessment.</summary>
    [JwtAuthorize]
    public class TrainingExamController : Controller
    {
        private const string F = AppFeatureConstants.TRAINING_ASSESSMENT;
        private const string Api = "training-exams";
        private readonly IApiService _api;
        private readonly IPermissionContext _perm;
        public TrainingExamController(IApiService api, IPermissionContext perm) { _api = api; _perm = perm; }

        private static string E(string? v) => Uri.EscapeDataString(v ?? "");

        [HttpGet, PermissionAuthorize(F, Actions.View)]
        public async Task<IActionResult> Index(string? search)
        {
            ViewBag.Search = search;
            try { return View(await _api.GetAsync<List<ExamAssessmentRow>>($"{Api}?search={E(search)}") ?? new()); }
            catch (Exception ex) when (ex is not ApiException { StatusCode: 401 }) { TempData["Error"] = TraineePortalProfileController.ApiMessage(ex); return View(new List<ExamAssessmentRow>()); }
        }

        [HttpGet, PermissionAuthorize(F, Actions.View)]
        public async Task<IActionResult> Manage(string id)
        {
            ViewBag.CanEdit = await _perm.CanAsync(F, Actions.Edit);
            try { return View(await _api.GetAsync<ExamAdminDto>($"{Api}/{E(id)}") ?? new ExamAdminDto()); }
            catch (Exception ex) when (ex is not ApiException { StatusCode: 401 }) { TempData["Error"] = TraineePortalProfileController.ApiMessage(ex); return RedirectToAction(nameof(Index)); }
        }

        private async Task<IActionResult> Act(string url, object body, string ok, string assessmentId)
        {
            try { await _api.PostAsync<Newtonsoft.Json.Linq.JObject>(url, body); TempData["Success"] = ok; }
            catch (Exception ex) when (ex is not ApiException { StatusCode: 401 }) { TempData["Error"] = TraineePortalProfileController.ApiMessage(ex); }
            return RedirectToAction(nameof(Manage), new { id = assessmentId });
        }

        [HttpPost, ValidateAntiForgeryToken, PermissionAuthorize(F, Actions.Edit)]
        public Task<IActionResult> SaveConfig(ExamConfigDto dto) => Act($"{Api}/config", dto, "Exam settings saved.", dto.TrainingAssessmentId);

        [HttpPost, ValidateAntiForgeryToken, PermissionAuthorize(F, Actions.Edit)]
        public Task<IActionResult> SaveQuestion(ExamQuestionDto dto) => Act($"{Api}/questions", dto, "Question saved.", dto.TrainingAssessmentId);

        [HttpPost, ValidateAntiForgeryToken, PermissionAuthorize(F, Actions.Edit)]
        public Task<IActionResult> DeleteQuestion(string id, string assessmentId) => Act($"{Api}/questions/{E(id)}/delete", new { }, "Question deleted.", assessmentId);

        [HttpPost, ValidateAntiForgeryToken, PermissionAuthorize(F, Actions.Edit)]
        public Task<IActionResult> ResetAttempt(string id, string assessmentId) => Act($"{Api}/attempts/{E(id)}/reset", new { }, "Attempt reset. The trainee can take the exam again.", assessmentId);
    }
}
