using APP.Attributes;
using APP.Helpers;
using APP.Models.DTOs;
using APP.Services.Interfaces;
using Application.DTOs.Payroll;
using Domain.Helper;
using Microsoft.AspNetCore.Mvc;
using Newtonsoft.Json.Linq;

namespace APP.Controllers
{
    /// <summary>
    /// Stipend Assignment - assign an approved stipend structure to an intern / trainee / apprentice.
    /// Thin proxy to the API; separate from regular salary assignment.
    /// </summary>
    [JwtAuthorize]
    public class StipendAssignmentController : Controller
    {
        private const string Feature = AppFeatureConstants.STIPEND_ASSIGNMENT;
        private const string Xlsx = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";
        private const string Api = "stipend-assignments";

        private readonly IApiService _api;
        private readonly IPermissionContext _perm;
        private readonly APP.Excel.IExcelEngine _excel;
        public StipendAssignmentController(IApiService api, IPermissionContext perm, APP.Excel.IExcelEngine excel) { _api = api; _perm = perm; _excel = excel; }

        private static string ApiMessage(Exception ex)
        {
            if (ex is ApiException api && !string.IsNullOrWhiteSpace(api.ResponseContent))
            {
                try
                {
                    using var doc = System.Text.Json.JsonDocument.Parse(api.ResponseContent);
                    if (doc.RootElement.TryGetProperty("message", out var m) || doc.RootElement.TryGetProperty("Message", out m)) return m.GetString() ?? ex.Message;
                }
                catch { }
            }
            return ex.Message;
        }

        private async Task LoadFlagsAsync()
        {
            ViewBag.CanAdd = await _perm.CanAsync(Feature, Actions.Create);
            ViewBag.CanEdit = await _perm.CanAsync(Feature, Actions.Edit);
            ViewBag.CanApprove = await _perm.CanAsync(Feature, Actions.Approve);
            ViewBag.CanExport = await _perm.CanAsync(Feature, Actions.Export);
        }

        private static string Qs(StipendAssignmentQuery q, int page, int size)
        {
            string e(string? v) => Uri.EscapeDataString(v ?? "");
            return $"{Api}?employee={e(q.Employee)}&employeeId={e(q.EmployeeId)}&structureId={e(q.StructureId)}&type={e(q.Type)}&status={e(q.Status)}"
                 + $"&effectiveDate={(q.EffectiveDate.HasValue ? q.EffectiveDate.Value.ToString("yyyy-MM-dd") : "")}&page={page}&pageSize={size}";
        }

        // ---------------------------------------------------------------- Index / Export
        [HttpGet, PermissionAuthorize(Feature, Actions.View)]
        public async Task<IActionResult> Index([FromQuery] StipendAssignmentQuery q)
        {
            var r = await _api.GetAsync<StipendAssignmentListResult>(Qs(q, q.Page < 1 ? 1 : q.Page, q.PageSize)) ?? new();
            await LoadFlagsAsync();
            return View(new StipendAssignmentIndexVm { Result = r, Query = q });
        }

        [HttpGet, PermissionAuthorize(Feature, Actions.Export)]
        public async Task<IActionResult> Export([FromQuery] StipendAssignmentQuery q)
        {
            var all = new List<StipendAssignmentDto>();
            for (int page = 1; page <= 200; page++)
            {
                var r = await _api.GetAsync<StipendAssignmentListResult>(Qs(q, page, 100));
                if (r == null || r.Items.Count == 0) break;
                all.AddRange(r.Items);
                if (all.Count >= r.TotalCount) break;
            }
            string D(DateTime? d) => d.HasValue ? d.Value.ToString("dd-MMM-yyyy") : "";
            var cols = new List<APP.Excel.ExcelColumn<StipendAssignmentDto>>
            {
                new("Employee Code", d => d.EmployeeCode, (d, v) => { }), new("Employee Name", d => d.EmployeeName, (d, v) => { }),
                new("Department", d => d.Department, (d, v) => { }), new("Designation", d => d.Designation, (d, v) => { }),
                new("Structure Code", d => d.StructureCode + " v" + d.StructureVersion, (d, v) => { }), new("Structure Name", d => d.StructureName, (d, v) => { }),
                new("Stipend", d => d.RateText, (d, v) => { }), new("Frequency", d => d.PaymentFrequency, (d, v) => { }),
                new("Effective From", d => D(d.EffectiveFrom), (d, v) => { }), new("Effective To", d => D(d.EffectiveTo), (d, v) => { }),
                new("Payment Method", d => d.PaymentMethod, (d, v) => { }), new("Status", d => d.DisplayStatus, (d, v) => { }),
            };
            return File(_excel.Export(all, cols, "Stipend Assignments"), Xlsx, "Stipend-Assignments.xlsx");
        }

        // ----------------------------------------------------- employee info (AJAX)
        [HttpGet, PermissionAuthorize(Feature, Actions.View)]
        public async Task<IActionResult> EmployeeInfo(string employeeId)
        {
            try
            {
                var r = await _api.GetAsync<JObject>($"{Api}/employee/{Uri.EscapeDataString(employeeId ?? "")}");
                return Content(r.ToString(), "application/json");
            }
            catch (Exception ex) { return BadRequest(new { Message = ApiMessage(ex) }); }
        }

        private async Task<List<StipendStructureOptionDto>> StructuresAsync(DateTime? asOf = null)
            => await _api.GetAsync<List<StipendStructureOptionDto>>($"{Api}/structures?asOf={(asOf.HasValue ? asOf.Value.ToString("yyyy-MM-dd") : "")}") ?? new();

        // ---------------------------------------------------------------- Create
        [HttpGet, PermissionAuthorize(Feature, Actions.Create)]
        public async Task<IActionResult> Create(string? employeeId)
        {
            var vm = new StipendAssignmentFormVm { A = new StipendAssignmentDto { EmployeeId = employeeId ?? "" }, Structures = await StructuresAsync(), CanOverride = await _perm.CanAsync(Feature, Actions.Approve) };
            return View(vm);
        }

        [HttpPost, ValidateAntiForgeryToken, PermissionAuthorize(Feature, Actions.Create)]
        public async Task<IActionResult> Create(StipendAssignmentDto vm)
        {
            ModelState.Clear();
            try
            {
                var r = await _api.PostAsync<StipendAssignmentSaveResult>(Api, vm);
                TempData["Success"] = r.Message;
                return RedirectToAction(nameof(Details), new { id = r.Id });
            }
            catch (Exception ex)
            {
                TempData["Error"] = ApiMessage(ex);
                return View(new StipendAssignmentFormVm { A = vm, Structures = await StructuresAsync(), CanOverride = await _perm.CanAsync(Feature, Actions.Approve) });
            }
        }

        // --------------------------------------------------------------- Details
        [HttpGet, PermissionAuthorize(Feature, Actions.View)]
        public async Task<IActionResult> Details(string id)
        {
            var d = await LoadAsync(id);
            if (d == null) return NotFound();
            await LoadFlagsAsync();
            return View(d);
        }

        private async Task<StipendAssignmentDetailDto?> LoadAsync(string id)
        {
            if (string.IsNullOrWhiteSpace(id)) return null;
            try { return await _api.GetAsync<StipendAssignmentDetailDto>($"{Api}/{Uri.EscapeDataString(id)}"); }
            catch (ApiException ex) when ((int)ex.StatusCode == 404) { return null; }
        }

        // ------------------------------------------------------ Edit (limited details) + End
        [HttpGet, PermissionAuthorize(Feature, Actions.Edit)]
        public async Task<IActionResult> Edit(string id)
        {
            var d = await LoadAsync(id);
            if (d == null) return NotFound();
            if (d.Assignment.Status == 2) { TempData["Error"] = "A cancelled assignment cannot be edited."; return RedirectToAction(nameof(Details), new { id }); }
            var info = await _api.GetAsync<EmployeeStipendInfoDto>($"{Api}/employee/{Uri.EscapeDataString(d.Assignment.EmployeeId)}");
            return View(new StipendAssignmentFormVm { A = d.Assignment, Current = d.Assignment, Banks = info?.BankAccounts ?? new() });
        }

        [HttpPost, ValidateAntiForgeryToken, PermissionAuthorize(Feature, Actions.Edit)]
        public async Task<IActionResult> UpdateDetails(string id, StipendDetailsUpdate vm)
        {
            try { await _api.PostAsync<JObject>($"{Api}/{Uri.EscapeDataString(id)}/details", vm); TempData["Success"] = "Assignment updated."; }
            catch (Exception ex) { TempData["Error"] = ApiMessage(ex); return RedirectToAction(nameof(Edit), new { id }); }
            return RedirectToAction(nameof(Details), new { id });
        }

        [HttpPost, ValidateAntiForgeryToken, PermissionAuthorize(Feature, Actions.Edit)]
        public async Task<IActionResult> EndAssignment(string id, StipendEndRequest vm)
        {
            try { await _api.PostAsync<JObject>($"{Api}/{Uri.EscapeDataString(id)}/end", vm); TempData["Success"] = "Assignment ended."; }
            catch (Exception ex) { TempData["Error"] = ApiMessage(ex); return RedirectToAction(nameof(Edit), new { id }); }
            return RedirectToAction(nameof(Details), new { id });
        }

        // ---------------------------------------------------------------- Revise
        [HttpGet, PermissionAuthorize(Feature, Actions.Edit)]
        public async Task<IActionResult> Revise(string id)
        {
            var d = await LoadAsync(id);
            if (d == null) return NotFound();
            if (d.Assignment.Status == 2) { TempData["Error"] = "A cancelled assignment cannot be revised."; return RedirectToAction(nameof(Details), new { id }); }
            var cur = d.Assignment;
            return View(new StipendAssignmentFormVm
            {
                A = new StipendAssignmentDto { Id = cur.Id, EmployeeId = cur.EmployeeId, StructureId = cur.StructureId, EffectiveFrom = DateTime.Today > cur.EffectiveFrom ? DateTime.Today : cur.EffectiveFrom.AddDays(1), EffectiveTo = cur.EffectiveTo },
                Current = cur, Structures = await StructuresAsync(), CanOverride = await _perm.CanAsync(Feature, Actions.Approve)
            });
        }

        [HttpPost, ValidateAntiForgeryToken, PermissionAuthorize(Feature, Actions.Edit)]
        public async Task<IActionResult> Revise(string id, StipendReviseRequest vm)
        {
            try
            {
                var r = await _api.PostAsync<StipendAssignmentSaveResult>($"{Api}/{Uri.EscapeDataString(id)}/revise", vm);
                TempData["Success"] = r.Message;
                return RedirectToAction(nameof(Details), new { id = r.Id });
            }
            catch (Exception ex) { TempData["Error"] = ApiMessage(ex); return RedirectToAction(nameof(Revise), new { id }); }
        }

        // ---------------------------------------------------------------- Cancel
        [HttpPost, ValidateAntiForgeryToken, PermissionAuthorize(Feature, Actions.Approve)]
        public async Task<IActionResult> CancelAssignment(string id, string? remarks, string? returnTo)
        {
            try { await _api.PostAsync<JObject>($"{Api}/{Uri.EscapeDataString(id)}/cancel", new { Remarks = remarks }); TempData["Success"] = "Assignment cancelled."; }
            catch (Exception ex) { TempData["Error"] = ApiMessage(ex); }
            return returnTo == "details" ? RedirectToAction(nameof(Details), new { id }) : RedirectToAction(nameof(Index));
        }
    }
}
