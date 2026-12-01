using APP.Attributes;
using APP.Helpers;
using APP.Models.DTOs;
using APP.Services.Interfaces;
using Application.DTOs.Payroll;
using Domain.Helper;
using Microsoft.AspNetCore.Mvc;
using Newtonsoft.Json.Linq;

namespace APP.Controllers
{
    /// <summary>Stipend Processing - monthly runs for interns / trainees / apprentices. Thin proxy to the API; separate from regular payroll.</summary>
    [JwtAuthorize]
    public class StipendProcessingController : Controller
    {
        private const string Feature = AppFeatureConstants.STIPEND_PROCESSING;
        private const string Xlsx = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";
        private const string Api = "stipend-processing";

        private readonly IApiService _api;
        private readonly IPermissionContext _perm;
        private readonly APP.Excel.IExcelEngine _excel;
        public StipendProcessingController(IApiService api, IPermissionContext perm, APP.Excel.IExcelEngine excel) { _api = api; _perm = perm; _excel = excel; }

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

        private async Task LoadFlagsAsync()
        {
            ViewBag.CanAdd = await _perm.CanAsync(Feature, Actions.Create);
            ViewBag.CanEdit = await _perm.CanAsync(Feature, Actions.Edit);
            ViewBag.CanApprove = await _perm.CanAsync(Feature, Actions.Approve);
            ViewBag.CanExport = await _perm.CanAsync(Feature, Actions.Export);
        }

        private static string Qs(StipendProcessingQuery q, int page, int size)
        {
            string e(string? v) => Uri.EscapeDataString(v ?? "");
            return $"{Api}?year={q.Year}&month={q.Month}&status={e(q.Status)}&employee={e(q.Employee)}&page={page}&pageSize={size}";
        }

        [HttpGet, PermissionAuthorize(Feature, Actions.View)]
        public async Task<IActionResult> Index([FromQuery] StipendProcessingQuery q)
        {
            var r = await _api.GetAsync<StipendProcessingListResult>(Qs(q, q.Page < 1 ? 1 : q.Page, q.PageSize)) ?? new();
            await LoadFlagsAsync();
            return View(new StipendProcessingIndexVm { Result = r, Query = q });
        }

        // -------------------------------------------------------------------- create
        [HttpGet, PermissionAuthorize(Feature, Actions.Create)]
        public IActionResult Create()
        {
            var prev = DateTime.Today.AddMonths(-1);
            return View(new StipendProcessingCreateRequest { Year = prev.Year, Month = prev.Month });
        }

        [HttpPost, ValidateAntiForgeryToken, PermissionAuthorize(Feature, Actions.Create)]
        public async Task<IActionResult> Create(StipendProcessingCreateRequest vm)
        {
            ModelState.Clear();
            try
            {
                var r = await _api.PostAsync<StipendProcessingSaveResult>(Api, vm);
                TempData["Success"] = r.Message;
                if (r.Warnings.Count > 0) TempData["Warning"] = string.Join(" | ", r.Warnings.Take(5)) + (r.Warnings.Count > 5 ? $" (+{r.Warnings.Count - 5} more)" : "");
                return RedirectToAction(nameof(Details), new { id = r.Id });
            }
            catch (Exception ex) { TempData["Error"] = ApiMessage(ex); return View(vm); }
        }

        // ------------------------------------------------------------------- details
        [HttpGet, PermissionAuthorize(Feature, Actions.View)]
        public async Task<IActionResult> Details(string id)
        {
            if (string.IsNullOrWhiteSpace(id)) return NotFound();
            StipendProcessingDetailDto? d;
            try { d = await _api.GetAsync<StipendProcessingDetailDto>($"{Api}/{Uri.EscapeDataString(id)}"); }
            catch (ApiException ex) when ((int)ex.StatusCode == 404) { return NotFound(); }
            if (d == null) return NotFound();
            await LoadFlagsAsync();
            return View(d);
        }

        [HttpGet, PermissionAuthorize(Feature, Actions.Export)]
        public async Task<IActionResult> Export(string id)
        {
            var d = await _api.GetAsync<StipendProcessingDetailDto>($"{Api}/{Uri.EscapeDataString(id)}");
            if (d == null) return NotFound();
            var cols = new List<APP.Excel.ExcelColumn<StipendProcessingLineDto>>
            {
                new("Employee Code", l => l.EmployeeCode, (l, v) => { }), new("Employee Name", l => l.EmployeeName, (l, v) => { }), new("Department", l => l.Department, (l, v) => { }),
                new("Structure", l => l.StructureCode + " v" + l.StructureVersion, (l, v) => { }), new("Rate", l => l.RateText, (l, v) => { }),
                new("Period Days", l => l.PeriodDays.ToString("0.##"), (l, v) => { }), new("Payable Days", l => l.PayableDays.ToString("0.##"), (l, v) => { }), new("Absent Days", l => l.AbsentDays.ToString("0.##"), (l, v) => { }),
                new("Gross", l => l.GrossAmount.ToString("0.00"), (l, v) => { }), new("Deductions", l => l.TotalDeductions.ToString("0.00"), (l, v) => { }), new("Net Payable", l => l.NetAmount.ToString("0.00"), (l, v) => { }),
                new("Payment Method", l => l.PaymentMethod, (l, v) => { }), new("Bank", l => l.BankAccountReference, (l, v) => { }), new("Payment Status", l => l.PaymentStatus, (l, v) => { }),
                new("Excluded", l => l.Excluded ? "Yes: " + l.ExcludeReason : "", (l, v) => { }),
            };
            return File(_excel.Export(d.Lines, cols, "Stipend " + d.Run.RunNumber), Xlsx, $"Stipend-{d.Run.RunNumber}.xlsx");
        }

        // ------------------------------------------------------------------ actions
        private async Task<IActionResult> Act(string id, string path, object? body, string ok, string? returnTo = null)
        {
            try { await _api.PostAsync<JObject>($"{Api}/{Uri.EscapeDataString(id)}/{path}", body ?? new { }); TempData["Success"] = ok; }
            catch (Exception ex) { TempData["Error"] = ApiMessage(ex); }
            return RedirectToAction(nameof(Details), new { id });
        }

        [HttpPost, ValidateAntiForgeryToken, PermissionAuthorize(Feature, Actions.Edit)]
        public async Task<IActionResult> Recalculate(string id)
        {
            try
            {
                var r = await _api.PostAsync<StipendProcessingSaveResult>($"{Api}/{Uri.EscapeDataString(id)}/recalculate", new { });
                TempData["Success"] = r.Message;
                if (r.Warnings.Count > 0) TempData["Warning"] = string.Join(" | ", r.Warnings.Take(5));
            }
            catch (Exception ex) { TempData["Error"] = ApiMessage(ex); }
            return RedirectToAction(nameof(Details), new { id });
        }

        [HttpPost, ValidateAntiForgeryToken, PermissionAuthorize(Feature, Actions.Edit)]
        public Task<IActionResult> Submit(string id, string? remarks) => Act(id, "submit", new { Remarks = remarks }, "Run submitted for approval.");

        [HttpPost, ValidateAntiForgeryToken, PermissionAuthorize(Feature, Actions.Approve)]
        public Task<IActionResult> Approve(string id, string? remarks) => Act(id, "approve", new { Remarks = remarks }, "Run approved.");

        [HttpPost, ValidateAntiForgeryToken, PermissionAuthorize(Feature, Actions.Approve)]
        public Task<IActionResult> Reject(string id, string? remarks) => Act(id, "reject", new { Remarks = remarks }, "Run rejected.");

        [HttpPost, ValidateAntiForgeryToken, PermissionAuthorize(Feature, Actions.Approve)]
        public Task<IActionResult> Process(string id, string? remarks) => Act(id, "process", new { Remarks = remarks }, "Run processed and locked.");

        [HttpPost, ValidateAntiForgeryToken, PermissionAuthorize(Feature, Actions.Approve)]
        public Task<IActionResult> Cancel(string id, string? remarks) => Act(id, "cancel", new { Remarks = remarks }, "Run cancelled.");

        [HttpPost, ValidateAntiForgeryToken, PermissionAuthorize(Feature, Actions.Approve)]
        public Task<IActionResult> Reverse(string id, string? remarks) => Act(id, "reverse", new { Remarks = remarks }, "Run reversed. The month can be processed again.");

        [HttpPost, ValidateAntiForgeryToken, PermissionAuthorize(Feature, Actions.Approve)]
        public Task<IActionResult> Pay(string id, DateTime? paidOn, string? reference, string? remarks)
            => Act(id, "pay", new StipendPayRequest { PaidOn = paidOn ?? DateTime.Today, Reference = reference, Remarks = remarks }, "Run marked as paid.");

        /// <summary>Saves exclusion / remarks / deductions for one line. Posted by the line editor on the details page.</summary>
        [HttpPost, ValidateAntiForgeryToken, PermissionAuthorize(Feature, Actions.Edit)]
        public async Task<IActionResult> UpdateLine(string id, string lineId, bool excluded, string? excludeReason, string? remarks,
            string[]? dedType, decimal[]? dedAmount, string?[]? dedRemarks)
        {
            var u = new StipendLineUpdate { Excluded = excluded, ExcludeReason = excludeReason, Remarks = remarks };
            for (int i = 0; dedType != null && i < dedType.Length; i++)
                u.Deductions.Add(new StipendDeductionDto { DeductionType = dedType[i], Amount = dedAmount != null && i < dedAmount.Length ? dedAmount[i] : 0, Remarks = dedRemarks != null && i < dedRemarks.Length ? dedRemarks[i] : null });
            try { await _api.PostAsync<JObject>($"{Api}/lines/{Uri.EscapeDataString(lineId)}", u); TempData["Success"] = "Line updated."; }
            catch (Exception ex) { TempData["Error"] = ApiMessage(ex); }
            return RedirectToAction(nameof(Details), new { id });
        }
    }
}
