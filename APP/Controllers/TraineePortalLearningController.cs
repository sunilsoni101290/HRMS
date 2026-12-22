using APP.Attributes;
using APP.Helpers;
using APP.Services.Interfaces;
using Application.DTOs.Training;
using Microsoft.AspNetCore.Mvc;

namespace APP.Controllers
{
    /// <summary>Trainee Self Service Portal - My Learning (my batches, batch workspace with sessions) and the session calendar.</summary>
    [JwtAuthorize]
    [Route("TraineePortal/Learning")]
    public class TraineePortalLearningController : Controller
    {
        private readonly IApiService _api;
        public TraineePortalLearningController(IApiService api) { _api = api; }

        private IActionResult? Guard() => SessionHelper.IsTraineeRole() ? null : RedirectToAction("Index", SessionHelper.IsAdminRole() ? "Dashboard" : "EmployeeDashboard");

        [HttpGet]
        public async Task<IActionResult> Index()
        {
            if (Guard() is { } g) return g;
            try { return View(await _api.GetAsync<List<LearningBatchItem>>("trainee-portal/learning") ?? new()); }
            catch (ApiException ex) when (ex.StatusCode == 403) { return RedirectToAction("Dashboard", "TraineePortal"); }
            catch (Exception ex) when (ex is not ApiException { StatusCode: 401 }) { TempData["Error"] = TraineePortalProfileController.ApiMessage(ex); return View(new List<LearningBatchItem>()); }
        }

        [HttpGet("Batch/{id}")]
        public async Task<IActionResult> Batch(string id)
        {
            if (Guard() is { } g) return g;
            try { return View(await _api.GetAsync<LearningBatchDetailDto>($"trainee-portal/learning/{Uri.EscapeDataString(id ?? "")}") ?? new()); }
            catch (Exception ex) when (ex is not ApiException { StatusCode: 401 }) { TempData["Error"] = TraineePortalProfileController.ApiMessage(ex); return RedirectToAction(nameof(Index)); }
        }

        [HttpGet("Calendar")]
        public async Task<IActionResult> Calendar(int? year, int? month)
        {
            if (Guard() is { } g) return g;
            var now = DateTime.Today;
            try { return View(await _api.GetAsync<LearningCalendarDto>($"trainee-portal/calendar?year={year ?? now.Year}&month={month ?? now.Month}") ?? new LearningCalendarDto { Year = now.Year, Month = now.Month }); }
            catch (Exception ex) when (ex is not ApiException { StatusCode: 401 }) { TempData["Error"] = TraineePortalProfileController.ApiMessage(ex); return View(new LearningCalendarDto { Year = year ?? now.Year, Month = month ?? now.Month }); }
        }
    }
}
