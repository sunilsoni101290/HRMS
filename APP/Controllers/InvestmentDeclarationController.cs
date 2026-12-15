using APP.Attributes;
using Microsoft.AspNetCore.Mvc;

namespace APP.Controllers
{
    // No separate screen exists for "InvestmentDeclaration". Old menu rows / bookmarks pointing at /InvestmentDeclaration/Index land on TaxDeclaration instead of a 404.
    [JwtAuthorize]
    public class InvestmentDeclarationController : Controller
    {
        [HttpGet]
        public IActionResult Index() => RedirectToAction("Index", "TaxDeclaration");
    }
}
