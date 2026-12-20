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
    public class TrainingScheduleController : TrainingControllerBase
    {
        private const string F = AppFeatureConstants.TRAINING_SCHEDULE;
        public TrainingScheduleController(IApiService api, IPermissionContext perm, APP.Excel.IExcelEngine excel) : base(api, perm, excel) { }

        private static string Qs(SessionQuery q, int page, int size, string path = "sessions") =>
            $"{Api}/{path}?search={E(q.Search)}&batchId={E(q.BatchId)}&trainerId={E(q.TrainerId)}&locationId={E(q.LocationId)}&branchId={E(q.BranchId)}&status={E(q.Status)}&from={D(q.From)}&to={D(q.To)}&page={page}&pageSize={size}";

        [HttpGet, PermissionAuthorize(F, Actions.View)]
        public async Task<IActionResult> Index([FromQuery] SessionQuery q)
        {
            q.Page = Math.Max(1, q.Page); q.PageSize = q.PageSize is < 5 or > 100 ? 25 : q.PageSize;
            return View(new ScheduleIndexVm
            {
                Result = await _api.GetAsync<SessionListResult>(Qs(q, q.Page, q.PageSize)) ?? new(), Query = q,
                Lookups = await LookupsAsync(), Planning = await PlanningLookupsAsync(),
                CanAdd = await _perm.CanAsync(F, Actions.Create), CanEdit = await _perm.CanAsync(F, Actions.Edit),
                CanDelete = await _perm.CanAsync(F, Actions.Delete), CanExport = await _perm.CanAsync(F, Actions.Export)
            });
        }

        [HttpGet, PermissionAuthorize(F, Actions.Export)]
        public async Task<IActionResult> Export([FromQuery] SessionQuery q)
        {
            var all = await _api.GetAsync<List<SessionListItem>>(Qs(q, 1, 100, "sessions/export")) ?? new();
            var cols = new List<APP.Excel.ExcelColumn<SessionListItem>>
            {
                new("Session Code", x => x.Code, (x, v) => { }), new("Batch", x => (x.BatchCode + " " + x.BatchName).Trim(), (x, v) => { }), new("Title", x => x.Title, (x, v) => { }),
                new("Date", x => Ex(x.SessionDate), (x, v) => { }), new("Start", x => x.StartTime, (x, v) => { }), new("End", x => x.EndTime, (x, v) => { }),
                new("Trainer", x => x.TrainerName, (x, v) => { }), new("Location", x => x.LocationName, (x, v) => { }), new("Status", x => x.Status, (x, v) => { })
            };
            return File(_excel.Export(all, cols, "Training Schedule"), Xlsx, "Training-Schedule.xlsx");
        }

        private async Task<ScheduleFormVm> FormVm(SessionDto s, bool edit) => new() { S = s, IsEdit = edit, Lookups = await LookupsAsync(), Planning = await PlanningLookupsAsync() };

        [HttpGet, PermissionAuthorize(F, Actions.Create)]
        public async Task<IActionResult> Create(string? batchId)
        {
            var s = new SessionDto { Status = "Scheduled", TrainingBatchId = batchId, SessionDate = DateTime.Today, StartTime = "10:00", EndTime = "12:00" };
            if (!string.IsNullOrEmpty(batchId))
            {
                var b = await TryGet<BatchDto>($"{Api}/batches/{E(batchId)}");
                if (b != null)
                {
                    s.TrainerId = b.TrainerId; s.TrainingLocationId = b.TrainingLocationId;
                    if (b.StartDate.HasValue && s.SessionDate < b.StartDate) s.SessionDate = b.StartDate;
                    if (b.EndDate.HasValue && s.SessionDate > b.EndDate) s.SessionDate = b.EndDate;
                }
            }
            return View("Form", await FormVm(s, false));
        }

        [HttpGet, PermissionAuthorize(F, Actions.Edit)]
        public async Task<IActionResult> Edit(string id)
        {
            var s = await TryGet<SessionDto>($"{Api}/sessions/{E(id)}");
            if (s == null) return NotFound();
            if (s.Status != "Scheduled") { TempData["Error"] = $"A {s.Status} session cannot be edited."; return RedirectToAction(nameof(Details), new { id }); }
            return View("Form", await FormVm(s, true));
        }

        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> Save(SessionDto vm)
        {
            bool edit = !string.IsNullOrEmpty(vm.Id);
            if (!await _perm.CanAsync(F, edit ? Actions.Edit : Actions.Create)) return Forbid();
            ModelState.Clear();
            try
            {
                var r = await _api.PostAsync<TrainingActionResult>($"{Api}/sessions", vm);
                TempData["Success"] = r.Message;
                return RedirectToAction(nameof(Details), new { id = r.Id });
            }
            catch (Exception ex) { TempData["Error"] = ApiMessage(ex); return View("Form", await FormVm(vm, edit)); }
        }

        [HttpGet, PermissionAuthorize(F, Actions.View)]
        public async Task<IActionResult> Details(string id)
        {
            var s = await TryGet<SessionDto>($"{Api}/sessions/{E(id)}");
            if (s == null) return NotFound();
            return View(new ScheduleDetailVm
            {
                S = s, History = await HistoryAsync("sessions", id),
                CanEdit = await _perm.CanAsync(F, Actions.Edit), CanDelete = await _perm.CanAsync(F, Actions.Delete)
            });
        }

        [HttpPost, ValidateAntiForgeryToken, PermissionAuthorize(F, Actions.Delete)]
        public async Task<IActionResult> Delete(string id, string? batchId)
        {
            try { await _api.PostAsync<JObject>($"{Api}/sessions/{E(id)}/delete", new { }); TempData["Success"] = "Session deleted."; }
            catch (Exception ex) { TempData["Error"] = ApiMessage(ex); return RedirectToAction(nameof(Details), new { id }); }
            return string.IsNullOrEmpty(batchId) ? RedirectToAction(nameof(Index)) : RedirectToAction("Details", "TrainingBatch", new { id = batchId });
        }

        [HttpPost, ValidateAntiForgeryToken, PermissionAuthorize(F, Actions.Edit)]
        public async Task<IActionResult> ChangeStatus(string id, string status, string? remarks)
        {
            try { await _api.PostAsync<JObject>($"{Api}/sessions/{E(id)}/status", new SessionStatusRequest { Status = status, Remarks = remarks }); TempData["Success"] = "Session marked " + status + "."; }
            catch (Exception ex) { TempData["Error"] = ApiMessage(ex); }
            return RedirectToAction(nameof(Details), new { id });
        }
    }
}
