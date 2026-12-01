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
    /// Stipend Salary Structure (interns / trainees / apprentices) - Index, Create, Edit, Details and the approval workflow.
    /// Thin proxy: all rules, validation and tenant scoping live in the API (IStipendStructureService).
    /// Separate from CtcSalary / SalaryStructure / Payroll.
    /// </summary>
    [JwtAuthorize]
    public class StipendStructureController : Controller
    {
        private const string Feature = AppFeatureConstants.STIPEND_STRUCTURE;
        private const string Xlsx = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";
        private const string Api = "stipend-structures";

        private readonly IApiService _api;
        private readonly IPermissionContext _perm;
        private readonly APP.Excel.IExcelEngine _excel;

        public StipendStructureController(IApiService api, IPermissionContext perm, APP.Excel.IExcelEngine excel)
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

        private async Task LoadPermissionFlagsAsync()
        {
            ViewBag.CanAdd = await _perm.CanAsync(Feature, Actions.Create);
            ViewBag.CanEdit = await _perm.CanAsync(Feature, Actions.Edit);
            ViewBag.CanApprove = await _perm.CanAsync(Feature, Actions.Approve);
            ViewBag.CanDelete = await _perm.CanAsync(Feature, Actions.Delete);
            ViewBag.CanExport = await _perm.CanAsync(Feature, Actions.Export);
        }

        private static string Qs(StipendListQuery q, int page, int size)
        {
            string e(string? v) => Uri.EscapeDataString(v ?? "");
            return $"{Api}?code={e(q.Code)}&name={e(q.Name)}&type={e(q.Type)}&frequency={e(q.Frequency)}&status={e(q.Status)}"
                 + $"&effectiveDate={(q.EffectiveDate.HasValue ? q.EffectiveDate.Value.ToString("yyyy-MM-dd") : "")}&page={page}&pageSize={size}";
        }

        // ---------------------------------------------------------------- Index
        [HttpGet]
        [PermissionAuthorize(Feature, Actions.View)]
        public async Task<IActionResult> Index([FromQuery] StipendListQuery q)
        {
            var r = await _api.GetAsync<StipendListResult>(Qs(q, q.Page < 1 ? 1 : q.Page, q.PageSize)) ?? new StipendListResult();
            await LoadPermissionFlagsAsync();
            return View(new StipendIndexVm { Result = r, Query = q });
        }

        [HttpGet]
        [PermissionAuthorize(Feature, Actions.Export)]
        public async Task<IActionResult> Export([FromQuery] StipendListQuery q)
        {
            var all = new List<StipendStructureDto>();
            for (int page = 1; page <= 200; page++)
            {
                var r = await _api.GetAsync<StipendListResult>(Qs(q, page, 100));
                if (r == null || r.Items.Count == 0) break;
                all.AddRange(r.Items);
                if (all.Count >= r.TotalCount) break;
            }
            string D(DateTime? d) => d.HasValue ? d.Value.ToString("dd-MMM-yyyy") : "";
            var cols = new List<APP.Excel.ExcelColumn<StipendStructureDto>>
            {
                new("Structure Code", d => d.StructureCode, (d, v) => { }),
                new("Version", d => "v" + d.Version, (d, v) => { }),
                new("Structure Name", d => d.Name, (d, v) => { }),
                new("Stipend Type", d => d.StipendType, (d, v) => { }),
                new("Calculation", d => d.MethodText, (d, v) => { }),
                new("Stipend", d => d.RateText, (d, v) => { }),
                new("Payment Frequency", d => d.PaymentFrequency, (d, v) => { }),
                new("Effective From", d => D(d.EffectiveFrom), (d, v) => { }),
                new("Effective To", d => D(d.EffectiveTo), (d, v) => { }),
                new("Status", d => d.DisplayStatus, (d, v) => { }),
            };
            return File(_excel.Export(all, cols, "Stipend Structures"), Xlsx, "Stipend-Salary-Structures.xlsx");
        }

        // ------------------------------------------------------- Create / Edit
        [HttpGet]
        [PermissionAuthorize(Feature, Actions.Create)]
        public IActionResult Create() => View("Editor", new StipendEditorVm { S = new StipendStructureDto { ApprovalAuthority = "HR Manager" } });

        [HttpGet]
        [PermissionAuthorize(Feature, Actions.Edit)]
        public async Task<IActionResult> Edit(string id)
        {
            var d = await LoadAsync(id);
            if (d == null) return NotFound();
            if (d.Structure.Status == 2)
            {
                TempData["Error"] = "This structure is awaiting approval and cannot be edited. Ask the approver to reject it first.";
                return RedirectToAction(nameof(Details), new { id });
            }
            return View("Editor", new StipendEditorVm { S = d.Structure, IsEdit = true, CreatesRevision = d.Structure.IsLocked });
        }

        [HttpPost, ValidateAntiForgeryToken]
        [PermissionAuthorize(Feature, Actions.Edit)]
        public async Task<IActionResult> Save(StipendStructureDto vm, bool submitAfter = false)
        {
            ModelState.Clear();   // the API validates every rule
            try
            {
                var r = await _api.PostAsync<StipendSaveResult>(Api, vm);
                if (submitAfter)
                {
                    await _api.PostAsync<JObject>($"{Api}/{r.Id}/submit", new { });
                    TempData["Success"] = "Structure submitted for approval.";
                }
                else TempData["Success"] = r.Message;
                return RedirectToAction(nameof(Details), new { id = r.Id });
            }
            catch (Exception ex)
            {
                TempData["Error"] = ApiMessage(ex);
                return View("Editor", new StipendEditorVm { S = vm, IsEdit = !string.IsNullOrEmpty(vm.Id), CreatesRevision = vm.Status is 3 or 5 });
            }
        }

        // -------------------------------------------------------------- Details
        [HttpGet]
        [PermissionAuthorize(Feature, Actions.View)]
        public async Task<IActionResult> Details(string id)
        {
            var d = await LoadAsync(id);
            if (d == null) return NotFound();
            await LoadPermissionFlagsAsync();
            return View(d);
        }

        private async Task<StipendDetailDto?> LoadAsync(string id)
        {
            if (string.IsNullOrWhiteSpace(id)) return null;
            try { return await _api.GetAsync<StipendDetailDto>($"{Api}/{Uri.EscapeDataString(id)}"); }
            catch (ApiException ex) when ((int)ex.StatusCode == 404) { return null; }
        }

        // ------------------------------------------------------------- Validate (AJAX)
        [HttpPost]
        [PermissionAuthorize(Feature, Actions.View)]
        public async Task<IActionResult> Validate([FromForm] StipendStructureDto vm)
        {
            try
            {
                var r = await _api.PostAsync<JObject>($"{Api}/validate", vm);
                return Content(r.ToString(), "application/json");
            }
            catch (Exception ex) { return BadRequest(new { Message = ApiMessage(ex) }); }
        }

        // ------------------------------------------------------ Workflow (POST + anti-forgery)
        private async Task<IActionResult> Workflow(string id, string action, string ok, string? remarks, string? returnTo)
        {
            try { await _api.PostAsync<JObject>($"{Api}/{Uri.EscapeDataString(id)}/{action}", new { Remarks = remarks }); TempData["Success"] = ok; }
            catch (Exception ex) { TempData["Error"] = ApiMessage(ex); }
            return returnTo == "details" ? RedirectToAction(nameof(Details), new { id }) : RedirectToAction(nameof(Index));
        }

        [HttpPost, ValidateAntiForgeryToken, PermissionAuthorize(Feature, Actions.Edit)]
        public Task<IActionResult> SubmitForApproval(string id, string? returnTo) => Workflow(id, "submit", "Structure submitted for approval.", null, returnTo);

        [HttpPost, ValidateAntiForgeryToken, PermissionAuthorize(Feature, Actions.Approve)]
        public Task<IActionResult> ApproveStructure(string id, string? remarks, string? returnTo) => Workflow(id, "approve", "Structure approved.", remarks, returnTo);

        [HttpPost, ValidateAntiForgeryToken, PermissionAuthorize(Feature, Actions.Approve)]
        public Task<IActionResult> RejectStructure(string id, string? remarks, string? returnTo) => Workflow(id, "reject", "Structure rejected.", remarks, returnTo);

        [HttpPost, ValidateAntiForgeryToken, PermissionAuthorize(Feature, Actions.Delete)]
        public Task<IActionResult> DeactivateStructure(string id, string? remarks, string? returnTo) => Workflow(id, "deactivate", "Structure deactivated. Existing history is unchanged.", remarks, returnTo);

        [HttpPost, ValidateAntiForgeryToken, PermissionAuthorize(Feature, Actions.Approve)]
        public Task<IActionResult> ActivateStructure(string id, string? remarks, string? returnTo) => Workflow(id, "activate", "Structure activated.", remarks, returnTo);

        [HttpPost, ValidateAntiForgeryToken, PermissionAuthorize(Feature, Actions.Delete)]
        public Task<IActionResult> DeleteDraft(string id, string? returnTo) => Workflow(id, "delete", "Draft deleted.", null, "index");

        [HttpPost, ValidateAntiForgeryToken, PermissionAuthorize(Feature, Actions.Create)]
        public async Task<IActionResult> DuplicateStructure(string id)
        {
            try
            {
                var r = await _api.PostAsync<StipendSaveResult>($"{Api}/{Uri.EscapeDataString(id)}/duplicate", new { });
                TempData["Success"] = r.Message;
                return RedirectToAction(nameof(Edit), new { id = r.Id });
            }
            catch (Exception ex) { TempData["Error"] = ApiMessage(ex); return RedirectToAction(nameof(Index)); }
        }
    }
}
