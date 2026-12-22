using APP.Attributes;
using APP.Helpers;
using APP.Services.Interfaces;
using Application.DTOs.Training;
using Domain.Helper;
using Microsoft.AspNetCore.Mvc;

namespace APP.Controllers
{
    /// <summary>HR / trainer: create and publish assignments for a batch, review submissions, grade or return them. Permission: Training Assessment (View / Create / Edit / Delete), enforced again by the API.</summary>
    [JwtAuthorize]
    public class TrainingAssignmentController : Controller
    {
        private const string F = AppFeatureConstants.TRAINING_ASSESSMENT;
        private const string Api = "training-assignments";
        private readonly IApiService _api;
        private readonly IPermissionContext _perm;
        private readonly IEmployeeDocumentFileStore _store;
        public TrainingAssignmentController(IApiService api, IPermissionContext perm, IEmployeeDocumentFileStore store) { _api = api; _perm = perm; _store = store; }

        private static string E(string? v) => Uri.EscapeDataString(v ?? "");

        [HttpGet, PermissionAuthorize(F, Actions.View)]
        public async Task<IActionResult> Index(string? batchId, string? status, string? search)
        {
            ViewBag.BatchId = batchId; ViewBag.Status = status; ViewBag.Search = search;
            ViewBag.CanAdd = await _perm.CanAsync(F, Actions.Create); ViewBag.CanEdit = await _perm.CanAsync(F, Actions.Edit); ViewBag.CanDelete = await _perm.CanAsync(F, Actions.Delete);
            try
            {
                ViewBag.Batches = await _api.GetAsync<List<AssignmentBatchOption>>($"{Api}/batches") ?? new();
                return View(await _api.GetAsync<List<AssignmentListItem>>($"{Api}?batchId={E(batchId)}&status={E(status)}&search={E(search)}") ?? new());
            }
            catch (Exception ex) when (ex is not ApiException { StatusCode: 401 })
            {
                TempData["Error"] = TraineePortalProfileController.ApiMessage(ex);
                ViewBag.Batches = new List<AssignmentBatchOption>();
                return View(new List<AssignmentListItem>());
            }
        }

        private async Task<IActionResult> FormView(AssignmentDto dto, bool edit)
        {
            ViewBag.IsEdit = edit;
            ViewBag.Batches = await _api.GetAsync<List<AssignmentBatchOption>>($"{Api}/batches") ?? new();
            return View("Form", dto);
        }

        [HttpGet, PermissionAuthorize(F, Actions.Create)]
        public Task<IActionResult> Create(string? batchId) => FormView(new AssignmentDto { TrainingBatchId = batchId ?? "" }, false);

        [HttpGet, PermissionAuthorize(F, Actions.Edit)]
        public async Task<IActionResult> Edit(string id)
        {
            try { var d = await _api.GetAsync<AssignmentDto>($"{Api}/{E(id)}"); return d == null ? NotFound() : await FormView(d, true); }
            catch (Exception ex) when (ex is not ApiException { StatusCode: 401 }) { TempData["Error"] = TraineePortalProfileController.ApiMessage(ex); return RedirectToAction(nameof(Index)); }
        }

        [HttpPost, ValidateAntiForgeryToken, RequestSizeLimit(60_000_000)]
        public async Task<IActionResult> Save(AssignmentDto dto, IFormFile? file)
        {
            bool edit = !string.IsNullOrEmpty(dto.Id);
            if (!await _perm.CanAsync(F, edit ? Actions.Edit : Actions.Create)) return RedirectToAction(nameof(Index));
            StoredDocumentFile? stored = null; string? oldPath = null;
            // file fields are never trusted from the browser
            dto.AttachmentPath = null; dto.AttachmentName = null; dto.AttachmentExtension = null; dto.AttachmentSize = 0; dto.ReplaceAttachment = false;
            try
            {
                if (edit) oldPath = (await _api.GetAsync<AssignmentDto>($"{Api}/{E(dto.Id)}"))?.AttachmentPath;
                if (file != null && file.Length > 0)
                {
                    var err = await _store.ValidateAsync(file);
                    if (err != null) { TempData["Error"] = err; return await FormView(dto, edit); }
                    stored = await _store.SaveAsync(file, SessionHelper.GetActiveTenantId);
                    dto.AttachmentPath = stored.StoredPath; dto.AttachmentName = stored.FileName; dto.AttachmentExtension = stored.Extension; dto.AttachmentSize = stored.Size; dto.ReplaceAttachment = true;
                }
                await _api.PostAsync<Newtonsoft.Json.Linq.JObject>(Api, dto);
                if (!string.IsNullOrEmpty(oldPath) && (dto.RemoveAttachment || (stored != null && oldPath != stored.StoredPath))) _store.DiscardUnreferenced(oldPath);
                TempData["Success"] = "Assignment saved.";
                return RedirectToAction(nameof(Index));
            }
            catch (Exception ex) when (ex is not ApiException { StatusCode: 401 })
            {
                if (stored != null) _store.DiscardUnreferenced(stored.StoredPath);
                TempData["Error"] = TraineePortalProfileController.ApiMessage(ex);
                return await FormView(dto, edit);
            }
        }

        [HttpPost, ValidateAntiForgeryToken, PermissionAuthorize(F, Actions.Delete)]
        public async Task<IActionResult> Delete(string id)
        {
            try
            {
                var old = (await _api.GetAsync<AssignmentDto>($"{Api}/{E(id)}"))?.AttachmentPath;
                await _api.PostAsync<Newtonsoft.Json.Linq.JObject>($"{Api}/{E(id)}/delete", new { });
                if (!string.IsNullOrEmpty(old)) _store.DiscardUnreferenced(old);
                TempData["Success"] = "Assignment deleted.";
            }
            catch (Exception ex) when (ex is not ApiException { StatusCode: 401 }) { TempData["Error"] = TraineePortalProfileController.ApiMessage(ex); }
            return RedirectToAction(nameof(Index));
        }

        [HttpGet, PermissionAuthorize(F, Actions.View)]
        public async Task<IActionResult> Submissions(string id)
        {
            ViewBag.CanEdit = await _perm.CanAsync(F, Actions.Edit);
            try { return View(await _api.GetAsync<AssignmentSubmissionsDto>($"{Api}/{E(id)}/submissions") ?? new()); }
            catch (Exception ex) when (ex is not ApiException { StatusCode: 401 }) { TempData["Error"] = TraineePortalProfileController.ApiMessage(ex); return RedirectToAction(nameof(Index)); }
        }

        [HttpPost, ValidateAntiForgeryToken, PermissionAuthorize(F, Actions.Edit)]
        public Task<IActionResult> Grade(string assignmentId, AssignmentReviewRequest req) => Review($"{Api}/grade", assignmentId, req, "Submission graded.");

        [HttpPost, ValidateAntiForgeryToken, PermissionAuthorize(F, Actions.Edit)]
        public Task<IActionResult> Return(string assignmentId, AssignmentReviewRequest req) => Review($"{Api}/return", assignmentId, req, "Returned to the trainee for re-submission.");

        private async Task<IActionResult> Review(string url, string assignmentId, AssignmentReviewRequest req, string ok)
        {
            try { await _api.PostAsync<Newtonsoft.Json.Linq.JObject>(url, req); TempData["Success"] = ok; }
            catch (Exception ex) when (ex is not ApiException { StatusCode: 401 }) { TempData["Error"] = TraineePortalProfileController.ApiMessage(ex); }
            return RedirectToAction(nameof(Submissions), new { id = assignmentId });
        }

        [HttpGet, PermissionAuthorize(F, Actions.View)]
        public async Task<IActionResult> DownloadAttachment(string id)
        {
            var d = await _api.GetAsync<AssignmentDto>($"{Api}/{E(id)}");
            return Stream(d?.AttachmentPath, d?.AttachmentExtension, d?.AttachmentName) ?? Missing(nameof(Index), null);
        }

        [HttpGet, PermissionAuthorize(F, Actions.View)]
        public async Task<IActionResult> DownloadSubmission(string id, string assignmentId)
        {
            try
            {
                var f = await _api.GetAsync<StoredFileInfo>($"{Api}/submissions/{E(id)}/file");
                return Stream(f?.StoredPath, f?.Extension, f?.FileName) ?? Missing(nameof(Submissions), assignmentId);
            }
            catch (Exception ex) when (ex is not ApiException { StatusCode: 401 }) { TempData["Error"] = TraineePortalProfileController.ApiMessage(ex); return RedirectToAction(nameof(Submissions), new { id = assignmentId }); }
        }

        private IActionResult? Stream(string? storedPath, string? ext, string? name)
        {
            var path = _store.ResolvePhysicalPath(storedPath);
            if (path == null) return null;
            Response.Headers["X-Content-Type-Options"] = "nosniff";
            Response.Headers["Cache-Control"] = "private, no-store";
            return PhysicalFile(path, _store.ContentTypeFor(ext), Path.GetFileName(name ?? "file"));
        }

        private IActionResult Missing(string action, string? id)
        {
            TempData["Error"] = "The file was not found.";
            return id == null ? RedirectToAction(action) : RedirectToAction(action, new { id });
        }
    }
}
