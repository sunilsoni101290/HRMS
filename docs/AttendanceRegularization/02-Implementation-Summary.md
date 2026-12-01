# Attendance Regularization – Implementation Summary

**Status: nothing here has been compiled or run.** No .NET SDK was available while authoring. Build and test locally first.

## Required local steps
1. `dotnet ef migrations add AddAttendanceRegularizationEnhancements -p Infrastructure -s API` then update the database.
2. `dotnet build ERP.slnx`
3. `dotnet test Tests/AttendanceRegularization.Tests`

## Database changes (migration not yet generated)
- `AttendanceRegularizations`: RequestNumber (unique, filtered), RegularizationType, ShiftId, SupportingDocument, ApprovedFirstIn/LastOut, FinalApprovalRemarks, AppliedDate; (TenantId, Status) index.
- New `AttendanceRegularizationAudits` (original vs corrected times/status/hours, source, applied by/date, payroll-adjustment flag).
- `AttendancePolicies`: RegularizationWindowDays (0 = unlimited), RegularizationAttachmentRequired.

## Workflow
Employee → Reporting Manager (L1) → Department Head (L2, if any) → HR (L3, RolePermission Approve on ATTENDANCE_REGULARIZATION) → attendance updated in one transaction. Attendance is never changed before final approval. Raw biometric logs are never modified; the correction sets `IsManualEntry` and adds a log with DeviceType "Regularization". Self-approval is blocked. If payroll for the month is Processed/Paid, the correction is applied, flagged `PayrollAdjustmentRequired`, and HR is notified; payroll is never reopened.

## API additions
`POST AttendanceRegularization/report` (admin/HR), `GET AttendanceRegularization/{id}/punch-logs`; identity and tenant now come from the JWT, with 403 on unauthorized access.

## UI
Type selector with conditional IN/OUT fields, attachment upload, request number/type columns, dashboard cards, Details with punch logs and applied section, Reports page with Excel export, calendar badges and "Apply Regularization" link.

## Known gaps
- No scheduled-shift / employee info panel on the request form.
- Approve modal has no time-adjust inputs (API supports ApprovedFirstIn/LastOut).
- Calendar has badge/link/tooltip only, no detail panel.
- PDF export is browser print.
- Org-wide list endpoints (GetAll/Pending/Approved/Rejected/Cancelled) are not yet restricted server-side.
- Verify month-wise sync/reconcile paths honor `IsManualEntry`.
- No new feature/menu seeded; report access uses admin/HR check.
- Tests cover rules and request creation/cancel; multi-level approval/apply, resync-safety and payroll-finalized scenarios still need integration tests once the suite builds.
