using APP.Attributes;
using APP.Helpers;
using APP.Services.Interfaces;
using Application.DTOs.Payroll;
using Domain.Helper;
using Microsoft.AspNetCore.Mvc;
using Newtonsoft.Json.Linq;

namespace APP.Controllers
{
    /// <summary>Reset Salary Configurations. Thin proxy: the API does the dependency-safe soft delete in one transaction.</summary>
    [JwtAuthorize]
    public class SalaryConfigResetController : Controller
    {
        private const string Feature = AppFeatureConstants.SALARY_CONFIG_RESET;
        private readonly IApiService _api;
        private readonly IPermissionContext _perm;
        public SalaryConfigResetController(IApiService api, IPermissionContext perm) { _api = api; _perm = perm; }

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

        [HttpGet, PermissionAuthorize(Feature, Actions.View)]
        public async Task<IActionResult> Index()
        {
            ViewBag.CanReset = await _perm.CanAsync(Feature, Actions.Delete);
            try { return View(await _api.GetAsync<SalaryConfigResetPreviewDto>("salary-config-reset/preview") ?? new SalaryConfigResetPreviewDto()); }
            catch (Exception ex) { ViewBag.Error = ApiMessage(ex); return View(new SalaryConfigResetPreviewDto()); }
        }

        [HttpGet, PermissionAuthorize(Feature, Actions.View)]
        public async Task<IActionResult> Preview()
        {
            try { return Content((await _api.GetAsync<JObject>("salary-config-reset/preview")).ToString(), "application/json"); }
            catch (Exception ex) { return BadRequest(new { Message = ApiMessage(ex) }); }
        }

        [HttpPost, ValidateAntiForgeryToken, PermissionAuthorize(Feature, Actions.Delete)]
        public async Task<IActionResult> Reset([FromBody] SalaryConfigResetRequest req)
        {
            try { return Content((await _api.PostAsync<JObject>("salary-config-reset/reset", req)).ToString(), "application/json"); }
            catch (Exception ex) { return BadRequest(new { Message = ApiMessage(ex) }); }
        }
    }
}
