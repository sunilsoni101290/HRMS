using APP.Helpers;
using APP.Models.DTOs;
using APP.Services.Interfaces;
using Application.DTOs.Overtime;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace APP.Controllers
{
    // Shared plumbing for the Overtime (OT) MVC controllers. All business
    // rules live in the API (OvertimeCalculationService et al.); these
    // controllers only call it and render. Tenant/user/employee identity is
    // always taken from the session, never from posted values.
    public abstract class OvertimeControllerBase : Controller
    {
        protected readonly IApiService _apiService;
        protected readonly string _tenantId;
        protected readonly string _userId;
        protected readonly string _companyId;
        protected readonly string? _employeeId;
        protected readonly bool _isAdmin;

        protected OvertimeControllerBase(IApiService apiService)
        {
            _apiService = apiService;
            _tenantId = SessionHelper.GetActiveTenantId;
            _userId = SessionHelper.GetActiveUserId;
            _companyId = SessionHelper.GetActiveCompanyId;
            _employeeId = SessionHelper.GetActiveEmployeeId;
            _isAdmin = SessionHelper.IsAdminRole();
        }

        protected async Task<SelectList> DepartmentsAsync(string? selected = null)
        {
            var list = await _apiService.GetAsync<List<DropdownDto>>("dropdown/department") ?? new List<DropdownDto>();
            return new SelectList(list, "Value", "Text", selected);
        }

        protected async Task<OvertimePolicyDto> PolicyAsync()
        {
            try
            {
                return await _apiService.GetAsync<OvertimePolicyDto>(
                    $"overtimepolicy?companyId={Uri.EscapeDataString(_companyId ?? string.Empty)}") ?? new OvertimePolicyDto();
            }
            catch { return new OvertimePolicyDto { IsDefaultFallback = true }; }
        }

        protected IActionResult RedirectBack(string fallbackAction)
        {
            var referer = Request.Headers["Referer"].ToString();
            if (!string.IsNullOrEmpty(referer) && Url.IsLocalUrl(referer)) return Redirect(referer);
            return RedirectToAction(fallbackAction);
        }

        protected void SetResult(bool ok, string success, string failure)
            => TempData[ok ? "Success" : "GlobalError"] = ok ? success : failure;

        // API errors come back as JSON {"Message": "..."} (sometimes prefixed
        // with "Bad Request (400): ") - same handling as the other request modules.
        protected static string GetErrorMessage(string? raw)
        {
            if (string.IsNullOrWhiteSpace(raw)) return "Unable to process this OT request.";
            try
            {
                var i = raw.IndexOf('{');
                var obj = Newtonsoft.Json.Linq.JObject.Parse(i >= 0 ? raw.Substring(i) : raw);
                if (obj["Message"] != null) return obj["Message"]!.ToString();
                if (obj["errors"] is Newtonsoft.Json.Linq.JObject errs)
                    foreach (var p in errs.Properties())
                        if (p.Value is Newtonsoft.Json.Linq.JArray a && a.Count > 0) return a[0]?.ToString() ?? raw;
                return "Unable to process this OT request.";
            }
            catch { return raw; }
        }
    }
}
