using APP.Helpers;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;

namespace APP.Attributes
{
    // Global gate: a self-service (non-admin) user must only ever be able to
    // reach the employee self-service (ESS) area of the site, never an
    // admin/HR page, regardless of how they got the URL (typed it, bookmarked
    // it, clicked an old link, etc.) - hiding buttons/menu items alone is not
    // enough, since the underlying controller actions are still directly
    // reachable by URL.
    //
    // This is registered once, globally, in Program.cs
    // (options.Filters.Add<EssRestrictionAttribute>()) rather than decorating
    // every controller, so nothing can be reached by simply forgetting to add
    // a guard to a new controller - it is deny-by-default for two categories:
    //
    //  1. Controllers that are entirely admin/HR (master data, org setup,
    //     recruitment, payroll administration, user/role management, etc.) -
    //     blocked wholesale.
    //  2. Specific admin-only actions inside "mixed" controllers that also
    //     serve a legitimate self-service purpose (e.g. LeaveApplication has
    //     both the org-wide Index/Pending/Approved lists AND the self-service
    //     Create/EmployeeLeaves/MyApprovals actions) - only the admin-only
    //     actions are blocked, the rest of the controller stays reachable.
    //
    // Admin/HR users are never restricted by this filter.
    public class EssRestrictionAttribute : IAsyncAuthorizationFilter, IOrderedFilter
    {
        // This filter is registered globally, while JwtAuthorizeAttribute is
        // applied per-controller. ASP.NET Core would otherwise run the
        // global filter BEFORE the controller-scoped one - which matters
        // because JwtAuthorizeAttribute can silently re-populate an expired
        // Session (role included) from a "Remember Me" cookie. Without this
        // explicit Order, this filter could make its allow/deny decision
        // using a stale, not-yet-restored session on that first request.
        // A higher Order value here means "run later" - after any
        // default-Order (0) filter such as JwtAuthorizeAttribute.
        public int Order => 1000;


        // Entirely admin/HR - every action in these controllers is blocked
        // for a self-service user.
        private static readonly HashSet<string> AdminOnlyControllers = new(StringComparer.OrdinalIgnoreCase)
        {
            "AppFeatures",
            "AssetAllocation",
            "AssetCategory",
            "Asset",
            "AttendanceLog",
            // OT policy configuration is HR/Admin only. OvertimeRequest, WeeklyWorkingHours and
            // OvertimeReport stay reachable by self-service users (own data only - the API scopes them).
            "OvertimePolicy",
            // Attendance Policy master data, org-wide Attendance Summary
            // (with department filter + Excel export), and the org-wide
            // Attendance Dashboard KPIs are Admin/HR only - the self-service
            // equivalent of "my own summary" lives on the ESS-reachable
            // Attendance/MyAttendance action instead.
            //
            // TeamAttendanceController is deliberately NOT listed here - like
            // LeaveApplication/MyApprovals, a Reporting Manager may be logged
            // in under the plain self-service role (org hierarchy is
            // independent of login role), and the API itself already scopes
            // the result to that caller's direct reports (or org-wide only
            // for a real HR/Admin caller).
            "AttendancePolicy",
            "AttendanceSummary",
            "AttendanceDashboard",
            "BiometricDevice",
            "Branch",
            "CandidateApplication",
            "Candidate",
            "City",
            "Company",
            "Country",
            "Dashboard",
            "Department",
            "Designation",
            // ESS profile-change APPROVAL queue is HR only (the employee-facing EssProfile controller stays open to self-service).
            "ProfileChangeApproval",
            // HR side of performance (cycles, skill master, 360 requests); employees use EssPerformance.
            "PerformanceAdmin",
            "EmployeeBiometricMapping",
            "EmployeeShiftMapping",
            // eSSL eTimeTrackLite1 direct-SQL attendance integration -
            // admin configuration screen, same gating as the other
            // Biometric/Attendance admin screens above.
            "EsslAttendance",
            // Standalone Historical Attendance Sync - a COMPLETELY SEPARATE
            // admin screen from EsslAttendance above (see
            // APP/Controllers/HistoricalAttendanceSyncController.cs). Same
            // admin/HR-only gating.
            "HistoricalAttendanceSync",
            // Standalone "Sync Biometric Attendance (Month Wise)" bulk-assign
            // tool - a brand-new, COMPLETELY SEPARATE admin screen from both
            // EsslAttendance and HistoricalAttendanceSync above (see
            // APP/Controllers/MonthWiseBiometricSyncController.cs). Same
            // admin/HR-only gating.
            "MonthWiseBiometricSync",
            // Centralized Error Log - System Configurator/Admin only (see
            // SystemConfiguratorOnlyAttribute, applied directly on
            // ErrorLogController - this entry only stops a plain
            // self-service employee from reaching it at all, same as every
            // other admin-only controller in this list).
            "ErrorLog",
            "FinancialYear",
            "HolidayGroup",
            "InterviewSchedule",
            "JobOpening",
            "LeaveApprovalHistory",
            "LeaveBalance",
            "LeaveType",
            "Location",
            "LoginHistory",
            "RecruitmentDashboard",
            "Role",
            "Permission",
            "SalaryComponent",
            "SalaryStructure",
            "SalaryTemplate",
            "Shift",
            "State",
            "Tenant",
            "User",
            "WeekOff",
            // Employee Transfer (Maker-Checker) - HR/Admin only, no
            // self-service equivalent (an employee never proposes/approves
            // their own transfer). See
            // Domain/Helper/AppFeatureConstants.EMPLOYEE_TRANSFER.
            "EmployeeTransfer",
            // Rejoining - HR-only single-step rehire action for a FORMER
            // employee, no self-service equivalent. See
            // Domain/Helper/AppFeatureConstants.REJOINING.
            "Rejoining",
            // Probation Confirmation (Maker-Checker) - HR-internal decision
            // workflow, never self-service. See
            // Domain/Helper/AppFeatureConstants.PROBATION_CONFIRMATION.
            "ProbationConfirmation",
            // PIP (Performance Improvement Plan) - HR-internal, only ever
            // created off an approved Probation Confirmation. See
            // Domain/Helper/AppFeatureConstants.PIP.
            "Pip",
        };

        // NOTE: "EmployeeFeedback" is deliberately NOT listed here (neither
        // in AdminOnlyControllers nor below) - a plain employee legitimately
        // needs Index (their own "My Feedback", via
        // EmployeeFeedbackController.Index with no employeeId) reachable,
        // same reasoning as LeaveApplication/TeamAttendance's self-service
        // actions above. The API's own visibility filter
        // (IsVisibleToEmployee) and Reporting-Manager-or-HR authorization
        // rule are the real authority on Create/Edit/Delete/GivenByMe -
        // this filter only ever blocks whole controllers or whole actions,
        // it has no concept of "this specific record".

        // Mixed controllers - reachable by self-service by default, EXCEPT
        // the specific admin-only actions listed here.
        private static readonly Dictionary<string, HashSet<string>> AdminOnlyActionsByController =
            new(StringComparer.OrdinalIgnoreCase)
            {
                ["Employee"] = new(StringComparer.OrdinalIgnoreCase)
                {
                    "Index", "Create", "Delete", "Import", "DownloadImportTemplate",
                    "GetBranchByCompanyId", "GetDesignationByDepartmentId",
                    "ViewPassport", "DownloadPassport"
                },
                ["Attendance"] = new(StringComparer.OrdinalIgnoreCase)
                {
                    "Index", "GetEmployeeAttendanceStatus"
                },
                ["LeaveApplication"] = new(StringComparer.OrdinalIgnoreCase)
                {
                    // Approve/Reject/SendBack/MyApprovals are deliberately NOT
                    // here - a Reporting Manager or Department Head may be
                    // logged in under the plain self-service role, since org
                    // hierarchy is independent of login role in this system.
                    //
                    // Calendar is also deliberately NOT here - it's the
                    // month-grid view of approved leaves (scoped to the
                    // employee's own department for ESS, org-wide for
                    // admin/HR) and exists specifically so a self-service
                    // employee can plan around their teammates' leave.
                    "Index", "Pending", "Approved", "Rejected", "Cancelled", "Edit"
                },
                ["AttendanceRegularization"] = new(StringComparer.OrdinalIgnoreCase)
                {
                    // Approve/Reject/SendBack/MyApprovals/Resubmit/Cancel are
                    // deliberately NOT here - a Reporting Manager or
                    // Department Head may be logged in under the plain
                    // self-service role, since org hierarchy is independent
                    // of login role in this system (same rule as
                    // LeaveApplication above). Only the org-wide admin lists
                    // are blocked; Create/Request/MyRequests/Details(own)
                    // stay open to everyone.
                    "Index", "Pending", "Approved", "Rejected", "Cancelled"
                },
                ["EmployeeDocument"] = new(StringComparer.OrdinalIgnoreCase)
                {
                    "Index", "Create", "Edit", "Delete", "Verify", "UnVerify", "Reject",
                    "Expired", "Expiring", "Data", "Summary", "Reveal",
                    "BulkUpdate", "BulkDelete", "BulkReminder", "BulkUploadValidate", "BulkUploadExecute",
                    "BulkDownload", "DownloadMappingTemplate", "ParseMapping", "Export"
                },
                ["EmployeeTask"] = new(StringComparer.OrdinalIgnoreCase)
                {
                    "Index", "Create", "Edit", "Delete"
                },
                ["Payroll"] = new(StringComparer.OrdinalIgnoreCase)
                {
                    "Index", "Generate", "Details", "Process", "MarkPaid",
                    "Delete", "Dashboard", "Report",
                    // MyPayslips/Payslip used to be the self-service direct-
                    // access path (no approval gate) - now superseded by
                    // PayslipRequestController's Employee -> Reporting
                    // Manager -> Finance workflow, so these two are admin-
                    // only the same as the rest of Payroll. PayslipRequest
                    // itself is deliberately NOT listed anywhere in this
                    // file - see the comment on that controller.
                    "MyPayslips", "Payslip"
                },
                ["Announcement"] = new(StringComparer.OrdinalIgnoreCase)
                {
                    "Create", "Edit", "Delete"
                },
                ["Event"] = new(StringComparer.OrdinalIgnoreCase)
                {
                    "Create", "Edit", "Delete"
                },
                ["Notification"] = new(StringComparer.OrdinalIgnoreCase)
                {
                    // Manage/Create/Delete build/administer org-wide broadcast
                    // notifications - these had no server-side admin guard at
                    // all before this filter existed.
                    "Manage", "Create", "Delete"
                },
                ["SupportTicket"] = new(StringComparer.OrdinalIgnoreCase)
                {
                    // Index lists every ticket org-wide; UpdateStatus lets
                    // support close/resolve a ticket. MyTickets/Create/
                    // Details/Reply stay open - ticket raising and viewing
                    // one's own tickets is open to everyone by design.
                    "Index", "UpdateStatus"
                },
                ["Faq"] = new(StringComparer.OrdinalIgnoreCase)
                {
                    // Managing the knowledge base is Admin/HR only. Browse
                    // (published FAQs) stays open to everyone.
                    "Index", "Create", "Edit", "Delete", "ToggleActive"
                },
                ["Auth"] = new(StringComparer.OrdinalIgnoreCase)
                {
                    // User list / user creation / arbitrary user lookup are
                    // admin-only. Login/ForgotPassword are pre-auth and never
                    // reach this filter anyway (see below); Logout and
                    // ChangePassword stay open to everyone.
                    "Index", "Register", "Details"
                },
                ["CompOff"] = new(StringComparer.OrdinalIgnoreCase)
                {
                    // The HR review queue (list + Approve/Reject act on it)
                    // is HR/Admin only - Comp Off candidates are
                    // system-detected, not employee-submitted, so there is
                    // no self-service equivalent to open up here. Index
                    // (role-based redirect), MyHistory (own history/
                    // transparency view), and Details deliberately stay off
                    // this list so a plain employee can still see their own
                    // Comp Off credits.
                    "PendingReview"
                },
            };

        // Controllers a Trainee Self Service login may reach. TraineePortal* = the portal itself (later phases add more
        // TraineePortal-prefixed controllers); Auth is limited to the actions below.
        private static readonly HashSet<string> TraineeAllowedControllers = new(StringComparer.OrdinalIgnoreCase)
        {
            "TraineePortal", "Auth", "Error", "Home"
        };

        private static readonly HashSet<string> TraineeAllowedAuthActions = new(StringComparer.OrdinalIgnoreCase)
        {
            "Login", "Logout", "ChangePassword", "ForgotPassword", "ResetPassword", "AccessDenied"
        };

        public Task OnAuthorizationAsync(AuthorizationFilterContext context)
        {
            var session = context.HttpContext.Session;

            // Not authenticated yet - nothing to restrict here, the
            // per-controller [JwtAuthorize] filter (where present) is
            // responsible for bouncing anonymous requests to Login.
            var accessToken = session.GetString("AccessToken");

            if (string.IsNullOrEmpty(accessToken))
                return Task.CompletedTask;

            // Admin/HR/Manager roles are unrestricted.
            if (SessionHelper.IsAdminRole())
                return Task.CompletedTask;

            var controller = context.RouteData.Values["controller"]?.ToString() ?? "";
            var action = context.RouteData.Values["action"]?.ToString() ?? "";

            // Trainee Self Service login: allow-list (deny everything that is not the trainee portal or basic account pages),
            // so a trainee can never open an HR / ESS / admin page by typing its URL.
            if (SessionHelper.IsTraineeRole())
            {
                if (!TraineeAllowedControllers.Contains(controller) && !controller.StartsWith("TraineePortal", StringComparison.OrdinalIgnoreCase))
                    context.Result = new RedirectToActionResult("Dashboard", "TraineePortal", null);
                else if (string.Equals(controller, "Auth", StringComparison.OrdinalIgnoreCase) && !TraineeAllowedAuthActions.Contains(action))
                    context.Result = new RedirectToActionResult("Dashboard", "TraineePortal", null);
                return Task.CompletedTask;
            }

            bool blocked =
                AdminOnlyControllers.Contains(controller) ||
                (AdminOnlyActionsByController.TryGetValue(controller, out var deniedActions) &&
                 deniedActions.Contains(action));

            if (!blocked)
                return Task.CompletedTask;

            // Send them back to their own dashboard rather than a bare
            // Forbid - a self-service user hitting a stale/bookmarked admin
            // link should land somewhere useful, not a dead end.
            context.Result = new RedirectToActionResult("Index", "EmployeeDashboard", null);

            return Task.CompletedTask;
        }
    }
}
