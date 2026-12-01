using APP.Attributes;
using APP.Helpers;
using APP.Models.DTOs;
using APP.Services.Interfaces;
using Application.DTOs.Payroll;
using Domain.Helper;
using Microsoft.AspNetCore.Mvc;

namespace APP.Controllers
{
    /// <summary>Stipend Payslip - view / print / PDF / email the payslip of a processed stipend line. Separate from the regular payslip.</summary>
    [JwtAuthorize]
    public class StipendPayslipController : Controller
    {
        private const string Feature = AppFeatureConstants.STIPEND_PAYSLIP;
        private const string Api = "stipend-payslips";
        private readonly IApiService _api;
        private readonly IPermissionContext _perm;
        public StipendPayslipController(IApiService api, IPermissionContext perm) { _api = api; _perm = perm; }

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
            ViewBag.CanEmail = await _perm.CanAsync(Feature, Actions.Edit);
            ViewBag.CanExport = await _perm.CanAsync(Feature, Actions.Export);
        }

        [HttpGet, PermissionAuthorize(Feature, Actions.View)]
        public async Task<IActionResult> Index(string? employeeId, string? employeeLabel, string? period)
        {
            var prev = DateTime.Today.AddMonths(-1);
            var vm = new StipendPayslipPageVm { EmployeeId = employeeId, EmployeeLabel = employeeLabel, Period = string.IsNullOrWhiteSpace(period) ? prev.ToString("yyyy-MM") : period };
            if (!string.IsNullOrWhiteSpace(employeeId) && DateTime.TryParseExact(vm.Period + "-01", "yyyy-MM-dd", null, System.Globalization.DateTimeStyles.None, out var p))
            {
                try { vm.Payslip = await _api.GetAsync<StipendPayslipDto>($"{Api}?employeeId={Uri.EscapeDataString(employeeId)}&year={p.Year}&month={p.Month}"); }
                catch (ApiException ex) when ((int)ex.StatusCode == 404) { ViewBag.NotFound = ApiMessage(ex); }
                if (vm.Payslip != null) vm.EmployeeLabel = $"{vm.Payslip.EmployeeCode} - {vm.Payslip.EmployeeName}";
            }
            await FlagsAsync();
            return View(vm);
        }

        /// <summary>Opens a payslip straight from a stipend run line.</summary>
        [HttpGet, PermissionAuthorize(Feature, Actions.View)]
        public async Task<IActionResult> Open(string id)
        {
            StipendPayslipDto? d;
            try { d = await _api.GetAsync<StipendPayslipDto>($"{Api}/{Uri.EscapeDataString(id ?? "")}"); }
            catch (ApiException ex) when ((int)ex.StatusCode == 404) { TempData["Error"] = ApiMessage(ex); return RedirectToAction(nameof(Index)); }
            if (d == null) return RedirectToAction(nameof(Index));
            await FlagsAsync();
            return View(nameof(Index), new StipendPayslipPageVm { EmployeeId = d.EmployeeId, EmployeeLabel = $"{d.EmployeeCode} - {d.EmployeeName}", Period = $"{d.PeriodYear}-{d.PeriodMonth:00}", Payslip = d });
        }

        [HttpPost, ValidateAntiForgeryToken, PermissionAuthorize(Feature, Actions.Edit)]
        public async Task<IActionResult> Email(string id)
        {
            try
            {
                var r = await _api.PostAsync<StipendPayslipEmailResult>($"{Api}/{Uri.EscapeDataString(id)}/email", new { });
                TempData[r.Sent ? "Success" : "Error"] = r.Message;
            }
            catch (Exception ex) { TempData["Error"] = ApiMessage(ex); }
            return RedirectToAction(nameof(Open), new { id });
        }
    }
}
