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
    /// <summary>
    /// Trainee registration, list, profile, status management and documents. Thin proxy: validation, branch scoping,
    /// code generation, status transitions and audit live in the API (ITraineeService). A trainee is NOT an employee.
    /// Documents are sensitive: files go to the private store (never wwwroot) and are served only through DownloadDocument.
    /// </summary>
    [JwtAuthorize]
    public class TraineeController : Controller
    {
        private const string Xlsx = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";
        private const string Api = "trainees";

        private readonly IApiService _api;
        private readonly IPermissionContext _perm;
        private readonly APP.Excel.IExcelEngine _excel;
        private readonly IEmployeeDocumentFileStore _store;

        public TraineeController(IApiService api, IPermissionContext perm, APP.Excel.IExcelEngine excel, IEmployeeDocumentFileStore store)
        { _api = api; _perm = perm; _excel = excel; _store = store; }

        private static string ApiMessage(Exception ex)
        {
            if (ex is ApiException api && !string.IsNullOrWhiteSpace(api.ResponseContent))
            {
                try
                {
                    using var doc = System.Text.Json.JsonDocument.Parse(api.ResponseContent);
                    if (doc.RootElement.TryGetProperty("message", out var m) || doc.RootElement.TryGetProperty("Message", out m))
                        return m.GetString() ?? ex.Message;
                }
                catch { }
            }
            return ex.Message;
        }

        private static string E(string? v) => Uri.EscapeDataString(v ?? "");
        private static string Qs(TraineeListQuery q, int page, int size) =>
            $"{Api}?search={E(q.Search)}&categoryId={E(q.CategoryId)}&branchId={E(q.BranchId)}&departmentId={E(q.DepartmentId)}" +
            $"&status={E(q.Status)}&legalClassification={E(q.LegalClassification)}" +
            $"&joiningFrom={q.JoiningFrom:yyyy-MM-dd}&joiningTo={q.JoiningTo:yyyy-MM-dd}&page={page}&pageSize={size}";

        private async Task<TrainingLookups> LookupsAsync()
        {
            try { return await _api.GetAsync<TrainingLookups>("training/lookups") ?? new TrainingLookups(); }
            catch (Exception ex) when (ex is not ApiException { StatusCode: 401 }) { return new TrainingLookups(); }
        }

        // ------------------------------------------------------------------ list / status management

        private async Task<IActionResult> ListAsync(TraineeListQuery q, bool statusMode)
        {
            q.Page = q.Page < 1 ? 1 : q.Page;
            q.PageSize = q.PageSize is < 5 or > 100 ? 25 : q.PageSize;
            var r = await _api.GetAsync<TraineeListResult>(Qs(q, q.Page, q.PageSize)) ?? new TraineeListResult();
            return View("Index", new TraineeIndexVm
            {
                Result = r, Query = q, StatusMode = statusMode, Lookups = await LookupsAsync(),
                CanRegister = await _perm.CanAsync(AppFeatureConstants.TRAINEE_REGISTRATION, Actions.Create),
                CanEdit = await _perm.CanAsync(AppFeatureConstants.TRAINEE_LIST, Actions.Edit),
                CanDelete = await _perm.CanAsync(AppFeatureConstants.TRAINEE_LIST, Actions.Delete),
                CanExport = await _perm.CanAsync(AppFeatureConstants.TRAINEE_LIST, Actions.Export),
                CanChangeStatus = await _perm.CanAsync(AppFeatureConstants.TRAINEE_STATUS, Actions.Edit)
            });
        }

        [HttpGet, PermissionAuthorize(AppFeatureConstants.TRAINEE_LIST, Actions.View)]
        public Task<IActionResult> Index([FromQuery] TraineeListQuery q) => ListAsync(q, false);

        [HttpGet, PermissionAuthorize(AppFeatureConstants.TRAINEE_STATUS, Actions.View)]
        public Task<IActionResult> Status([FromQuery] TraineeListQuery q) => ListAsync(q, true);

        [HttpGet, PermissionAuthorize(AppFeatureConstants.TRAINEE_LIST, Actions.Export)]
        public async Task<IActionResult> Export([FromQuery] TraineeListQuery q)
        {
            var all = new List<TraineeListItem>();
            for (int page = 1; page <= 200; page++)
            {
                var r = await _api.GetAsync<TraineeListResult>(Qs(q, page, 100));
                if (r == null || r.Items.Count == 0) break;
                all.AddRange(r.Items);
                if (all.Count >= r.TotalCount) break;
            }
            string D(DateTime? d) => d.HasValue ? d.Value.ToString("dd-MMM-yyyy") : "";
            var cols = new List<APP.Excel.ExcelColumn<TraineeListItem>>
            {
                new("Trainee Code", x => x.TraineeCode, (x, v) => { }),
                new("Name", x => x.FullName, (x, v) => { }),
                new("Gender", x => x.Gender, (x, v) => { }),
                new("Mobile", x => x.Mobile, (x, v) => { }),
                new("Email", x => x.Email, (x, v) => { }),
                new("Category", x => x.CategoryName, (x, v) => { }),
                new("Training Type", x => x.TypeName, (x, v) => { }),
                new("Legal Classification", x => x.LegalClassification, (x, v) => { }),
                new("Branch", x => x.BranchName, (x, v) => { }),
                new("Department", x => x.DepartmentName, (x, v) => { }),
                new("Designation", x => x.DesignationName, (x, v) => { }),
                new("Trainer", x => x.TrainerName, (x, v) => { }),
                new("Joining Date", x => D(x.JoiningDate), (x, v) => { }),
                new("Training Start", x => D(x.TrainingStartDate), (x, v) => { }),
                new("Expected End", x => D(x.ExpectedEndDate), (x, v) => { }),
                new("Duration (days)", x => x.DurationDays?.ToString(), (x, v) => { }),
                new("Status", x => x.Status, (x, v) => { }),
            };
            return File(_excel.Export(all, cols, "Trainees"), Xlsx, "Trainees.xlsx");
        }

        // ------------------------------------------------------------------ create / edit

        [HttpGet, PermissionAuthorize(AppFeatureConstants.TRAINEE_REGISTRATION, Actions.Create)]
        public async Task<IActionResult> Create()
        {
            var t = new TraineeDto { JoiningDate = DateTime.Today, LegalClassification = "NotClassified" };
            t.Education.Add(new TraineeEducationDto());
            return View("Form", await FormVmAsync(t, false));
        }

        [HttpGet, PermissionAuthorize(AppFeatureConstants.TRAINEE_LIST, Actions.Edit)]
        public async Task<IActionResult> Edit(string id)
        {
            var t = await LoadAsync(id);
            if (t == null) return NotFound();
            if (t.Education.Count == 0) t.Education.Add(new TraineeEducationDto());
            return View("Form", await FormVmAsync(t, true));
        }

        private async Task<TraineeFormVm> FormVmAsync(TraineeDto t, bool edit) => new()
        {
            T = t, IsEdit = edit, Lookups = await LookupsAsync(),
            CanUploadDocuments = await _perm.CanAsync(AppFeatureConstants.TRAINEE_DOCUMENTS, Actions.Create)
        };

        [HttpPost, ValidateAntiForgeryToken]
        [RequestSizeLimit(60_000_000)]
        public async Task<IActionResult> Save(TraineeDto vm, List<IFormFile>? files, List<string>? fileTypes)
        {
            bool isEdit = !string.IsNullOrEmpty(vm.Id);
            if (!await _perm.CanAsync(isEdit ? AppFeatureConstants.TRAINEE_LIST : AppFeatureConstants.TRAINEE_REGISTRATION,
                                      isEdit ? Actions.Edit : Actions.Create))
                return Forbid();

            ModelState.Clear();   // the API validates every rule
            vm.Documents = new();
            vm.Education = (vm.Education ?? new()).Where(e => !string.IsNullOrWhiteSpace(e.Qualification) || !string.IsNullOrWhiteSpace(e.Institute)).ToList();

            TrainingActionResult r;
            try { r = await _api.PostAsync<TrainingActionResult>(Api, vm); }
            catch (Exception ex)
            {
                TempData["Error"] = ApiMessage(ex);
                if (vm.Education.Count == 0) vm.Education.Add(new TraineeEducationDto());
                return View("Form", await FormVmAsync(vm, isEdit));
            }

            // Documents are optional on the form and need their own permission; a failed file never loses the saved trainee.
            string? docNote = null;
            if (files is { Count: > 0 } && await _perm.CanAsync(AppFeatureConstants.TRAINEE_DOCUMENTS, Actions.Create))
            {
                int ok = 0; var errs = new List<string>();
                for (int i = 0; i < files.Count; i++)
                {
                    var type = fileTypes != null && i < fileTypes.Count ? fileTypes[i] : "Other";
                    var err = await StoreDocumentAsync(r.Id!, files[i], type, null);
                    if (err == null) ok++; else errs.Add(files[i].FileName + ": " + err);
                }
                if (errs.Count > 0) docNote = " Some documents were not uploaded - " + string.Join("; ", errs);
            }

            TempData["Success"] = r.Message + docNote;
            if (docNote != null) TempData["Error"] = docNote.Trim();
            return RedirectToAction(nameof(Profile), new { id = r.Id });
        }

        // ------------------------------------------------------------------ profile

        private async Task<TraineeDto?> LoadAsync(string id)
        {
            if (string.IsNullOrWhiteSpace(id)) return null;
            try { return await _api.GetAsync<TraineeDto>($"{Api}/{E(id)}"); }
            catch (ApiException ex) when ((int)ex.StatusCode == 404) { return null; }
        }

        [HttpGet, PermissionAuthorize(AppFeatureConstants.TRAINEE_LIST, Actions.View)]
        public async Task<IActionResult> Profile(string id)
        {
            var t = await LoadAsync(id);
            if (t == null) return NotFound();
            List<TraineeHistoryItem> hist;
            try { hist = await _api.GetAsync<List<TraineeHistoryItem>>($"{Api}/{E(id)}/history") ?? new(); }
            catch (Exception ex) when (ex is not ApiException { StatusCode: 401 }) { hist = new(); }
            return View(new TraineeProfileVm
            {
                T = t, History = hist,
                CanEdit = await _perm.CanAsync(AppFeatureConstants.TRAINEE_LIST, Actions.Edit),
                CanDelete = await _perm.CanAsync(AppFeatureConstants.TRAINEE_LIST, Actions.Delete),
                CanChangeStatus = await _perm.CanAsync(AppFeatureConstants.TRAINEE_STATUS, Actions.Edit),
                CanViewDocuments = await _perm.CanAsync(AppFeatureConstants.TRAINEE_DOCUMENTS, Actions.View),
                CanUploadDocuments = await _perm.CanAsync(AppFeatureConstants.TRAINEE_DOCUMENTS, Actions.Create),
                CanDeleteDocuments = await _perm.CanAsync(AppFeatureConstants.TRAINEE_DOCUMENTS, Actions.Delete)
            });
        }

        // ------------------------------------------------------------------ delete / status

        [HttpPost, ValidateAntiForgeryToken, PermissionAuthorize(AppFeatureConstants.TRAINEE_LIST, Actions.Delete)]
        public async Task<IActionResult> Delete(string id)
        {
            try { await _api.PostAsync<JObject>($"{Api}/{E(id)}/delete", new { }); TempData["Success"] = "Trainee deleted."; }
            catch (Exception ex) { TempData["Error"] = ApiMessage(ex); return RedirectToAction(nameof(Profile), new { id }); }
            return RedirectToAction(nameof(Index));
        }

        [HttpPost, ValidateAntiForgeryToken, PermissionAuthorize(AppFeatureConstants.TRAINEE_STATUS, Actions.Edit)]
        public async Task<IActionResult> ChangeStatus(string id, string status, DateTime? effectiveDate, string? remarks, string? returnTo)
        {
            try
            {
                await _api.PostAsync<JObject>($"{Api}/{E(id)}/status", new TraineeStatusChangeRequest { Status = status, EffectiveDate = effectiveDate, Remarks = remarks });
                TempData["Success"] = "Status changed to " + status + ".";
            }
            catch (Exception ex) { TempData["Error"] = ApiMessage(ex); }
            return returnTo == "status" ? RedirectToAction(nameof(Status))
                 : returnTo == "index" ? RedirectToAction(nameof(Index))
                 : RedirectToAction(nameof(Profile), new { id });
        }

        // ------------------------------------------------------------------ documents (sensitive)

        /// <summary>Validates, stores privately, registers metadata. Returns an error text, or null on success.</summary>
        private async Task<string?> StoreDocumentAsync(string traineeId, IFormFile file, string? type, string? remarks)
        {
            var fileError = await _store.ValidateAsync(file);
            if (fileError != null) return fileError;

            StoredDocumentFile stored;
            try { stored = await _store.SaveAsync(file, SessionHelper.GetActiveTenantId); }
            catch (Exception ex) { return "The file could not be stored: " + ex.Message; }

            try
            {
                await _api.PostAsync<JObject>($"{Api}/{E(traineeId)}/documents", new TraineeDocumentDto
                {
                    DocumentType = string.IsNullOrWhiteSpace(type) ? "Other" : type!,
                    FileName = stored.FileName, StoredPath = stored.StoredPath, Extension = stored.Extension, FileSize = stored.Size, Remarks = remarks
                });
                return null;
            }
            catch (Exception ex)
            {
                _store.DiscardUnreferenced(stored.StoredPath);   // never became a record
                return ApiMessage(ex);
            }
        }

        [HttpPost, ValidateAntiForgeryToken, PermissionAuthorize(AppFeatureConstants.TRAINEE_DOCUMENTS, Actions.Create)]
        [RequestSizeLimit(60_000_000)]
        public async Task<IActionResult> UploadDocument(string id, IFormFile? file, string? documentType, string? remarks)
        {
            if (file == null || file.Length == 0) TempData["Error"] = "Please choose a file to upload.";
            else
            {
                var err = await StoreDocumentAsync(id, file, documentType, remarks);
                if (err == null) TempData["Success"] = "Document uploaded."; else TempData["Error"] = err;
            }
            return RedirectToAction(nameof(Profile), new { id });
        }

        [HttpGet, PermissionAuthorize(AppFeatureConstants.TRAINEE_DOCUMENTS, Actions.View)]
        public async Task<IActionResult> DownloadDocument(string id, string documentId)
        {
            TraineeDocumentDto? d;
            try { d = await _api.GetAsync<TraineeDocumentDto>($"{Api}/{E(id)}/documents/{E(documentId)}"); }
            catch (ApiException ex) when ((int)ex.StatusCode == 404) { d = null; }
            var path = _store.ResolvePhysicalPath(d?.StoredPath);
            if (d == null || path == null) { TempData["Error"] = "The document file was not found."; return RedirectToAction(nameof(Profile), new { id }); }

            Response.Headers["X-Content-Type-Options"] = "nosniff";
            Response.Headers["Cache-Control"] = "private, no-store";
            return PhysicalFile(path, _store.ContentTypeFor(d.Extension), Path.GetFileName(d.FileName));
        }

        [HttpPost, ValidateAntiForgeryToken, PermissionAuthorize(AppFeatureConstants.TRAINEE_DOCUMENTS, Actions.Delete)]
        public async Task<IActionResult> DeleteDocument(string id, string documentId)
        {
            try { await _api.PostAsync<JObject>($"{Api}/{E(id)}/documents/{E(documentId)}/delete", new { }); TempData["Success"] = "Document deleted."; }
            catch (Exception ex) { TempData["Error"] = ApiMessage(ex); }
            return RedirectToAction(nameof(Profile), new { id });
        }
    }
}
