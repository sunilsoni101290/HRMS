# ESS - QA and Security Checklist (Phases 1-7)

Nothing below has been compiled or run yet. Tick each line after trying it.

## 0. Build / data
- [ ] Rebuild API + APP, restart API (menu seeding)
- [ ] Run Database/Scripts/2026-12-19_ESS_Phase2.sql (or migration, not both) + Training Phase 5 SQL
- [ ] Grant roles: PROFILE_CHANGE_REQUESTS (View+Approve), Training features
- [ ] dotnet test Tests/Ess.Tests (13) and Tests/Training.Tests

## 1. Isolation (log in as employee A, then B)
- [ ] /EssProfile, /EssAttendance/Calendar, /EssLeave, /EssFinance/*, /EssGrowth, /EssRequests show only A's data
- [ ] A cannot open B's request: /EssProfile/RequestDetails/{B id}, /PayslipRequest/Details/{B id}, /PayslipRequest/Download/{B id}
- [ ] Calling the API directly with A's token:
  - GET api/attendanceinsights/calendar?employeeId={B} -> 403
  - POST api/leaveapplication/cancel with B's leave id -> 403
  - GET api/taxdeclaration/my?actingUserId={HR id} -> returns A's own data (JWT overrides the parameter)
- [ ] Payslip amounts show "Locked" until the request is Completed
- [ ] Self-approval: A cannot approve A's own profile-change request

## 2. Admin regression (JwtIdentityArgumentFilter is global)
- [ ] Loans: list, apply, approve, disburse
- [ ] Tax declaration: employee submit, HR verify
- [ ] Payslip request: manager approve, finance upload
- [ ] Leave: apply, approve, cancel by HR
- [ ] Any cross-tenant / platform-admin screen that passes tenantId explicitly

## 3. UI at 1920x1080, 1600x900, 1366x768, 1280x720 and mobile
- [ ] Sidebar groups, active state, badges
- [ ] Attendance Calendar grid, KPI cards, details panel, print, CSV
- [ ] Tables scroll horizontally on narrow screens; no clipped buttons
- [ ] Double-click on Submit / Cancel buttons posts once

## 4. Performance (watch the API log)
- [ ] /EssFinance/Index issues a handful of queries (no per-row queries)
- [ ] /EssRequests loads < 1s with a year of history
- [ ] Attendance/MyAttendance still loads the org-wide list (existing, not changed)

## 5. Known gaps (not built)
- Form 16 inside the app; Document Requests; Bank details change; Task assignment; Notification preferences
- Goals / appraisal / skills (no data model exists)
- api/employee-profile/{id}/* checks permission only, not "is this my own id". Verify non-HR roles do NOT hold EMPLOYEE View/Edit or SALARY_STRUCTURE View.
- GET api/leaveapplication/{id} readable by any signed-in user (managers need it)
