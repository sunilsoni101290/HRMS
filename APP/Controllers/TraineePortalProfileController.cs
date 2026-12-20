using APP.Attributes;
using APP.Helpers;
using APP.Services.Interfaces;
using Application.DTOs.Training;
using Microsoft.AspNetCore.Mvc;

namespace APP.Controllers
{
    /// <summary>Trainee Self Service Portal - My Profile (view, and edit of contact details only). The API resolves the trainee from the login.</summary>
    [JwtAuthorize]
    [Route("TraineePortal/Profile")]
    public class TraineePortalProfileController : Controller
    {
        private readonly IApiService _api;
        public TraineePortalProfileController(IApiService api) { _api = api; }

        internal static string ApiMessage(Exception ex)
        {
            if (ex is ApiException api && !string.IsNullOrWhiteSpace(api.ResponseContent))
            {
                try
                {
                    using var doc = System.Text.Json.JsonDocument.Parse(api.ResponseContent);
                    if (doc.RootElement.TryGetProperty("message", out var m) || doc.RootElement.TryGetProperty("Message", out m))
                        return m.GetString() ?? ex.Message;
                }
                catch { }
            }
            return ex.Message;
        }

        [HttpGet]
        public async Task<IActionResult> Index()
        {
            if (!SessionHelper.IsTraineeRole()) return RedirectToAction("Index", SessionHelper.IsAdminRole() ? "Dashboard" : "EmployeeDashboard");
            try { return View(await _api.GetAsync<TraineeProfileFullDto>("trainee-portal/profile") ?? new TraineeProfileFullDto()); }
            catch (ApiException ex) when (ex.StatusCode == 403) { return RedirectToAction("Dashboard", "TraineePortal"); }
            catch (Exception ex) when (ex is not ApiException { StatusCode: 401 })
            {
                TempData["Error"] = ApiMessage(ex);
                return View(new TraineeProfileFullDto());
            }
        }

        [HttpPost("Update"), ValidateAntiForgeryToken]
        public async Task<IActionResult> Update(TraineeProfileUpdateRequest req)
        {
            if (!SessionHelper.IsTraineeRole()) return RedirectToAction("Index", "Dashboard");
            try { await _api.PutAsync<Newtonsoft.Json.Linq.JObject>("trainee-portal/profile", req); TempData["Success"] = "Profile updated."; }
            catch (Exception ex) when (ex is not ApiException { StatusCode: 401 }) { TempData["Error"] = ApiMessage(ex); }
            return RedirectToAction(nameof(Index));
        }
    }
}
