using APP.Attributes;
using APP.Helpers;
using APP.Services.Interfaces;
using Application.DTOs.Training;
using Microsoft.AspNetCore.Mvc;

namespace APP.Controllers
{
    /// <summary>Trainee Self Service Portal - My Attendance and attendance correction requests.</summary>
    [JwtAuthorize]
    [Route("TraineePortal/Attendance")]
    public class TraineePortalAttendanceController : Controller
    {
        private readonly IApiService _api;
        public TraineePortalAttendanceController(IApiService api) { _api = api; }

        [HttpGet]
        public async Task<IActionResult> Index(string? batchId, [FromQuery(Name = "from")] DateTime? fromDate, [FromQuery(Name = "to")] DateTime? toDate)
        {
            if (!SessionHelper.IsTraineeRole()) return RedirectToAction("Index", SessionHelper.IsAdminRole() ? "Dashboard" : "EmployeeDashboard");
            var url = $"trainee-portal/attendance?batchId={Uri.EscapeDataString(batchId ?? "")}";
            if (fromDate.HasValue) url += "&from=" + fromDate.Value.ToString("yyyy-MM-dd");
            if (toDate.HasValue) url += "&to=" + toDate.Value.ToString("yyyy-MM-dd");
            ViewBag.BatchId = batchId;
            try { return View(await _api.GetAsync<LearningAttendancePageDto>(url) ?? new()); }
            catch (ApiException ex) when (ex.StatusCode == 403) { return RedirectToAction("Dashboard", "TraineePortal"); }
            catch (Exception ex) when (ex is not ApiException { StatusCode: 401 }) { TempData["Error"] = TraineePortalProfileController.ApiMessage(ex); return View(new LearningAttendancePageDto { From = DateTime.Today.AddDays(-60), To = DateTime.Today }); }
        }

        [HttpPost("Correction"), ValidateAntiForgeryToken]
        public async Task<IActionResult> RequestCorrection(AttendanceCorrectionCreate req, string? returnUrl)
        {
            if (!SessionHelper.IsTraineeRole()) return RedirectToAction("Index", "Dashboard");
            try { await _api.PostAsync<Newtonsoft.Json.Linq.JObject>("trainee-portal/attendance-corrections", req); TempData["Success"] = "Correction request submitted. HR will review it."; }
            catch (Exception ex) when (ex is not ApiException { StatusCode: 401 }) { TempData["Error"] = TraineePortalProfileController.ApiMessage(ex); }
            return !string.IsNullOrEmpty(returnUrl) && Url.IsLocalUrl(returnUrl) ? Redirect(returnUrl) : RedirectToAction(nameof(Index));
        }

        [HttpPost("CorrectionCancel"), ValidateAntiForgeryToken]
        public async Task<IActionResult> Cancel(string id)
        {
            if (!SessionHelper.IsTraineeRole()) return RedirectToAction("Index", "Dashboard");
            try { await _api.PostAsync<Newtonsoft.Json.Linq.JObject>($"trainee-portal/attendance-corrections/{Uri.EscapeDataString(id ?? "")}/cancel", new { }); TempData["Success"] = "Request cancelled."; }
            catch (Exception ex) when (ex is not ApiException { StatusCode: 401 }) { TempData["Error"] = TraineePortalProfileController.ApiMessage(ex); }
            return RedirectToAction(nameof(Index));
        }
    }
}
