using APP.Attributes;
using APP.Helpers;
using APP.Services.Interfaces;
using Application.DTOs.Training;
using Microsoft.AspNetCore.Mvc;

namespace APP.Controllers
{
    /// <summary>Trainee Self Service Portal - online exams and results. Questions are served without the correct answers; the deadline and the score are decided by the API.</summary>
    [JwtAuthorize]
    [Route("TraineePortal/Exams")]
    public class TraineePortalExamsController : Controller
    {
        private readonly IApiService _api;
        public TraineePortalExamsController(IApiService api) { _api = api; }

        private IActionResult? Guard() => SessionHelper.IsTraineeRole() ? null : RedirectToAction("Index", SessionHelper.IsAdminRole() ? "Dashboard" : "EmployeeDashboard");
        private static string E(string? v) => Uri.EscapeDataString(v ?? "");

        [HttpGet]
        public async Task<IActionResult> Index()
        {
            if (Guard() is { } g) return g;
            try { return View(await _api.GetAsync<TraineeExamsPage>("trainee-portal/exams") ?? new TraineeExamsPage()); }
            catch (ApiException ex) when (ex.StatusCode == 403) { return RedirectToAction("Dashboard", "TraineePortal"); }
            catch (Exception ex) when (ex is not ApiException { StatusCode: 401 }) { TempData["Error"] = TraineePortalProfileController.ApiMessage(ex); return View(new TraineeExamsPage()); }
        }

        /// <summary>Starts a new attempt or resumes the running one, then shows the exam. POST so that opening a link or a browser prefetch can never start the clock.</summary>
        [HttpPost("Start/{id}"), ValidateAntiForgeryToken]
        public async Task<IActionResult> Start(string id)
        {
            if (Guard() is { } g) return g;
            try
            {
                var s = await _api.PostAsync<ExamSession>($"trainee-portal/exams/{E(id)}/start", new { });
                return View("Take", s);
            }
            catch (Exception ex) when (ex is not ApiException { StatusCode: 401 })
            {
                TempData["Error"] = TraineePortalProfileController.ApiMessage(ex);
                return RedirectToAction(nameof(Index));
            }
        }

        [HttpPost("Answer/{id}"), ValidateAntiForgeryToken]
        public async Task<IActionResult> Answer(string id, string questionId, string? option)
        {
            if (!SessionHelper.IsTraineeRole()) return Forbid();
            try
            {
                await _api.PostAsync<Newtonsoft.Json.Linq.JObject>($"trainee-portal/exams/{E(id)}/answer", new ExamAnswerRequest { QuestionId = questionId, Option = option });
                return Json(new { ok = true });
            }
            catch (Exception ex) when (ex is not ApiException { StatusCode: 401 }) { return BadRequest(new { ok = false, message = TraineePortalProfileController.ApiMessage(ex) }); }
        }

        [HttpPost("Submit/{id}"), ValidateAntiForgeryToken]
        public async Task<IActionResult> Submit(string id)
        {
            if (Guard() is { } g) return g;
            var req = new ExamSubmitRequest();
            foreach (var key in Request.Form.Keys.Where(k => k.StartsWith("ans_", StringComparison.Ordinal)))
                req.Answers.Add(new ExamAnswerRequest { QuestionId = key.Substring(4), Option = Request.Form[key].ToString() });
            try
            {
                await _api.PostAsync<ExamResultView>($"trainee-portal/exams/{E(id)}/submit", req);
                TempData["Success"] = "Your exam has been submitted.";
                return RedirectToAction(nameof(Result), new { id });
            }
            catch (Exception ex) when (ex is not ApiException { StatusCode: 401 })
            {
                TempData["Error"] = TraineePortalProfileController.ApiMessage(ex);
                return RedirectToAction(nameof(Index));
            }
        }

        [HttpGet("Result/{id}")]
        public async Task<IActionResult> Result(string id)
        {
            if (Guard() is { } g) return g;
            try { return View(await _api.GetAsync<ExamResultView>($"trainee-portal/exams/{E(id)}/result") ?? new ExamResultView()); }
            catch (Exception ex) when (ex is not ApiException { StatusCode: 401 }) { TempData["Error"] = TraineePortalProfileController.ApiMessage(ex); return RedirectToAction(nameof(Index)); }
        }
    }
}
