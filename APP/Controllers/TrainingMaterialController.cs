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
    /// <summary>Learning materials. Uploaded files go to the private store (never wwwroot) and are served only through Download.</summary>
    [JwtAuthorize]
    public class TrainingMaterialController : TrainingControllerBase
    {
        private const string F = AppFeatureConstants.TRAINING_MATERIAL;
        private readonly IEmployeeDocumentFileStore _store;
        public TrainingMaterialController(IApiService api, IPermissionContext perm, APP.Excel.IExcelEngine excel, IEmployeeDocumentFileStore store) : base(api, perm, excel) { _store = store; }

        [HttpGet, PermissionAuthorize(F, Actions.View)]
        public async Task<IActionResult> Index([FromQuery] MaterialQuery q)
        {
            q.Page = Math.Max(1, q.Page); q.PageSize = q.PageSize is < 5 or > 100 ? 25 : q.PageSize;
            var url = $"{Ops}/materials?search={E(q.Search)}&programId={E(q.ProgramId)}&batchId={E(q.BatchId)}&type={E(q.Type)}&page={q.Page}&pageSize={q.PageSize}";
            return View(new MaterialIndexVm
            {
                Result = await _api.GetAsync<MaterialListResult>(url) ?? new(), Query = q, Ops = await OpsLookupsAsync(),
                CanAdd = await _perm.CanAsync(F, Actions.Create), CanEdit = await _perm.CanAsync(F, Actions.Edit), CanDelete = await _perm.CanAsync(F, Actions.Delete)
            });
        }

        private async Task<MaterialFormVm> FormVm(MaterialDto m, bool edit) => new() { M = m, IsEdit = edit, Ops = await OpsLookupsAsync() };

        [HttpGet, PermissionAuthorize(F, Actions.Create)]
        public async Task<IActionResult> Create(string? programId, string? batchId) =>
            View("Form", await FormVm(new MaterialDto { MaterialType = "Document", TrainingProgramId = programId, TrainingBatchId = batchId }, false));

        [HttpGet, PermissionAuthorize(F, Actions.Edit)]
        public async Task<IActionResult> Edit(string id)
        {
            var m = await TryGet<MaterialDto>($"{Ops}/materials/{E(id)}");
            return m == null ? NotFound() : View("Form", await FormVm(m, true));
        }

        [HttpPost, ValidateAntiForgeryToken, RequestSizeLimit(60_000_000)]
        public async Task<IActionResult> Save(MaterialDto vm, IFormFile? file)
        {
            bool edit = !string.IsNullOrEmpty(vm.Id);
            if (!await _perm.CanAsync(F, edit ? Actions.Edit : Actions.Create)) return Forbid();
            ModelState.Clear();
            vm.StoredPath = null; vm.FileName = null; vm.Extension = null; vm.FileSize = 0;     // never trust these from the browser
            StoredDocumentFile? stored = null; string? oldPath = null;
            try
            {
                if (edit) oldPath = (await TryGet<MaterialDto>($"{Ops}/materials/{E(vm.Id)}"))?.StoredPath;
                if (file != null && file.Length > 0)
                {
                    var fileError = await _store.ValidateAsync(file);
                    if (fileError != null) { TempData["Error"] = fileError; return View("Form", await FormVm(vm, edit)); }
                    stored = await _store.SaveAsync(file, SessionHelper.GetActiveTenantId);
                    vm.StoredPath = stored.StoredPath; vm.FileName = stored.FileName; vm.Extension = stored.Extension; vm.FileSize = stored.Size;
                }
                var r = await _api.PostAsync<TrainingActionResult>($"{Ops}/materials", vm);
                if (stored != null && !string.IsNullOrEmpty(oldPath) && oldPath != stored.StoredPath) _store.DiscardUnreferenced(oldPath);   // replaced file
                TempData["Success"] = r.Message;
                return RedirectToAction(nameof(Index));
            }
            catch (Exception ex)
            {
                if (stored != null) _store.DiscardUnreferenced(stored.StoredPath);   // never became a record
                TempData["Error"] = ApiMessage(ex);
                return View("Form", await FormVm(vm, edit));
            }
        }

        [HttpGet, PermissionAuthorize(F, Actions.View)]
        public async Task<IActionResult> Download(string id)
        {
            var m = await TryGet<MaterialDto>($"{Ops}/materials/{E(id)}");
            if (m == null) return NotFound();
            var path = _store.ResolvePhysicalPath(m.StoredPath);
            if (path != null)
            {
                Response.Headers["X-Content-Type-Options"] = "nosniff";
                Response.Headers["Cache-Control"] = "private, no-store";
                return PhysicalFile(path, _store.ContentTypeFor(m.Extension), Path.GetFileName(m.FileName ?? "material"));
            }
            if (!string.IsNullOrEmpty(m.ExternalUrl) && Uri.TryCreate(m.ExternalUrl, UriKind.Absolute, out var u) && (u.Scheme == Uri.UriSchemeHttp || u.Scheme == Uri.UriSchemeHttps))
                return Redirect(m.ExternalUrl);
            TempData["Error"] = "The material file was not found.";
            return RedirectToAction(nameof(Index));
        }

        [HttpPost, ValidateAntiForgeryToken, PermissionAuthorize(F, Actions.Delete)]
        public async Task<IActionResult> Delete(string id)
        {
            try { await _api.PostAsync<JObject>($"{Ops}/materials/{E(id)}/delete", new { }); TempData["Success"] = "Material deleted."; }
            catch (Exception ex) { TempData["Error"] = ApiMessage(ex); }
            return RedirectToAction(nameof(Index));
        }
    }
}
