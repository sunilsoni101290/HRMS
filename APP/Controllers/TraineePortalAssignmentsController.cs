using APP.Attributes;
using APP.Helpers;
using APP.Services.Interfaces;
using Application.DTOs.Training;
using Microsoft.AspNetCore.Mvc;

namespace APP.Controllers
{
    /// <summary>Trainee Self Service Portal - Assignments: list, read instructions, submit text and / or a file, see marks and feedback.</summary>
    [JwtAuthorize]
    [Route("TraineePortal/Assignments")]
    public class TraineePortalAssignmentsController : Controller
    {
        private readonly IApiService _api;
        private readonly IEmployeeDocumentFileStore _store;
        public TraineePortalAssignmentsController(IApiService api, IEmployeeDocumentFileStore store) { _api = api; _store = store; }

        private IActionResult? Guard() => SessionHelper.IsTraineeRole() ? null : RedirectToAction("Index", SessionHelper.IsAdminRole() ? "Dashboard" : "EmployeeDashboard");
        private static string E(string? v) => Uri.EscapeDataString(v ?? "");

        [HttpGet]
        public async Task<IActionResult> Index()
        {
            if (Guard() is { } g) return g;
            try { return View(await _api.GetAsync<List<TraineeAssignmentItem>>("trainee-portal/assignments") ?? new()); }
            catch (ApiException ex) when (ex.StatusCode == 403) { return RedirectToAction("Dashboard", "TraineePortal"); }
            catch (Exception ex) when (ex is not ApiException { StatusCode: 401 }) { TempData["Error"] = TraineePortalProfileController.ApiMessage(ex); return View(new List<TraineeAssignmentItem>()); }
        }

        [HttpGet("Detail/{id}")]
        public async Task<IActionResult> Detail(string id)
        {
            if (Guard() is { } g) return g;
            try { return View(await _api.GetAsync<TraineeAssignmentDetail>($"trainee-portal/assignments/{E(id)}") ?? new()); }
            catch (Exception ex) when (ex is not ApiException { StatusCode: 401 }) { TempData["Error"] = TraineePortalProfileController.ApiMessage(ex); return RedirectToAction(nameof(Index)); }
        }

        [HttpPost("Submit/{id}"), ValidateAntiForgeryToken, RequestSizeLimit(60_000_000)]
        public async Task<IActionResult> Submit(string id, string? answerText, IFormFile? file)
        {
            if (Guard() is { } g) return g;
            StoredDocumentFile? stored = null;
            try
            {
                var payload = new AssignmentSubmitPayload { AnswerText = answerText };
                if (file != null && file.Length > 0)
                {
                    var err = await _store.ValidateAsync(file);
                    if (err != null) { TempData["Error"] = err; return RedirectToAction(nameof(Detail), new { id }); }
                    stored = await _store.SaveAsync(file, SessionHelper.GetActiveTenantId);
                    payload.StoredPath = stored.StoredPath; payload.FileName = stored.FileName; payload.Extension = stored.Extension; payload.FileSize = stored.Size;
                }
                var r = await _api.PostAsync<AssignmentSubmitResult>($"trainee-portal/assignments/{E(id)}/submit", payload);
                if (!string.IsNullOrEmpty(r?.ReplacedPath)) _store.DiscardUnreferenced(r.ReplacedPath);
                TempData["Success"] = r?.Message ?? "Assignment submitted.";
            }
            catch (Exception ex) when (ex is not ApiException { StatusCode: 401 })
            {
                if (stored != null) _store.DiscardUnreferenced(stored.StoredPath);   // never became a record
                TempData["Error"] = TraineePortalProfileController.ApiMessage(ex);
            }
            return RedirectToAction(nameof(Detail), new { id });
        }

        [HttpGet("Download/{id}")]
        public async Task<IActionResult> Download(string id, bool mine = false)
        {
            if (Guard() is { } g) return g;
            try
            {
                var f = await _api.GetAsync<StoredFileInfo>($"trainee-portal/assignments/{E(id)}/file?mine={(mine ? "true" : "false")}");
                var path = f == null ? null : _store.ResolvePhysicalPath(f.StoredPath);
                if (path != null)
                {
                    Response.Headers["X-Content-Type-Options"] = "nosniff";
                    Response.Headers["Cache-Control"] = "private, no-store";
                    return PhysicalFile(path, _store.ContentTypeFor(f!.Extension), Path.GetFileName(f.FileName ?? "file"));
                }
                TempData["Error"] = "The file was not found.";
            }
            catch (Exception ex) when (ex is not ApiException { StatusCode: 401 }) { TempData["Error"] = TraineePortalProfileController.ApiMessage(ex); }
            return RedirectToAction(nameof(Detail), new { id });
        }
    }
}
