using APP.Attributes;
using Microsoft.AspNetCore.Mvc;

namespace APP.Controllers
{
    // No separate screen exists for "HouseProperty". Old menu rows / bookmarks pointing at /HouseProperty/Index land on TaxDeclaration instead of a 404.
    [JwtAuthorize]
    public class HousePropertyController : Controller
    {
        [HttpGet]
        public IActionResult Index() => RedirectToAction("Index", "TaxDeclaration");
    }
}
