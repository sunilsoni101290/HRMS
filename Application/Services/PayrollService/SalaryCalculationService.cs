using Application.DTOs.Payroll;
using Application.Interfaces.Attendances;
using Application.Interfaces.Payroll;
using Application.Interfaces.Taxation;
using Domain.Entities;
using Domain.Helper;
using Infrastructure;
using Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using static Domain.Enums.EnumExtensions;

namespace Application.Services.PayrollService
{
    // CURRENT RULE (supersedes the fixed-31 and Working-days bases described below): the divisor is the number of CALENDAR days of the
    // payroll month (28/29/30/31) - Domain.Helper.PayrollPolicy. A full eligible month pays the full monthly salary; only joining/exit
    // days and final LOP days (approved unpaid leave + unpaid absence, counted once) reduce it. Total paid days = calendar days - LOP days.
    // The older notes below are kept for history only.
    // =====================================================================
    // SALARY PROCESSING - attendance-based proration (dedicated calculator)
    // =====================================================================
    //
    // ROOT CAUSE this service fixes (see the "Salary Structure Management"
    // conversation's root-cause writeup for the full inspection):
    //
    //  1. The old formula in PayrollBusinessService.GenerateAsync computed
    //     `factor = presentDays / workingDays` where BOTH sides came from
    //     `COUNT(Attendance rows that month)` - NOT a fixed Calendar/Working
    //     Days denominator. Attendance rows are sparse (only written when a
    //     punch/WFH/OnDuty/manual entry happens - there is no nightly job
    //     that backfills Absent/WeekOff/Holiday rows for every calendar
    //     day), so "workingDays" silently varied employee-to-employee and
    //     month-to-month instead of being ₹31,000/31 or /26 as required.
    //
    //  2. Approved Leave (paid or unpaid) is NEVER synced into Attendance -
    //     LeaveApplicationService has no such code at all (an older,
    //     entirely-commented-out LeaveService class once did, and is dead).
    //     So a Paid Leave day produced NO Attendance row -> it was excluded
    //     from BOTH the numerator and denominator, silently double-hiding
    //     itself rather than being credited as a payable day. An Unpaid
    //     Leave day was hidden the exact same way, which is the real bug
    //     behind "salary isn't reducing correctly for unpaid leave": with a
    //     ratio-based factor, hiding a day from BOTH sides barely moves the
    //     ratio even though it should have reduced pay.
    //
    //  3. Attendance has no unique (EmployeeId, Date) constraint (plain
    //     index only), so duplicate rows for the same date were counted
    //     twice with no de-duplication.
    //
    // THE FIX (per confirmed decisions):
    //  - Payable Days = Present Days (deduplicated Attendance, ONE row per
    //    date) + Paid Leave Days, where Paid/Unpaid Leave is read DIRECTLY
    //    from approved LeaveApplication + LeaveType.IsPaid - bypassing
    //    Attendance for leave entirely, since that sync path is dead code
    //    and resurrecting it was explicitly out of scope for this fix.
    //  - Total Days In Period (the denominator) = a FIXED, config-driven
    //    number per AttendancePolicy.SalaryProrationBasis: either the
    //    month's actual Calendar Days (28-31), or a company-wide fixed
    //    Working Days figure (AttendancePolicy.FixedWorkingDaysPerMonth,
    //    default 26) - never a count of however many Attendance rows exist.
    //  - Each Earning salary-structure line is prorated as
    //    FullAmount * PayableDays / TotalDaysInPeriod, rounded once
    //    (2 decimals, AwayFromZero) - no compounding/intermediate rounding.
    //    Deductions stay flat/unprorated, exactly like the pre-existing
    //    behavior (this codebase has no PF/ESI/PT/TDS slab-calculation
    //    engine to plug in - only whatever flat Deduction-type Salary
    //    Component lines the Salary Structure carries).
    public class SalaryCalculationService : ISalaryCalculationService
    {
        private readonly ApplicationDbContext _context;
        private readonly IAttendancePolicyService _attendancePolicyService;
        // Optional so existing callers/tests that build this service by hand keep working; with it, the monthly TDS from the Taxation
        // module is deducted in payroll (see the TDS block in CalculateBatchAsync).
        private readonly ITaxComputationService? _taxComputationService;

        // Statuses that count as "present" for a day (same set
        // PayrollBusinessService used before this fix - unchanged).
        private static readonly AttendanceStatus[] PresentStatuses =
        {
            AttendanceStatus.Present, AttendanceStatus.Late, AttendanceStatus.EarlyExit,
            AttendanceStatus.WorkFromHome, AttendanceStatus.OnDuty,
            AttendanceStatus.Overtime, AttendanceStatus.CompOff
        };

        public SalaryCalculationService(ApplicationDbContext context, IAttendancePolicyService attendancePolicyService,
            ITaxComputationService? taxComputationService = null)
        {
            _context = context;
            _attendancePolicyService = attendancePolicyService;
            _taxComputationService = taxComputationService;
        }

        public async Task<SalaryCalculationResultDto> CalculateAsync(string employeeId, int salaryYear, int salaryMonth, string tenantId)
        {
            var results = await CalculateBatchAsync(new List<string> { employeeId }, salaryYear, salaryMonth, tenantId);
            return results.FirstOrDefault();
        }

        public async Task<List<SalaryCalculationResultDto>> CalculateBatchAsync(List<string> employeeIds, int salaryYear, int salaryMonth, string tenantId)
        {
            var results = new List<SalaryCalculationResultDto>();

            if (employeeIds == null || !employeeIds.Any())
                return results;

            var monthStart = new DateTime(salaryYear, salaryMonth, 1);
            var monthEnd = new DateTime(salaryYear, salaryMonth, DateTime.DaysInMonth(salaryYear, salaryMonth));

            var employees = await _context.Employees
                .AsNoTracking()
                .Where(e => employeeIds.Contains(e.Id) && !e.IsDeleted)
                .ToListAsync();

            // Existing Payroll rows for this month, for the "already
            // processed" flag the Review screen needs.
            var existingPayrolls = await _context.Payrolls
                .AsNoTracking()
                .Where(p => employeeIds.Contains(p.EmployeeId)
                    && p.SalaryYear == salaryYear && p.SalaryMonth == salaryMonth && !p.IsDeleted)
                .ToDictionaryAsync(p => p.EmployeeId, p => p);

            foreach (var employeeId in employeeIds)
            {
                var employee = employees.FirstOrDefault(e => e.Id == employeeId);
                var result = new SalaryCalculationResultDto
                {
                    EmployeeId = employeeId,
                    SalaryYear = salaryYear,
                    SalaryMonth = salaryMonth
                };

                if (employee == null)
                {
                    result.CanProcess = false;
                    result.BlockReason = "Employee not found.";
                    results.Add(result);
                    continue;
                }

                result.EmployeeName = $"{employee.FirstName} {employee.LastName}".Trim();
                result.EmployeeCode = employee.EmployeeCode;

                if (existingPayrolls.TryGetValue(employeeId, out var existing))
                {
                    result.AlreadyProcessed = true;
                    result.ExistingPayrollId = existing.Id;
                    result.ExistingPayrollStatus = existing.Status;
                }

                // ---- Salary Structure (latest effective by period end) ----
                var structure = await _context.SalaryStructures
                    .AsNoTracking()
                    .Include(s => s.SalaryDetails)
                        .ThenInclude(d => d.SalaryComponent)
                    .Where(s => s.EmployeeId == employeeId && !s.IsDeleted && s.EffectiveFrom <= monthEnd)
                    .OrderByDescending(s => s.EffectiveFrom)
                    .FirstOrDefaultAsync();

                if (structure == null || structure.SalaryDetails == null || !structure.SalaryDetails.Any())
                {
                    result.CanProcess = false;
                    result.BlockReason = "No salary structure (assignment) found for this employee, effective by this period.";
                    results.Add(result);
                    continue;
                }

                // ---- Employment window within the month ----
                var joiningDate = ((DateTime)employee.JoiningDate).Date;
                var effectiveStart = joiningDate > monthStart ? joiningDate : monthStart;
                var effectiveEnd = monthEnd;

                if (employee.RelievingDate.HasValue && employee.RelievingDate.Value.Date < effectiveEnd)
                    effectiveEnd = employee.RelievingDate.Value.Date;

                if (effectiveStart > monthEnd || effectiveEnd < monthStart || effectiveStart > effectiveEnd)
                {
                    result.CanProcess = false;
                    result.BlockReason = "Employee was not employed during any part of this period (Joining/Relieving Date).";
                    results.Add(result);
                    continue;
                }

                if (joiningDate > monthStart)
                    result.Warnings.Add($"Employee joined on {joiningDate:dd MMM yyyy} - days before joining are excluded from Payable Days.");

                if (employee.RelievingDate.HasValue && employee.RelievingDate.Value.Date <= monthEnd)
                    result.Warnings.Add($"Employee was relieved on {employee.RelievingDate.Value:dd MMM yyyy} - days after relieving are excluded from Payable Days.");

                // ---- Divisor: the calendar days of THIS payroll month (Domain.Helper.PayrollPolicy) - never a hard-coded 30/31,
                //      never the scheduled working days and never read from the attendance policy ----
                var calendarDays = PayrollPolicy.CalendarDays(salaryYear, salaryMonth);
                result.ProrationBasisUsed = (int)SalaryProrationBasis.CalendarDays;
                result.ProrationBasisUsedName = PayrollPolicy.BasisLabel;
                result.TotalDaysInPeriod = calendarDays;
                result.CalendarDays = calendarDays;
                result.FormulaVersion = PayrollPolicy.FormulaVersion;

                // ---- Attendance: one row per date, most-recently-updated
                //      wins (de-duplication - see class remarks #3) ----
                var rawAttendance = await _context.Attendances
                    .AsNoTracking()
                    .Where(a => a.EmployeeId == employeeId
                        && a.Date >= effectiveStart && a.Date <= effectiveEnd
                        && !a.IsDeleted)
                    .Select(a => new { a.Date, a.Status, a.ModifiedOn, a.CreatedOn })
                    .ToListAsync();

                var dedupedAttendance = rawAttendance
                    .GroupBy(a => a.Date.Date)
                    .Select(g => g.OrderByDescending(a => a.ModifiedOn ?? a.CreatedOn).First())
                    .ToList();

                if (rawAttendance.Count > dedupedAttendance.Count)
                {
                    result.Warnings.Add(
                        $"{rawAttendance.Count - dedupedAttendance.Count} duplicate attendance record(s) were found for {dedupedAttendance.Count} date(s) - the most recently updated row per date was used.");
                }

                // ---- Approved Leave (Paid/Unpaid), read directly from
                //      LeaveApplication - NOT from Attendance (see class
                //      remarks #2 for why) ----
                var leaveApplications = await _context.LeaveApplications
                    .AsNoTracking()
                    .Include(l => l.LeaveType)
                    .Where(l => l.EmployeeId == employeeId
                        && l.Status == ApprovalStatus.Approved
                        && !l.IsDeleted
                        && l.FromDate.Date <= effectiveEnd && l.ToDate.Date >= effectiveStart)
                    .ToListAsync();

                // date -> (isPaid, dayValue) - built once so Attendance and
                // Leave never both count the same date (Leave always wins
                // for a date it covers).
                var leaveByDate = new Dictionary<DateTime, (bool IsPaid, decimal DayValue)>();

                foreach (var leave in leaveApplications)
                {
                    var isPaid = leave.LeaveType == null || leave.LeaveType.IsPaid;
                    var overlapStart = leave.FromDate.Date < effectiveStart ? effectiveStart : leave.FromDate.Date;
                    var overlapEnd = leave.ToDate.Date > effectiveEnd ? effectiveEnd : leave.ToDate.Date;

                    if (overlapStart > overlapEnd)
                        continue;

                    var isSingleDayHalf = leave.IsHalfDay && leave.FromDate.Date == leave.ToDate.Date;

                    for (var d = overlapStart; d <= overlapEnd; d = d.AddDays(1))
                    {
                        var dayValue = isSingleDayHalf ? 0.5m : 1m;
                        // A date already covered by another leave application
                        // (shouldn't normally happen - overlapping leave
                        // requests should be prevented by the Leave module)
                        // keeps whichever was recorded first rather than
                        // double-counting.
                        if (!leaveByDate.ContainsKey(d))
                            leaveByDate[d] = (isPaid, dayValue);
                    }
                }

                // Attendance days, paid leave days and unpaid (LOP) days are counted separately, once per date. Leave wins for a date it
                // covers, so one absence is never counted both as leave and as attendance LOP. LOP is never inferred from missing punches.
                decimal presentDays = 0, attendanceLopDays = 0;
                var missPunchDays = 0;
                foreach (var a in dedupedAttendance)
                {
                    var date = a.Date.Date;
                    if (leaveByDate.ContainsKey(date))
                        continue; // Leave takes precedence for this date.

                    if (a.Status == AttendanceStatus.HalfDay)
                    {
                        presentDays += 0.5m;
                        attendanceLopDays += 0.5m;
                    }
                    else if (PresentStatuses.Contains(a.Status))
                        presentDays += 1m;
                    else if (a.Status == AttendanceStatus.Absent || a.Status == AttendanceStatus.UnpaidLeave)
                        attendanceLopDays += 1m;
                    else if (a.Status == AttendanceStatus.MissPunch)
                        missPunchDays++;
                }

                var paidLeaveDays = leaveByDate.Values.Where(v => v.IsPaid).Sum(v => v.DayValue);
                var unpaidLeaveDays = leaveByDate.Values.Where(v => !v.IsPaid).Sum(v => v.DayValue);

                if (dedupedAttendance.Count == 0 && leaveByDate.Count == 0)
                    result.Warnings.Add("No attendance or leave records were found for this period - no LOP was derived. Verify attendance before finalizing.");
                if (missPunchDays > 0)
                    result.Warnings.Add($"{missPunchDays} day(s) are marked Miss Punch and are not treated as LOP until regularized/approved.");

                var pendingLeaves = await _context.LeaveApplications
                    .AsNoTracking()
                    .CountAsync(l => l.EmployeeId == employeeId && l.Status == ApprovalStatus.Pending && !l.IsDeleted
                        && l.FromDate.Date <= effectiveEnd && l.ToDate.Date >= effectiveStart);
                if (pendingLeaves > 0)
                    result.Warnings.Add($"{pendingLeaves} leave request(s) in this period are still pending - pending requests are not treated as approved and do not create LOP.");

                // Joining / exit: J = calendar days of the month outside the employment window. EligibleDays = calendar days - J.
                var joinExitNonPayable = (decimal)((effectiveStart - monthStart).Days + (monthEnd - effectiveEnd).Days);
                var eligibleDays = PayrollPolicy.EligibleDays(joinExitNonPayable, calendarDays);

                // Final LOP days, counted once and capped at the eligible days.
                var lopDays = Math.Min(unpaidLeaveDays + attendanceLopDays, eligibleDays);
                var payableDays = eligibleDays - lopDays;

                result.PresentDays = presentDays;
                result.PaidLeaveDays = paidLeaveDays;
                result.UnpaidLeaveDays = lopDays;   // stored/printed as LOP days (unpaid leave + unpaid absence, once)
                result.LopDays = lopDays;
                result.JoiningExitNonPayableDays = joinExitNonPayable;
                result.EligibleDays = eligibleDays;
                result.PayableDays = payableDays;

                // ---- Prorate the Salary Structure lines ----
                decimal monthlySalary = 0, grossSalary = 0, totalDeductions = 0;

                foreach (var line in structure.SalaryDetails)
                {
                    var isEarning = line.SalaryComponent != null
                        && line.SalaryComponent.ComponentType == SalaryComponentType.Earning;

                    var lineDto = new SalaryCalculationLineDto
                    {
                        SalaryComponentId = line.SalaryComponentId,
                        SalaryComponentName = line.SalaryComponent?.Name ?? "",
                        ComponentType = isEarning ? (int)SalaryComponentType.Earning : (int)SalaryComponentType.Deduction,
                        FullAmount = line.Amount
                    };

                    if (isEarning)
                    {
                        monthlySalary += line.Amount;

                        var split = PayrollPolicy.Split(line.Amount, joinExitNonPayable, lopDays, calendarDays);
                        lineDto.ProratedAmount = split.Payable;
                        lineDto.LopDeduction = split.LopDeduction;
                        lineDto.JoiningExitDeduction = split.JoiningExitDeduction;
                        result.LopDeduction += split.LopDeduction;
                        result.JoiningExitDeduction += split.JoiningExitDeduction;

                        grossSalary += lineDto.ProratedAmount;
                    }
                    else
                    {
                        // Deductions are NOT prorated - flat, same as the
                        // pre-existing behavior (no statutory PF/ESI/PT/TDS
                        // calculation engine exists in this codebase to
                        // recompute them from Payable Days).
                        lineDto.ProratedAmount = line.Amount;
                        totalDeductions += line.Amount;
                    }

                    result.Lines.Add(lineDto);
                }

                // ---- TDS (Taxation module): the employee's monthly TDS for the remaining months of the financial year is deducted as a flat
                //      "TDS" deduction line. Skipped if the structure already carries its own TDS line (never deducted twice). Never blocks payroll:
                //      a missing "TDS" component or a Taxation error only adds a warning. TDS can never take the net below zero. ----
                if (_taxComputationService != null)
                {
                    var structureHasTds = structure.SalaryDetails.Any(d => d.SalaryComponent != null
                        && d.SalaryComponent.ComponentType == SalaryComponentType.Deduction
                        && string.Equals(d.SalaryComponent.Code, "TDS", StringComparison.OrdinalIgnoreCase));
                    if (!structureHasTds)
                    {
                        try
                        {
                            var tds = await _taxComputationService.GetMonthlyTdsAsync(employeeId, monthStart, tenantId);
                            if (tds > 0)
                            {
                                var tdsComponent = await _context.SalaryComponents.AsNoTracking()
                                    .FirstOrDefaultAsync(c => c.TenantId == tenantId && !c.IsDeleted
                                        && c.ComponentType == SalaryComponentType.Deduction && c.Code.ToUpper() == "TDS");
                                if (tdsComponent == null)
                                {
                                    // First TDS ever for this tenant: create the master component once (Deduction, code TDS), so no manual setup is needed.
                                    var created = new SalaryComponent
                                    {
                                        Id = IDManager.GetNewId(new SalaryComponent()), TenantId = tenantId, CreatedBy = "system", CreatedOn = DateTime.UtcNow,
                                        Name = "Income Tax (TDS)", Code = "TDS", ComponentType = SalaryComponentType.Deduction, ComponentCategory = 2,
                                        IsTaxable = false, IncludeInGross = false, IncludeInCtc = false, IsProratable = false, ShowOnPayslip = true, SortOrder = 900
                                    };
                                    _context.SalaryComponents.Add(created);
                                    await _context.SaveChangesAsync();
                                    tdsComponent = created;
                                }
                                {
                                    var tdsAmount = PayrollPolicy.Round(Math.Min(tds, Math.Max(0m, grossSalary - totalDeductions)));
                                    if (tdsAmount < tds)
                                        result.Warnings.Add($"TDS reduced from {tds:N2} to {tdsAmount:N2} because it cannot exceed the net pay.");
                                    if (tdsAmount > 0)
                                    {
                                        result.Lines.Add(new SalaryCalculationLineDto
                                        {
                                            SalaryComponentId = tdsComponent.Id,
                                            SalaryComponentName = tdsComponent.Name ?? "TDS",
                                            ComponentType = (int)SalaryComponentType.Deduction,
                                            FullAmount = tdsAmount,
                                            ProratedAmount = tdsAmount
                                        });
                                        totalDeductions += tdsAmount;
                                        result.Breakdown.Add($"TDS (Taxation module) {tdsAmount:N2} deducted.");
                                    }
                                }
                            }
                        }
                        catch (Exception ex)
                        {
                            result.Warnings.Add($"TDS could not be read from the Taxation module and was not deducted: {ex.Message}");
                        }
                    }
                }

                result.MonthlySalary = monthlySalary;
                result.DailyRate = PayrollPolicy.DailyRate(monthlySalary, calendarDays);
                result.GrossSalary = grossSalary;
                result.TotalDeductions = totalDeductions;
                result.NetSalary = grossSalary - totalDeductions;

                result.Breakdown.Add($"Monthly salary {monthlySalary:N2} / calendar days {calendarDays} = daily rate {result.DailyRate:N2}.");
                result.Breakdown.Add($"Eligible days = {calendarDays} calendar days - {joinExitNonPayable:0.#} joining/exit non-payable = {eligibleDays:0.#}.");
                result.Breakdown.Add($"Present {presentDays:0.#}, paid leave {paidLeaveDays:0.#}, LOP {lopDays:0.#} (unpaid leave {unpaidLeaveDays:0.#} + unpaid absence {attendanceLopDays:0.#}, counted once).");
                result.Breakdown.Add($"Total paid days = {eligibleDays:0.#} - {lopDays:0.#} LOP = {payableDays:0.#}.");
                result.Breakdown.Add($"Joining/exit deduction {result.JoiningExitDeduction:N2}; LOP deduction {result.LopDeduction:N2}; payable earnings {grossSalary:N2}.");

                results.Add(result);
            }

            return results;
        }
    }
}
