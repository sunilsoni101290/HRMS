using APP.Attributes;
using APP.Models;
using APP.Services.Interfaces;
using Application.DTOs.Training;
using Domain.Helper;
using Microsoft.AspNetCore.Mvc;

namespace APP.Controllers
{
    /// <summary>Completion evaluation per batch: criteria snapshot, trainer sign-off, HR decision.</summary>
    [JwtAuthorize]
    public class TrainingCompletionController : TrainingControllerBase
    {
        private const string F = AppFeatureConstants.TRAINING_COMPLETION;
        private const string Cert = AppFeatureConstants.TRAINING_CERTIFICATE;
        public TrainingCompletionController(IApiService api, IPermissionContext perm, APP.Excel.IExcelEngine excel) : base(api, perm, excel) { }

        [HttpGet, PermissionAuthorize(F, Actions.View)]
        public async Task<IActionResult> Index(string? batchId)
        {
            var vm = new TrainingCompletionIndexVm
            {
                Lookups = (await TryGet<OpsLookups>($"{Cmp}/lookups")) ?? new(), BatchId = batchId,
                CanEdit = await _perm.CanAsync(F, Actions.Edit), CanApprove = await _perm.CanAsync(F, Actions.Approve), CanIssue = await _perm.CanAsync(Cert, Actions.Create)
            };
            if (!string.IsNullOrEmpty(batchId))
            {
                try { vm.Batch = await _api.GetAsync<CompletionBatchDto>($"{Cmp}/batch/{E(batchId)}"); }
                catch (Exception ex) { TempData["Error"] = ApiMessage(ex); }
            }
            return View(vm);
        }

        [HttpPost, ValidateAntiForgeryToken, PermissionAuthorize(F, Actions.Edit)]
        public async Task<IActionResult> Evaluate(string batchId)
        {
            try { var r = await _api.PostAsync<TrainingActionResult>($"{Cmp}/batch/{E(batchId)}/evaluate", new { }); TempData["Success"] = r.Message; }
            catch (Exception ex) { TempData["Error"] = ApiMessage(ex); }
            return RedirectToAction(nameof(Index), new { batchId });
        }

        [HttpPost, ValidateAntiForgeryToken, PermissionAuthorize(F, Actions.Edit)]
        public async Task<IActionResult> Trainer(string id, string batchId, bool approved, string? remarks)
        {
            try { var r = await _api.PostAsync<TrainingActionResult>($"{Cmp}/{E(id)}/trainer-approval", new CompletionTrainerRequest { Approved = approved, Remarks = remarks }); TempData["Success"] = r.Message; }
            catch (Exception ex) { TempData["Error"] = ApiMessage(ex); }
            return RedirectToAction(nameof(Index), new { batchId });
        }

        [HttpPost, ValidateAntiForgeryToken, PermissionAuthorize(F, Actions.Approve)]
        public async Task<IActionResult> Decide(string id, string batchId, string decision, string? grade, DateTime? completionDate, string? remarks)
        {
            try { var r = await _api.PostAsync<TrainingActionResult>($"{Cmp}/{E(id)}/decision", new CompletionDecisionRequest { Decision = decision, Grade = grade, CompletionDate = completionDate, Remarks = remarks }); TempData["Success"] = r.Message; }
            catch (Exception ex) { TempData["Error"] = ApiMessage(ex); }
            return RedirectToAction(nameof(Index), new { batchId });
        }
    }
}
