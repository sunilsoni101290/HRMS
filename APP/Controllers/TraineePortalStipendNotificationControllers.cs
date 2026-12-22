using APP.Attributes;
using APP.Helpers;
using APP.Services.Interfaces;
using Application.DTOs.Training;
using Microsoft.AspNetCore.Mvc;

namespace APP.Controllers
{
    /// <summary>Trainee Self Service Portal - own stipend and payslips (read-only).</summary>
    [JwtAuthorize]
    [Route("TraineePortal/Stipend")]
    public class TraineePortalStipendController : Controller
    {
        private readonly IApiService _api;
        public TraineePortalStipendController(IApiService api) { _api = api; }

        [HttpGet]
        public async Task<IActionResult> Index()
        {
            if (!SessionHelper.IsTraineeRole()) return RedirectToAction("Index", SessionHelper.IsAdminRole() ? "Dashboard" : "EmployeeDashboard");
            try { return View(await _api.GetAsync<TraineeStipendPage>("trainee-portal/stipend") ?? new()); }
            catch (ApiException ex) when (ex.StatusCode == 403) { return RedirectToAction("Dashboard", "TraineePortal"); }
            catch (Exception ex) when (ex is not ApiException { StatusCode: 401 }) { TempData["Error"] = TraineePortalProfileController.ApiMessage(ex); return View(new TraineeStipendPage()); }
        }

        [HttpGet("Payslip/{id}")]
        public async Task<IActionResult> Payslip(string id)
        {
            if (!SessionHelper.IsTraineeRole()) return RedirectToAction("Index", "Dashboard");
            try { return View(await _api.GetAsync<TraineeStipendPayslip>($"trainee-portal/stipend/payslip/{Uri.EscapeDataString(id ?? "")}") ?? new TraineeStipendPayslip()); }
            catch (Exception ex) when (ex is not ApiException { StatusCode: 401 }) { TempData["Error"] = TraineePortalProfileController.ApiMessage(ex); return RedirectToAction(nameof(Index)); }
        }
    }

    /// <summary>Trainee Self Service Portal - notifications and the unread badge.</summary>
    [JwtAuthorize]
    [Route("TraineePortal/Notifications")]
    public class TraineePortalNotificationsController : Controller
    {
        private readonly IApiService _api;
        public TraineePortalNotificationsController(IApiService api) { _api = api; }

        [HttpGet]
        public async Task<IActionResult> Index(bool unreadOnly = false)
        {
            if (!SessionHelper.IsTraineeRole()) return RedirectToAction("Index", SessionHelper.IsAdminRole() ? "Dashboard" : "EmployeeDashboard");
            ViewBag.UnreadOnly = unreadOnly;
            try { return View(await _api.GetAsync<TraineeNotificationsPage>($"trainee-portal/notifications?unreadOnly={(unreadOnly ? "true" : "false")}") ?? new()); }
            catch (ApiException ex) when (ex.StatusCode == 403) { return RedirectToAction("Dashboard", "TraineePortal"); }
            catch (Exception ex) when (ex is not ApiException { StatusCode: 401 }) { TempData["Error"] = TraineePortalProfileController.ApiMessage(ex); return View(new TraineeNotificationsPage()); }
        }

        /// <summary>Marks one notification read, then opens the page it points to (only a local path is ever followed).</summary>
        [HttpGet("Open/{id}")]
        public async Task<IActionResult> Open(string id, string? to)
        {
            if (!SessionHelper.IsTraineeRole()) return RedirectToAction("Index", "Dashboard");
            try { await _api.PostAsync<Newtonsoft.Json.Linq.JObject>($"trainee-portal/notifications/{Uri.EscapeDataString(id ?? "")}/read", new { }); } catch (Exception ex) when (ex is not ApiException { StatusCode: 401 }) { }
            return !string.IsNullOrEmpty(to) && Url.IsLocalUrl(to) ? LocalRedirect(to) : RedirectToAction(nameof(Index));
        }

        [HttpPost("ReadAll"), ValidateAntiForgeryToken]
        public async Task<IActionResult> ReadAll()
        {
            if (!SessionHelper.IsTraineeRole()) return RedirectToAction("Index", "Dashboard");
            try { await _api.PostAsync<Newtonsoft.Json.Linq.JObject>("trainee-portal/notifications/read-all", new { }); }
            catch (Exception ex) when (ex is not ApiException { StatusCode: 401 }) { TempData["Error"] = TraineePortalProfileController.ApiMessage(ex); }
            return RedirectToAction(nameof(Index));
        }

        /// <summary>Latest few notifications for the dashboard panel.</summary>
        [HttpGet("Latest")]
        public async Task<IActionResult> Latest(int take = 4)
        {
            if (!SessionHelper.IsTraineeRole()) return Json(new { items = new object[0] });
            try
            {
                var page = await _api.GetAsync<TraineeNotificationsPage>("trainee-portal/notifications?unreadOnly=false") ?? new();
                var items = page.Items.OrderByDescending(x => x.EventOn).Take(Math.Clamp(take, 1, 20)).Select(x => new
                {
                    id = x.Id, title = x.Title, message = x.Message, isRead = x.IsRead, category = x.Category,
                    when = x.EventOn.ToString("dd MMM yyyy, hh:mm tt"),
                    url = Url.Action("Open", "TraineePortalNotifications", new { id = x.Id, to = x.LinkUrl })
                });
                return Json(new { items });
            }
            catch { return Json(new { items = new object[0] }); }
        }

        [HttpGet("Count")]
        public async Task<IActionResult> Count()
        {
            if (!SessionHelper.IsTraineeRole()) return Json(new { unread = 0 });
            try { var r = await _api.GetAsync<Newtonsoft.Json.Linq.JObject>("trainee-portal/notifications/count"); return Json(new { unread = (int?)r?["unread"] ?? (int?)r?["Unread"] ?? 0 }); }
            catch { return Json(new { unread = 0 }); }
        }
    }
}
