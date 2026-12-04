using APP.Attributes;
using APP.Helpers;
using APP.Models.DTOs;
using APP.Services.Interfaces;
using Domain.Helper;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace APP.Controllers
{
    #region Salary Template (reusable "Salary Structure" master) Controller

    // Naming note: the HR-facing screens under this controller are titled
    // "Salary Structure" (matching the feature spec), while the existing
    // per-employee assignment screens (APP/Controllers/
    // SalaryStructureController.cs, unchanged) are titled "Salary
    // Assignments" in the menu - see the DbSeeder menu entries for both.
    // The two are intentionally different controllers/entities; see
    // Domain/Entities/SalaryTemplate.cs for why.
    //
    // Thin proxy: every rule (unique code, lifecycle, dependency checks,
    // permissions, transactions) is enforced again in the API.
    [JwtAuthorize]
    public class SalaryTemplateController : Controller
    {
        private const string Feature = AppFeatureConstants.SALARY_TEMPLATE;
        private const string Api = "salary-template";

        private readonly IApiService _apiService;
        private readonly IPermissionContext _perm;
        private string _tenantId;
        private string _userId;

        public SalaryTemplateController(IApiService apiService, IPermissionContext perm)
        {
            _apiService = apiService;
            _perm = perm;
            _tenantId = SessionHelper.GetActiveTenantId;
            _userId = SessionHelper.GetActiveUserId;
        }

        private async Task LoadPermissionFlagsAsync()
        {
            ViewBag.CanAdd = await _perm.CanAsync(Feature, Actions.Create);
            ViewBag.CanEdit = await _perm.CanAsync(Feature, Actions.Edit);
            ViewBag.CanDelete = await _perm.CanAsync(Feature, Actions.Delete);
            ViewBag.CanDuplicate = await _perm.CanAsync(Feature, Actions.Duplicate);
            ViewBag.CanAssign = await _perm.CanAsync(Feature, Actions.Assign);
            ViewBag.CanApprove = await _perm.CanAsync(Feature, Actions.Approve);
            ViewBag.CanDeactivate = await _perm.CanAsync(Feature, Actions.Deactivate);
        }

        // ---------------------------------------------------------------- Index
        [HttpGet]
        [PermissionAuthorize(Feature, Actions.View)]
        public async Task<IActionResult> Index()
        {
            var data = await _apiService.GetAsync<List<SalaryTemplateListDto>>(Api) ?? new();
            ViewBag.Summary = await _apiService.GetAsync<SalaryTemplateSummaryDto>($"{Api}/summary") ?? new SalaryTemplateSummaryDto();
            await LoadPermissionFlagsAsync();
            return View(data);
        }

        // ---------------------------------------------------------------- Create / Edit
        [HttpGet]
        [PermissionAuthorize(Feature, Actions.Create)]
        public async Task<IActionResult> Create()
        {
            await LoadDropdowns();
            await LoadPermissionFlagsAsync();
            return View(new SalaryTemplateDto { EffectiveFrom = DateTime.Today });
        }

        [HttpPost]
        [PermissionAuthorize(Feature, Actions.Create)]
        public async Task<IActionResult> Create(SalaryTemplateDto dto)
        {
            if (dto != null && dto.Details != null && dto.Details.Any(d => !string.IsNullOrEmpty(d.SalaryComponentId)))
            {
                dto.TenantId = _tenantId;
                dto.CreatedBy = _userId;

                try
                {
                    await _apiService.PostAsync<dynamic>(Api, dto);
                    TempData["Success"] = "Salary structure saved successfully.";
                    return RedirectToAction(nameof(Index));
                }
                catch (ApiException apiEx)
                {
                    TempData["Error"] = GetErrorMessage(apiEx.ResponseContent);
                    await LoadDropdowns();
                    await LoadPermissionFlagsAsync();
                    return View(dto);
                }
            }

            TempData["Error"] = "Please add at least one salary component.";
            await LoadDropdowns();
            await LoadPermissionFlagsAsync();
            return View(dto ?? new SalaryTemplateDto());
        }

        [HttpGet]
        [PermissionAuthorize(Feature, Actions.View)]
        public async Task<IActionResult> Details(string id)
        {
            var data = await _apiService.GetAsync<SalaryTemplateDto>($"{Api}/{id}");
            if (data == null) return NotFound();

            ViewBag.Audit = await _apiService.GetAsync<List<SalaryTemplateAuditDto>>($"{Api}/{id}/audit") ?? new();
            await LoadPermissionFlagsAsync();
            return View(data);
        }

        [HttpGet]
        [PermissionAuthorize(Feature, Actions.Edit)]
        public async Task<IActionResult> Edit(string id)
        {
            var data = await _apiService.GetAsync<SalaryTemplateDto>($"{Api}/{id}");
            if (data == null) return NotFound();

            await LoadDropdowns();
            await LoadPermissionFlagsAsync();
            return View("Create", data);
        }

        [HttpPost]
        [PermissionAuthorize(Feature, Actions.Edit)]
        public async Task<IActionResult> Edit(string id, SalaryTemplateDto dto)
        {
            if (dto != null && dto.Details != null && dto.Details.Any(d => !string.IsNullOrEmpty(d.SalaryComponentId)))
            {
                dto.TenantId = _tenantId;
                dto.ModifiedBy = _userId;
                dto.ModifiedOn = DateTime.UtcNow;

                try
                {
                    await _apiService.PutAsync<dynamic>($"{Api}/{id}", dto);
                    TempData["Success"] = "Salary structure updated successfully.";
                    return RedirectToAction(nameof(Index));
                }
                catch (ApiException apiEx)
                {
                    TempData["Error"] = GetErrorMessage(apiEx.ResponseContent);
                    await LoadDropdowns();
                    await LoadPermissionFlagsAsync();
                    return View("Create", dto);
                }
            }

            TempData["Error"] = "Please add at least one salary component.";
            await LoadDropdowns();
            await LoadPermissionFlagsAsync();
            return View("Create", dto ?? new SalaryTemplateDto());
        }

        // ---------------------------------------------------------------- Row actions (all POST)
        [HttpPost]
        [ValidateAntiForgeryToken]
        [PermissionAuthorize(Feature, Actions.Duplicate)]
        public async Task<IActionResult> Duplicate(string id)
        {
            try
            {
                var r = await _apiService.PostAsync<SalaryTemplateIdResult>($"{Api}/{id}/duplicate", new { });
                TempData["Success"] = "Duplicated as a draft. Review it, then activate it.";
                if (!string.IsNullOrEmpty(r?.Id))
                    return RedirectToAction(nameof(Edit), new { id = r.Id });
            }
            catch (ApiException apiEx) { TempData["Error"] = GetErrorMessage(apiEx.ResponseContent); }

            return RedirectToAction(nameof(Index));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [PermissionAuthorize(Feature, Actions.Approve)]
        public Task<IActionResult> Activate(string id) =>
            Act(id, "activate", "Salary structure activated. It can now be assigned to employees.");

        [HttpPost]
        [ValidateAntiForgeryToken]
        [PermissionAuthorize(Feature, Actions.Deactivate)]
        public Task<IActionResult> Deactivate(string id) =>
            Act(id, "deactivate", "Salary structure deactivated. Existing assignments and payroll are unchanged.");

        [HttpPost]
        [ValidateAntiForgeryToken]
        [PermissionAuthorize(Feature, Actions.Deactivate)]
        public Task<IActionResult> Archive(string id) =>
            Act(id, "archive", "Salary structure archived. Existing assignments and payroll are unchanged.");

        private async Task<IActionResult> Act(string id, string verb, string success)
        {
            try
            {
                await _apiService.PostAsync<dynamic>($"{Api}/{id}/{verb}", new { });
                TempData["Success"] = success;
            }
            catch (ApiException apiEx) { TempData["Error"] = GetErrorMessage(apiEx.ResponseContent); }

            return RedirectToAction(nameof(Index));
        }

        // What delete would do - fetched by the confirmation dialog BEFORE anything is deleted.
        [HttpGet]
        [PermissionAuthorize(Feature, Actions.Delete)]
        public async Task<IActionResult> DeleteCheck(string id)
        {
            try
            {
                var check = await _apiService.GetAsync<SalaryTemplateDeleteCheckDto>($"{Api}/{id}/delete-check");
                if (check == null) return NotFound(new { message = "Salary structure not found." });
                return Json(check);
            }
            catch (ApiException apiEx)
            {
                return BadRequest(new { message = GetErrorMessage(apiEx.ResponseContent) });
            }
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [PermissionAuthorize(Feature, Actions.Delete)]
        public async Task<IActionResult> Delete(string id)
        {
            try
            {
                await _apiService.DeleteAsync($"{Api}/{id}");
                TempData["Success"] = "Salary structure deleted successfully.";
            }
            catch (ApiException apiEx)
            {
                TempData["Error"] = GetErrorMessage(apiEx.ResponseContent);
            }

            return RedirectToAction(nameof(Index));
        }

        // ---------------------------------------------------------------- Assignment history
        [HttpGet]
        [PermissionAuthorize(Feature, Actions.View)]
        public async Task<IActionResult> Assignments(string? templateId, string? search)
        {
            var qs = $"{Api}/assignments?templateId={Uri.EscapeDataString(templateId ?? "")}&search={Uri.EscapeDataString(search ?? "")}";
            var data = await _apiService.GetAsync<List<SalaryTemplateAssignmentDto>>(qs) ?? new();

            ViewBag.TemplateId = templateId;
            ViewBag.Search = search;
            ViewBag.TemplateName = string.IsNullOrEmpty(templateId)
                ? null
                : (await _apiService.GetAsync<SalaryTemplateDto>($"{Api}/{templateId}"))?.Name;

            return View(data);
        }

        #region Assign (bulk apply to employees)

        // GET: Assign?templateId=... - templateId is optional so the same
        // page can be opened either from a template's row action (pre-
        // selects that template) or from the Employee list bulk toolbar
        // (pre-selects the chosen employees instead, template picked here).
        [HttpGet]
        [PermissionAuthorize(Feature, Actions.Assign)]
        public async Task<IActionResult> Assign(string? templateId, string? employeeIds)
        {
            var templates = await _apiService.GetAsync<List<SalaryTemplateListDto>>(Api) ?? new();
            var activeTemplates = templates.Where(t => string.Equals(t.Status, "Active", StringComparison.OrdinalIgnoreCase)).ToList();

            ViewBag.TemplateList = new SelectList(activeTemplates, "Id", "Name", templateId);
            ViewBag.Templates = activeTemplates;

            var employees = await _apiService.GetAsync<List<EmployeeListDto>>("Employee/employee-list") ?? new();
            ViewBag.Employees = employees;

            var dto = new SalaryTemplateAssignDto
            {
                SalaryTemplateId = templateId ?? string.Empty,
                EffectiveFrom = DateTime.Today
            };

            if (!string.IsNullOrWhiteSpace(employeeIds))
            {
                dto.EmployeeIds = employeeIds
                    .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                    .ToList();
            }

            return View(dto);
        }

        // Component lines of one structure for the Assign screen's
        // "employee-specific amounts" panel.
        [HttpGet]
        [PermissionAuthorize(Feature, Actions.Assign)]
        public async Task<IActionResult> Components(string id)
        {
            var t = await _apiService.GetAsync<SalaryTemplateDto>($"{Api}/{id}");
            if (t == null) return NotFound();

            return Json(new
            {
                allowOverride = t.AllowEmployeeOverride,
                effectiveTo = t.EffectiveTo?.ToString("yyyy-MM-dd"),
                lines = t.Details.Select(d => new
                {
                    componentId = d.SalaryComponentId,
                    name = d.SalaryComponentName,
                    type = d.ComponentType,
                    amount = d.Amount
                })
            });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [PermissionAuthorize(Feature, Actions.Assign)]
        public async Task<IActionResult> Assign(SalaryTemplateAssignDto dto)
        {
            dto.TenantId = _tenantId;
            dto.CreatedBy = _userId;

            // Only send overrides that differ from "blank".
            dto.Overrides = (dto.Overrides ?? new())
                .Where(o => !string.IsNullOrWhiteSpace(o.SalaryComponentId))
                .ToList();

            SalaryTemplateAssignResultDto? result;
            try
            {
                result = await _apiService.PostAsync<SalaryTemplateAssignResultDto>($"{Api}/assign", dto);
            }
            catch (ApiException apiEx)
            {
                TempData["Error"] = GetErrorMessage(apiEx.ResponseContent);
                return RedirectToAction(nameof(Assign), new { templateId = dto.SalaryTemplateId });
            }

            if (result == null)
            {
                TempData["Error"] = "Could not apply the salary structure. Please try again.";
                return RedirectToAction(nameof(Assign), new { templateId = dto.SalaryTemplateId });
            }

            if (result.AppliedCount > 0 && result.SkippedCount == 0)
            {
                TempData["Success"] = $"Salary structure applied to {result.AppliedCount} employee(s) successfully.";
            }
            else if (result.AppliedCount > 0 && result.SkippedCount > 0)
            {
                TempData["Info"] = $"Applied to {result.AppliedCount} of {result.TotalSelected} employee(s). {result.SkippedCount} skipped - see below.";
            }
            else
            {
                var firstMessage = result.Results.FirstOrDefault()?.Message ?? "Nothing was applied.";
                TempData["Error"] = firstMessage;
            }

            TempData["AssignResult"] = Newtonsoft.Json.JsonConvert.SerializeObject(result);
            return RedirectToAction(nameof(Index));
        }

        #endregion

        #region Load Dropdowns

        private async Task LoadDropdowns()
        {
            // The full component list (not just Value/Text) is needed here
            // - the Create/Edit grid shows Component Type per row and
            // computes Gross Salary from Earning lines only, client-side.
            var components = await _apiService.GetAsync<List<SalaryComponentListDto>>("salary-component") ?? new();
            ViewBag.ComponentList = components.OrderBy(c => c.Name).ToList();

            ViewBag.Departments = await _apiService.GetAsync<List<DropdownDto>>("dropdown/department") ?? new();

            // Approved CTC policies (they carry the PF / ESI / PT configuration). Optional.
            try
            {
                ViewBag.Policies = await _apiService.GetAsync<List<SalaryTemplatePolicyOptionDto>>("ctc-salary/approved-policies") ?? new();
            }
            catch (ApiException)
            {
                ViewBag.Policies = new List<SalaryTemplatePolicyOptionDto>();
            }
        }

        #endregion

        private static string GetErrorMessage(string? json)
        {
            if (string.IsNullOrWhiteSpace(json)) return "Something went wrong.";

            try
            {
                var obj = Newtonsoft.Json.Linq.JObject.Parse(json);

                var msg = obj["Message"] ?? obj["message"];
                if (msg != null) return msg.ToString();

                if ((obj["Errors"] ?? obj["errors"]) is Newtonsoft.Json.Linq.JArray errors && errors.Count > 0)
                    return errors[0]?.ToString() ?? "Something went wrong.";
            }
            catch { }

            return "Something went wrong.";
        }
    }

    #endregion
}
