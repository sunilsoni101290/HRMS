using APP.Attributes;
using APP.Helpers;
using APP.Services.Interfaces;
using Application.DTOs.Training;
using Microsoft.AspNetCore.Mvc;

namespace APP.Controllers
{
    /// <summary>Trainee Self Service Portal - Training Enrollment: program catalog, request enrollment into a batch, track / cancel own requests.</summary>
    [JwtAuthorize]
    [Route("TraineePortal/Enrollment")]
    public class TraineePortalEnrollmentController : Controller
    {
        private readonly IApiService _api;
        public TraineePortalEnrollmentController(IApiService api) { _api = api; }

        [HttpGet]
        public async Task<IActionResult> Index(string? search)
        {
            if (!SessionHelper.IsTraineeRole()) return RedirectToAction("Index", SessionHelper.IsAdminRole() ? "Dashboard" : "EmployeeDashboard");
            var vm = new TraineeEnrollmentPageVm { Search = search };
            try
            {
                vm.Programs = await _api.GetAsync<List<CatalogProgramDto>>($"trainee-portal/catalog?search={Uri.EscapeDataString(search ?? "")}") ?? new();
                vm.Requests = await _api.GetAsync<List<EnrollmentRequestItem>>("trainee-portal/enrollment-requests") ?? new();
            }
            catch (ApiException ex) when (ex.StatusCode == 403) { return RedirectToAction("Dashboard", "TraineePortal"); }
            catch (Exception ex) when (ex is not ApiException { StatusCode: 401 }) { TempData["Error"] = TraineePortalProfileController.ApiMessage(ex); }
            return View(vm);
        }

        [HttpPost("Request"), ValidateAntiForgeryToken]
        public async Task<IActionResult> RequestEnrollment(EnrollmentRequestCreate req)
        {
            if (!SessionHelper.IsTraineeRole()) return RedirectToAction("Index", "Dashboard");
            try { await _api.PostAsync<Newtonsoft.Json.Linq.JObject>("trainee-portal/enrollment-requests", req); TempData["Success"] = "Enrollment request submitted. HR will review it."; }
            catch (Exception ex) when (ex is not ApiException { StatusCode: 401 }) { TempData["Error"] = TraineePortalProfileController.ApiMessage(ex); }
            return RedirectToAction(nameof(Index));
        }

        [HttpPost("Cancel"), ValidateAntiForgeryToken]
        public async Task<IActionResult> Cancel(string id)
        {
            if (!SessionHelper.IsTraineeRole()) return RedirectToAction("Index", "Dashboard");
            try { await _api.PostAsync<Newtonsoft.Json.Linq.JObject>($"trainee-portal/enrollment-requests/{Uri.EscapeDataString(id ?? "")}/cancel", new { }); TempData["Success"] = "Request cancelled."; }
            catch (Exception ex) when (ex is not ApiException { StatusCode: 401 }) { TempData["Error"] = TraineePortalProfileController.ApiMessage(ex); }
            return RedirectToAction(nameof(Index));
        }
    }

    public class TraineeEnrollmentPageVm
    {
        public string? Search { get; set; }
        public List<CatalogProgramDto> Programs { get; set; } = new();
        public List<EnrollmentRequestItem> Requests { get; set; } = new();
    }
}
