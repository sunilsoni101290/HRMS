using APP.Attributes;
using APP.Models;
using APP.Services.Interfaces;
using Application.DTOs.Training;
using Domain.Helper;
using Microsoft.AspNetCore.Mvc;

namespace APP.Controllers
{
    [JwtAuthorize]
    public class TrainingStipendRunController : TrainingControllerBase
    {
        private const string F = AppFeatureConstants.TRAINING_STIPEND_RUN;
        public TrainingStipendRunController(IApiService api, IPermissionContext perm, APP.Excel.IExcelEngine excel) : base(api, perm, excel) { }

        [HttpGet, PermissionAuthorize(F, Actions.View)]
        public async Task<IActionResult> Index([FromQuery] StipendRunQuery q)
        {
            q.Page = Math.Max(1, q.Page); q.PageSize = q.PageSize is < 5 or > 100 ? 25 : q.PageSize;
            var url = $"{Stp}/runs?year={q.Year}&month={q.Month}&status={E(q.Status)}&page={q.Page}&pageSize={q.PageSize}";
            return View(new TraineeStipendRunIndexVm { Result = await _api.GetAsync<StipendRunListResult>(url) ?? new(), Query = q, CanAdd = await _perm.CanAsync(F, Actions.Create) });
        }

        [HttpPost, ValidateAntiForgeryToken, PermissionAuthorize(F, Actions.Create)]
        public async Task<IActionResult> Create(int year, int month, string? remarks)
        {
            try
            {
                var r = await _api.PostAsync<StipendRunResult>($"{Stp}/runs", new StipendRunCreateRequest { Year = year, Month = month, Remarks = remarks });
                TempData["Success"] = r.Message; if (r.Warnings.Any()) TempData["Warnings"] = string.Join("|", r.Warnings.Take(20));
                return RedirectToAction(nameof(Details), new { id = r.Id });
            }
            catch (Exception ex) { TempData["Error"] = ApiMessage(ex); return RedirectToAction(nameof(Index)); }
        }

        [HttpGet, PermissionAuthorize(F, Actions.View)]
        public async Task<IActionResult> Details(string id)
        {
            var r = await TryGet<StipendRunDto>($"{Stp}/runs/{E(id)}");
            if (r == null) return NotFound();
            return View(new TraineeStipendRunDetailVm { R = r, History = await StipendHistoryAsync("runs", id), CanEdit = await _perm.CanAsync(F, Actions.Edit), CanApprove = await _perm.CanAsync(F, Actions.Approve) });
        }

        [HttpPost, ValidateAntiForgeryToken, PermissionAuthorize(F, Actions.Edit)]
        public async Task<IActionResult> Recalculate(string id)
        {
            try { var r = await _api.PostAsync<StipendRunResult>($"{Stp}/runs/{E(id)}/recalculate", new { }); TempData["Success"] = r.Message; if (r.Warnings.Any()) TempData["Warnings"] = string.Join("|", r.Warnings.Take(20)); }
            catch (Exception ex) { TempData["Error"] = ApiMessage(ex); }
            return RedirectToAction(nameof(Details), new { id });
        }

        [HttpPost, ValidateAntiForgeryToken, PermissionAuthorize(F, Actions.Edit)]
        public async Task<IActionResult> UpdateLine(string id, string lineId, decimal deductionAmount, string? deductionRemarks, bool excluded, string? excludeReason, string? remarks)
        {
            try
            {
                await _api.PostAsync<TrainingActionResult>($"{Stp}/runs/lines/{E(lineId)}", new StipendLineUpdateRequest
                { DeductionAmount = deductionAmount, DeductionRemarks = deductionRemarks, Excluded = excluded, ExcludeReason = excludeReason, Remarks = remarks });
                TempData["Success"] = "Line updated.";
            }
            catch (Exception ex) { TempData["Error"] = ApiMessage(ex); }
            return RedirectToAction(nameof(Details), new { id });
        }

        [HttpPost, ValidateAntiForgeryToken, PermissionAuthorize(F, Actions.Approve)]
        public async Task<IActionResult> Approve(string id, string? remarks)
        {
            try { var r = await _api.PostAsync<TrainingActionResult>($"{Stp}/runs/{E(id)}/approve", new StipendRunActionRequest { Remarks = remarks }); TempData["Success"] = r.Message; }
            catch (Exception ex) { TempData["Error"] = ApiMessage(ex); }
            return RedirectToAction(nameof(Details), new { id });
        }

        [HttpPost, ValidateAntiForgeryToken, PermissionAuthorize(F, Actions.Approve)]
        public async Task<IActionResult> Pay(string id, DateTime? paidOn, string? paymentReference)
        {
            try { var r = await _api.PostAsync<TrainingActionResult>($"{Stp}/runs/{E(id)}/pay", new StipendRunActionRequest { PaidOn = paidOn, PaymentReference = paymentReference }); TempData["Success"] = r.Message; }
            catch (Exception ex) { TempData["Error"] = ApiMessage(ex); }
            return RedirectToAction(nameof(Details), new { id });
        }

        [HttpPost, ValidateAntiForgeryToken, PermissionAuthorize(F, Actions.Edit)]
        public async Task<IActionResult> CancelRun(string id, string? remarks)
        {
            try { var r = await _api.PostAsync<TrainingActionResult>($"{Stp}/runs/{E(id)}/cancel", new StipendRunActionRequest { Remarks = remarks }); TempData["Success"] = r.Message; }
            catch (Exception ex) { TempData["Error"] = ApiMessage(ex); }
            return RedirectToAction(nameof(Details), new { id });
        }

        [HttpGet, PermissionAuthorize(F, Actions.View)]
        public async Task<IActionResult> Export(string id)
        {
            var r = await TryGet<StipendRunDto>($"{Stp}/runs/{E(id)}");
            if (r == null) return NotFound();
            var cols = new List<APP.Excel.ExcelColumn<StipendRunLineDto>>
            {
                new("Trainee Code", x => x.TraineeCode, (x, v) => { }), new("Trainee", x => x.TraineeName, (x, v) => { }), new("Structure", x => x.StructureCode, (x, v) => { }),
                new("Rate", x => x.RateText, (x, v) => { }), new("Payable Days", x => x.PayableDays.ToString("0.##"), (x, v) => { }), new("Absent Days", x => x.AbsentDays.ToString("0.##"), (x, v) => { }),
                new("Hours", x => x.Hours.ToString("0.##"), (x, v) => { }), new("Gross", x => x.GrossAmount.ToString("0.00"), (x, v) => { }), new("Deduction", x => x.DeductionAmount.ToString("0.00"), (x, v) => { }),
                new("Net", x => x.NetAmount.ToString("0.00"), (x, v) => { }), new("Excluded", x => x.Excluded ? "Yes" : "", (x, v) => { }), new("Payment", x => x.PaymentStatus, (x, v) => { })
            };
            return File(_excel.Export(r.Lines, cols, "Stipend Run"), Xlsx, $"Trainee-Stipend-{r.RunNumber}.xlsx");
        }
    }
}
