using APP.Attributes;
using APP.Models;
using APP.Services.Interfaces;
using Application.DTOs.Training;
using Domain.Helper;
using Microsoft.AspNetCore.Mvc;
using Newtonsoft.Json.Linq;

namespace APP.Controllers
{
    [JwtAuthorize]
    public class TrainingAssessmentController : TrainingControllerBase
    {
        private const string F = AppFeatureConstants.TRAINING_ASSESSMENT;
        public TrainingAssessmentController(IApiService api, IPermissionContext perm, APP.Excel.IExcelEngine excel) : base(api, perm, excel) { }

        private static string Qs(AssessmentQuery q, int page, int size) =>
            $"search={E(q.Search)}&batchId={E(q.BatchId)}&type={E(q.Type)}&status={E(q.Status)}&from={D(q.From)}&to={D(q.To)}&page={page}&pageSize={size}";

        [HttpGet, PermissionAuthorize(F, Actions.View)]
        public async Task<IActionResult> Index([FromQuery] AssessmentQuery q)
        {
            q.Page = Math.Max(1, q.Page); q.PageSize = q.PageSize is < 5 or > 100 ? 25 : q.PageSize;
            return View(new AssessmentIndexVm
            {
                Result = await _api.GetAsync<AssessmentListResult>($"{Ops}/assessments?{Qs(q, q.Page, q.PageSize)}") ?? new(), Query = q, Ops = await OpsLookupsAsync(),
                CanAdd = await _perm.CanAsync(F, Actions.Create), CanEdit = await _perm.CanAsync(F, Actions.Edit),
                CanDelete = await _perm.CanAsync(F, Actions.Delete), CanExport = await _perm.CanAsync(F, Actions.Export)
            });
        }

        [HttpGet, PermissionAuthorize(F, Actions.Export)]
        public async Task<IActionResult> Export([FromQuery] AssessmentQuery q)
        {
            var all = await _api.GetAsync<List<AssessmentDto>>($"{Ops}/assessments/export?{Qs(q, 1, 100)}") ?? new();
            var cols = new List<APP.Excel.ExcelColumn<AssessmentDto>>
            {
                new("Code", x => x.Code, (x, v) => { }), new("Title", x => x.Title, (x, v) => { }), new("Batch", x => x.BatchName, (x, v) => { }), new("Type", x => x.AssessmentType, (x, v) => { }),
                new("Date", x => Ex(x.AssessmentDate), (x, v) => { }), new("Max Marks", x => x.MaxMarks.ToString("0.##"), (x, v) => { }), new("Pass Marks", x => x.PassMarks.ToString("0.##"), (x, v) => { }),
                new("Enrolled", x => x.EnrolledCount.ToString(), (x, v) => { }), new("Evaluated", x => x.EvaluatedCount.ToString(), (x, v) => { }),
                new("Pass", x => x.PassCount.ToString(), (x, v) => { }), new("Fail", x => x.FailCount.ToString(), (x, v) => { }), new("Absent", x => x.AbsentCount.ToString(), (x, v) => { }),
                new("Average %", x => x.AveragePercentage?.ToString("0.##") ?? "", (x, v) => { }), new("Status", x => x.Status, (x, v) => { })
            };
            return File(_excel.Export(all, cols, "Assessments"), Xlsx, "Training-Assessments.xlsx");
        }

        private async Task<AssessmentFormVm> FormVm(AssessmentDto a, bool edit) => new() { A = a, IsEdit = edit, Ops = await OpsLookupsAsync() };

        [HttpGet, PermissionAuthorize(F, Actions.Create)]
        public async Task<IActionResult> Create(string? batchId) =>
            View("Form", await FormVm(new AssessmentDto { Status = "Scheduled", TrainingBatchId = batchId, AssessmentType = "Written", AssessmentDate = DateTime.Today, MaxMarks = 100, PassMarks = 40 }, false));

        [HttpGet, PermissionAuthorize(F, Actions.Edit)]
        public async Task<IActionResult> Edit(string id)
        {
            var a = await TryGet<AssessmentDto>($"{Ops}/assessments/{E(id)}");
            if (a == null) return NotFound();
            if (a.Status != "Scheduled") { TempData["Error"] = $"A {a.Status} assessment cannot be edited."; return RedirectToAction(nameof(Details), new { id }); }
            return View("Form", await FormVm(a, true));
        }

        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> Save(AssessmentDto vm)
        {
            bool edit = !string.IsNullOrEmpty(vm.Id);
            if (!await _perm.CanAsync(F, edit ? Actions.Edit : Actions.Create)) return Forbid();
            ModelState.Clear(); vm.Results = new();
            try
            {
                var r = await _api.PostAsync<TrainingActionResult>($"{Ops}/assessments", vm);
                TempData["Success"] = r.Message;
                return RedirectToAction(nameof(Details), new { id = r.Id });
            }
            catch (Exception ex) { TempData["Error"] = ApiMessage(ex); return View("Form", await FormVm(vm, edit)); }
        }

        [HttpGet, PermissionAuthorize(F, Actions.View)]
        public async Task<IActionResult> Details(string id)
        {
            var a = await TryGet<AssessmentDto>($"{Ops}/assessments/{E(id)}");
            if (a == null) return NotFound();
            return View(new AssessmentDetailVm
            {
                A = a, History = await OpsHistoryAsync("assessments", id),
                CanEdit = await _perm.CanAsync(F, Actions.Edit), CanDelete = await _perm.CanAsync(F, Actions.Delete)
            });
        }

        [HttpPost, ValidateAntiForgeryToken, PermissionAuthorize(F, Actions.Edit)]
        public async Task<IActionResult> SaveResults(string id, List<AssessmentResultDto>? rows)
        {
            try
            {
                var r = await _api.PostAsync<TrainingActionResult>($"{Ops}/assessments/{E(id)}/results", new AssessmentResultsRequest { Rows = rows ?? new() });
                TempData["Success"] = r.Message;
            }
            catch (Exception ex) { TempData["Error"] = ApiMessage(ex); }
            return RedirectToAction(nameof(Details), new { id });
        }

        [HttpPost, ValidateAntiForgeryToken, PermissionAuthorize(F, Actions.Edit)]
        public async Task<IActionResult> ChangeStatus(string id, string status, string? remarks)
        {
            try { var r = await _api.PostAsync<TrainingActionResult>($"{Ops}/assessments/{E(id)}/status", new AssessmentStatusRequest { Status = status, Remarks = remarks }); TempData["Success"] = r.Message; }
            catch (Exception ex) { TempData["Error"] = ApiMessage(ex); }
            return RedirectToAction(nameof(Details), new { id });
        }

        [HttpPost, ValidateAntiForgeryToken, PermissionAuthorize(F, Actions.Delete)]
        public async Task<IActionResult> Delete(string id)
        {
            try { await _api.PostAsync<JObject>($"{Ops}/assessments/{E(id)}/delete", new { }); TempData["Success"] = "Assessment deleted."; }
            catch (Exception ex) { TempData["Error"] = ApiMessage(ex); return RedirectToAction(nameof(Details), new { id }); }
            return RedirectToAction(nameof(Index));
        }
    }
}
