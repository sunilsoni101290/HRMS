using APP.Attributes;
using APP.Helpers;
using APP.Models.DTOs;
using APP.Services.Interfaces;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace APP.Controllers
{
    // HR/Payroll surface over the Income Tax / TDS calculation engine -
    // see API/Controllers/TaxComputationController.cs
    // (api/taxcomputation). Named exactly "TaxComputation" to match
    // AppFeatureConstants.TAX_COMPUTATION_CONTROLLER.
    public class ComputeAllResultVm { public int Computed { get; set; } public int Failed { get; set; } public string? FirstError { get; set; } }

    [JwtAuthorize]
    public class TaxComputationController : Controller
    {
        private readonly IApiService _apiService;
        private string _tenantId;
        private string _userId;
        public TaxComputationController(IApiService apiService)
        {
            _apiService = apiService;
            _tenantId = SessionHelper.GetActiveTenantId;
            _userId = SessionHelper.GetActiveUserId;
        }

        [HttpGet]
        public async Task<IActionResult> Index(string? financialYearId, string? departmentId, string? search)
        {
            if (string.IsNullOrEmpty(financialYearId))
            {
                var current = await _apiService.GetAsync<FinancialYearDto>("financialyear/current");
                financialYearId = current?.Id;
            }

            ViewBag.FinancialYearId = financialYearId;
            ViewBag.DepartmentId = departmentId;
            ViewBag.Search = search;

            await BindFinancialYearDropdown(financialYearId);
            await BindDepartmentDropdown(departmentId);

            if (string.IsNullOrEmpty(financialYearId))
                return View(new List<EmployeeTaxComputationDto>());

            var url =
                $"taxcomputation/all?financialYearId={Uri.EscapeDataString(financialYearId)}" +
                $"&departmentId={Uri.EscapeDataString(departmentId ?? string.Empty)}" +
                $"&tenantId={Uri.EscapeDataString(_tenantId ?? string.Empty)}" +
                $"&actingUserId={Uri.EscapeDataString(_userId ?? string.Empty)}" +
                $"&search={Uri.EscapeDataString(search ?? string.Empty)}";

            try
            {
                var data = await _apiService.GetAsync<List<EmployeeTaxComputationDto>>(url);
                return View(data ?? new List<EmployeeTaxComputationDto>());
            }
            catch (UnauthorizedAccessException ex) when (ex.Message.StartsWith("Access Denied"))
            {
                TempData["GlobalError"] = "You are not authorized to view Tax Computations.";
                return RedirectToAction("Index", "Dashboard");
            }
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Compute(string employeeId, string financialYearId)
        {
            try
            {
                var result = await _apiService.PostAsync<EmployeeTaxComputationDto>(
                $"taxcomputation/compute?" +
                $"employeeId={Uri.EscapeDataString(employeeId)}" +
                $"&financialYearId={Uri.EscapeDataString(financialYearId)}" +
                $"&tenantId={Uri.EscapeDataString(_tenantId)}" +
                $"&actingUserId={Uri.EscapeDataString(_userId)}",
                new { });

                TempData[result != null ? "Success" : "GlobalError"] = result != null
                    ? "Tax computed successfully."
                    : "Unable to compute Tax for this employee.";
            }
            catch (ApiException ex)
            {
                TempData["GlobalError"] = GetErrorMessage(ex.ResponseContent);
            }
            catch (Exception ex) when (ex is not UnauthorizedAccessException)
            {
                // ApiService raises a plain Exception carrying the API's message for 400s (e.g. "no Salary Structure ...").
                TempData["GlobalError"] = ex.Message;
            }

            return RedirectToAction(nameof(Index), new { financialYearId });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ComputeAll(string financialYearId, string? departmentId)
        {
            try
            {
                var r = await _apiService.PostAsync<ComputeAllResultVm>(
                    $"taxcomputation/compute-all?financialYearId={Uri.EscapeDataString(financialYearId ?? string.Empty)}" +
                    $"&departmentId={Uri.EscapeDataString(departmentId ?? string.Empty)}" +
                    $"&tenantId={Uri.EscapeDataString(_tenantId ?? string.Empty)}" +
                    $"&actingUserId={Uri.EscapeDataString(_userId ?? string.Empty)}", new { });

                if (r == null) TempData["GlobalError"] = "Unable to compute Tax.";
                else if (r.Computed == 0 && r.Failed > 0) TempData["GlobalError"] = $"Tax could not be computed for {r.Failed} employee(s): {r.FirstError}";
                else TempData["Success"] = $"Tax computed for {r.Computed} employee(s)" + (r.Failed > 0 ? $"; {r.Failed} failed ({r.FirstError})." : ".");
            }
            catch (ApiException ex)
            {
                TempData["GlobalError"] = GetErrorMessage(ex.ResponseContent);
            }
            catch (Exception ex) when (ex is not UnauthorizedAccessException)
            {
                // ApiService raises a plain Exception carrying the API's message for 400s (e.g. "no Salary Structure ...").
                TempData["GlobalError"] = ex.Message;
            }

            return RedirectToAction(nameof(Index), new { financialYearId, departmentId });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Delete(string employeeId, string financialYearId, string? departmentId)
        {
            try
            {
                await _apiService.DeleteAsync(
                    $"taxcomputation?employeeId={Uri.EscapeDataString(employeeId ?? string.Empty)}" +
                    $"&financialYearId={Uri.EscapeDataString(financialYearId ?? string.Empty)}" +
                    $"&tenantId={Uri.EscapeDataString(_tenantId ?? string.Empty)}" +
                    $"&actingUserId={Uri.EscapeDataString(_userId ?? string.Empty)}");
                TempData["Success"] = "Tax computation deleted.";
            }
            catch (ApiException ex) { TempData["GlobalError"] = GetErrorMessage(ex.ResponseContent); }
            catch (Exception ex) when (ex is not UnauthorizedAccessException) { TempData["GlobalError"] = ex.Message; }
            return RedirectToAction(nameof(Index), new { financialYearId, departmentId });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> DeleteAll(string financialYearId, string? departmentId)
        {
            try
            {
                await _apiService.DeleteAsync(
                    $"taxcomputation/all?financialYearId={Uri.EscapeDataString(financialYearId ?? string.Empty)}" +
                    $"&departmentId={Uri.EscapeDataString(departmentId ?? string.Empty)}" +
                    $"&tenantId={Uri.EscapeDataString(_tenantId ?? string.Empty)}" +
                    $"&actingUserId={Uri.EscapeDataString(_userId ?? string.Empty)}");
                TempData["Success"] = "Tax computations deleted for the selected year" + (string.IsNullOrWhiteSpace(departmentId) ? "." : " and department.");
            }
            catch (ApiException ex) { TempData["GlobalError"] = GetErrorMessage(ex.ResponseContent); }
            catch (Exception ex) when (ex is not UnauthorizedAccessException) { TempData["GlobalError"] = ex.Message; }
            return RedirectToAction(nameof(Index), new { financialYearId, departmentId });
        }

        private async Task BindFinancialYearDropdown(string? selectedId)
        {
            var years = await _apiService.GetAsync<List<FinancialYearDto>>("financialyear")
                ?? new List<FinancialYearDto>();

            var options = years
                .OrderByDescending(x => x.StartDate)
                .Select(x => new { Value = x.Id, Text = x.Name })
                .ToList();

            ViewBag.FinancialYearList = new SelectList(options, "Value", "Text", selectedId);
        }

        private async Task BindDepartmentDropdown(string? selectedDepartmentId)
        {
            var departments = await _apiService.GetAsync<List<DropdownDto>>("dropdown/department")
                ?? new List<DropdownDto>();

            ViewBag.DepartmentList = new SelectList(departments, "Value", "Text", selectedDepartmentId);
        }

        private string GetErrorMessage(string raw)
        {
            try
            {
                var jsonStart = raw.IndexOf('{');
                var json = jsonStart >= 0 ? raw.Substring(jsonStart) : raw;

                var obj = Newtonsoft.Json.Linq.JObject.Parse(json);

                return obj["Message"] != null
                    ? obj["Message"]!.ToString()
                    : "Unable to process this Tax Computation request.";
            }
            catch
            {
                return string.IsNullOrWhiteSpace(raw) ? "Unable to process this Tax Computation request." : raw;
            }
        }
    }
}
