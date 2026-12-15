using APP.Attributes;
using APP.Helpers;
using APP.Services.Interfaces;
using Application.DTOs.Payroll;
using Domain.Helper;
using Microsoft.AspNetCore.Mvc;
using Newtonsoft.Json.Linq;

namespace APP.Controllers
{
    /// <summary>Advanced Salary Component Master (types, calculation methods, wage flags, rounding, effective dates). Thin proxy to api/component-master.</summary>
    [JwtAuthorize]
    public class ComponentMasterController : Controller
    {
        private const string Feature = AppFeatureConstants.SALARY_COMPONENT;
        private readonly IApiService _api;
        private readonly IPermissionContext _perm;
        public ComponentMasterController(IApiService api, IPermissionContext perm) { _api = api; _perm = perm; }

        private static string ApiMessage(Exception ex)
        {
            if (ex is ApiException api && !string.IsNullOrWhiteSpace(api.ResponseContent))
            {
                try
                {
                    using var doc = System.Text.Json.JsonDocument.Parse(api.ResponseContent);
                    if (doc.RootElement.TryGetProperty("message", out var m) || doc.RootElement.TryGetProperty("Message", out m)) return m.GetString() ?? ex.Message;
                }
                catch { }
            }
            return ex.Message;
        }

        private async Task FlagsAsync()
        {
            ViewBag.CanAdd = await _perm.CanAsync(Feature, Actions.Create);
            ViewBag.CanEdit = await _perm.CanAsync(Feature, Actions.Edit);
            ViewBag.CanDelete = await _perm.CanAsync(Feature, Actions.Delete);
        }

        [HttpGet, PermissionAuthorize(Feature, Actions.View)]
        public async Task<IActionResult> Index()
        {
            var list = await _api.GetAsync<List<ComponentMasterDto>>("component-master") ?? new();
            await FlagsAsync(); return View(list);
        }

        [HttpGet, PermissionAuthorize(Feature, Actions.Create)]
        public async Task<IActionResult> Create() { await FlagsAsync(); await NamesAsync(); return View("Edit", new ComponentMasterDto()); }

        [HttpGet, PermissionAuthorize(Feature, Actions.View)]
        public async Task<IActionResult> Edit(string id)
        {
            try
            {
                var d = await _api.GetAsync<ComponentMasterDto>($"component-master/{id}");
                if (d == null) return NotFound();
                await FlagsAsync(); await NamesAsync(); return View(d);
            }
            catch (ApiException ex) when ((int)ex.StatusCode == 404) { return NotFound(); }
        }

        private async Task NamesAsync()
        {
            try { ViewBag.FormulaNames = await _api.GetAsync<List<string>>("component-master/formula-names") ?? new(); }
            catch { ViewBag.FormulaNames = new List<string>(); }
        }

        [HttpPost, ValidateAntiForgeryToken, PermissionAuthorize(Feature, Actions.Edit)]
        public async Task<IActionResult> Save([FromBody] System.Text.Json.JsonElement body)
        {
            try { return Content((await _api.PostAsync<JObject>("component-master", JObject.Parse(body.GetRawText()))).ToString(), "application/json"); }
            catch (Exception ex) { return BadRequest(new { Message = ApiMessage(ex) }); }
        }

        [HttpPost, ValidateAntiForgeryToken, PermissionAuthorize(Feature, Actions.View)]
        public async Task<IActionResult> TestFormula([FromBody] System.Text.Json.JsonElement body)
        {
            try { return Content((await _api.PostAsync<JObject>("component-master/test-formula", JObject.Parse(body.GetRawText()))).ToString(), "application/json"); }
            catch (Exception ex) { return BadRequest(new { Message = ApiMessage(ex) }); }
        }

        [HttpPost, ValidateAntiForgeryToken, PermissionAuthorize(Feature, Actions.Edit)]
        public async Task<IActionResult> SetActive(string id, bool active)
        {
            try { await _api.PostAsync<JObject>($"component-master/{id}/active/{active.ToString().ToLower()}", new { }); TempData["Success"] = "Updated."; }
            catch (Exception ex) { TempData["Error"] = ApiMessage(ex); }
            return RedirectToAction(nameof(Index));
        }

        [HttpPost, ValidateAntiForgeryToken, PermissionAuthorize(Feature, Actions.Delete)]
        public async Task<IActionResult> Delete(string id)
        {
            try { await _api.DeleteAsync($"component-master/{id}"); TempData["Success"] = "Deleted."; }
            catch (Exception ex) { TempData["Error"] = ApiMessage(ex); }
            return RedirectToAction(nameof(Index));
        }
    }
}
