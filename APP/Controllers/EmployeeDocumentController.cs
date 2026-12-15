using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using APP.Attributes;
using APP.Excel;
using APP.Helpers;
using APP.Models.DTOs;
using APP.Services.Interfaces;
using Application.DTOs.EmployeeDocuments;
using Application.Services.EmployeeServices;
using Domain.Helper;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Newtonsoft.Json.Linq;
using static APP.Helpers.EnumExtensions;

namespace APP.Controllers
{
    /// <summary>
    /// Employee Documents: register, single add / edit, and the bulk workflows (upload, update, status / expiry, download, delete, reminders,
    /// Excel mapping import and export). This tier owns the files (private storage, content checks, authorised download, ZIP); the API owns
    /// the data and re-checks every permission. Nothing here ever sends a storage path to the browser.
    /// </summary>
    [JwtAuthorize]
    public class EmployeeDocumentController : Controller
    {
        private const string Feature = AppFeatureConstants.EMPLOYEE_DOCUMENT;
        private const string Api = "EmployeeDocument";
        private const string Xlsx = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";

        private static readonly JsonSerializerOptions Camel = new(JsonSerializerDefaults.Web);

        private readonly IApiService _api;
        private readonly IPermissionContext _perm;
        private readonly IEmployeeDocumentFileStore _store;
        private readonly IExcelEngine _excel;
        private readonly string? _employeeId;

        public EmployeeDocumentController(IApiService api, IPermissionContext perm, IEmployeeDocumentFileStore store, IExcelEngine excel)
        {
            _api = api;
            _perm = perm;
            _store = store;
            _excel = excel;
            _employeeId = SessionHelper.GetActiveEmployeeId;
        }

        #region Helpers

        private JsonResult J(object value, int status = 200) => new(value, Camel) { StatusCode = status };

        private static string ApiMessage(Exception ex)
        {
            if (ex is ApiException api && !string.IsNullOrWhiteSpace(api.ResponseContent))
            {
                var m = FromJson(api.ResponseContent);
                if (m != null) return m;
            }
            var msg = ex.Message ?? "";
            var i = msg.IndexOf('{');
            if (i >= 0) { var m = FromJson(msg[i..]); if (m != null) return m; }
            return msg;
        }

        private static string? FromJson(string json)
        {
            try
            {
                using var doc = JsonDocument.Parse(json);
                if (doc.RootElement.ValueKind == JsonValueKind.Object &&
                    (doc.RootElement.TryGetProperty("message", out var m) || doc.RootElement.TryGetProperty("Message", out m)))
                    return m.GetString();
            }
            catch { }
            return null;
        }

        private static bool IsSessionExpired(Exception ex) => ex is UnauthorizedAccessException && ex.Message.Contains("Session expired", StringComparison.OrdinalIgnoreCase);

        private static bool IsForbidden(Exception ex) => ex is UnauthorizedAccessException && ex.Message.Contains("403");

        private static string Iso(DateTime? d) => d.HasValue ? d.Value.ToString("yyyy-MM-dd") : "";

        private static string Qs(EmployeeDocumentFilterDto f)
        {
            var p = new List<string>();
            void A(string k, string? v) { if (!string.IsNullOrWhiteSpace(v)) p.Add($"{k}={Uri.EscapeDataString(v)}"); }
            A("Search", f.Search); A("EmployeeId", f.EmployeeId); A("DepartmentId", f.DepartmentId);
            A("DocumentType", f.DocumentType?.ToString()); A("DocumentStatus", f.DocumentStatus);
            A("Validity", f.Validity); A("VerificationStatus", f.VerificationStatus);
            A("IssueFrom", Iso(f.IssueFrom)); A("IssueTo", Iso(f.IssueTo));
            A("ExpiryFrom", Iso(f.ExpiryFrom)); A("ExpiryTo", Iso(f.ExpiryTo));
            A("ExpiringDays", f.ExpiringDays.ToString()); A("SortBy", f.SortBy); A("SortDir", f.SortDir);
            A("Skip", f.Skip.ToString()); A("Take", f.Take.ToString());
            return p.Count == 0 ? "" : "?" + string.Join("&", p);
        }

        private async Task SetPermissionFlagsAsync()
        {
            ViewBag.CanCreate = await _perm.CanAsync(Feature, Actions.Create);
            ViewBag.CanEdit = await _perm.CanAsync(Feature, Actions.Edit);
            ViewBag.CanDelete = await _perm.CanAsync(Feature, Actions.Delete);
            ViewBag.CanApprove = await _perm.CanAsync(Feature, Actions.Approve);
            ViewBag.CanExport = await _perm.CanAsync(Feature, Actions.Export);
        }

        private async Task BindFormAsync()
        {
            List<DocumentTemplateDto> templates;
            try { templates = await _api.GetAsync<List<DocumentTemplateDto>>($"{Api}/templates") ?? new(); }
            catch { templates = new(); }

            ViewBag.DocumentTypes = templates.Count > 0
                ? templates.Select(t => new SelectListItem(t.Name, t.Value.ToString())).ToList()
                : Enum.GetValues(typeof(EmployeeDocumentType)).Cast<EmployeeDocumentType>()
                    .Select(x => new SelectListItem(x.ToString(), ((int)x).ToString())).ToList();
            ViewBag.SensitiveTypes = templates.Where(t => t.IsSensitive).Select(t => t.Value).ToList();
            ViewBag.MaxFileMb = _store.MaxFileBytes / 1024 / 1024;
            ViewBag.AllowedExtensions = string.Join(",", _store.AllowedExtensions);
            await SetPermissionFlagsAsync();
        }

        private bool IsAjax => string.Equals(Request.Headers["X-Requested-With"], "XMLHttpRequest", StringComparison.OrdinalIgnoreCase);

        #endregion

        #region Register (dashboard)

        [HttpGet]
        [PermissionAuthorize(Feature, Actions.View)]
        public async Task<IActionResult> Index(string? validity, string? verification, string? docStatus, string? employeeId)
        {
            await SetPermissionFlagsAsync();
            ViewBag.InitValidity = validity;
            ViewBag.InitVerification = verification;
            ViewBag.InitDocStatus = docStatus;
            ViewBag.InitEmployeeId = employeeId;
            if (!string.IsNullOrWhiteSpace(employeeId))
            {
                try { var e = await _api.GetAsync<Application.DTOs.Employee.EmployeeListDto>($"Employee/get-employee-detail/{Uri.EscapeDataString(employeeId)}"); ViewBag.InitEmployeeName = e == null ? employeeId : $"{e.EmployeeCode} - {e.FirstName} {e.LastName}".Trim(); }
                catch (Exception ex) when (!IsSessionExpired(ex)) { ViewBag.InitEmployeeName = employeeId; }
            }
            ViewBag.ExpiringDays = _store.ExpiringDays;
            ViewBag.MaxFileMb = _store.MaxFileBytes / 1024 / 1024;
            ViewBag.AllowedExtensions = _store.AllowedExtensions.ToList();
            ViewBag.MaxBulkFiles = _store.MaxBulkFiles;
            ViewBag.MaxBulkDownload = _store.MaxBulkDownload;
            try { ViewBag.Templates = await _api.GetAsync<List<DocumentTemplateDto>>($"{Api}/templates?days={_store.ExpiringDays}") ?? new(); }
            catch (Exception ex) when (!IsSessionExpired(ex)) { ViewBag.Templates = new List<DocumentTemplateDto>(); }
            return View();
        }

        // Old links (Expired / Expiring) land on the same register with the filter pre-applied.
        [HttpGet][PermissionAuthorize(Feature, Actions.View)]
        public IActionResult Expired() => RedirectToAction(nameof(Index), new { validity = "Expired" });

        [HttpGet][PermissionAuthorize(Feature, Actions.View)]
        public IActionResult Expiring(int days = 30) => RedirectToAction(nameof(Index), new { validity = "Expiring" });

        /// <summary>DataTables server-side source: filter, sort and page happen in SQL; the browser only ever holds one page.</summary>
        [HttpGet]
        [PermissionAuthorize(Feature, Actions.View)]
        public async Task<IActionResult> Data(int draw, [FromQuery] EmployeeDocumentFilterDto f)
        {
            f.Take = Math.Clamp(f.Take <= 0 ? 10 : f.Take, 1, 100);
            f.ExpiringDays = _store.ExpiringDays;
            try
            {
                var r = await _api.GetAsync<PagedDocumentsDto>($"{Api}/search{Qs(f)}") ?? new PagedDocumentsDto();
                Response.Headers["Cache-Control"] = "no-store";
                return J(new
                {
                    draw,
                    recordsTotal = r.TotalCount,
                    recordsFiltered = r.FilteredCount,
                    data = r.Items.Select(x => new
                    {
                        id = x.Id,
                        employeeId = x.EmployeeId,
                        code = x.EmployeeCode,
                        name = x.EmployeeName,
                        department = x.DepartmentName,
                        designation = x.DesignationName,
                        type = x.DocumentTypeText,
                        typeValue = x.DocumentType,
                        number = x.DocumentNumberMasked,
                        sensitive = x.IsSensitive,
                        issue = x.IssueDate?.ToString("dd-MMM-yyyy"),
                        expiry = x.ExpiryDate?.ToString("dd-MMM-yyyy"),
                        status = x.DisplayStatus,
                        verification = x.VerificationStatus,
                        docStatus = x.DocumentStatus,
                        fileName = x.FileName,
                        fileSize = x.FileSize,
                        fileExt = x.FileExtension,
                        hasFile = x.HasFile,
                        uploadedOn = x.UploadedOn.ToLocalTime().ToString("dd-MMM-yyyy")
                    })
                });
            }
            catch (Exception ex) when (!IsSessionExpired(ex))
            {
                return J(new { draw, recordsTotal = 0, recordsFiltered = 0, data = Array.Empty<object>(), error = ApiMessage(ex) });
            }
        }

        [HttpGet]
        [PermissionAuthorize(Feature, Actions.View)]
        public async Task<IActionResult> Summary()
        {
            try
            {
                Response.Headers["Cache-Control"] = "no-store";
                return J(await _api.GetAsync<EmployeeDocumentSummaryDto>($"{Api}/summary?days={_store.ExpiringDays}") ?? new EmployeeDocumentSummaryDto());
            }
            catch (Exception ex) when (!IsSessionExpired(ex)) { return J(new { message = ApiMessage(ex) }, 400); }
        }

        /// <summary>Self-service: the signed-in employee's own documents.</summary>
        [HttpGet]
        public async Task<IActionResult> MyDocuments()
        {
            if (string.IsNullOrEmpty(_employeeId)) { ViewBag.NoEmployeeProfile = true; return View(new List<EmployeeDocumentListItemDto>()); }
            try
            {
                var r = await _api.GetAsync<PagedDocumentsDto>($"{Api}/my?Take=500&SortBy=expirydate&SortDir=asc");
                return View(r?.Items ?? new List<EmployeeDocumentListItemDto>());
            }
            catch (Exception ex) when (!IsSessionExpired(ex))
            {
                TempData["GlobalError"] = ApiMessage(ex);
                return View(new List<EmployeeDocumentListItemDto>());
            }
        }

        #endregion

        #region Details / file access

        [HttpGet]
        public async Task<IActionResult> Details(string id)
        {
            if (string.IsNullOrWhiteSpace(id)) return RedirectToAction(nameof(Index));
            EmployeeDocumentDto? model;
            try { model = await _api.GetAsync<EmployeeDocumentDto>($"{Api}/{Uri.EscapeDataString(id)}"); }
            catch (Exception ex) when (IsForbidden(ex)) { return Forbid(); }
            catch (KeyNotFoundException) { return NotFound(); }
            if (model == null) return NotFound();

            await SetPermissionFlagsAsync();
            bool canView = await _perm.CanAsync(Feature, Actions.View);
            if (!canView && model.EmployeeId != _employeeId) return Forbid();
            ViewBag.CanView = canView;
            ViewBag.IsSensitive = model.DocumentNumberMasked != null && model.DocumentNumberMasked != model.DocumentNumber;

            try { ViewBag.Audit = canView ? await _api.GetAsync<List<DocumentAuditDto>>($"{Api}/{Uri.EscapeDataString(id)}/audit") : null; }
            catch { ViewBag.Audit = null; }
            return View(model);
        }

        private async Task<(EmployeeDocumentDto? Dto, string? Path, IActionResult? Error)> OpenFileAsync(string id)
        {
            EmployeeDocumentDto? dto;
            try { dto = await _api.GetAsync<EmployeeDocumentDto>($"{Api}/{Uri.EscapeDataString(id)}"); }
            catch (Exception ex) when (IsForbidden(ex)) { return (null, null, Forbid()); }
            catch (KeyNotFoundException) { return (null, null, NotFound()); }

            if (dto == null || string.IsNullOrWhiteSpace(dto.FilePath)) return (null, null, NotFound());
            if (!await _perm.CanAsync(Feature, Actions.View) && dto.EmployeeId != _employeeId) return (null, null, Forbid());

            var path = _store.ResolvePhysicalPath(dto.FilePath);
            if (path == null) return (dto, null, NotFound("The stored file could not be found."));
            return (dto, path, null);
        }

        private async Task AuditAsync(string id, string action)
        {
            // best effort: a failed audit write must not block the user from their own file
            try { await _api.PostAsync<object>($"{Api}/log", new { Ids = new[] { id }, Action = action }); } catch { }
        }

        /// <summary>Opens a document in the browser (PDF / image inline, Office files as a download). Authorised on every call.</summary>
        [HttpGet]
        public async Task<IActionResult> Preview(string id)
        {
            var (dto, path, error) = await OpenFileAsync(id);
            if (error != null) return error;
            await AuditAsync(id, "Viewed");

            var ext = (dto!.FileExtension ?? Path.GetExtension(path!)).ToLowerInvariant();
            var inline = ext is ".pdf" or ".jpg" or ".jpeg" or ".png";
            var name = EmployeeDocumentRules.SafeFileName(dto.FileName);
            Response.Headers["X-Content-Type-Options"] = "nosniff";
            Response.Headers["Cache-Control"] = "private, no-store";
            if (inline)
            {
                Response.Headers["Content-Disposition"] = $"inline; filename*=UTF-8''{Uri.EscapeDataString(name)}";
                return PhysicalFile(path!, _store.ContentTypeFor(ext));
            }
            return PhysicalFile(path!, _store.ContentTypeFor(ext), name);
        }

        [HttpGet]
        public async Task<IActionResult> Download(string id)
        {
            var (dto, path, error) = await OpenFileAsync(id);
            if (error != null) return error;
            await AuditAsync(id, "Downloaded");

            Response.Headers["X-Content-Type-Options"] = "nosniff";
            Response.Headers["Cache-Control"] = "private, no-store";
            return PhysicalFile(path!, _store.ContentTypeFor(dto!.FileExtension), EmployeeDocumentRules.SafeFileName(dto.FileName));
        }

        /// <summary>Full document number on demand: Edit permission, antiforgery, audited by the API.</summary>
        [HttpPost]
        [ValidateAntiForgeryToken]
        [PermissionAuthorize(Feature, Actions.Edit)]
        public async Task<IActionResult> Reveal(string id)
        {
            try
            {
                var r = await _api.PostAsync<JObject>($"{Api}/{Uri.EscapeDataString(id)}/reveal", new { });
                Response.Headers["Cache-Control"] = "no-store";
                var number = (string?)r?["number"] ?? (string?)r?["Number"];
                return J(new { ok = number != null, number });
            }
            catch (Exception ex) when (!IsSessionExpired(ex)) { return J(new { ok = false, message = ApiMessage(ex) }, 400); }
        }

        #endregion

        #region Create / Edit

        [HttpGet]
        [PermissionAuthorize(Feature, Actions.Create)]
        public async Task<IActionResult> Create(string? employeeId)
        {
            await BindFormAsync();
            var dto = new EmployeeDocumentDto { EmployeeId = employeeId ?? "", DocumentStatus = "Active" };
            if (!string.IsNullOrWhiteSpace(employeeId))
            {
                // Opened from the Employee Details page: pre-select that employee in the dropdown.
                try
                {
                    var e = await _api.GetAsync<Application.DTOs.Employee.EmployeeListDto>($"Employee/get-employee-detail/{Uri.EscapeDataString(employeeId)}");
                    if (e != null) { dto.EmployeeCode = e.EmployeeCode; dto.EmployeeName = $"{e.FirstName} {e.LastName}".Trim(); }
                }
                catch (Exception ex) when (!IsSessionExpired(ex)) { }
            }
            return View(dto);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [PermissionAuthorize(Feature, Actions.Create)]
        [RequestSizeLimit(60_000_000)]
        public async Task<IActionResult> Create(EmployeeDocumentDto model, bool saveAndAddAnother = false)
        {
            var fileError = await _store.ValidateAsync(model.UploadFile);
            if (fileError != null)
                ModelState.AddModelError(nameof(model.UploadFile), model.UploadFile == null || model.UploadFile.Length == 0 ? "Please select a file to upload." : fileError);

            if (!ModelState.IsValid) { await BindFormAsync(); return View(model); }

            StoredDocumentFile stored;
            try { stored = await _store.SaveAsync(model.UploadFile!, SessionHelper.GetActiveTenantId); }
            catch (Exception ex) { ModelState.AddModelError("", "The file could not be stored: " + ex.Message); await BindFormAsync(); return View(model); }

            model.FileName = stored.FileName;
            model.FilePath = stored.StoredPath;
            model.FileExtension = stored.Extension;
            model.FileSize = stored.Size;
            model.TenantId = SessionHelper.GetActiveTenantId;
            model.CreatedBy = SessionHelper.GetActiveUserId;
            model.UploadFile = null;                       // never serialise the stream to the API

            try { await _api.PostAsync<EmployeeDocumentDto>(Api, model); }
            catch (Exception ex) when (!IsSessionExpired(ex))
            {
                _store.DiscardUnreferenced(stored.StoredPath);   // the file never became a record
                ModelState.AddModelError("", ApiMessage(ex));
                model.FilePath = null; model.FileName = null;
                await BindFormAsync();
                return View(model);
            }

            TempData["Success"] = "Employee document saved.";
            return saveAndAddAnother ? RedirectToAction(nameof(Create)) : RedirectToAction(nameof(Index));
        }

        [HttpGet]
        [PermissionAuthorize(Feature, Actions.Edit)]
        public async Task<IActionResult> Edit(string id)
        {
            if (string.IsNullOrWhiteSpace(id)) return RedirectToAction(nameof(Index));
            EmployeeDocumentDto? model;
            try { model = await _api.GetAsync<EmployeeDocumentDto>($"{Api}/{Uri.EscapeDataString(id)}"); }
            catch (KeyNotFoundException) { return NotFound(); }
            if (model == null) return NotFound();
            await BindFormAsync();
            return View("Create", model);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [PermissionAuthorize(Feature, Actions.Edit)]
        [RequestSizeLimit(60_000_000)]
        public async Task<IActionResult> Edit(string id, EmployeeDocumentDto model)
        {
            StoredDocumentFile? stored = null;
            bool replacing = model.UploadFile != null && model.UploadFile.Length > 0;
            if (replacing)
            {
                var fileError = await _store.ValidateAsync(model.UploadFile);
                if (fileError != null) ModelState.AddModelError(nameof(model.UploadFile), fileError);
            }

            if (!ModelState.IsValid) { await ReloadFileInfoAsync(id, model); await BindFormAsync(); return View("Create", model); }

            if (replacing)
            {
                try { stored = await _store.SaveAsync(model.UploadFile!, SessionHelper.GetActiveTenantId); }
                catch (Exception ex) { ModelState.AddModelError("", "The file could not be stored: " + ex.Message); await ReloadFileInfoAsync(id, model); await BindFormAsync(); return View("Create", model); }
                model.FileName = stored.FileName; model.FilePath = stored.StoredPath;
                model.FileExtension = stored.Extension; model.FileSize = stored.Size;
            }
            else
            {
                model.FilePath = null;   // service keeps the existing file
            }

            model.Id = id;
            model.TenantId = SessionHelper.GetActiveTenantId;
            model.ModifiedBy = SessionHelper.GetActiveUserId;
            model.UploadFile = null;

            try { await _api.PutAsync<EmployeeDocumentDto>($"{Api}/{Uri.EscapeDataString(id)}", model); }
            catch (Exception ex) when (!IsSessionExpired(ex))
            {
                if (stored != null) _store.DiscardUnreferenced(stored.StoredPath);   // old file is untouched; only the new upload is dropped
                ModelState.AddModelError("", ApiMessage(ex));
                await ReloadFileInfoAsync(id, model);
                await BindFormAsync();
                return View("Create", model);
            }

            TempData["Success"] = "Employee document updated.";
            return RedirectToAction(nameof(Index));
        }

        private async Task ReloadFileInfoAsync(string id, EmployeeDocumentDto model)
        {
            try
            {
                var current = await _api.GetAsync<EmployeeDocumentDto>($"{Api}/{Uri.EscapeDataString(id)}");
                if (current != null) { model.Id = id; model.FileName = current.FileName; model.FileSize = current.FileSize; model.FileExtension = current.FileExtension; }
            }
            catch { }
        }

        #endregion

        #region Single delete / verification

        [HttpPost]
        [ValidateAntiForgeryToken]
        [PermissionAuthorize(Feature, Actions.Delete)]
        public async Task<IActionResult> Delete(string id)
        {
            try
            {
                await _api.DeleteAsync($"{Api}/{Uri.EscapeDataString(id)}");   // soft delete; the file stays in storage
                if (IsAjax) return J(new { success = true });
                TempData["Success"] = "Employee document deleted.";
            }
            catch (Exception ex) when (!IsSessionExpired(ex))
            {
                if (IsAjax) return J(new { success = false, message = ApiMessage(ex) }, 400);
                TempData["GlobalError"] = ApiMessage(ex);
            }
            return RedirectToAction(nameof(Index));
        }

        private async Task<IActionResult> SetVerificationAsync(string id, string status, string? remarks)
        {
            try
            {
                var r = await _api.PostAsync<BulkResultDto>($"{Api}/bulk/update", new BulkDocumentRequestDto
                {
                    Ids = new List<string> { id },
                    Fields = new BulkDocumentFieldsDto { VerificationStatus = status, Remarks = remarks, AppendRemarks = true }
                });
                var item = r?.Items.FirstOrDefault();
                if (item is { Success: true }) TempData["Success"] = $"Document marked {status}.";
                else TempData["GlobalError"] = item?.Message ?? "Could not update the document.";
            }
            catch (Exception ex) when (!IsSessionExpired(ex)) { TempData["GlobalError"] = ApiMessage(ex); }
            return RedirectToAction(nameof(Details), new { id });
        }

        [HttpPost][ValidateAntiForgeryToken][PermissionAuthorize(Feature, Actions.Approve)]
        public Task<IActionResult> Verify(string id, string? remarks) => SetVerificationAsync(id, "Verified", remarks);

        [HttpPost][ValidateAntiForgeryToken][PermissionAuthorize(Feature, Actions.Approve)]
        public Task<IActionResult> Reject(string id, string? remarks) => SetVerificationAsync(id, "Rejected", remarks);

        [HttpPost][ValidateAntiForgeryToken][PermissionAuthorize(Feature, Actions.Approve)]
        public Task<IActionResult> UnVerify(string id) => SetVerificationAsync(id, "Pending", null);

        #endregion

        #region Bulk update / status / expiry / delete / reminders (JSON)

        private async Task<IActionResult> ProxyBulkAsync(string path, object body)
        {
            try { return J(await _api.PostAsync<BulkResultDto>($"{Api}/{path}", body)); }
            catch (Exception ex) when (!IsSessionExpired(ex)) { return J(new { success = false, message = ApiMessage(ex) }, 400); }
        }

        [HttpPost][ValidateAntiForgeryToken][PermissionAuthorize(Feature, Actions.Edit)]
        public Task<IActionResult> BulkUpdate([FromBody] BulkDocumentRequestDto req) => ProxyBulkAsync("bulk/update", req);

        [HttpPost][ValidateAntiForgeryToken][PermissionAuthorize(Feature, Actions.Delete)]
        public Task<IActionResult> BulkDelete([FromBody] BulkDocumentRequestDto req) => ProxyBulkAsync("bulk/delete", req);

        [HttpPost][ValidateAntiForgeryToken][PermissionAuthorize(Feature, Actions.Edit)]
        public Task<IActionResult> BulkReminder([FromBody] BulkDocumentRequestDto req) => ProxyBulkAsync("bulk/reminders", new { req.Ids });

        #endregion

        #region Bulk upload

        public class UploadItem
        {
            public int Key { get; set; }
            public string EmployeeId { get; set; } = "";
            public int DocumentType { get; set; }
            public string? DocumentNumber { get; set; }
            public string? DocumentName { get; set; }
            public DateTime? IssueDate { get; set; }
            public DateTime? ExpiryDate { get; set; }
            public string? IssuedBy { get; set; }
            public string? Remarks { get; set; }
            public bool Replace { get; set; }
            public bool ExpiryReminderEnabled { get; set; }
            public bool ApplyToCompliance { get; set; }
            public string? VerificationStatus { get; set; }
        }

        public class ValidateUploadBody { public List<ValidateUploadItemDto> Items { get; set; } = new(); }

        /// <summary>Pre-flight (no files yet): employee, type, dates and duplicates per planned row, so the preview can show problems before anything is stored.</summary>
        [HttpPost][ValidateAntiForgeryToken][PermissionAuthorize(Feature, Actions.Create)]
        public async Task<IActionResult> BulkUploadValidate([FromBody] ValidateUploadBody body)
        {
            if (body.Items.Count > _store.MaxBulkFiles) return J(new { success = false, message = $"At most {_store.MaxBulkFiles} files per upload." }, 400);
            try { return J(await _api.PostAsync<List<ValidateUploadResultDto>>($"{Api}/bulk/validate-upload", body)); }
            catch (Exception ex) when (!IsSessionExpired(ex)) { return J(new { success = false, message = ApiMessage(ex) }, 400); }
        }

        /// <summary>
        /// Stores and registers one batch of files. Each file is validated and saved on its own; one bad file never blocks the others, and the
        /// response lists the outcome per file. The browser sends large uploads as several small batches of this action.
        /// </summary>
        [HttpPost]
        [ValidateAntiForgeryToken]
        [PermissionAuthorize(Feature, Actions.Create)]
        [RequestSizeLimit(250_000_000)]
        [RequestFormLimits(MultipartBodyLengthLimit = 250_000_000, ValueCountLimit = 5000)]
        public async Task<IActionResult> BulkUploadExecute([FromForm] string items)
        {
            List<UploadItem>? list;
            try { list = JsonSerializer.Deserialize<List<UploadItem>>(items ?? "[]", Camel); }
            catch { return J(new { success = false, message = "Invalid upload request." }, 400); }
            if (list == null || list.Count == 0) return J(new { success = false, message = "No files to upload." }, 400);
            if (list.Count > _store.MaxBulkFiles) return J(new { success = false, message = $"At most {_store.MaxBulkFiles} files per upload." }, 400);

            var tenant = SessionHelper.GetActiveTenantId;
            var results = new Dictionary<int, object>();
            var pending = new List<(UploadItem Item, StoredDocumentFile File)>();

            object Row(int key, string? fileName, bool ok, string message, string? action = null) =>
                new { key, fileName, success = ok, message, action };

            foreach (var it in list)
            {
                var file = Request.Form.Files.GetFile($"file_{it.Key}");
                if (file == null) { results[it.Key] = Row(it.Key, null, false, "No file was received for this row."); continue; }
                var err = await _store.ValidateAsync(file);
                if (err != null) { results[it.Key] = Row(it.Key, file.FileName, false, err); continue; }
                try { pending.Add((it, await _store.SaveAsync(file, tenant))); }
                catch (Exception ex) { results[it.Key] = Row(it.Key, file.FileName, false, "Could not store the file: " + ex.Message); }
            }

            foreach (var chunk in pending.Chunk(50))
            {
                var req = new BulkCreateRequestDto
                {
                    Items = chunk.Select(c => new BulkCreateItemDto
                    {
                        Key = c.Item.Key, EmployeeId = c.Item.EmployeeId, DocumentType = c.Item.DocumentType,
                        DocumentNumber = c.Item.DocumentNumber, DocumentName = c.Item.DocumentName,
                        IssueDate = c.Item.IssueDate, ExpiryDate = c.Item.ExpiryDate, IssuedBy = c.Item.IssuedBy, Remarks = c.Item.Remarks,
                        Replace = c.Item.Replace, ExpiryReminderEnabled = c.Item.ExpiryReminderEnabled, ApplyToCompliance = c.Item.ApplyToCompliance,
                        VerificationStatus = c.Item.VerificationStatus,
                        FileName = c.File.FileName, FilePath = c.File.StoredPath, FileExtension = c.File.Extension, FileSize = c.File.Size
                    }).ToList()
                };

                List<BulkCreateResultItemDto> apiResults;
                try { apiResults = await _api.PostAsync<List<BulkCreateResultItemDto>>($"{Api}/bulk/create", req) ?? new(); }
                catch (Exception ex) when (!IsSessionExpired(ex))
                {
                    foreach (var c in chunk)
                    {
                        _store.DiscardUnreferenced(c.File.StoredPath);
                        results[c.Item.Key] = Row(c.Item.Key, c.File.FileName, false, ApiMessage(ex));
                    }
                    continue;
                }

                foreach (var c in chunk)
                {
                    var r = apiResults.FirstOrDefault(x => x.Key == c.Item.Key);
                    if (r is { Success: true }) results[c.Item.Key] = Row(c.Item.Key, c.File.FileName, true, r.Message, r.Action);
                    else
                    {
                        _store.DiscardUnreferenced(c.File.StoredPath);   // new file only; replaced files are never touched
                        results[c.Item.Key] = Row(c.Item.Key, c.File.FileName, false, r?.Message ?? "No result returned for this file.");
                    }
                }
            }

            return J(new { success = true, results = list.Select(i => results[i.Key]).ToList() });
        }

        // ---- Excel mapping (employee code -> document -> file name) ----

        public class DocumentMappingRow
        {
            public string? EmployeeCode { get; set; }
            public string? DocumentType { get; set; }
            public string? DocumentNumber { get; set; }
            public string? DocumentName { get; set; }
            public DateTime? IssueDate { get; set; }
            public DateTime? ExpiryDate { get; set; }
            public string? IssuedBy { get; set; }
            public string? FileName { get; set; }
            public string? Remarks { get; set; }
        }

        private static DateTime? ParseDate(string? s)
        {
            if (string.IsNullOrWhiteSpace(s)) return null;
            s = s.Trim();
            if (double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out var oa) && oa > 20000 && oa < 80000)
                return DateTime.FromOADate(oa).Date;
            string[] formats = { "dd-MMM-yyyy", "dd-MM-yyyy", "dd/MM/yyyy", "yyyy-MM-dd", "d-M-yyyy", "d/M/yyyy", "dd-MMM-yy", "dd MMM yyyy", "M/d/yyyy h:mm:ss tt", "dd-MM-yyyy HH:mm:ss", "yyyy-MM-dd HH:mm:ss" };
            if (DateTime.TryParseExact(s, formats, CultureInfo.InvariantCulture, DateTimeStyles.None, out var d)) return d.Date;
            if (DateTime.TryParse(s, new CultureInfo("en-GB"), DateTimeStyles.None, out d)) return d.Date;
            throw new FormatException("Invalid date '" + s + "' (use dd-MMM-yyyy, e.g. 10-Jan-2030).");
        }

        private static List<ExcelColumn<DocumentMappingRow>> MappingColumns() => new()
        {
            new("Employee Code*", r => r.EmployeeCode, (r, v) => r.EmployeeCode = v?.Trim(), true, "26011"),
            new("Document Type*", r => r.DocumentType, (r, v) => r.DocumentType = v?.Trim(), true, "Aadhaar Card"),
            new("Document Number", r => r.DocumentNumber, (r, v) => r.DocumentNumber = v?.Trim(), false, "123412344567"),
            new("Document Name", r => r.DocumentName, (r, v) => r.DocumentName = v?.Trim(), false, "Aadhaar Card"),
            new("Issue Date (dd-MMM-yyyy)", r => r.IssueDate?.ToString("dd-MMM-yyyy"), (r, v) => r.IssueDate = ParseDate(v), false, "10-Jan-2020"),
            new("Expiry Date (dd-MMM-yyyy)", r => r.ExpiryDate?.ToString("dd-MMM-yyyy"), (r, v) => r.ExpiryDate = ParseDate(v), false, "10-Jan-2030"),
            new("Issued By", r => r.IssuedBy, (r, v) => r.IssuedBy = v?.Trim(), false, "UIDAI"),
            new("File Name*", r => r.FileName, (r, v) => r.FileName = v?.Trim(), true, "26011_Aadhaar.pdf"),
            new("Remarks", r => r.Remarks, (r, v) => r.Remarks = v?.Trim(), false, "")
        };

        [HttpGet]
        [PermissionAuthorize(Feature, Actions.Create)]
        public async Task<IActionResult> DownloadMappingTemplate()
        {
            List<DocumentTemplateDto> types;
            try { types = await _api.GetAsync<List<DocumentTemplateDto>>($"{Api}/templates") ?? new(); } catch { types = new(); }

            var sheets = new List<ExcelTemplateReferenceSheet>
            {
                new("Document Types", new List<ExcelReferenceColumn> { new("Document Type", types.Select(t => t.Name)) })
            };
            var bytes = _excel.BuildTemplate(MappingColumns(), "Mapping", sheets,
                new DocumentMappingRow
                {
                    EmployeeCode = "26011", DocumentType = "Aadhaar Card", DocumentNumber = "123412344567", DocumentName = "Aadhaar Card",
                    IssueDate = new DateTime(2020, 1, 10), ExpiryDate = new DateTime(2030, 1, 10), IssuedBy = "UIDAI", FileName = "26011_Aadhaar.pdf"
                });
            return File(bytes, Xlsx, "Employee-Document-Mapping-Template.xlsx");
        }

        /// <summary>Reads the mapping workbook and returns its rows; nothing is saved. The browser matches the rows to the dropped files and previews them.</summary>
        [HttpPost][ValidateAntiForgeryToken][PermissionAuthorize(Feature, Actions.Create)]
        public IActionResult ParseMapping(IFormFile file)
        {
            try
            {
                var rows = _excel.ReadRows(file, MappingColumns());
                if (rows.Count > _store.MaxBulkFiles) return J(new { success = false, message = $"The mapping file has {rows.Count} rows; at most {_store.MaxBulkFiles} are allowed per upload." }, 400);
                return J(new
                {
                    success = true,
                    rows = rows.Select(r => new
                    {
                        row = r.RowNumber,
                        employeeCode = r.Item.EmployeeCode,
                        documentType = r.Item.DocumentType,
                        documentNumber = r.Item.DocumentNumber,
                        documentName = r.Item.DocumentName,
                        issueDate = Iso(r.Item.IssueDate),
                        expiryDate = Iso(r.Item.ExpiryDate),
                        issuedBy = r.Item.IssuedBy,
                        fileName = r.Item.FileName,
                        remarks = r.Item.Remarks,
                        errors = r.ParseErrors.Concat(
                            string.IsNullOrWhiteSpace(r.Item.EmployeeCode) ? new[] { "Employee Code is required." } : Array.Empty<string>())
                            .Concat(string.IsNullOrWhiteSpace(r.Item.FileName) ? new[] { "File Name is required." } : Array.Empty<string>()).ToList()
                    }).ToList()
                });
            }
            catch (ExcelFileValidationException ex) { return J(new { success = false, message = ex.Message }, 400); }
        }

        #endregion

        #region Bulk download (ZIP) / export

        public class DownloadBody { public List<string> Ids { get; set; } = new(); public bool IncludeManifest { get; set; } = true; }

        private static string CsvCell(string? v) => "\"" + (v ?? "").Replace("\"", "\"\"") + "\"";

        /// <summary>ZIP of the selected documents. Permission is checked here and again by the API; missing files are listed in the ZIP, not silently dropped.</summary>
        [HttpPost]
        [ValidateAntiForgeryToken]
        [PermissionAuthorize(Feature, Actions.Export)]
        public async Task<IActionResult> BulkDownload([FromBody] DownloadBody body)
        {
            var ids = body.Ids.Where(x => !string.IsNullOrWhiteSpace(x)).Distinct().ToList();
            if (ids.Count == 0) return J(new { success = false, message = "No documents selected." }, 400);
            if (ids.Count > _store.MaxBulkDownload) return J(new { success = false, message = $"Select at most {_store.MaxBulkDownload} documents for one ZIP." }, 400);

            List<EmployeeDocumentListItemDto> docs;
            try { docs = await _api.PostAsync<List<EmployeeDocumentListItemDto>>($"{Api}/by-ids", new { Ids = ids }) ?? new(); }
            catch (Exception ex) when (!IsSessionExpired(ex)) { return J(new { success = false, message = ApiMessage(ex) }, 400); }

            var tmp = Path.Combine(Path.GetTempPath(), "empdocs_" + Guid.NewGuid().ToString("N") + ".zip");
            var included = new List<EmployeeDocumentListItemDto>();
            var skipped = new List<string>();
            var manifest = new StringBuilder("Employee Code,Employee Name,Document Type,File Name,Zip Entry,Status\r\n");
            var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            try
            {
                using (var fs = new FileStream(tmp, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None))
                using (var zip = new ZipArchive(fs, ZipArchiveMode.Create, leaveOpen: false))
                {
                    foreach (var d in docs)
                    {
                        var phys = _store.ResolvePhysicalPath(d.FilePath);
                        if (phys == null)
                        {
                            skipped.Add($"{d.EmployeeCode} - {d.DocumentTypeText}: file not found");
                            manifest.Append(string.Join(",", CsvCell(d.EmployeeCode), CsvCell(d.EmployeeName), CsvCell(d.DocumentTypeText), CsvCell(d.FileName), CsvCell(""), CsvCell("Missing file"))).Append("\r\n");
                            continue;
                        }

                        var original = EmployeeDocumentRules.SafeFileName(d.FileName, "document" + d.FileExtension);
                        var baseName = $"{EmployeeDocumentRules.SafeFileName(d.EmployeeCode, "emp")}_{EmployeeDocumentRules.SafeFileName(d.DocumentTypeText, "doc").Replace(' ', '_')}_{original}";
                        var entryName = baseName; var n = 2;
                        while (!used.Add(entryName))
                            entryName = Path.GetFileNameWithoutExtension(baseName) + $" ({n++})" + Path.GetExtension(baseName);

                        zip.CreateEntryFromFile(phys, entryName, CompressionLevel.Optimal);
                        included.Add(d);
                        manifest.Append(string.Join(",", CsvCell(d.EmployeeCode), CsvCell(d.EmployeeName), CsvCell(d.DocumentTypeText), CsvCell(d.FileName), CsvCell(entryName), CsvCell("Included"))).Append("\r\n");
                    }

                    if (body.IncludeManifest)
                    {
                        var e = zip.CreateEntry("_manifest.csv");
                        await using var w = new StreamWriter(e.Open(), new UTF8Encoding(true));
                        await w.WriteAsync(manifest.ToString());
                    }
                    if (skipped.Count > 0)
                    {
                        var e = zip.CreateEntry("_not-included.txt");
                        await using var w = new StreamWriter(e.Open(), new UTF8Encoding(false));
                        await w.WriteAsync("These documents could not be added:\r\n" + string.Join("\r\n", skipped));
                    }
                }

                if (included.Count == 0)
                {
                    try { System.IO.File.Delete(tmp); } catch { }
                    return J(new { success = false, message = "None of the selected files could be found in storage." }, 404);
                }

                try { await _api.PostAsync<object>($"{Api}/log", new { Ids = included.Select(x => x.Id).ToList(), Action = "BulkDownloaded", Details = $"{included.Count} file(s) in ZIP" }); }
                catch { /* audit is best effort here; the permission was already enforced before the ZIP was built */ }

                Response.Headers["X-Zip-Included"] = included.Count.ToString();
                Response.Headers["X-Zip-Skipped"] = skipped.Count.ToString();
                Response.Headers["Access-Control-Expose-Headers"] = "X-Zip-Included, X-Zip-Skipped";
                Response.Headers["Cache-Control"] = "private, no-store";
                var stream = new FileStream(tmp, FileMode.Open, FileAccess.Read, FileShare.Read, 81920, FileOptions.DeleteOnClose);
                return File(stream, "application/zip", $"Employee-Documents-{DateTime.Now:yyyyMMdd-HHmm}.zip");
            }
            catch
            {
                try { System.IO.File.Delete(tmp); } catch { }
                throw;
            }
        }

        [HttpGet]
        [PermissionAuthorize(Feature, Actions.Export)]
        public async Task<IActionResult> Export([FromQuery] EmployeeDocumentFilterDto f, string? ids)
        {
            var rows = new List<EmployeeDocumentListItemDto>();
            try
            {
                if (!string.IsNullOrWhiteSpace(ids))
                {
                    var list = ids.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Distinct().Take(2000).ToList();
                    rows = await _api.PostAsync<List<EmployeeDocumentListItemDto>>($"{Api}/by-ids", new { Ids = list }) ?? new();
                }
                else
                {
                    f.ExpiringDays = _store.ExpiringDays; f.Take = 500; f.Skip = 0;
                    while (rows.Count < 50000)
                    {
                        var page = await _api.GetAsync<PagedDocumentsDto>($"{Api}/search{Qs(f)}");
                        if (page == null || page.Items.Count == 0) break;
                        rows.AddRange(page.Items);
                        if (rows.Count >= page.FilteredCount) break;
                        f.Skip += f.Take;
                    }
                }
            }
            catch (Exception ex) when (!IsSessionExpired(ex)) { TempData["GlobalError"] = ApiMessage(ex); return RedirectToAction(nameof(Index)); }

            // numbers stay masked in the export; the full value is only available through the audited reveal action
            var cols = new List<ExcelColumn<EmployeeDocumentListItemDto>>
            {
                new("Employee Code", d => d.EmployeeCode, (d, v) => { }),
                new("Employee Name", d => d.EmployeeName, (d, v) => { }),
                new("Department", d => d.DepartmentName ?? "", (d, v) => { }),
                new("Designation", d => d.DesignationName ?? "", (d, v) => { }),
                new("Document Type", d => d.DocumentTypeText, (d, v) => { }),
                new("Document Number (masked)", d => d.DocumentNumberMasked ?? "", (d, v) => { }),
                new("Issue Date", d => d.IssueDate?.ToString("dd-MMM-yyyy") ?? "", (d, v) => { }),
                new("Expiry Date", d => d.ExpiryDate?.ToString("dd-MMM-yyyy") ?? "", (d, v) => { }),
                new("Status", d => d.DisplayStatus, (d, v) => { }),
                new("Verification", d => d.VerificationStatus, (d, v) => { }),
                new("File Name", d => d.FileName ?? "", (d, v) => { }),
                new("Uploaded On", d => d.UploadedOn.ToLocalTime().ToString("dd-MMM-yyyy"), (d, v) => { })
            };
            return File(_excel.Export(rows, cols, "Employee Documents"), Xlsx, "Employee-Documents.xlsx");
        }

        #endregion
    }
}
