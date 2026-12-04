using APP.Attributes;
using APP.Helpers;
using APP.Models.DTOs;
using APP.Services.Interfaces;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Newtonsoft.Json.Linq;
using Domain.Helper;

namespace APP.Controllers
{
    #region CTC Based Salary Structure

    public class CtcRequestVm
    {
        public decimal AnnualCtc { get; set; }
        public string? EmployeeId { get; set; }
        public DateTime? EffectiveFrom { get; set; }
        public decimal TdsMonthly { get; set; }
        public string? StructureName { get; set; }
        public string? PolicyId { get; set; }
    }

    /// <summary>
    /// Thin proxy: the browser preview and the save both go to the API, which
    /// recalculates everything. Amounts shown in the browser are never posted.
    /// </summary>
    [JwtAuthorize]
    public class CtcSalaryController : Controller
    {
        private readonly IApiService _api;
        private readonly IPermissionContext _perm;
        private readonly APP.Excel.IExcelEngine _excel;

        public CtcSalaryController(IApiService api, IPermissionContext perm, APP.Excel.IExcelEngine excel)
        {
            _api = api; _perm = perm; _excel = excel;
        }

        [HttpGet]
        public async Task<IActionResult> Create()
        {
            var employees = await _api.GetAsync<List<DropdownDto>>("dropdown/employee");
            ViewBag.EmployeeList = new SelectList(employees, "Value", "Text");
            ViewBag.PolicyOptions = await _api.GetAsync<List<Application.DTOs.Payroll.CtcPolicyOptionDto>>("ctc-salary/approved-policies") ?? new();
            return View();
        }

        [HttpPost]
        public async Task<IActionResult> Calculate([FromBody] CtcRequestVm vm)
        {
            try
            {
                var r = await _api.PostAsync<JObject>("ctc-salary/calculate", vm);
                return Content(r.ToString(), "application/json");
            }
            catch (Exception ex) { return BadRequest(new { Message = ex.Message }); }
        }

        [HttpPost]
        public async Task<IActionResult> Save([FromBody] CtcRequestVm vm)
        {
            try
            {
                var r = await _api.PostAsync<JObject>("ctc-salary/save", vm);
                return Content(r.ToString(), "application/json");
            }
            catch (Exception ex) { return BadRequest(new { Message = ex.Message }); }
        }

        #region Policy (CTC Salary Policies - index / create / edit / details / workflow)

        private const string Feature = AppFeatureConstants.CTC_POLICY;
        private const string Xlsx = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";

        private static string ApiMessage(Exception ex)
        {
            if (ex is ApiException api && !string.IsNullOrWhiteSpace(api.ResponseContent))
            {
                try
                {
                    using var doc = System.Text.Json.JsonDocument.Parse(api.ResponseContent);
                    if (doc.RootElement.TryGetProperty("message", out var m) ||
                        doc.RootElement.TryGetProperty("Message", out m))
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
            ViewBag.CanDeactivate = await _perm.CanAsync(Feature, Actions.Delete);
            ViewBag.CanExport = await _perm.CanAsync(Feature, Actions.Export);
        }

        // ---------- Index ----------
        [HttpGet]
        [PermissionAuthorize(Feature, Actions.View)]
        public async Task<IActionResult> Policies()
        {
            var list = await _api.GetAsync<List<CtcPolicyVm>>("ctc-salary/policies") ?? new();
            await LoadPermissionFlagsAsync();
            return View(list);
        }

        [HttpGet]
        [PermissionAuthorize(Feature, Actions.Export)]
        public async Task<IActionResult> ExportPolicies()
        {
            var data = await _api.GetAsync<List<CtcPolicyVm>>("ctc-salary/policies") ?? new();
            string D(DateTime? d) => d.HasValue ? d.Value.ToString("dd-MMM-yyyy") : "";
            string N(decimal? v) => v.HasValue ? v.Value.ToString("0.##") : "";
            string Rule(string method, decimal? pct, decimal? fixedAmt)
                => method.StartsWith("Fixed") ? (fixedAmt.HasValue ? $"Fixed {N(fixedAmt)}/month" : "not set")
                                              : (pct.HasValue ? $"{N(pct)}% {method.Replace("% ", "")}" : "not set");

            var cols = new List<APP.Excel.ExcelColumn<CtcPolicyVm>>
            {
                new("Policy Name", d => d.Name, (d, v) => { }),
                new("Policy Code", d => d.PolicyCode, (d, v) => { }),
                new("Version", d => d.VersionText, (d, v) => { }),
                new("Effective From", d => D(d.EffectiveFrom), (d, v) => { }),
                new("Effective To", d => D(d.EffectiveTo), (d, v) => { }),
                new("Basic Rule", d => Rule(d.BasicMethodText, d.BasicPercent, d.BasicFixedMonthly), (d, v) => { }),
                new("HRA Rule", d => Rule(d.HraMethodText, d.HraPercent, d.HraFixedMonthly), (d, v) => { }),
                new("ESI Limit", d => N(d.EsiGrossLimit), (d, v) => { }),
                new("Gratuity %", d => N(d.GratuityRate), (d, v) => { }),
                new("Status", d => d.StatusText, (d, v) => { }),
                new("Created By", d => d.CreatedByName, (d, v) => { }),
            };
            return File(_excel.Export(data, cols, "CTC Salary Policies"), Xlsx, "CTC-Salary-Policies.xlsx");
        }

        // ---------- Create / Edit (one shared editor view) ----------
        [HttpGet]
        [PermissionAuthorize(Feature, Actions.Create)]
        public IActionResult CreatePolicy()
            => View("PolicyEditor", new CtcPolicyEditorVm { Policy = new CtcPolicyVm { StatusText = CtcPolicyStatusText.Draft } });

        [HttpGet]
        [PermissionAuthorize(Feature, Actions.Edit)]
        public async Task<IActionResult> EditPolicy(string id)
        {
            var d = await LoadDetailAsync(id);
            if (d == null) return NotFound();

            if (d.Policy.IsPending)
            {
                TempData["Error"] = "This policy is awaiting approval and cannot be edited. Ask the approver to reject it first.";
                return RedirectToAction(nameof(PolicyDetails), new { id });
            }

            return View("PolicyEditor", new CtcPolicyEditorVm
            {
                Policy = d.Policy,
                IsEdit = true,
                CreatesRevision = !d.Policy.IsEditableInPlace,
                CanDeactivate = d.Policy.IsApproved && await _perm.CanAsync(Feature, Actions.Delete)
            });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [PermissionAuthorize(Feature, Actions.Edit)]
        public async Task<IActionResult> SavePolicy(CtcPolicyVm vm)
        {
            ModelState.Clear();   // empty numeric boxes bind as 0 / null; the API validates every rule
            try
            {
                var r = await _api.PostAsync<CtcPolicySaveResultVm>("ctc-salary/policies", vm);
                TempData["Success"] = r.IsRevision
                    ? $"New revision v{r.Version} of {r.PolicyCode} created as Draft. The approved version is unchanged."
                    : "Policy saved as Draft.";
                return RedirectToAction(nameof(PolicyDetails), new { id = r.Id });
            }
            catch (Exception ex)
            {
                TempData["Error"] = ApiMessage(ex);
                return View("PolicyEditor", new CtcPolicyEditorVm
                {
                    Policy = vm,
                    IsEdit = !string.IsNullOrEmpty(vm.Id),
                    CreatesRevision = vm.PolicyStatus == 2 || vm.PolicyStatus == 3
                });
            }
        }

        // ---------- Details ----------
        [HttpGet]
        [PermissionAuthorize(Feature, Actions.View)]
        public async Task<IActionResult> PolicyDetails(string id)
        {
            var d = await LoadDetailAsync(id);
            if (d == null) return NotFound();
            await LoadPermissionFlagsAsync();
            return View(d);
        }

        private async Task<CtcPolicyDetailVm?> LoadDetailAsync(string id)
        {
            if (string.IsNullOrWhiteSpace(id)) return null;
            try { return await _api.GetAsync<CtcPolicyDetailVm>($"ctc-salary/policies/{id}"); }
            catch (ApiException ex) when ((int)ex.StatusCode == 404) { return null; }
        }

        // ---------- AJAX: validate + live preview (calculation stays in the API engine) ----------
        [HttpPost]
        [PermissionAuthorize(Feature, Actions.View)]
        public async Task<IActionResult> ValidatePolicy([FromBody] CtcPolicyVm vm)
        {
            try
            {
                var r = await _api.PostAsync<JObject>("ctc-salary/policies/validate", vm);
                return Content(r.ToString(), "application/json");
            }
            catch (Exception ex) { return BadRequest(new { Message = ApiMessage(ex) }); }
        }

        [HttpPost]
        [PermissionAuthorize(Feature, Actions.View)]
        public async Task<IActionResult> PreviewCalculation([FromBody] CtcPolicyPreviewVm vm)
        {
            try
            {
                var r = await _api.PostAsync<JObject>("ctc-salary/policies/preview", vm);
                return Content(r.ToString(), "application/json");
            }
            catch (Exception ex) { return BadRequest(new { Message = ApiMessage(ex) }); }
        }

        // ---------- Workflow (POST + anti-forgery; result shown through TempData / SweetAlert) ----------
        private async Task<IActionResult> Workflow(string id, string apiAction, string successMessage, string? remarks, string returnTo)
        {
            try
            {
                await _api.PostAsync<JObject>($"ctc-salary/policies/{id}/{apiAction}", new { Remarks = remarks });
                TempData["Success"] = successMessage;
            }
            catch (Exception ex) { TempData["Error"] = ApiMessage(ex); }

            return returnTo == "details"
                ? RedirectToAction(nameof(PolicyDetails), new { id })
                : RedirectToAction(nameof(Policies));
        }

        [HttpPost, ValidateAntiForgeryToken, PermissionAuthorize(Feature, Actions.Edit)]
        public Task<IActionResult> SubmitForApproval(string id, string? returnTo)
            => Workflow(id, "submit", "Policy submitted for HR approval.", null, returnTo ?? "");

        [HttpPost, ValidateAntiForgeryToken, PermissionAuthorize(Feature, Actions.Approve)]
        public Task<IActionResult> ApprovePolicy(string id, string? remarks, string? returnTo)
            => Workflow(id, "approve", "Policy approved and activated.", remarks, returnTo ?? "");

        [HttpPost, ValidateAntiForgeryToken, PermissionAuthorize(Feature, Actions.Approve)]
        public Task<IActionResult> RejectPolicy(string id, string? remarks, string? returnTo)
            => Workflow(id, "reject", "Policy rejected.", remarks, returnTo ?? "");

        [HttpPost, ValidateAntiForgeryToken, PermissionAuthorize(Feature, Actions.Delete)]
        public Task<IActionResult> DeactivatePolicy(string id, string? remarks, string? returnTo)
            => Workflow(id, "deactivate", "Policy deactivated. Existing salary structures keep their values.", remarks, returnTo ?? "");

        /// <summary>Delete is always followed by the list (the details page no longer exists afterwards).</summary>
        [HttpPost, ValidateAntiForgeryToken, PermissionAuthorize(Feature, Actions.Delete)]
        public Task<IActionResult> DeletePolicy(string id, string? remarks)
            => Workflow(id, "delete", "Policy deleted.", remarks, "");

        [HttpPost, ValidateAntiForgeryToken, PermissionAuthorize(Feature, Actions.Create)]
        public async Task<IActionResult> DuplicatePolicy(string id)
        {
            try
            {
                var r = await _api.PostAsync<CtcPolicySaveResultVm>($"ctc-salary/policies/{id}/duplicate", new { });
                TempData["Success"] = $"Policy duplicated as Draft ({r.PolicyCode}).";
                return RedirectToAction(nameof(EditPolicy), new { id = r.Id });
            }
            catch (Exception ex)
            {
                TempData["Error"] = ApiMessage(ex);
                return RedirectToAction(nameof(Policies));
            }
        }

        // ---------- Professional Tax rules (location based; used by every policy) ----------
        [HttpGet]
        [PermissionAuthorize(Feature, Actions.View)]
        public async Task<IActionResult> PtRules()
        {
            var rules = await _api.GetAsync<List<CtcPtRuleVm>>("ctc-salary/pt-rules") ?? new();
            var states = await _api.GetAsync<List<DropdownDto>>("ctc-salary/states");
            ViewBag.StateList = new SelectList(states, "Value", "Text");
            await LoadPermissionFlagsAsync();
            return View(rules);
        }

        [HttpPost]
        [PermissionAuthorize(Feature, Actions.Edit)]
        public async Task<IActionResult> SavePtRule([FromBody] System.Text.Json.JsonElement body)
        {
            try
            {
                var r = await _api.PostAsync<JObject>("ctc-salary/pt-rules", JObject.Parse(body.GetRawText()));
                return Content(r.ToString(), "application/json");
            }
            catch (Exception ex) { return BadRequest(new { Message = ApiMessage(ex) }); }
        }

        #endregion
    }

    #endregion
}
