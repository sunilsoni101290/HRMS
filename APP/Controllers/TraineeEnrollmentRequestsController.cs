using APP.Attributes;
using APP.Helpers;
using APP.Services.Interfaces;
using Application.DTOs.Training;
using Domain.Helper;
using Microsoft.AspNetCore.Mvc;

namespace APP.Controllers
{
    /// <summary>HR / Training Manager: review trainee enrollment requests. Permission: Training Batch (View to open, Edit to approve / reject), enforced again by the API.</summary>
    [JwtAuthorize]
    public class TraineeEnrollmentRequestsController : Controller
    {
        private const string Api = "trainee-enrollment-requests";
        private readonly IApiService _api;
        private readonly IPermissionContext _perm;
        public TraineeEnrollmentRequestsController(IApiService api, IPermissionContext perm) { _api = api; _perm = perm; }

        [HttpGet]
        public async Task<IActionResult> Index(string? status = "Pending", string? search = null)
        {
            if (!await _perm.CanAsync(AppFeatureConstants.TRAINING_BATCH, Actions.View)) return RedirectToAction("Index", "Trainee");
            ViewBag.Status = status; ViewBag.Search = search;
            ViewBag.CanEdit = await _perm.CanAsync(AppFeatureConstants.TRAINING_BATCH, Actions.Edit);
            try { return View(await _api.GetAsync<List<EnrollmentRequestItem>>($"{Api}?status={Uri.EscapeDataString(status ?? "")}&search={Uri.EscapeDataString(search ?? "")}") ?? new()); }
            catch (Exception ex) when (ex is not ApiException { StatusCode: 401 })
            {
                TempData["Error"] = TraineePortalProfileController.ApiMessage(ex);
                return View(new List<EnrollmentRequestItem>());
            }
        }

        [HttpPost, ValidateAntiForgeryToken]
        public Task<IActionResult> Approve(EnrollmentRequestDecision req) => Do(() => _api.PostAsync<Newtonsoft.Json.Linq.JObject>($"{Api}/approve", req), "Request approved and trainee enrolled.");

        [HttpPost, ValidateAntiForgeryToken]
        public Task<IActionResult> Reject(EnrollmentRequestDecision req) => Do(() => _api.PostAsync<Newtonsoft.Json.Linq.JObject>($"{Api}/reject", req), "Request rejected.");

        private async Task<IActionResult> Do(Func<Task<Newtonsoft.Json.Linq.JObject>> call, string ok)
        {
            try { await call(); TempData["Success"] = ok; }
            catch (Exception ex) when (ex is not ApiException { StatusCode: 401 }) { TempData["Error"] = TraineePortalProfileController.ApiMessage(ex); }
            return RedirectToAction(nameof(Index));
        }
    }
}
