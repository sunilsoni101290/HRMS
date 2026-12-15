using APP.Attributes;
using Microsoft.AspNetCore.Mvc;

namespace APP.Controllers
{
    // No separate screen exists for "TaxRegime". Old menu rows / bookmarks pointing at /TaxRegime/Index land on TaxDeclaration instead of a 404.
    [JwtAuthorize]
    public class TaxRegimeController : Controller
    {
        [HttpGet]
        public IActionResult Index() => RedirectToAction("Index", "TaxDeclaration");
    }
}
