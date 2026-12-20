using APP.Attributes;
using APP.Helpers;
using APP.Services.Interfaces;
using Application.DTOs.Training;
using Microsoft.AspNetCore.Mvc;

namespace APP.Controllers
{
    /// <summary>
    /// Trainee Self Service Portal. Thin proxy: the API resolves the trainee from the signed-in user mapping (no trainee id is
    /// ever sent from the browser) and rejects any login that is not an active trainee login.
    /// </summary>
    [JwtAuthorize]
    public class TraineePortalController : Controller
    {
        private readonly IApiService _api;
        public TraineePortalController(IApiService api) { _api = api; }

        [HttpGet]
        public async Task<IActionResult> Dashboard()
        {
            // Staff opening the URL are sent to their own home; only trainee logins use the portal.
            if (!SessionHelper.IsTraineeRole())
                return RedirectToAction("Index", SessionHelper.IsAdminRole() ? "Dashboard" : "EmployeeDashboard");

            try
            {
                var d = await _api.GetAsync<TraineePortalDashboardDto>("trainee-portal/dashboard");
                return View(d ?? new TraineePortalDashboardDto());
            }
            catch (ApiException ex) when (ex.StatusCode == 403)
            {
                return View("NotLinked");
            }
            catch (Exception ex) when (ex is not ApiException { StatusCode: 401 })
            {
                TempData["Error"] = "The dashboard could not be loaded. Please try again.";
                return View(new TraineePortalDashboardDto());
            }
        }
    }
}
