using APP.Attributes;
using Microsoft.AspNetCore.Mvc;

namespace APP.Controllers
{
    // No separate screen exists for "TDSProjection". Old menu rows / bookmarks pointing at /TDSProjection/Index land on TaxComputation instead of a 404.
    [JwtAuthorize]
    public class TDSProjectionController : Controller
    {
        [HttpGet]
        public IActionResult Index() => RedirectToAction("Index", "TaxComputation");
    }
}
