using APP.Attributes;
using APP.Helpers;
using APP.Services.Interfaces;
using Domain.Helper;
using Microsoft.AspNetCore.Mvc;
using Newtonsoft.Json.Linq;

namespace APP.Controllers
{
    /// <summary>Salary Structure Builder screen. All calculation is done by api/ctc-builder (server engine); this controller only proxies.</summary>
    [JwtAuthorize]
    public class CtcBuilderController : Controller
    {
        private const string Feature = AppFeatureConstants.SALARY_TEMPLATE;
        private readonly IApiService _api;
        private readonly IPermissionContext _perm;
        public CtcBuilderController(IApiService api, IPermissionContext perm) { _api = api; _perm = perm; }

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

        [HttpGet, PermissionAuthorize(Feature, Actions.View)]
        public async Task<IActionResult> Index(string? employeeId)
        {
            ViewBag.CanSave = await _perm.CanAsync(Feature, Actions.Create);
            ViewBag.CanApply = await _perm.CanAsync(Feature, Actions.Assign);
            ViewBag.InitEmployeeId = employeeId;
            try
            {
                ViewBag.StateNames = (await _api.GetAsync<List<Application.DTOs.Payroll.CtcStateOption>>("ctc-salary/states") ?? new())
                    .Select(s => s.Text).Where(s => !string.IsNullOrWhiteSpace(s)).Distinct().OrderBy(s => s).ToList();
            }
            catch { ViewBag.StateNames = new List<string>(); }
            return View();
        }

        private async Task<IActionResult> Proxy(string url, System.Text.Json.JsonElement body)
        {
            try { return Content((await _api.PostAsync<JObject>(url, JObject.Parse(body.GetRawText()))).ToString(), "application/json"); }
            catch (Exception ex) { return BadRequest(new { Message = ApiMessage(ex) }); }
        }

        [HttpPost, ValidateAntiForgeryToken, PermissionAuthorize(Feature, Actions.View)]
        public Task<IActionResult> Calculate([FromBody] System.Text.Json.JsonElement body) => Proxy("ctc-builder/calculate", body);

        [HttpPost, ValidateAntiForgeryToken, PermissionAuthorize(Feature, Actions.Create)]
        public Task<IActionResult> SaveTemplate([FromBody] System.Text.Json.JsonElement body) => Proxy("ctc-builder/save-template", body);

        [HttpPost, ValidateAntiForgeryToken, PermissionAuthorize(Feature, Actions.Assign)]
        public Task<IActionResult> SaveApply([FromBody] System.Text.Json.JsonElement body) => Proxy("ctc-builder/save-apply", body);

        [HttpGet, PermissionAuthorize(Feature, Actions.View)]
        public async Task<IActionResult> History(string employeeId)
        {
            try { return Content((await _api.GetAsync<Newtonsoft.Json.Linq.JArray>("ctc-builder/history/" + Uri.EscapeDataString(employeeId)))?.ToString() ?? "[]", "application/json"); }
            catch (Exception ex) { return BadRequest(new { Message = ApiMessage(ex) }); }
        }

        [HttpGet, PermissionAuthorize(Feature, Actions.View)]
        public async Task<IActionResult> EmployeeTds(string employeeId, int? year, int? month)
        {
            try { return Content((await _api.GetAsync<JObject>($"taxcomputation/monthly-tds?employeeId={Uri.EscapeDataString(employeeId)}&year={year}&month={month}"))?.ToString() ?? "{}", "application/json"); }
            catch (Exception ex) { return BadRequest(new { Message = ApiMessage(ex) }); }
        }

        [HttpPost, ValidateAntiForgeryToken, PermissionAuthorize(Feature, Actions.Create)]
        public async Task<IActionResult> EnsureComponents()
        {
            try { return Content((await _api.PostAsync<JObject>("ctc-builder/ensure-components", new { })).ToString(), "application/json"); }
            catch (Exception ex) { return BadRequest(new { Message = ApiMessage(ex) }); }
        }
    }
}
