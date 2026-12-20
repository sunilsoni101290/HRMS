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
    public class TrainingProgramController : TrainingControllerBase
    {
        private const string F = AppFeatureConstants.TRAINING_PROGRAM;
        public TrainingProgramController(IApiService api, IPermissionContext perm, APP.Excel.IExcelEngine excel) : base(api, perm, excel) { }

        private static string Qs(ProgramQuery q, int page, int size) => $"{Api}/programs?search={E(q.Search)}&categoryId={E(q.CategoryId)}&status={E(q.Status)}&page={page}&pageSize={size}";

        [HttpGet, PermissionAuthorize(F, Actions.View)]
        public async Task<IActionResult> Index([FromQuery] ProgramQuery q)
        {
            q.Page = Math.Max(1, q.Page); q.PageSize = q.PageSize is < 5 or > 100 ? 25 : q.PageSize;
            return View(new ProgramIndexVm
            {
                Result = await _api.GetAsync<ProgramListResult>(Qs(q, q.Page, q.PageSize)) ?? new(), Query = q, Lookups = await LookupsAsync(),
                CanAdd = await _perm.CanAsync(F, Actions.Create), CanEdit = await _perm.CanAsync(F, Actions.Edit),
                CanDelete = await _perm.CanAsync(F, Actions.Delete), CanExport = await _perm.CanAsync(F, Actions.Export)
            });
        }

        [HttpGet, PermissionAuthorize(F, Actions.Export)]
        public async Task<IActionResult> Export([FromQuery] ProgramQuery q)
        {
            var all = await _api.GetAsync<List<ProgramListItem>>($"{Api}/programs/export?search={E(q.Search)}&categoryId={E(q.CategoryId)}&status={E(q.Status)}") ?? new();
            var cols = new List<APP.Excel.ExcelColumn<ProgramListItem>>
            {
                new("Code", x => x.Code, (x, v) => { }), new("Program", x => x.Name, (x, v) => { }), new("Category", x => x.CategoryName, (x, v) => { }),
                new("Training Type", x => x.TypeName, (x, v) => { }), new("Duration (days)", x => x.DurationDays.ToString(), (x, v) => { }),
                new("Total Hours", x => x.TotalHours.ToString("0.##"), (x, v) => { }), new("Pass %", x => x.PassPercentage?.ToString("0.##"), (x, v) => { }),
                new("Status", x => x.Status, (x, v) => { })
            };
            return File(_excel.Export(all, cols, "Training Programs"), Xlsx, "Training-Programs.xlsx");
        }

        private async Task<ProgramFormVm> FormVm(ProgramDto p, bool edit) => new() { P = p, IsEdit = edit, Lookups = await LookupsAsync(), Planning = await PlanningLookupsAsync() };

        [HttpGet, PermissionAuthorize(F, Actions.Create)]
        public async Task<IActionResult> Create() => View("Form", await FormVm(new ProgramDto { Status = "Active" }, false));

        [HttpGet, PermissionAuthorize(F, Actions.Edit)]
        public async Task<IActionResult> Edit(string id)
        {
            var p = await TryGet<ProgramDto>($"{Api}/programs/{E(id)}");
            return p == null ? NotFound() : View("Form", await FormVm(p, true));
        }

        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> Save(ProgramDto vm)
        {
            bool edit = !string.IsNullOrEmpty(vm.Id);
            if (!await _perm.CanAsync(F, edit ? Actions.Edit : Actions.Create)) return Forbid();
            ModelState.Clear();
            try
            {
                var r = await _api.PostAsync<TrainingActionResult>($"{Api}/programs", vm);
                TempData["Success"] = r.Message;
                return RedirectToAction(nameof(Details), new { id = r.Id });
            }
            catch (Exception ex) { TempData["Error"] = ApiMessage(ex); return View("Form", await FormVm(vm, edit)); }
        }

        [HttpGet, PermissionAuthorize(F, Actions.View)]
        public async Task<IActionResult> Details(string id)
        {
            var p = await TryGet<ProgramDto>($"{Api}/programs/{E(id)}");
            if (p == null) return NotFound();
            return View(new ProgramDetailVm
            {
                P = p, History = await HistoryAsync("programs", id),
                CanEdit = await _perm.CanAsync(F, Actions.Edit), CanDelete = await _perm.CanAsync(F, Actions.Delete),
                CanCreateBatch = await _perm.CanAsync(AppFeatureConstants.TRAINING_BATCH, Actions.Create)
            });
        }

        [HttpPost, ValidateAntiForgeryToken, PermissionAuthorize(F, Actions.Delete)]
        public async Task<IActionResult> Delete(string id)
        {
            try { await _api.PostAsync<JObject>($"{Api}/programs/{E(id)}/delete", new { }); TempData["Success"] = "Program deleted."; }
            catch (Exception ex) { TempData["Error"] = ApiMessage(ex); return RedirectToAction(nameof(Details), new { id }); }
            return RedirectToAction(nameof(Index));
        }
    }
}
