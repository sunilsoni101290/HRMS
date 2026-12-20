using APP.Attributes;
using APP.Helpers;
using APP.Services.Interfaces;
using Application.DTOs.Training;
using Domain.Helper;
using Microsoft.AspNetCore.Mvc;

namespace APP.Controllers
{
    /// <summary>HR / Training Manager: create, activate, deactivate and reset the Trainee Self Service login of a trainee. Permission: Trainee List (View / Edit), enforced again by the API.</summary>
    [JwtAuthorize]
    public class TraineeAccessController : Controller
    {
        private const string Api = "trainee-access";
        private readonly IApiService _api;
        private readonly IPermissionContext _perm;
        public TraineeAccessController(IApiService api, IPermissionContext perm) { _api = api; _perm = perm; }

        private static string ApiMessage(Exception ex)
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
        public async Task<IActionResult> Index(string? search, string? status)
        {
            if (!await _perm.CanAsync(AppFeatureConstants.TRAINEE_LIST, Actions.View)) return RedirectToAction("Index", "Trainee");
            ViewBag.Search = search; ViewBag.Status = status;
            ViewBag.CanEdit = await _perm.CanAsync(AppFeatureConstants.TRAINEE_LIST, Actions.Edit);
            try
            {
                var rows = await _api.GetAsync<List<TraineeAccessItem>>($"{Api}?search={Uri.EscapeDataString(search ?? "")}&status={Uri.EscapeDataString(status ?? "")}");
                return View(rows ?? new List<TraineeAccessItem>());
            }
            catch (Exception ex) when (ex is not ApiException { StatusCode: 401 })
            {
                TempData["Error"] = ApiMessage(ex);
                return View(new List<TraineeAccessItem>());
            }
        }

        [HttpPost, ValidateAntiForgeryToken]
        public Task<IActionResult> Create(TraineeLoginCreateRequest req) => Do(() => _api.PostAsync<Newtonsoft.Json.Linq.JObject>($"{Api}/create", req), "Trainee login created.");

        [HttpPost, ValidateAntiForgeryToken]
        public Task<IActionResult> ResetPassword(TraineeLoginPasswordRequest req) => Do(() => _api.PostAsync<Newtonsoft.Json.Linq.JObject>($"{Api}/reset-password", req), "Password reset.");

        [HttpPost, ValidateAntiForgeryToken]
        public Task<IActionResult> Deactivate(TraineeLoginDeactivateRequest req) => Do(() => _api.PostAsync<Newtonsoft.Json.Linq.JObject>($"{Api}/deactivate", req), "Login deactivated.");

        [HttpPost, ValidateAntiForgeryToken]
        public Task<IActionResult> Activate(TraineeLoginDeactivateRequest req) => Do(() => _api.PostAsync<Newtonsoft.Json.Linq.JObject>($"{Api}/activate", req), "Login activated.");

        private async Task<IActionResult> Do(Func<Task<Newtonsoft.Json.Linq.JObject>> call, string ok)
        {
            try { await call(); TempData["Success"] = ok; }
            catch (Exception ex) when (ex is not ApiException { StatusCode: 401 }) { TempData["Error"] = ApiMessage(ex); }
            return RedirectToAction(nameof(Index));
        }
    }
}
