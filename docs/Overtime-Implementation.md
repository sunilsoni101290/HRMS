# OT Apply Request & Weekly Working Hours – Implementation Notes

## Deployment order
1. Run `Database/Scripts/2026-11-18_Overtime_Management.sql` on the production DB (idempotent, transactional) BEFORE publishing.
2. Publish API + APP. Start the API once: DbSeeder creates the Overtime menu/features.
3. In Roles & Permissions grant: OT Apply Request, OT Approval (Approve), Weekly Working Hours, OT Reports, OT Policy (HR only).
4. Review the default OT Policy (Overtime > OT Policy) per tenant. Multipliers are NULL on purpose.

## Policy decisions (defaults, all configurable in OT Policy)
- Week Monday-Sunday, standard 45 h.
- OT only after scheduled shift end; pre-shift time not OT unless AllowPreShiftOt.
- Unpaid breaks: punched BreakIn/Out gaps; else implied break (shift span - MinimumWorkingMinutes) only when worked beyond schedule. Never deducted twice.
- Payable = Min(Approved, verified Actual). Unverified/missing-punch days count 0.
- Weekly eligibility default: CapAtWeeklyExcess (daily OT payable only up to hours beyond 45) – no double counting.
- Week-off / holiday OT disabled by default (overlaps Comp Off).
- Pre-approval required; self-approval off.
- `Attendance.OvertimeHours` and SalaryCalculationService are untouched.

## Payroll
Payroll feed returns only verified/approved/payable hours (+ configured multipliers, if any); mark-included is conditional so an OT request is never paid twice. Rate/amount wiring is NOT done: no rate or multiplier was specified.

## Tests
`Tests/Overtime.Tests` (xUnit, pure OvertimeMath). Run `dotnet test Tests/Overtime.Tests`.
Not compiled/run when authored (no dotnet available).
