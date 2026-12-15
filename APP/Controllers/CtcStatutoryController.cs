using APP.Attributes;
using APP.Helpers;
using APP.Services.Interfaces;
using Application.DTOs.Payroll;
using Domain.Helper;
using Microsoft.AspNetCore.Mvc;
using Newtonsoft.Json.Linq;

namespace APP.Controllers
{
    /// <summary>Statutory Configuration (effective-dated PF/ESI/LWF/PT/gratuity/bonus/minimum-wage rules). Thin proxy: the API validates, approves and calculates.</summary>
    [JwtAuthorize]
    public class CtcStatutoryController : Controller
    {
        private const string Feature = AppFeatureConstants.CTC_POLICY;
        private readonly IApiService _api;
        private readonly IPermissionContext _perm;
        public CtcStatutoryController(IApiService api, IPermissionContext perm) { _api = api; _perm = perm; }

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

        private async Task LoadFlagsAsync()
        {
            try { ViewBag.StateNames = (await _api.GetAsync<List<Application.DTOs.Payroll.CtcStateOption>>("ctc-salary/states") ?? new())
                        .Select(s => s.Text).Where(s => !string.IsNullOrWhiteSpace(s)).Distinct().OrderBy(s => s).ToList(); }
            catch { ViewBag.StateNames = new List<string>(); }
            ViewBag.CanAdd = await _perm.CanAsync(Feature, Actions.Create);
            ViewBag.CanEdit = await _perm.CanAsync(Feature, Actions.Edit);
            ViewBag.CanApprove = await _perm.CanAsync(Feature, Actions.Approve);
            ViewBag.CanDeactivate = await _perm.CanAsync(Feature, Actions.Delete);
        }

        [HttpGet, PermissionAuthorize(Feature, Actions.View)]
        public async Task<IActionResult> Index()
        {
            var list = await _api.GetAsync<List<CtcStatutoryConfigDto>>("ctc-statutory") ?? new();
            await LoadFlagsAsync();
            return View(list);
        }

        [HttpGet, PermissionAuthorize(Feature, Actions.Create)]
        public async Task<IActionResult> Create()
        {
            await LoadFlagsAsync();
            return View("Edit", new CtcStatutoryConfigDto());
        }

        [HttpGet, PermissionAuthorize(Feature, Actions.View)]
        public async Task<IActionResult> Edit(string id)
        {
            try
            {
                var d = await _api.GetAsync<CtcStatutoryConfigDto>($"ctc-statutory/{id}");
                if (d == null) return NotFound();
                await LoadFlagsAsync();
                return View(d);
            }
            catch (ApiException ex) when ((int)ex.StatusCode == 404) { return NotFound(); }
        }

        [HttpPost, ValidateAntiForgeryToken, PermissionAuthorize(Feature, Actions.Edit)]
        public async Task<IActionResult> Save([FromBody] System.Text.Json.JsonElement body)
        {
            try { return Content((await _api.PostAsync<JObject>("ctc-statutory", JObject.Parse(body.GetRawText()))).ToString(), "application/json"); }
            catch (Exception ex) { return BadRequest(new { Message = ApiMessage(ex) }); }
        }

        [HttpPost, ValidateAntiForgeryToken, PermissionAuthorize(Feature, Actions.View)]
        public async Task<IActionResult> Preview([FromBody] System.Text.Json.JsonElement body)
        {
            try { return Content((await _api.PostAsync<JObject>("ctc-statutory/preview", JObject.Parse(body.GetRawText()))).ToString(), "application/json"); }
            catch (Exception ex) { return BadRequest(new { Message = ApiMessage(ex) }); }
        }

        [HttpPost, ValidateAntiForgeryToken, PermissionAuthorize(Feature, Actions.Approve)]
        public Task<IActionResult> Approve(string id, string? remarks) => Act(id, "approve", remarks);

        [HttpPost, ValidateAntiForgeryToken, PermissionAuthorize(Feature, Actions.Delete)]
        public Task<IActionResult> Deactivate(string id, string? remarks) => Act(id, "deactivate", remarks);

        [HttpPost, ValidateAntiForgeryToken, PermissionAuthorize(Feature, Actions.Delete)]
        public async Task<IActionResult> Delete(string id)
        {
            try { await _api.DeleteAsync($"ctc-statutory/{id}"); TempData["Success"] = "Configuration deleted."; }
            catch (Exception ex) { TempData["Error"] = ApiMessage(ex); }
            return RedirectToAction(nameof(Index));
        }

        [HttpPost, ValidateAntiForgeryToken, PermissionAuthorize(Feature, Actions.Create)]
        public async Task<IActionResult> Duplicate(string id)
        {
            try
            {
                var r = await _api.PostAsync<JObject>($"ctc-statutory/{id}/duplicate", new { });
                return RedirectToAction(nameof(Edit), new { id = r["Id"]?.ToString() ?? r["id"]?.ToString() });
            }
            catch (Exception ex) { TempData["Error"] = ApiMessage(ex); return RedirectToAction(nameof(Index)); }
        }

        private async Task<IActionResult> Act(string id, string verb, string? remarks)
        {
            try { await _api.PostAsync<JObject>($"ctc-statutory/{id}/{verb}", new { Remarks = remarks }); TempData["Success"] = "Done."; }
            catch (Exception ex) { TempData["Error"] = ApiMessage(ex); }
            return RedirectToAction(nameof(Index));
        }
    }
}
