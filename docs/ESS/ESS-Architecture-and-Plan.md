# ESS Module - Architecture Analysis and Implementation Plan

## 1. Findings (existing solution)
- ESS already exists: `EmployeeLayout` (_EmployeeLayout/_EmployeeNavbar/_EmployeeSidebar), `EmployeeDashboardController` (APP) + `api/employee-dashboard` + `EmployeeDashboardService`, `employee-dashboard.js/css`, `employee-sidebar.js`.
- Employee isolation: API resolves employee from the JWT UserId -> User.EmployeeId (never from request params); API rejects userId != caller. APP uses `SessionHelper.GetActiveEmployeeId`.
- `EssRestrictionAttribute` (global filter) denies admin controllers/actions for non-admin users.
- Existing self-service modules (reuse, do not duplicate): Attendance, AttendanceRegularization, LeaveApplication, WFH/OnDuty/ShortLeave, Overtime, PayslipRequest (payslip lock until approved), TaxDeclaration, EmployeeDocument, EmployeeTask, Announcement, Notification, SupportTicket, Faq, Training.

## 2. Menu mapping (spec -> existing)
| Group | Page | Status |
|---|---|---|
| My Workspace | Dashboard, Profile, Documents, Tasks, Announcements, Notifications | existing |
| Attendance & Time | My Attendance, Calendar, Punch, Regularization, Overtime, Comp Off | existing |
| | Missing Punch, Shift Schedule | GAP (Phase 3) |
| Leave | Apply, Requests/History, Calendar | existing |
| | Balance page, Cancellation | GAP (Phase 3) - LeaveBalance controller is admin-only |
| Payroll & Finance | Payslips, Tax Declaration | existing |
| | Salary Details/CTC, Investment Proof, Form 16, Loan/Advance (employee view) | GAP (Phase 4) - controllers exist but ownership scoping must be verified |
| Performance & Development | Training | Training module; employee-facing views = Phase 5 |
| | Goals, Appraisal | no module - Phase 5 |
| Employee Services | Helpdesk (SupportTicket), Service requests | partial; Profile Change / Document Requests = Phase 2/6 |

## 3. New tables (only when required, later phases)
EmployeeProfileChangeRequests (P2), EmployeeDocumentRequests, EmployeeServiceRequests(+Messages) (P6), EmployeeESSAuditLogs, EmployeeDashboardPreferences (optional).

## 4. Phase 1 delivered
- Sidebar regrouped into spec groups (links only to existing actions; missing ones are skipped, no dummy pages).
- Dashboard KPI strip (7 cards) with real data; salary only shown when payslip request approved; training card empty-state until trainee-employee link.
- `PendingRequestCount` computed server-side from own records (leave, regularization, WFH, on-duty, short leave, payslip).
- No DB change in Phase 1.

## 5. Security notes
Employee id never from request; payslip lock retained; follow-ups for later phases: ownership checks on downloads (documents/payslip/Form16), masking of bank/statutory, ESS audit log.
