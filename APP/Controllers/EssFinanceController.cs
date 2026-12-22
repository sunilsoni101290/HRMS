using APP.Attributes;
using APP.Services.Interfaces;
using Application.DTOs.Ess;
using Microsoft.AspNetCore.Mvc;

namespace APP.Controllers
{
    /// <summary>ESS Payroll &amp; Finance (read-only hub). Employee scoping is enforced by api/ess/finance (JWT user); nothing here accepts an employee id.</summary>
    [JwtAuthorize]
    public class EssFinanceController : Controller
    {
        private readonly IApiService _api;
        public EssFinanceController(IApiService api) { _api = api; }

        private async Task<IActionResult> Load<T>(string url) where T : new()
        {
            try { return View(await _api.GetAsync<T>(url) ?? new T()); }
            catch (Exception ex) { TempData["Error"] = ex.Message; return View(new T()); }
        }

        [HttpGet] public Task<IActionResult> Index() => Load<EssFinanceOverviewDto>("ess/finance/overview");
        [HttpGet] public Task<IActionResult> Payslips(int? year) => Load<EssPayslipsDto>($"ess/finance/payslips?year={year}");
        [HttpGet] public Task<IActionResult> Salary() => Load<EssSalaryDto>("ess/finance/salary");
        [HttpGet] public Task<IActionResult> Tax() => Load<EssTaxDto>("ess/finance/tax");
        [HttpGet] public Task<IActionResult> Loans() => Load<EssLoansDto>("ess/finance/loans");
    }
}
