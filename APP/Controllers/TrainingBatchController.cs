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
    public class TrainingBatchController : TrainingControllerBase
    {
        private const string F = AppFeatureConstants.TRAINING_BATCH;
        public TrainingBatchController(IApiService api, IPermissionContext perm, APP.Excel.IExcelEngine excel) : base(api, perm, excel) { }

        private static string Qs(BatchQuery q, int page, int size) =>
            $"{Api}/batches?search={E(q.Search)}&programId={E(q.ProgramId)}&branchId={E(q.BranchId)}&trainerId={E(q.TrainerId)}&status={E(q.Status)}&from={D(q.From)}&to={D(q.To)}&page={page}&pageSize={size}";

        [HttpGet, PermissionAuthorize(F, Actions.View)]
        public async Task<IActionResult> Index([FromQuery] BatchQuery q)
        {
            q.Page = Math.Max(1, q.Page); q.PageSize = q.PageSize is < 5 or > 100 ? 25 : q.PageSize;
            return View(new BatchIndexVm
            {
                Result = await _api.GetAsync<BatchListResult>(Qs(q, q.Page, q.PageSize)) ?? new(), Query = q,
                Lookups = await LookupsAsync(), Planning = await PlanningLookupsAsync(),
                CanAdd = await _perm.CanAsync(F, Actions.Create), CanEdit = await _perm.CanAsync(F, Actions.Edit),
                CanDelete = await _perm.CanAsync(F, Actions.Delete), CanExport = await _perm.CanAsync(F, Actions.Export)
            });
        }

        [HttpGet, PermissionAuthorize(F, Actions.Export)]
        public async Task<IActionResult> Export([FromQuery] BatchQuery q)
        {
            var all = await _api.GetAsync<List<BatchListItem>>(Qs(q, 1, 100).Replace($"{Api}/batches?", $"{Api}/batches/export?")) ?? new();
            var cols = new List<APP.Excel.ExcelColumn<BatchListItem>>
            {
                new("Batch Code", x => x.Code, (x, v) => { }), new("Batch", x => x.Name, (x, v) => { }), new("Program", x => x.ProgramName, (x, v) => { }),
                new("Branch", x => x.BranchName, (x, v) => { }), new("Trainer", x => x.TrainerName, (x, v) => { }), new("Location", x => x.LocationName, (x, v) => { }),
                new("Start", x => Ex(x.StartDate), (x, v) => { }), new("End", x => Ex(x.EndDate), (x, v) => { }),
                new("Capacity", x => x.Capacity.ToString(), (x, v) => { }), new("Enrolled", x => x.EnrolledCount.ToString(), (x, v) => { }), new("Status", x => x.Status, (x, v) => { })
            };
            return File(_excel.Export(all, cols, "Training Batches"), Xlsx, "Training-Batches.xlsx");
        }

        private async Task<BatchFormVm> FormVm(BatchDto b, bool edit) => new() { B = b, IsEdit = edit, Lookups = await LookupsAsync(), Planning = await PlanningLookupsAsync() };

        [HttpGet, PermissionAuthorize(F, Actions.Create)]
        public async Task<IActionResult> Create(string? programId)
        {
            var b = new BatchDto { Status = "Planned", TrainingProgramId = programId, StartDate = DateTime.Today, EndDate = DateTime.Today.AddDays(30), Capacity = 20 };
            if (!string.IsNullOrEmpty(programId))
            {
                var p = await TryGet<ProgramDto>($"{Api}/programs/{E(programId)}");
                if (p != null && p.DurationDays > 0) b.EndDate = DateTime.Today.AddDays(p.DurationDays - 1);
            }
            return View("Form", await FormVm(b, false));
        }

        [HttpGet, PermissionAuthorize(F, Actions.Edit)]
        public async Task<IActionResult> Edit(string id)
        {
            var b = await TryGet<BatchDto>($"{Api}/batches/{E(id)}");
            if (b == null) return NotFound();
            if (b.Status is "Completed" or "Cancelled") { TempData["Error"] = $"A {b.Status} batch cannot be edited."; return RedirectToAction(nameof(Details), new { id }); }
            return View("Form", await FormVm(b, true));
        }

        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> Save(BatchDto vm)
        {
            bool edit = !string.IsNullOrEmpty(vm.Id);
            if (!await _perm.CanAsync(F, edit ? Actions.Edit : Actions.Create)) return Forbid();
            ModelState.Clear(); vm.Trainees = new(); vm.Sessions = new();
            try
            {
                var r = await _api.PostAsync<TrainingActionResult>($"{Api}/batches", vm);
                TempData["Success"] = r.Message;
                return RedirectToAction(nameof(Details), new { id = r.Id });
            }
            catch (Exception ex) { TempData["Error"] = ApiMessage(ex); return View("Form", await FormVm(vm, edit)); }
        }

        [HttpGet, PermissionAuthorize(F, Actions.View)]
        public async Task<IActionResult> Details(string id)
        {
            var b = await TryGet<BatchDto>($"{Api}/batches/{E(id)}");
            if (b == null) return NotFound();
            return View(new BatchDetailVm
            {
                B = b, History = await HistoryAsync("batches", id),
                CanEdit = await _perm.CanAsync(F, Actions.Edit), CanDelete = await _perm.CanAsync(F, Actions.Delete),
                CanAddSession = await _perm.CanAsync(AppFeatureConstants.TRAINING_SCHEDULE, Actions.Create),
                CanViewSessions = await _perm.CanAsync(AppFeatureConstants.TRAINING_SCHEDULE, Actions.View)
            });
        }

        [HttpPost, ValidateAntiForgeryToken, PermissionAuthorize(F, Actions.Delete)]
        public async Task<IActionResult> Delete(string id)
        {
            try { await _api.PostAsync<JObject>($"{Api}/batches/{E(id)}/delete", new { }); TempData["Success"] = "Batch deleted."; }
            catch (Exception ex) { TempData["Error"] = ApiMessage(ex); return RedirectToAction(nameof(Details), new { id }); }
            return RedirectToAction(nameof(Index));
        }

        [HttpPost, ValidateAntiForgeryToken, PermissionAuthorize(F, Actions.Edit)]
        public async Task<IActionResult> ChangeStatus(string id, string status, string? remarks)
        {
            try { await _api.PostAsync<JObject>($"{Api}/batches/{E(id)}/status", new BatchStatusRequest { Status = status, Remarks = remarks }); TempData["Success"] = "Batch status changed to " + status + "."; }
            catch (Exception ex) { TempData["Error"] = ApiMessage(ex); }
            return RedirectToAction(nameof(Details), new { id });
        }

        [HttpPost, ValidateAntiForgeryToken, PermissionAuthorize(F, Actions.Edit)]
        public async Task<IActionResult> Enroll(string id, List<string>? traineeIds)
        {
            try
            {
                var r = await _api.PostAsync<TrainingActionResult>($"{Api}/batches/{E(id)}/enroll", new BatchEnrollRequest { TraineeIds = traineeIds ?? new() });
                TempData["Success"] = r.Message;
            }
            catch (Exception ex) { TempData["Error"] = ApiMessage(ex); }
            return RedirectToAction(nameof(Details), new { id });
        }

        [HttpPost, ValidateAntiForgeryToken, PermissionAuthorize(F, Actions.Edit)]
        public async Task<IActionResult> RemoveTrainee(string id, string traineeId, string? remarks)
        {
            try { await _api.PostAsync<JObject>($"{Api}/batches/{E(id)}/trainees/{E(traineeId)}/remove", new BatchRemoveTraineeRequest { Remarks = remarks }); TempData["Success"] = "Trainee removed from the batch."; }
            catch (Exception ex) { TempData["Error"] = ApiMessage(ex); }
            return RedirectToAction(nameof(Details), new { id });
        }

        /// <summary>JSON for the enrol picker (search + paging).</summary>
        [HttpGet, PermissionAuthorize(F, Actions.Edit)]
        public async Task<IActionResult> Eligible(string id, string? search, int page = 1)
        {
            try
            {
                var r = await _api.GetAsync<JArray>($"{Api}/batches/{E(id)}/eligible-trainees?search={E(search)}&page={page}");
                return Content((r ?? new JArray()).ToString(), "application/json");
            }
            catch (Exception ex) { return BadRequest(new { message = ApiMessage(ex) }); }
        }
    }
}
