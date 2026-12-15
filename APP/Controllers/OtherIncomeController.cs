using APP.Attributes;
using Microsoft.AspNetCore.Mvc;

namespace APP.Controllers
{
    // No separate screen exists for "OtherIncome". Old menu rows / bookmarks pointing at /OtherIncome/Index land on TaxDeclaration instead of a 404.
    [JwtAuthorize]
    public class OtherIncomeController : Controller
    {
        [HttpGet]
        public IActionResult Index() => RedirectToAction("Index", "TaxDeclaration");
    }
}
