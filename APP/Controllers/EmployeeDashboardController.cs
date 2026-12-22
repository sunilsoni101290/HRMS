using System.Globalization;
using APP.Attributes;
using APP.Helpers;
using APP.Models;
using APP.Services.Interfaces;
using Application.DTOs.Dashboard;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Mvc.Infrastructure;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging;
using Newtonsoft.Json.Linq;

namespace APP.Controllers
{
    #region Employee Dashboard Controller

    /// <summary>
    /// Employee Self-Service dashboard.
    /// Index renders the page shell immediately (no API call); the widgets are then loaded by the
    /// browser from <see cref="Data"/> in two independent groups:
    ///   core  = employee info, today's attendance, leave balance, payroll summary, quick actions
    ///   extra = analytics, holidays, tasks, approvals, announcements, events, celebrations, activity.
    /// Both groups are served by the same API endpoint (api/employee-dashboard/{userId}?part=...), which only
    /// runs the queries of the requested group and only ever returns the signed-in user's own data.
    /// </summary>
    [JwtAuthorize]
    public class EmployeeDashboardController : Controller
    {
        private readonly IApiService _apiService;
        private readonly IActionDescriptorCollectionProvider _actions;
        private readonly ILogger<EmployeeDashboardController> _logger;

        public EmployeeDashboardController(IApiService apiService,
                                           IActionDescriptorCollectionProvider actions,
                                           ILogger<EmployeeDashboardController> logger)
        {
            _apiService = apiService;
            _actions = actions;
            _logger = logger;
        }

        // The page shell. Rendering never waits for the API.
        public IActionResult Index() => View();

        // JSON for one widget group. part = "core" | "extra".
        [HttpGet]
        public async Task<IActionResult> Data(string part = "core")
        {
            part = string.Equals(part, "extra", StringComparison.OrdinalIgnoreCase) ? "extra" : "core";
            try
            {
                var userId = SessionHelper.GetActiveUserId;
                var d = await _apiService.GetAsync<EmployeeDashboardDto>(
                    $"employee-dashboard/{Uri.EscapeDataString(userId ?? "")}?part={part}");
                if (d == null) return Fail(503, "UNAVAILABLE", "The dashboard could not be loaded.");

                return Json(part == "core" ? BuildCore(d) : BuildExtra(d));
            }
            catch (Exception ex) { return Failure(ex, part); }
        }

        #region Sidebar badges

        // Pending counts for the Employee Self-Service sidebar (Tasks + Approvals). Each count comes from the same API
        // list the corresponding page uses, so the API's own approver/permission scoping applies. A failing source
        // counts as 0. The result is kept 45 seconds per user (counts only - no personal data) when a memory cache exists.
        [HttpGet]
        public async Task<IActionResult> NavBadges()
        {
            var userId = SessionHelper.GetActiveUserId ?? "";
            var employeeId = SessionHelper.GetActiveEmployeeId ?? "";
            var cache = HttpContext.RequestServices.GetService<IMemoryCache>();
            var key = "ess-nav-badges:" + userId;
            if (cache != null && cache.TryGetValue(key, out object? hit) && hit != null) return Json(hit);

            var e = Uri.EscapeDataString(employeeId);
            var u = Uri.EscapeDataString(userId);
            var tTasks = CountTasksAsync(employeeId);
            var tLeave = CountAsync($"LeaveApplication/pending-for-approver?employeeId={e}&userId={u}");
            var tReg = CountAsync($"AttendanceRegularization/pending-for-approver?employeeId={e}&userId={u}");
            var tWfh = CountAsync("wfhrequest/pending-for-approver");
            var tOd = CountAsync("ondutyrequest/pending-for-approver");
            var tSl = CountAsync("shortleaverequest/pending-for-approver");
            var tPay = CountAsync("paysliprequest/pending-for-manager");
            await Task.WhenAll(tTasks, tLeave, tReg, tWfh, tOd, tSl, tPay);

            var result = new
            {
                tasks = tTasks.Result,
                leave = tLeave.Result,
                reg = tReg.Result,
                wfh = tWfh.Result,
                onduty = tOd.Result,
                shortleave = tSl.Result,
                payslip = tPay.Result,
                approvals = tLeave.Result + tReg.Result + tWfh.Result + tOd.Result + tSl.Result + tPay.Result
            };
            cache?.Set(key, result, TimeSpan.FromSeconds(45));
            return Json(result);
        }

        private async Task<int> CountAsync(string url)
        {
            try { return (await _apiService.GetAsync<JToken>(url)) is JArray a ? a.Count : 0; }
            catch { return 0; }
        }

        private async Task<int> CountTasksAsync(string employeeId)
        {
            if (string.IsNullOrEmpty(employeeId)) return 0;
            try
            {
                if (await _apiService.GetAsync<JToken>("employee-task") is not JArray a) return 0;
                return a.Count(t =>
                    string.Equals((string?)(t["employeeId"] ?? t["EmployeeId"]), employeeId, StringComparison.OrdinalIgnoreCase)
                    && !string.Equals((string?)(t["status"] ?? t["Status"]), "Completed", StringComparison.OrdinalIgnoreCase));
            }
            catch { return 0; }
        }

        #endregion

        #region Payload builders

        private object BuildCore(EmployeeDashboardDto d)
        {
            var now = DateTime.Now;
            var hasEmployee = !string.IsNullOrEmpty(d.EmployeeId);
            var photo = string.IsNullOrWhiteSpace(d.PhotoUrl)
                ? Url.Content("~/global_assets/images/placeholders/placeholder.jpg")
                : Url.Content(d.PhotoUrl);

            // Financial year (April - March)
            var fyStart = now.Month >= 4 ? now.Year : now.Year - 1;
            var fy = $"FY {fyStart}-{((fyStart + 1) % 100):00}";

            var notMarked = string.IsNullOrWhiteSpace(d.AttendanceStatus) || d.AttendanceStatus == "—";

            // Leave
            var leaveItems = d.LeaveBalances
                .Select(b => new { name = b.LeaveTypeName ?? "", balance = b.Balance, used = b.Used, total = b.Balance + b.Used })
                .ToList();

            // Payroll
            object? payroll = null;
            var p = d.RecentPayslip;
            if (p != null)
            {
                payroll = new
                {
                    month = $"{p.MonthName} {p.Year}",
                    status = p.Status,
                    net = p.NetSalary,
                    gross = p.GrossSalary,
                    totalDeductions = p.TotalDeductions,
                    pf = p.PfAmount,
                    esi = p.EsiAmount,
                    pt = p.ProfessionalTax,
                    tds = p.Tds,
                    payDate = p.PayDate.ToString("yyyy-MM-dd"),
                    payslipUrl = !string.IsNullOrEmpty(p.PayrollId) ? Link("Payroll", "Payslip", new { id = p.PayrollId }) : null,
                    detailsUrl = Link("PayslipRequest", "MyPayslips")
                };
            }

            return new
            {
                profile = new
                {
                    hasEmployee,
                    employeeId = d.EmployeeId,
                    fullName = d.FullName,
                    code = d.EmployeeCode,
                    designation = d.DesignationName,
                    department = d.DepartmentName,
                    photo,
                    joiningDate = d.JoiningDate?.ToString("dd MMM yyyy"),
                    completion = d.ProfileCompletionPercent,
                    greeting = now.Hour < 12 ? "Good Morning" : now.Hour < 17 ? "Good Afternoon" : "Good Evening",
                    dateLong = now.ToString("ddd, dd MMM yyyy", CultureInfo.InvariantCulture),
                    week = ISOWeek.GetWeekOfYear(now),
                    financialYear = fy,
                    profileUrl = hasEmployee ? (Link("EssProfile", "Index") ?? Link("Employee", "Details", new { id = d.EmployeeId })) : null,
                    unreadNotifications = d.UnreadNotificationCount
                },
                attendance = new
                {
                    status = notMarked ? null : d.AttendanceStatus,
                    checkIn = d.CheckIn?.ToString("hh:mm tt", CultureInfo.InvariantCulture),
                    checkOut = d.CheckOut?.ToString("hh:mm tt", CultureInfo.InvariantCulture),
                    workingHours = d.WorkingHours > 0 ? (decimal?)d.WorkingHours : null,
                    breakHours = d.BreakHours > 0 ? (decimal?)d.BreakHours : null,
                    punchedIn = d.CheckIn.HasValue && !d.CheckOut.HasValue,
                    punchUrl = Link("Attendance", "Create"),
                    detailsUrl = Link("Attendance", "MyAttendance"),
                    regularizeUrl = Link("AttendanceRegularization", "Create"),
                    presentDays = d.PresentDaysThisMonth,
                    workingDays = d.WorkingDaysThisMonth,
                    absentDays = d.AbsentDaysThisMonth,
                    percent = d.AttendancePercent
                },
                leave = new
                {
                    available = d.TotalLeaveBalance,
                    used = d.TotalLeaveUsed,
                    total = d.TotalLeaveBalance + d.TotalLeaveUsed,
                    items = leaveItems,
                    applyUrl = Link("LeaveApplication", "Create"),
                    historyUrl = Link("LeaveApplication", "EmployeeLeaves") ?? Link("LeaveApplication", "Index")
                },
                // Header KPI strip (Employee Self Service). Every figure comes from the signed-in employee's own data.
                kpis = new
                {
                    attendancePercent = d.AttendancePercent,
                    presentDays = d.PresentDaysThisMonth,
                    workingDays = d.WorkingDaysThisMonth,
                    leaveBalance = d.TotalLeaveBalance,
                    netSalary = d.RecentPayslip?.NetSalary,
                    netSalaryMonth = d.RecentPayslip == null ? null : $"{d.RecentPayslip.MonthName} {d.RecentPayslip.Year}",
                    payslipUrl = Link("PayslipRequest", "MyPayslips"),
                    pendingRequests = d.PendingRequestCount,
                    upcomingTraining = d.UpcomingTrainingCount,
                    requestsUrl = Link("AttendanceRegularization", "MyRequests"),
                    pendingTasks = d.PendingTaskCount,
                    tasksUrl = Link("EmployeeTask", "MyTasks"),
                    attendanceUrl = Link("EssAttendance", "Calendar") ?? Link("Attendance", "MyAttendance"),
                    leaveUrl = Link("EssLeave", "Index") ?? Link("LeaveApplication", "EmployeeLeaves") ?? Link("LeaveApplication", "Index"),
                    // Trainee-to-employee link is not available yet (Phase 5 of ESS) - the card then shows its empty state.
                    trainingUrl = Link("EssPerformance", "Training")
                },
                payroll,
                payrollLocked = d.PayrollLocked ? new
                {
                    status = d.PayrollRequestStatus,
                    requestUrl = Link("PayslipRequest", "Create"),
                    myRequestsUrl = Link("PayslipRequest", "MyRequests")
                } : null,
                quickActions = QuickActions(),
                moreActions = MoreActions()
            };
        }

        private object BuildExtra(EmployeeDashboardDto d)
        {
            var today = DateTime.Today;
            var req = d.LatestPayslipRequest;

            return new
            {
                week = d.WeekAttendance.Select(w => new { day = w.DayName, status = w.Status, date = w.Date.ToString("yyyy-MM-dd") }),
                trend = d.AttendanceTrend.Select(t => new { label = t.Label, value = t.Value }),
                leaveUsed = d.LeaveDistribution.Select(l => new { name = l.Name, value = l.Value }),
                holidays = d.UpcomingHolidays.Take(3).Select(h => new
                {
                    name = h.Name,
                    day = h.Date.Day,
                    month = h.Date.ToString("MMM", CultureInfo.InvariantCulture),
                    weekday = h.Date.ToString("dddd", CultureInfo.InvariantCulture),
                    daysAway = (h.Date.Date - today).Days
                }),
                holidayUrl = Link("HolidayGroup", "HolidayList"),
                tasks = d.MyTasks.Select(t => new
                {
                    title = t.Title,
                    due = t.DueDate?.ToString("dd MMM yyyy"),
                    overdue = t.DueDate.HasValue && t.DueDate.Value.Date < today,
                    dueToday = t.DueDate.HasValue && t.DueDate.Value.Date == today,
                    priority = t.Priority,
                    status = t.Status
                }),
                taskCount = d.PendingTaskCount,
                tasksUrl = Link("EmployeeTask", "MyTasks"),
                pendingLeaves = d.PendingLeaveRequests.Select(l => new
                {
                    type = l.LeaveTypeName,
                    from = l.FromDate.ToString("dd MMM"),
                    to = l.ToDate.ToString("dd MMM"),
                    days = l.TotalDays
                }),
                pendingLeaveCount = d.PendingLeaveCount,
                leaveUrl = Link("LeaveApplication", "EmployeeLeaves") ?? Link("LeaveApplication", "Index"),
                payslipRequest = req == null ? null : new
                {
                    title = $"Payslip request - {req.MonthName} {req.Year}",
                    status = req.StatusText,
                    state = req.Status,
                    url = Link("PayslipRequest", "Details", new { id = req.Id })
                },
                announcements = d.Announcements.Select(a => new
                {
                    title = a.Title,
                    message = a.Message,
                    date = a.PublishDate.ToString("dd MMM yyyy"),
                    type = a.TypeText
                }),
                announcementUrl = Link("Announcement", "Index"),
                events = d.UpcomingEvents.Select(e => new
                {
                    title = e.Title,
                    date = e.StartDate.ToString("dd MMM yyyy"),
                    location = e.Location
                }),
                eventUrl = Link("Event", "Index"),
                birthdays = d.Birthdays.Select(b => new { name = b.Name, date = b.Date.ToString("dd MMM"), department = b.DepartmentName }),
                anniversaries = d.WorkAnniversaries.Select(w => new { name = w.Name, date = w.Date.ToString("dd MMM"), years = w.Years, department = w.DepartmentName }),
                activity = d.RecentActivity.Select(a => new { text = a.Text, date = a.Date.ToString("dd MMM yyyy") }),
                notificationUrl = Link("Notification", "Index")
            };
        }

        #endregion

        #region Quick actions (config) + link helpers

        // label, Lucide icon, controller, action, accent.  An entry whose controller/action does not exist in
        // this application is dropped automatically (e.g. "My Training" until a Training module is added).
        private static readonly (string Label, string Icon, string Controller, string Action, string Accent)[] QuickActionConfig =
        {
            ("Apply Leave",             "calendar-plus",  "LeaveApplication",        "Create",      "green"),
            ("Regularize Attendance",   "calendar-clock", "AttendanceRegularization","Create",      "purple"),
            ("Download Payslip",        "file-down",      "PayslipRequest",          "MyPayslips",  "blue"),
            ("Tax Declaration",         "percent",        "TaxDeclaration",          "MyDeclaration","orange"),
            ("Upload Documents",        "cloud-upload",   "EmployeeDocument",        "MyDocuments", "pink"),
            ("Service Request",         "wrench",         "SupportTicket",           "Create",      "teal"),
            ("My Training",             "graduation-cap", "Training",                "Index",       "violet"),
        };

        private static readonly (string Label, string Icon, string Controller, string Action)[] MoreActionConfig =
        {
            ("Work From Home",   "house",           "WfhRequest",       "MyRequests"),
            ("On Duty",          "briefcase",       "OnDutyRequest",    "MyRequests"),
            ("Short Leave",      "timer",           "ShortLeaveRequest","MyRequests"),
            ("Attendance Calendar","calendar-days", "EssAttendance",  "Calendar"),
            ("Leave Approvals",  "check-check",     "LeaveApplication", "MyApprovals"),
            ("My Tasks",         "list-checks",     "EmployeeTask",     "MyTasks"),
            ("Announcements",    "megaphone",       "Announcement",     "Index"),
            ("Events",           "party-popper",    "Event",            "Index"),
            ("Help / FAQ",       "circle-help",     "Faq",              "Browse"),
        };

        private object QuickActions() => QuickActionConfig
            .Select(q => new { label = q.Label, icon = q.Icon, accent = q.Accent, url = Link(q.Controller, q.Action) })
            .Where(q => q.url != null).ToList();

        private object MoreActions() => MoreActionConfig
            .Select(q => new { label = q.Label, icon = q.Icon, url = Link(q.Controller, q.Action) })
            .Where(q => q.url != null).ToList();

        private static HashSet<string>? _knownActions;
        private static readonly object _knownLock = new();

        private bool ActionExists(string controller, string action)
        {
            if (_knownActions == null)
            {
                lock (_knownLock)
                {
                    _knownActions ??= _actions.ActionDescriptors.Items
                        .OfType<ControllerActionDescriptor>()
                        .Select(a => (a.ControllerName + "/" + a.ActionName).ToLowerInvariant())
                        .ToHashSet();
                }
            }
            return _knownActions.Contains((controller + "/" + action).ToLowerInvariant());
        }

        // URL of an existing MVC action, or null when this application has no such action - so a card never
        // links to a page that is not there.
        private string? Link(string controller, string action, object? routeValues = null)
            => ActionExists(controller, action) ? Url.Action(action, controller, routeValues) : null;

        #endregion

        #region Errors

        private IActionResult Fail(int status, string code, string message)
            => new JsonResult(new { message, errorCode = code, traceId = HttpContext.TraceIdentifier }) { StatusCode = status };

        private IActionResult Failure(Exception ex, string part)
        {
            int status; string code; string message;
            switch (ex)
            {
                case UnauthorizedAccessException ua when ua.Message.StartsWith("Access Denied", StringComparison.OrdinalIgnoreCase):
                    status = 403; code = "ACCESS_DENIED"; message = "You do not have access to this section."; break;
                case UnauthorizedAccessException:
                    status = 401; code = "SESSION_EXPIRED"; message = "Your session has expired. Please sign in again."; break;
                case ApiException ae when ae.StatusCode == 403:
                    status = 403; code = "ACCESS_DENIED"; message = "You do not have access to this section."; break;
                case ApiException ae when ae.StatusCode == 401:
                    status = 401; code = "SESSION_EXPIRED"; message = "Your session has expired. Please sign in again."; break;
                case HttpRequestException:
                case TaskCanceledException:
                    status = 503; code = "API_UNAVAILABLE"; message = "The service is temporarily unavailable. Please try again."; break;
                default:
                    status = 500; code = "SERVER_ERROR"; message = "This section could not be loaded."; break;
            }
            if (status >= 500)
                _logger.LogError(ex, "Employee dashboard {Part} failed. TraceId={TraceId}", part, HttpContext.TraceIdentifier);
            return Fail(status, code, message);
        }

        #endregion
    }

    #endregion
}
