using APP.Attributes;
using APP.Helpers;
using APP.Services.Interfaces;
using Application.DTOs.Training;
using Microsoft.AspNetCore.Mvc;

namespace APP.Controllers
{
    /// <summary>Trainee Self Service Portal - Learning Materials of the trainee's own programs / batches. Files stay in the private store and are streamed only after the API authorises the trainee.</summary>
    [JwtAuthorize]
    [Route("TraineePortal/Materials")]
    public class TraineePortalMaterialsController : Controller
    {
        private readonly IApiService _api;
        private readonly IEmployeeDocumentFileStore _store;
        public TraineePortalMaterialsController(IApiService api, IEmployeeDocumentFileStore store) { _api = api; _store = store; }

        [HttpGet]
        public async Task<IActionResult> Index(string? batchId, string? search, string? type)
        {
            if (!SessionHelper.IsTraineeRole()) return RedirectToAction("Index", SessionHelper.IsAdminRole() ? "Dashboard" : "EmployeeDashboard");
            var vm = new TraineeMaterialsPageVm { BatchId = batchId, Search = search, Type = type };
            try
            {
                vm.Items = await _api.GetAsync<List<TraineeMaterialItem>>($"trainee-portal/materials?batchId={Uri.EscapeDataString(batchId ?? "")}&search={Uri.EscapeDataString(search ?? "")}&type={Uri.EscapeDataString(type ?? "")}") ?? new();
                vm.Batches = await _api.GetAsync<List<LearningBatchItem>>("trainee-portal/learning") ?? new();
            }
            catch (ApiException ex) when (ex.StatusCode == 403) { return RedirectToAction("Dashboard", "TraineePortal"); }
            catch (Exception ex) when (ex is not ApiException { StatusCode: 401 }) { TempData["Error"] = TraineePortalProfileController.ApiMessage(ex); }
            return View(vm);
        }

        [HttpGet("Download/{id}")]
        public async Task<IActionResult> Download(string id)
        {
            if (!SessionHelper.IsTraineeRole()) return RedirectToAction("Index", "Dashboard");
            try
            {
                var f = await _api.GetAsync<StoredFileInfo>($"trainee-portal/materials/{Uri.EscapeDataString(id ?? "")}/file");
                var path = f == null ? null : _store.ResolvePhysicalPath(f.StoredPath);
                if (path != null)
                {
                    Response.Headers["X-Content-Type-Options"] = "nosniff";
                    Response.Headers["Cache-Control"] = "private, no-store";
                    return PhysicalFile(path, _store.ContentTypeFor(f!.Extension), Path.GetFileName(f.FileName ?? "material"));
                }
                if (f != null && !string.IsNullOrEmpty(f.ExternalUrl) && Uri.TryCreate(f.ExternalUrl, UriKind.Absolute, out var u) && (u.Scheme == Uri.UriSchemeHttp || u.Scheme == Uri.UriSchemeHttps))
                    return Redirect(f.ExternalUrl);
                TempData["Error"] = "The material file was not found.";
            }
            catch (Exception ex) when (ex is not ApiException { StatusCode: 401 }) { TempData["Error"] = TraineePortalProfileController.ApiMessage(ex); }
            return RedirectToAction(nameof(Index));
        }
    }

    public class TraineeMaterialsPageVm
    {
        public string? BatchId { get; set; }
        public string? Search { get; set; }
        public string? Type { get; set; }
        public List<TraineeMaterialItem> Items { get; set; } = new();
        public List<LearningBatchItem> Batches { get; set; } = new();
    }
}
