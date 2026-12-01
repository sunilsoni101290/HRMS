using APP.Attributes;
using APP.Services.Interfaces;
using Application.DTOs.Overtime;
using Microsoft.AspNetCore.Mvc;

namespace APP.Controllers
{
    // HR/Admin-only OT policy configuration (weekly standard hours, week
    // start, approval/weekly-off/holiday rules, pay multipliers).
    [JwtAuthorize]
    public class OvertimePolicyController : OvertimeControllerBase
    {
        public OvertimePolicyController(IApiService apiService) : base(apiService) { }

        [HttpGet]
        public async Task<IActionResult> Index() => View(await PolicyAsync());

        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> Index(OvertimePolicyDto model)
        {
            try
            {
                model.CompanyId = string.IsNullOrWhiteSpace(model.CompanyId) ? null : model.CompanyId;
                var saved = await _apiService.PutAsync<OvertimePolicyDto>("overtimepolicy", model);
                TempData[saved != null ? "Success" : "GlobalError"] = saved != null ? "OT policy saved." : "Unable to save the OT policy.";
                return RedirectToAction(nameof(Index));
            }
            catch (Exception ex)
            {
                ModelState.AddModelError(string.Empty, GetErrorMessage(ex.Message));
                return View(model);
            }
        }
    }
}
