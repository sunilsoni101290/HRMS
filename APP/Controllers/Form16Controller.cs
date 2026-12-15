using APP.Attributes;
using Microsoft.AspNetCore.Mvc;

namespace APP.Controllers
{
    // No separate screen exists for "Form16". Old menu rows / bookmarks pointing at /Form16/Index land on TaxComputation instead of a 404.
    [JwtAuthorize]
    public class Form16Controller : Controller
    {
        [HttpGet]
        public IActionResult Index() => RedirectToAction("Index", "TaxComputation");
    }
}
