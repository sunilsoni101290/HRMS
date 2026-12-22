using APP.Attributes;
using APP.Helpers;
using APP.Models;
using APP.Services.Interfaces;
using Application.DTOs.Training;
using Domain.Helper;
using Microsoft.AspNetCore.Mvc;
using Newtonsoft.Json.Linq;

namespace APP.Controllers
{
    [JwtAuthorize]
    public class TrainingFeedbackController : TrainingControllerBase
    {
        private const string F = AppFeatureConstants.TRAINING_FEEDBACK;
        public TrainingFeedbackController(IApiService api, IPermissionContext perm, APP.Excel.IExcelEngine excel) : base(api, perm, excel) { }

        private static string Qs(FeedbackQuery q, int page, int size) => $"search={E(q.Search)}&batchId={E(q.BatchId)}&page={page}&pageSize={size}";

        [HttpGet, PermissionAuthorize(F, Actions.View)]
        public async Task<IActionResult> Index([FromQuery] FeedbackQuery q)
        {
            q.Page = Math.Max(1, q.Page); q.PageSize = q.PageSize is < 5 or > 100 ? 25 : q.PageSize;
            return View(new FeedbackIndexVm
            {
                Result = await _api.GetAsync<FeedbackListResult>($"{Ops}/feedback?{Qs(q, q.Page, q.PageSize)}") ?? new(), Query = q, Ops = await OpsLookupsAsync(),
                CanAdd = await _perm.CanAsync(F, Actions.Create), CanEdit = await _perm.CanAsync(F, Actions.Edit),
                CanDelete = await _perm.CanAsync(F, Actions.Delete), CanExport = await _perm.CanAsync(F, Actions.Export)
            });
        }

        [HttpGet, PermissionAuthorize(F, Actions.Export)]
        public async Task<IActionResult> Export([FromQuery] FeedbackQuery q)
        {
            var all = await _api.GetAsync<List<FeedbackDto>>($"{Ops}/feedback/export?{Qs(q, 1, 100)}") ?? new();
            var cols = new List<APP.Excel.ExcelColumn<FeedbackDto>>
            {
                new("Batch", x => x.BatchName, (x, v) => { }), new("Trainee Code", x => x.TraineeCode, (x, v) => { }), new("Trainee", x => x.TraineeName, (x, v) => { }),
                new("Content", x => x.ContentRating.ToString(), (x, v) => { }), new("Trainer", x => x.TrainerRating.ToString(), (x, v) => { }),
                new("Facility", x => x.FacilityRating.ToString(), (x, v) => { }), new("Overall", x => x.OverallRating.ToString(), (x, v) => { }),
                new("Would Recommend", x => x.WouldRecommend == null ? "" : x.WouldRecommend.Value ? "Yes" : "No", (x, v) => { }),
                new("Comments", x => x.Comments, (x, v) => { }), new("Submitted On", x => Ex(x.SubmittedOn), (x, v) => { })
            };
            return File(_excel.Export(all, cols, "Feedback"), Xlsx, "Training-Feedback.xlsx");
        }

        private async Task<FeedbackFormVm> FormVm(FeedbackDto f, bool edit)
        {
            var vm = new FeedbackFormVm { F = f, IsEdit = edit, Ops = await OpsLookupsAsync() };
            if (!edit && !string.IsNullOrEmpty(f.TrainingBatchId))
            {
                try { vm.Trainees = await _api.GetAsync<List<EligibleTraineeItem>>($"{Ops}/feedback/trainees/{E(f.TrainingBatchId)}") ?? new(); }
                catch (Exception ex) when (ex is not ApiException { StatusCode: 401 }) { TempData["Error"] = ApiMessage(ex); }
            }
            return vm;
        }

        [HttpGet, PermissionAuthorize(F, Actions.Create)]
        public async Task<IActionResult> Create(string? batchId) =>
            View("Form", await FormVm(new FeedbackDto { TrainingBatchId = batchId, ContentRating = 5, TrainerRating = 5, FacilityRating = 5, OverallRating = 5 }, false));

        [HttpGet, PermissionAuthorize(F, Actions.Edit)]
        public async Task<IActionResult> Edit(string id)
        {
            var f = await TryGet<FeedbackDto>($"{Ops}/feedback/{E(id)}");
            return f == null ? NotFound() : View("Form", await FormVm(f, true));
        }

        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> Save(FeedbackDto vm)
        {
            bool edit = !string.IsNullOrEmpty(vm.Id);
            if (!await _perm.CanAsync(F, edit ? Actions.Edit : Actions.Create)) return Forbid();
            ModelState.Clear();
            try
            {
                var r = await _api.PostAsync<TrainingActionResult>($"{Ops}/feedback", vm);
                TempData["Success"] = r.Message;
                return RedirectToAction(nameof(Index), new { batchId = vm.TrainingBatchId });
            }
            catch (Exception ex) { TempData["Error"] = ApiMessage(ex); return View("Form", await FormVm(vm, edit)); }
        }

        [HttpPost, ValidateAntiForgeryToken, PermissionAuthorize(F, Actions.Delete)]
        public async Task<IActionResult> Delete(string id, string? batchId)
        {
            try { await _api.PostAsync<JObject>($"{Ops}/feedback/{E(id)}/delete", new { }); TempData["Success"] = "Feedback deleted."; }
            catch (Exception ex) { TempData["Error"] = ApiMessage(ex); }
            return RedirectToAction(nameof(Index), new { batchId });
        }
    }
}
