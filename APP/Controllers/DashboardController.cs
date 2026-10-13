using APP.Attributes;
using APP.Helpers;
using APP.Models;
using APP.Services.Interfaces;
using Domain.Helper;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace APP.Controllers
{
    [JwtAuthorize]
    public class DashboardController : Controller
    {
        private readonly IApiService _apiService;
        private readonly IPermissionContext _permissions;

        // Widget name -> API route. A whitelist: the browser can never make
        // this controller call an arbitrary API path.
        private static readonly Dictionary<string, string> Widgets = new(StringComparer.OrdinalIgnoreCase)
        {
            ["kpis"] = "dashboard-insights/kpis",
            ["employee-trend"] = "dashboard-insights/employee-trend",
            ["departments"] = "dashboard-insights/departments",
            ["attendance"] = "dashboard-insights/attendance",
            ["activities"] = "dashboard-insights/activities",
            ["pending-approvals"] = "dashboard-insights/pending-approvals",
            ["leave-today"] = "dashboard-insights/leave-today",
            ["birthdays"] = "dashboard-insights/birthdays",
            ["announcements"] = "dashboard-insights/announcements"
        };

        private static readonly string[] DashboardFeatures =
        {
            AppFeatureConstants.EMPLOYEE, AppFeatureConstants.ATTENDANCE, AppFeatureConstants.LEAVE_APPLICATION,
            AppFeatureConstants.LEAVE_APPROVAL, AppFeatureConstants.ON_DUTY_REQUEST, AppFeatureConstants.SHORT_LEAVE_REQUEST,
            AppFeatureConstants.ATTENDANCE_REGULARIZATION, AppFeatureConstants.EMPLOYEE_DOCUMENT, AppFeatureConstants.ANNOUNCEMENT
        };

        private readonly ILogger<DashboardController> _logger;

        public DashboardController(IApiService apiService, IPermissionContext permissions, ILogger<DashboardController> logger)
        {
            _apiService = apiService;
            _permissions = permissions;
            _logger = logger;
        }

        public async Task<IActionResult> Index()
        {
            // Access is decided by the Feature+Action engine, not by role
            // name: anyone holding View on at least one dashboard feature gets
            // the HRMS dashboard. Only a user with none of them AND a linked
            // employee record falls back to the self-service dashboard; a
            // user with neither still gets the page, which explains the state.
            var canAny = false;
            foreach (var f in DashboardFeatures)
                if (await _permissions.CanViewAsync(f)) { canAny = true; break; }

            if (!canAny && !SessionHelper.IsAdminRole() && !string.IsNullOrEmpty(SessionHelper.GetActiveEmployeeId))
                return RedirectToAction("Index", "EmployeeDashboard");

            var hour = DateTime.Now.Hour;
            var model = new DashboardPageModel
            {
                Greeting = hour < 12 ? "Good Morning" : hour < 17 ? "Good Afternoon" : "Good Evening",
                FullName = SessionHelper.GetActiveFullName ?? "",
                CompanyName = SessionHelper.GetActiveCompanyName ?? "",
                Tiles = await BuildQuickAccessAsync()
            };
            return View(model);
        }

        // Why each dashboard feature is (not) available to the signed-in user.
        [HttpGet]
        public async Task<IActionResult> Access()
        {
            try
            {
                var data = await _apiService.GetAsync<JToken>("dashboard-insights/access");
                return Content(data?.ToString(Formatting.None) ?? "null", "application/json");
            }
            catch (Exception ex) { return Failure(ex, "access"); }
        }

        // JSON proxy for one widget. Authorization is enforced by the API
        // (Feature+Action engine). The status code tells the page WHY a
        // widget is empty: 200 = data (possibly empty), 403 = access denied,
        // 401 = session expired, 503 = API unreachable, 500 = server error.
        [HttpGet]
        public async Task<IActionResult> Widget(string name, int? year, DateTime? from, DateTime? to, int? page, int? pageSize, int? days)
        {
            if (string.IsNullOrWhiteSpace(name) || !Widgets.TryGetValue(name, out var route))
                return NotFound();

            var q = new List<string>();
            if (year.HasValue) q.Add("year=" + year.Value);
            if (from.HasValue) q.Add("from=" + Uri.EscapeDataString(from.Value.ToString("yyyy-MM-dd")));
            if (to.HasValue) q.Add("to=" + Uri.EscapeDataString(to.Value.ToString("yyyy-MM-dd")));
            if (page.HasValue) q.Add("page=" + page.Value);
            if (pageSize.HasValue) q.Add("pageSize=" + pageSize.Value);
            if (days.HasValue) q.Add("days=" + days.Value);
            var url = q.Count > 0 ? route + "?" + string.Join("&", q) : route;

            try
            {
                var data = await _apiService.GetAsync<JToken>(url);
                return Content(data?.ToString(Formatting.None) ?? "null", "application/json");
            }
            catch (Exception ex) { return Failure(ex, name); }
        }

        private IActionResult Failure(Exception ex, string widget)
        {
            var trace = HttpContext.TraceIdentifier;
            int status; string code; string message;
            switch (ex)
            {
                case UnauthorizedAccessException ua when ua.Message.StartsWith("Access Denied", StringComparison.OrdinalIgnoreCase):
                    status = 403; code = "ACCESS_DENIED"; message = "You do not have access to this widget."; break;
                case UnauthorizedAccessException:
                    status = 401; code = "SESSION_EXPIRED"; message = "Your session has expired. Please sign in again."; break;
                case ApiException ae when ae.StatusCode == 403:
                    status = 403; code = "ACCESS_DENIED"; message = "You do not have access to this widget."; break;
                case ApiException ae when ae.StatusCode == 401:
                    status = 401; code = "SESSION_EXPIRED"; message = "Your session has expired. Please sign in again."; break;
                case HttpRequestException:
                case TaskCanceledException:
                    status = 503; code = "API_UNAVAILABLE"; message = "The service is temporarily unavailable. Please try again."; break;
                default:
                    status = 500; code = "SERVER_ERROR"; message = "This widget could not be loaded."; break;
            }
            if (status >= 500)
                _logger.LogError(ex, "Dashboard widget {Widget} failed. TraceId={TraceId}", widget, trace);
            else
                _logger.LogInformation("Dashboard widget {Widget} returned {Status} ({Code}). TraceId={TraceId}", widget, status, code, trace);
            return new JsonResult(new { message, errorCode = code, traceId = trace }) { StatusCode = status };
        }

        // Quick Access: route catalog only. Visibility comes from the
        // central permission context (View on the target feature) - the
        // view itself contains no permission logic.
        private async Task<List<QuickAccessTile>> BuildQuickAccessAsync()
        {
            var catalog = new (string Label, string Icon, string Accent, string Feature, string Controller, string Action)[]
            {
                ("Employee List",       "bi-people-fill",            "blue",   AppFeatureConstants.EMPLOYEE,             AppFeatureConstants.EMPLOYEE_CONTROLLER,             AppFeatureConstants.EMPLOYEE_ACTION),
                ("Attendance Register", "bi-fingerprint",            "green",  AppFeatureConstants.ATTENDANCE,           AppFeatureConstants.ATTENDANCE_CONTROLLER,           AppFeatureConstants.ATTENDANCE_ACTION),
                ("Leave Approvals",     "bi-calendar2-check",        "orange", AppFeatureConstants.LEAVE_APPROVAL,       AppFeatureConstants.LEAVE_APPROVAL_CONTROLLER,       AppFeatureConstants.LEAVE_APPROVAL_ACTION),
                ("Salary Processing",   "bi-currency-rupee",         "purple", AppFeatureConstants.PAYROLL_PROCESS,      AppFeatureConstants.PAYROLL_PROCESS_CONTROLLER,      AppFeatureConstants.PAYROLL_PROCESS_ACTION),
                ("Payslip",             "bi-receipt",                "pink",   AppFeatureConstants.PAYSLIP,              AppFeatureConstants.PAYSLIP_CONTROLLER,              AppFeatureConstants.PAYSLIP_ACTION),
                ("Recruitment",         "bi-person-plus-fill",       "teal",   AppFeatureConstants.JOB_OPENING,          AppFeatureConstants.JOB_OPENING_CONTROLLER,          AppFeatureConstants.JOB_OPENING_ACTION),
                ("Attendance Reports",  "bi-bar-chart-line-fill",    "blue",   AppFeatureConstants.ATTENDANCE_SUMMARY,   AppFeatureConstants.ATTENDANCE_SUMMARY_CONTROLLER,   AppFeatureConstants.ATTENDANCE_SUMMARY_ACTION),
                ("Company Settings",    "bi-gear-fill",              "slate",  AppFeatureConstants.COMPANY,              AppFeatureConstants.COMPANY_CONTROLLER,              AppFeatureConstants.COMPANY_ACTION),
            };

            var tiles = new List<QuickAccessTile>();
            foreach (var c in catalog)
            {
                if (!await _permissions.CanViewAsync(c.Feature)) continue;
                tiles.Add(new QuickAccessTile
                {
                    Label = c.Label, Icon = c.Icon, Accent = c.Accent,
                    Url = Url.Action(c.Action, c.Controller) ?? "#"
                });
            }
            return tiles;
        }
    }
}
