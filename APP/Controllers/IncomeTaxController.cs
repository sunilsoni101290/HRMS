using APP.Attributes;
using Microsoft.AspNetCore.Mvc;

namespace APP.Controllers
{
    // "Income Tax" has no screen of its own: the income-tax / TDS calculation lives in Tax Computation.
    // This controller keeps the old /IncomeTax/Index address (bookmarks, old menu rows) working by sending it there.
    [JwtAuthorize]
    public class IncomeTaxController : Controller
    {
        [HttpGet]
        public IActionResult Index(string? financialYearId, string? departmentId, string? search) =>
            RedirectToAction("Index", "TaxComputation", new { financialYearId, departmentId, search });
    }
}
