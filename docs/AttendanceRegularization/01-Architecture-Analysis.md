# Attendance Regularization – Phase 1: Existing Architecture Analysis

Date: 2026-11-25. Scope: compare the requested "Complete Attendance Regularization Management System" spec against what already exists in PROSAEC Total HRMS.

## 1. Headline finding

An Attendance Regularization module **already exists** and is wired end to end. The spec says "do not duplicate", so this work is an **extension of the existing module**, not a new one.

Existing pieces:

| Layer | Existing item |
|---|---|
| Domain | `AttendanceRegularization` (prefix `ATR`), `AttendanceRegularizationApprovalHistory` (prefix `ARH`) |
| Application | `IAttendanceRegularizationService` / `AttendanceRegularizationService` (1,294 lines), DTOs in `Application/DTOs/Attendances/AttendanceRegularizationDto.cs` |
| API | `API/Controllers/AttendanceRegularizationController.cs` |
| APP (MVC) | `AttendanceRegularizationController`, views: Index, Create, Details, Resubmit, `_Filter`, `_RegularizationList`, `_Approve/_Reject/_SendBack/_CancelModal` |
| Calendar | `AttendanceCalendarDayDto.IsRegularized`; `Attendance/Calendar.cshtml` shows a "corrected" count/marker |
| RBAC | Feature constant `ATTENDANCE_REGULARIZATION` |
| Policy | `AttendancePolicy.MaxRegularizationRequestsPerMonth` |

Already satisfies the spec (verify, do not rebuild): employee request, duplicate-pending guard, multi-level approval chain (1 Reporting Manager, 2 Department Head, 3 HR, resolved per employee, with delegate support), reject, send-back/return, resubmit, cancel, approval history rows, write-back to `Attendance` on final approval, `RecomputeComputedFields` (hours, break, late, early exit, status), and biometric protection (see 3).

## 2. Existing building blocks to reuse

- `Attendance` (prefix `ATD`): `FirstIn`, `LastOut`, `TotalWorkingHours`, `BreakHours`, `OvertimeHours`, `Status`, `IsLate`, `IsEarlyExit`, `IsManualEntry`, `IsBiometricAttendance`, `ShiftId`, `Logs`.
- `AttendanceLog` (prefix `ATL`): `PunchTime`, `PunchType`, `IsManual`, `BiometricAttendanceLogId` (link back to the raw device row).
- Biometric chain: device -> `BiometricAgent` -> API -> `BiometricAttendanceLogs` -> `AttendanceProcessorService` -> `AttendanceLogs`/`Attendances`. Also ESSL sync and month-wise/historical sync services.
- Shift resolution: `EmployeeShiftMapping` first, then `Employee.DefaultShift` (`ResolveShiftForDateAsync`).
- `ApprovalStatus` enum: Draft, Pending, Approved, Rejected, Cancelled, OnHold, PartiallyApproved, ReSubmitted, ReturnedToEmployee.
- `INotificationService` / `NotificationService`, `EmailSender` (already used by Leave, Loan, Payslip services).
- `IDManager.GetNewId` and `GetSequencePrefix()` for IDs and sequence numbers.
- Tests: xUnit projects `Tests/AttendanceProcessing.Tests` (has an integration fixture) and others to model new tests on.

## 3. Biometric safety (spec section 9)

`AttendanceService` (apply-punch path, ~line 76) already contains: *"Manually entered / corrected attendance is never overwritten by device data"* and returns `NoChange` when `Attendance.IsManualEntry` is true. The regularization write-back sets `IsManualEntry = true`, so the **next automatic sync does not overwrite an approved correction**. Raw `BiometricAttendanceLogs` are never touched by regularization. This design is kept.

Residual risks to verify or close:
1. `ReconcileFirstInLastOutAsync` and the month-wise sync call the same apply path; confirm they honour `IsManualEntry` (month-wise sync sets `IsManualEntry = false` when it creates rows).
2. `IsManualEntry` is a single boolean shared with On-Duty and WFH write-backs, so the system cannot tell a regularized day from an on-duty day.

## 4. Gaps against the spec

| # | Spec requirement | Current state | Needed |
|---|---|---|---|
| G1 | Original vs corrected values preserved and audited | Write-back **overwrites** `Attendance.FirstIn/LastOut` in place. The request stores `OriginalFirstIn/LastOut`, but there is no applied-audit row (original/corrected status, applied by/at). | New `AttendanceRegularizationAudit` entity written at apply time |
| G2 | Regularization types (9) | None. One unified request; type is implied | Add `RegularizationType` enum + column |
| G3 | Request number | Only entity Id | Add `RequestNumber` (sequence service) |
| G4 | Shift info, scheduled in/out, break info, attachment | Not stored | Add `ShiftId`, attachment path, snapshot fields |
| G5 | Approved in/out distinct from requested | Approver cannot adjust times | Add `ApprovedInTime/OutTime` |
| G6 | `Applied` status | Not in enum or flow | Add applied state or `AppliedDate` marker (see decision below) |
| G7 | Configurable regularization window (days), attachment-required policy | Only monthly count limit on `AttendancePolicy` | Add window days + attachment-required + optional HR-verification flag to `AttendancePolicy` |
| G8 | Validation rules 3, 4, 5, 7, 8, 9 (past only, no future, window, overlap, in<out with overnight, within shift rules) | Only duplicate-pending and "at least one time" | Add validator |
| G9 | Own-attendance enforcement | Relies on caller-supplied `EmployeeId` in DTO | Enforce server-side from the JWT / acting employee |
| G10 | Self-approval prevention | Not seen | Verify and add |
| G11 | Payroll finalized handling | `Payroll` entity has no obvious lock check used by regularization | Check payroll status before apply; otherwise create a controlled adjustment record |
| G12 | Notifications at each step | Not wired in regularization service | Call `INotificationService` on submit/approve/reject/return/applied |
| G13 | Calendar: pending / approved / rejected / applied indicators and detail panel | Only a boolean `IsRegularized` | Extend `AttendanceCalendarDayDto` and `Calendar.cshtml` |
| G14 | Reports (8) with Excel/PDF | None for regularization | New report endpoints + views using existing report/export pattern |
| G15 | Tests (20 scenarios) | No regularization tests | New test project or folder |
| G16 | Manager/HR dashboard cards and detail with biometric logs | Pending list exists; no cards, no raw-log view | New approval dashboard view |

### Defect found in existing code
`AttendanceRegularizationService.CreateAsync` wraps the database work in `try { ... } catch (Exception) { return null; }`. Any failure (for example a database error) is silently swallowed and the caller gets `null`. This should rethrow or return a failure result.

## 5. Constraints and risks

- **No .NET SDK is available in the assistant's environment** (`dotnet` not found). Code cannot be compiled, EF migrations cannot be generated with `dotnet ef`, and tests cannot be run from here. Migrations would have to be hand-written (including the model snapshot) or generated by you locally. Everything delivered must be built and tested on your machine.
- Target framework is net9.0. Migrations live in `Infrastructure/Migrations`; the latest is `20261120114711_AddOTTable`.
- Existing data: existing requests have no type, number or approved times. New columns must be nullable or defaulted so current rows stay valid.

## 6. Proposed delivery order

1. Domain + migration: new columns on `AttendanceRegularization`, new `AttendanceRegularizationAudit`, `AttendancePolicy` settings. (G1-G7)
2. Validator + service changes: rules, own-attendance, self-approval, payroll check, audit write, notifications, fix the swallowed exception. (G8-G12)
3. Calendar integration and employee form changes. (G13)
4. Manager/HR approval dashboard and detail. (G16)
5. Reports. (G14)
6. Tests. (G15)

## 7. Decisions needed before coding

1. **Status model:** add `Applied` to the `ApprovalStatus` enum (shared by Leave, Loan, etc.; risky) or track it with `AppliedDate` plus audit row on the regularization (safer, recommended).
2. **Approval chain:** keep the existing configurable 3-level chain (recommended) rather than hard-coding Manager -> HR.
3. **Overwrite model:** keep `Attendance.FirstIn/LastOut` as the effective values (existing behaviour, calendar and payroll keep working) and preserve originals in the audit table (recommended).
