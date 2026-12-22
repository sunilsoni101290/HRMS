using APP.Attributes;
using APP.Models;
using APP.Services.Interfaces;
using Application.DTOs.Training;
using Domain.Helper;
using Microsoft.AspNetCore.Mvc;

namespace APP.Controllers
{
    [JwtAuthorize]
    public class TrainingStipendAssignmentController : TrainingControllerBase
    {
        private const string F = AppFeatureConstants.TRAINING_STIPEND_ASSIGNMENT;
        public TrainingStipendAssignmentController(IApiService api, IPermissionContext perm, APP.Excel.IExcelEngine excel) : base(api, perm, excel) { }

        private static string Qs(StipendAssignmentQuery q, int page, int size) => $"search={E(q.Search)}&status={E(q.Status)}&traineeId={E(q.TraineeId)}&page={page}&pageSize={size}";

        [HttpGet, PermissionAuthorize(F, Actions.View)]
        public async Task<IActionResult> Index([FromQuery] StipendAssignmentQuery q)
        {
            q.Page = Math.Max(1, q.Page); q.PageSize = q.PageSize is < 5 or > 100 ? 25 : q.PageSize;
            return View(new TraineeStipendAssignmentIndexVm
            {
                Result = await _api.GetAsync<StipendAssignmentListResult>($"{Stp}/assignments?{Qs(q, q.Page, q.PageSize)}") ?? new(), Query = q,
                CanAdd = await _perm.CanAsync(F, Actions.Create), CanEdit = await _perm.CanAsync(F, Actions.Edit),
                CanDelete = await _perm.CanAsync(F, Actions.Delete), CanExport = await _perm.CanAsync(F, Actions.Export)
            });
        }

        [HttpGet, PermissionAuthorize(F, Actions.Export)]
        public async Task<IActionResult> Export([FromQuery] StipendAssignmentQuery q)
        {
            var all = await _api.GetAsync<List<StipendAssignmentDto>>($"{Stp}/assignments/export?{Qs(q, 1, 100)}") ?? new();
            var cols = new List<APP.Excel.ExcelColumn<StipendAssignmentDto>>
            {
                new("Trainee Code", x => x.TraineeCode, (x, v) => { }), new("Trainee", x => x.TraineeName, (x, v) => { }),
                new("Structure", x => $"{x.StructureCode} v{x.StructureVersion}", (x, v) => { }), new("Rate", x => x.RateText, (x, v) => { }),
                new("From", x => Ex(x.EffectiveFrom), (x, v) => { }), new("To", x => Ex(x.EffectiveTo), (x, v) => { }),
                new("Payment Method", x => x.PaymentMethod, (x, v) => { }), new("Status", x => x.Status, (x, v) => { })
            };
            return File(_excel.Export(all, cols, "Trainee Stipend"), Xlsx, "Trainee-Stipend-Assignments.xlsx");
        }

        private async Task<TraineeStipendAssignmentFormVm> FormVm(StipendAssignmentDto a, bool edit) => new() { A = a, IsEdit = edit, Lookups = await StipendLookupsAsync() };

        [HttpGet, PermissionAuthorize(F, Actions.Create)]
        public async Task<IActionResult> Create(string? traineeId) =>
            View("Form", await FormVm(new StipendAssignmentDto { TraineeId = traineeId, EffectiveFrom = DateTime.Today, PaymentMethod = "BankTransfer" }, false));

        [HttpGet, PermissionAuthorize(F, Actions.Edit)]
        public async Task<IActionResult> Edit(string id)
        {
            var a = await TryGet<StipendAssignmentDto>($"{Stp}/assignments/{E(id)}");
            if (a == null) return NotFound();
            if (!a.Unused || a.Status == "Cancelled") { TempData["Error"] = "This assignment is already used in a run or cancelled. End it and create a new assignment instead."; return RedirectToAction(nameof(Index)); }
            return View("Form", await FormVm(a, true));
        }

        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> Save(StipendAssignmentDto vm)
        {
            bool edit = !string.IsNullOrEmpty(vm.Id);
            if (!await _perm.CanAsync(F, edit ? Actions.Edit : Actions.Create)) return Forbid();
            ModelState.Clear();
            try
            {
                var r = await _api.PostAsync<TrainingActionResult>($"{Stp}/assignments", vm);
                TempData["Success"] = r.Message;
                return RedirectToAction(nameof(Index));
            }
            catch (Exception ex) { TempData["Error"] = ApiMessage(ex); return View("Form", await FormVm(vm, edit)); }
        }

        [HttpPost, ValidateAntiForgeryToken, PermissionAuthorize(F, Actions.Edit)]
        public async Task<IActionResult> End(string id, DateTime? effectiveTo, string? remarks)
        {
            try { var r = await _api.PostAsync<TrainingActionResult>($"{Stp}/assignments/{E(id)}/end", new StipendAssignmentEndRequest { EffectiveTo = effectiveTo, Remarks = remarks }); TempData["Success"] = r.Message; }
            catch (Exception ex) { TempData["Error"] = ApiMessage(ex); }
            return RedirectToAction(nameof(Index));
        }

        [HttpPost, ValidateAntiForgeryToken, PermissionAuthorize(F, Actions.Delete)]
        public async Task<IActionResult> Cancel(string id, string? remarks)
        {
            try { var r = await _api.PostAsync<TrainingActionResult>($"{Stp}/assignments/{E(id)}/cancel", new StipendReasonRequest { Remarks = remarks }); TempData["Success"] = r.Message; }
            catch (Exception ex) { TempData["Error"] = ApiMessage(ex); }
            return RedirectToAction(nameof(Index));
        }
    }
}
