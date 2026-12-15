using APP.Attributes;
using APP.Helpers;
using APP.Models.DTOs;
using APP.Services.Interfaces;
using Application.DTOs.Statutory;
using Domain.Helper;
using Microsoft.AspNetCore.Mvc;

namespace APP.Controllers
{
    /// <summary>
    /// Statutory Register (masked) with compliance filters, XLSX export, on-demand reveal and legacy import.
    /// Thin proxy - every rule and authorization check is enforced again by the API (EMPLOYEE_STATUTORY feature).
    /// The per-employee Statutory section itself lives inside Employee Create / Edit / Details.
    /// </summary>
    [JwtAuthorize]
    public class EmployeeStatutoryController : Controller
    {
        private const string Feature = AppFeatureConstants.EMPLOYEE_STATUTORY;
        private const string Api = "employee-statutory";
        private const string Xlsx = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";

        private readonly IApiService _api;
        private readonly IPermissionContext _perm;
        private readonly APP.Excel.IExcelEngine _excel;

        public EmployeeStatutoryController(IApiService api, IPermissionContext perm, APP.Excel.IExcelEngine excel)
        { _api = api; _perm = perm; _excel = excel; }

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

        private static string Qs(EmployeeStatutoryFilterDto f)
        {
            var parts = new List<string>();
            void Add(string k, string? v) { if (!string.IsNullOrWhiteSpace(v)) parts.Add($"{k}={Uri.EscapeDataString(v)}"); }
            Add("Search", f.Search); Add("DepartmentId", f.DepartmentId); Add("PFApplicability", f.PFApplicability);
            Add("ESICApplicability", f.ESICApplicability); Add("Pending", f.Pending); Add("Verification", f.Verification);
            return parts.Count == 0 ? "" : "?" + string.Join("&", parts);
        }

        // ------------------------------------------------------------ register
        [HttpGet]
        [PermissionAuthorize(Feature, Actions.View)]
        public async Task<IActionResult> Index(EmployeeStatutoryFilterDto filter)
        {
            ViewBag.Filter = filter;
            ViewBag.CanExport = await _perm.CanAsync(Feature, Actions.Export);
            ViewBag.CanImport = await _perm.CanAsync(Feature, Actions.Approve);

            try
            {
                ViewBag.Summary = await _api.GetAsync<EmployeeStatutorySummaryDto>($"{Api}/summary") ?? new EmployeeStatutorySummaryDto();
                ViewBag.Departments = await _api.GetAsync<List<DropdownDto>>("dropdown/department") ?? new List<DropdownDto>();
                var rows = await _api.GetAsync<List<EmployeeStatutoryListDto>>($"{Api}/report{Qs(filter)}") ?? new List<EmployeeStatutoryListDto>();
                return View(rows);
            }
            catch (Exception ex)
            {
                TempData["Error"] = ApiMessage(ex);
                ViewBag.Summary = new EmployeeStatutorySummaryDto();
                ViewBag.Departments = new List<DropdownDto>();
                return View(new List<EmployeeStatutoryListDto>());
            }
        }

        [HttpGet]
        [PermissionAuthorize(Feature, Actions.Export)]
        public async Task<IActionResult> Export(EmployeeStatutoryFilterDto filter)
        {
            var rows = await _api.GetAsync<List<EmployeeStatutoryListDto>>($"{Api}/report{Qs(filter)}") ?? new List<EmployeeStatutoryListDto>();
            string D(DateTime? d) => d.HasValue ? d.Value.ToString("dd-MMM-yyyy") : "";
            string A(bool? v) => v == true ? "Applicable" : v == false ? "Not applicable" : "Not determined";

            // masked identifiers only - the export never contains a full UAN / PF / ESIC number
            var cols = new List<APP.Excel.ExcelColumn<EmployeeStatutoryListDto>>
            {
                new("Employee Code", d => d.EmployeeCode, (d, v) => { }),
                new("Employee Name", d => d.EmployeeName, (d, v) => { }),
                new("Department", d => d.DepartmentName ?? "", (d, v) => { }),
                new("Designation", d => d.DesignationName ?? "", (d, v) => { }),
                new("Joining Date", d => D(d.JoiningDate), (d, v) => { }),
                new("UAN (masked)", d => d.UANMasked ?? "", (d, v) => { }),
                new("PF Member ID (masked)", d => d.PFMemberIdMasked ?? "", (d, v) => { }),
                new("ESIC IP (masked)", d => d.ESICIPMasked ?? "", (d, v) => { }),
                new("PF", d => A(d.IsPFApplicable), (d, v) => { }),
                new("PF Effective From", d => D(d.PFEffectiveFrom), (d, v) => { }),
                new("ESIC", d => A(d.IsESICApplicable), (d, v) => { }),
                new("ESIC Effective From", d => D(d.ESICEffectiveFrom), (d, v) => { }),
                new("UAN Verification", d => d.UANVerificationStatus, (d, v) => { }),
                new("ESIC Verification", d => d.ESICVerificationStatus, (d, v) => { }),
                new("Pending", d => string.Join(", ", d.PendingItems), (d, v) => { }),
            };
            return File(_excel.Export(rows, cols, "Statutory Register"), Xlsx, "Employee-Statutory-Register.xlsx");
        }

        // ------------------------------------------------- reveal (on demand)
        // Plain identifiers are fetched only when the user asks; the API re-checks the Edit permission and audits the access.
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Reveal(string employeeId)
        {
            if (!await _perm.CanAsync(Feature, Actions.Edit)) return Forbid();
            try
            {
                var d = await _api.GetAsync<EmployeeStatutoryDto>($"{Api}/{Uri.EscapeDataString(employeeId)}?reveal=true");
                Response.Headers["Cache-Control"] = "no-store";
                return Json(new { ok = true, uan = d?.UANNumber, pf = d?.PFMemberId, esic = d?.ESICIPNumber });
            }
            catch (Exception ex) { return Json(new { ok = false, message = ApiMessage(ex) }); }
        }

        // ------------------------------------------------------- legacy import
        [HttpPost]
        [ValidateAntiForgeryToken]
        [PermissionAuthorize(Feature, Actions.Approve)]
        public async Task<IActionResult> BackfillLegacy(bool commit)
        {
            try
            {
                var r = await _api.PostAsync<StatutoryBackfillResultDto>($"{Api}/backfill-legacy?commit={(commit ? "true" : "false")}", new { });
                var head = commit ? "Legacy PF/ESIC details imported" : "Preview only (nothing saved)";
                TempData[r.Created > 0 || !commit ? "Success" : "Warning"] =
                    $"{head}: {r.Created} record(s) {(commit ? "created" : "would be created")}, {r.SkippedExisting} already had a record, " +
                    $"{r.SkippedInvalid} had no usable number, {r.SkippedDuplicate} duplicate(s) skipped." +
                    (r.Messages.Count > 0 ? " First note: " + r.Messages[0] : "");
            }
            catch (Exception ex) { TempData["Error"] = ApiMessage(ex); }
            return RedirectToAction(nameof(Index));
        }
    }
}
