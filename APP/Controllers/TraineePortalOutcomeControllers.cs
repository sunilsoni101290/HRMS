using APP.Attributes;
using APP.Helpers;
using APP.Services.Interfaces;
using Application.DTOs.Training;
using Microsoft.AspNetCore.Mvc;

namespace APP.Controllers
{
    /// <summary>Trainee Self Service Portal - batch feedback.</summary>
    [JwtAuthorize]
    [Route("TraineePortal/Feedback")]
    public class TraineePortalFeedbackController : Controller
    {
        private readonly IApiService _api;
        public TraineePortalFeedbackController(IApiService api) { _api = api; }

        [HttpGet]
        public async Task<IActionResult> Index()
        {
            if (!SessionHelper.IsTraineeRole()) return RedirectToAction("Index", SessionHelper.IsAdminRole() ? "Dashboard" : "EmployeeDashboard");
            try { return View(await _api.GetAsync<List<TraineeFeedbackItem>>("trainee-portal/feedback") ?? new()); }
            catch (ApiException ex) when (ex.StatusCode == 403) { return RedirectToAction("Dashboard", "TraineePortal"); }
            catch (Exception ex) when (ex is not ApiException { StatusCode: 401 }) { TempData["Error"] = TraineePortalProfileController.ApiMessage(ex); return View(new List<TraineeFeedbackItem>()); }
        }

        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> Save(TraineeFeedbackSave req)
        {
            if (!SessionHelper.IsTraineeRole()) return RedirectToAction("Index", "Dashboard");
            try { await _api.PostAsync<Newtonsoft.Json.Linq.JObject>("trainee-portal/feedback", req); TempData["Success"] = "Thank you. Your feedback has been saved."; }
            catch (Exception ex) when (ex is not ApiException { StatusCode: 401 }) { TempData["Error"] = TraineePortalProfileController.ApiMessage(ex); }
            return RedirectToAction(nameof(Index));
        }
    }

    /// <summary>Trainee Self Service Portal - completion progress and certificates.</summary>
    [JwtAuthorize]
    [Route("TraineePortal/Certification")]
    public class TraineePortalCertificationController : Controller
    {
        private readonly IApiService _api;
        public TraineePortalCertificationController(IApiService api) { _api = api; }

        [HttpGet]
        public async Task<IActionResult> Index()
        {
            if (!SessionHelper.IsTraineeRole()) return RedirectToAction("Index", SessionHelper.IsAdminRole() ? "Dashboard" : "EmployeeDashboard");
            try { return View(await _api.GetAsync<TraineeCertificationPage>("trainee-portal/certification") ?? new()); }
            catch (ApiException ex) when (ex.StatusCode == 403) { return RedirectToAction("Dashboard", "TraineePortal"); }
            catch (Exception ex) when (ex is not ApiException { StatusCode: 401 }) { TempData["Error"] = TraineePortalProfileController.ApiMessage(ex); return View(new TraineeCertificationPage()); }
        }

        /// <summary>Print-ready certificate (browser Print > Save as PDF). The API returns it only when it belongs to the signed-in trainee.</summary>
        [HttpGet("Certificate/{id}")]
        public async Task<IActionResult> Certificate(string id)
        {
            if (!SessionHelper.IsTraineeRole()) return RedirectToAction("Index", "Dashboard");
            try
            {
                var cert = await _api.GetAsync<CertificateDto>($"trainee-portal/certificates/{Uri.EscapeDataString(id ?? "")}") ?? new CertificateDto();
                APP.Helpers.CertificateVerifyHelper.Prepare(this, cert);
                return View(cert);
            }
            catch (Exception ex) when (ex is not ApiException { StatusCode: 401 }) { TempData["Error"] = TraineePortalProfileController.ApiMessage(ex); return RedirectToAction(nameof(Index)); }
        }
    }
}
