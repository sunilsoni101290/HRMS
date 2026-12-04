using APP.Attributes;
using Microsoft.AspNetCore.Mvc;

namespace APP.Controllers
{
    /// <summary>
    /// Legacy entry point. The old eSSL settings screen (database
    /// server/user/password form, Test Connection, Historical Import, DeviceLogs
    /// era sync logs) has been retired. Existing menu items and bookmarks that
    /// still point here are sent to the single eSSL Sync page.
    /// </summary>
    [JwtAuthorize]
    public class EsslAttendanceController : Controller
    {
        [HttpGet]
        public IActionResult Index() => RedirectToActionPermanent("Index", "EsslSync");
    }
}
