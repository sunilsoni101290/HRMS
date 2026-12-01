using Application.DTOs.Overtime;
using Application.Interfaces.Overtime;
using Domain.Entities;
using Domain.Helper;
using Infrastructure;
using Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using static Domain.Enums.EnumExtensions;

namespace Application.Services.Overtime
{
    // Centralized OT calculation. Reuses the existing attendance data
    // (Attendance.FirstIn/LastOut + AttendanceLog punches), Shift
    // (MinimumWorkingMinutes = scheduled working minutes), WeekOff,
    // HolidayGroupDetail and approved LeaveApplication - it does NOT change
    // any existing attendance rule or stored attendance value.
    public class OvertimeCalculationService : IOvertimeCalculationService
    {
        private readonly ApplicationDbContext _db;
        private readonly IOvertimePolicyService _policyService;

        public OvertimeCalculationService(ApplicationDbContext db, IOvertimePolicyService policyService)
        {
            _db = db;
            _policyService = policyService;
        }

        #region Public API

        public async Task<OvertimeWeeklyDto> CalculateWeekAsync(string employeeId, DateTime anyDateInWeek, string tenantId)
        {
            var list = await ComputeAsync(tenantId, anyDateInWeek, new[] { employeeId }, null, null, persist: false, actingUserId: null);
            return list.FirstOrDefault()?.Week ?? await EmptyWeekAsync(employeeId, anyDateInWeek, tenantId);
        }

        public async Task<OvertimeWeeklyDto> RefreshWeekAsync(string employeeId, DateTime anyDateInWeek, string tenantId, string? actingUserId)
        {
            var list = await ComputeAsync(tenantId, anyDateInWeek, new[] { employeeId }, null, null, persist: true, actingUserId);
            return list.FirstOrDefault()?.Week ?? await EmptyWeekAsync(employeeId, anyDateInWeek, tenantId);
        }

        public async Task<List<OvertimeWeeklyDto>> GetWeeklySummaryAsync(string tenantId, DateTime anyDateInWeek,
            string? departmentId, string? search, string? employeeId, bool persist, string? actingUserId)
        {
            var ids = string.IsNullOrEmpty(employeeId) ? null : new[] { employeeId };
            var list = await ComputeAsync(tenantId, anyDateInWeek, ids, departmentId, search, persist, actingUserId);
            return list.Select(x => x.Week).OrderBy(x => x.EmployeeCode).ToList();
        }

        public async Task<List<OvertimeDailyDto>> GetDailyReportAsync(string tenantId, DateTime fromDate, DateTime toDate,
            string? departmentId, string? search, string? employeeId)
        {
            if (toDate < fromDate) (fromDate, toDate) = (toDate, fromDate);
            if ((toDate - fromDate).TotalDays > 92) throw new Exception("Daily OT report supports a maximum range of 92 days.");

            var policyProbe = await _policyService.GetEffectiveAsync(tenantId, null, fromDate);
            var result = new List<OvertimeDailyDto>();
            // Walk week by week so the weekly eligibility cap is applied consistently.
            var cursor = OvertimeMath.GetWeek(fromDate, (DayOfWeek)policyProbe.WeekStartDay).start;
            var ids = string.IsNullOrEmpty(employeeId) ? null : new[] { employeeId };
            while (cursor <= toDate)
            {
                var weeks = await ComputeAsync(tenantId, cursor, ids, departmentId, search, persist: false, actingUserId: null);
                foreach (var w in weeks)
                    result.AddRange(w.Week.Days.Where(d => d.Date >= fromDate.Date && d.Date <= toDate.Date
                        && (d.ActualWorkedHours > 0 || d.RequestedOtHours > 0 || d.DailyOtCandidateHours > 0)));
                cursor = cursor.AddDays(7);
            }
            return result.OrderBy(d => d.Date).ThenBy(d => d.EmployeeCode).ToList();
        }

        #endregion

        #region Core computation

        private class EmpWeek { public OvertimeWeeklyDto Week = new(); public Dictionary<string, (decimal actual, decimal payable, decimal excess)> Alloc = new(); }

        private async Task<List<EmpWeek>> ComputeAsync(string tenantId, DateTime anyDate, string[]? employeeIds,
            string? departmentId, string? search, bool persist, string? actingUserId)
        {
            // ---- policy (tenant-wide week boundary; company overrides apply to the other flags per employee)
            var basePolicy = await _policyService.GetEffectiveAsync(tenantId, null, anyDate);
            var (weekStart, weekEnd) = OvertimeMath.GetWeek(anyDate, (DayOfWeek)basePolicy.WeekStartDay);

            // ---- employees in scope
            var empQuery = _db.Employees.AsNoTracking()
                .Include(e => e.Department).Include(e => e.Designation)
                .Where(e => e.TenantId == tenantId && !e.IsDeleted && e.IsActive);
            if (employeeIds != null) empQuery = empQuery.Where(e => employeeIds.Contains(e.Id));
            if (!string.IsNullOrWhiteSpace(departmentId)) empQuery = empQuery.Where(e => e.DepartmentId == departmentId);
            if (!string.IsNullOrWhiteSpace(search))
            {
                var t = search.Trim();
                empQuery = empQuery.Where(e => (e.FirstName + " " + e.LastName).Contains(t) || e.EmployeeCode.Contains(t));
            }
            var employees = await empQuery.ToListAsync();
            if (employees.Count == 0) return new List<EmpWeek>();
            var empIds = employees.Select(e => e.Id).ToList();

            // ---- bulk loads for the whole week (no N+1)
            var attendances = await _db.Attendances.AsNoTracking()
                .Include(a => a.Shift).Include(a => a.Logs)
                .Where(a => a.TenantId == tenantId && !a.IsDeleted && empIds.Contains(a.EmployeeId)
                            && a.Date >= weekStart && a.Date <= weekEnd)
                .ToListAsync();

            var mappings = await _db.EmployeeShiftMappings.AsNoTracking().Include(m => m.Shift)
                .Where(m => empIds.Contains(m.EmployeeId) && !m.IsDeleted && m.EffectiveFrom <= weekEnd
                            && (m.EffectiveTo == null || m.EffectiveTo >= weekStart))
                .ToListAsync();
            var defaultShift = await _db.Shifts.AsNoTracking()
                .FirstOrDefaultAsync(s => s.TenantId == tenantId && !s.IsDeleted && s.IsDefaultShift);

            var weekOffConfigs = await _db.WeekOffs.AsNoTracking().Include(w => w.Occurrences)
                .Where(w => w.TenantId == tenantId).ToListAsync();
            var weekOffDates = WeekOffCalculator.GetWeekOffDatesInRange(weekStart, weekEnd, weekOffConfigs);

            var holidayDates = (await _db.HolidayGroupDetails.AsNoTracking()
                .Where(h => h.TenantId == tenantId && h.HolidayDate >= weekStart && h.HolidayDate <= weekEnd)
                .Select(h => h.HolidayDate.Date).ToListAsync()).ToHashSet();

            var leaves = await _db.LeaveApplications.AsNoTracking()
                .Where(l => empIds.Contains(l.EmployeeId) && l.Status == ApprovalStatus.Approved
                            && l.FromDate <= weekEnd && l.ToDate >= weekStart)
                .ToListAsync();

            var requests = await _db.OvertimeRequests
                .Where(r => r.TenantId == tenantId && !r.IsDeleted && empIds.Contains(r.EmployeeId)
                            && r.OtDate >= weekStart && r.OtDate <= weekEnd
                            && (r.Status == OvertimeRequestStatus.Pending || r.Status == OvertimeRequestStatus.Approved
                                || r.Status == OvertimeRequestStatus.Completed))
                .ToListAsync();

            var companyPolicies = new Dictionary<string, OvertimePolicyDto>();
            async Task<OvertimePolicyDto> PolicyFor(string companyId)
            {
                if (!companyPolicies.TryGetValue(companyId ?? "", out var p))
                {
                    p = await _policyService.GetEffectiveAsync(tenantId, companyId, weekEnd);
                    companyPolicies[companyId ?? ""] = p;
                }
                return p;
            }

            var existingSummaries = persist
                ? await _db.OvertimeWeeklySummaries.Where(s => empIds.Contains(s.EmployeeId) && s.WeekStartDate == weekStart).ToListAsync()
                : new List<OvertimeWeeklySummary>();

            var output = new List<EmpWeek>();
            var today = DateTime.Today;

            foreach (var emp in employees)
            {
                var policy = await PolicyFor(emp.CompanyId);
                var ew = new EmpWeek();
                var w = ew.Week;
                w.EmployeeId = emp.Id; w.EmployeeCode = emp.EmployeeCode; w.EmployeeName = OvertimeAccess.FullName(emp);
                w.DepartmentName = emp.Department?.Name; w.DesignationName = emp.Designation?.Name;
                w.WeekStartDate = weekStart; w.WeekEndDate = weekEnd; w.WeeklyStandardHours = policy.WeeklyStandardHours;

                decimal scheduled = 0, worked = 0, candidateTotal = 0, requestedTotal = 0, approvedTotal = 0,
                        actualOtTotal = 0, pendingTotal = 0, dailyPayableTotal = 0;
                var perRequestDaily = new List<(OvertimeRequest req, decimal alloc, decimal candidate, decimal excess)>();

                for (var day = weekStart; day <= weekEnd; day = day.AddDays(1))
                {
                    var empLeaves = leaves.Where(l => l.EmployeeId == emp.Id && l.FromDate.Date <= day && l.ToDate.Date >= day).ToList();
                    var fullLeave = empLeaves.Any(l => !l.IsHalfDay);
                    var halfLeave = empLeaves.Any(l => l.IsHalfDay);

                    // Duplicate attendance rows for one day: keep the best-verified, latest one.
                    var dayAtt = attendances.Where(a => a.EmployeeId == emp.Id && a.Date.Date == day)
                        .OrderByDescending(a => a.FirstIn != null && a.LastOut != null)
                        .ThenByDescending(a => a.ModifiedOn ?? a.CreatedOn).ToList();
                    var att = dayAtt.FirstOrDefault();

                    var shift = att?.Shift
                        ?? mappings.Where(m => m.EmployeeId == emp.Id && m.EffectiveFrom <= day && (m.EffectiveTo == null || m.EffectiveTo >= day))
                                   .OrderByDescending(m => m.EffectiveFrom).Select(m => m.Shift).FirstOrDefault()
                        ?? defaultShift;

                    var kind = holidayDates.Contains(day) ? OtDayKind.Holiday
                             : weekOffDates.Contains(day) ? OtDayKind.WeekOff : OtDayKind.WorkingDay;

                    var row = new OvertimeDailyDto
                    {
                        EmployeeId = emp.Id, EmployeeCode = emp.EmployeeCode, EmployeeName = w.EmployeeName,
                        DepartmentName = w.DepartmentName, Date = day, ShiftName = shift?.Name,
                        DayTypeName = kind == OtDayKind.Holiday ? "Holiday" : kind == OtDayKind.WeekOff ? "Weekly Off" : "Working Day",
                        FirstIn = att?.FirstIn, LastOut = att?.LastOut
                    };

                    // Scheduled hours for the week (working days only, minus leave).
                    if (shift != null && kind == OtDayKind.WorkingDay && !fullLeave)
                    {
                        var sched = OvertimeMath.ScheduledWorking(shift.StartTime, shift.EndTime, shift.MinimumWorkingMinutes);
                        if (halfLeave) sched /= 2;
                        scheduled += OvertimeMath.ToHours(sched);
                    }

                    OtDayResult? res = null;
                    if (shift != null && att != null)
                    {
                        var verified = att.FirstIn != null && att.LastOut != null
                            && att.Status != AttendanceStatus.MissPunch && att.Status != AttendanceStatus.Absent;
                        res = OvertimeMath.ComputeDay(new OtDayInput
                        {
                            Date = day, ShiftStart = shift.StartTime, ShiftEnd = shift.EndTime,
                            ScheduledWorkingMinutes = shift.MinimumWorkingMinutes,
                            FirstIn = att.FirstIn, LastOut = att.LastOut,
                            PunchedGapMinutes = PunchedGapMinutes(att),
                            DayKind = kind, IsVerified = verified,
                            ExcludeUnpaidBreaks = policy.ExcludeUnpaidBreaks, AllowPreShiftOt = policy.AllowPreShiftOt
                        });
                        row.IsVerified = res.Verified;
                        row.ScheduledWorkingHours = res.ScheduledHours;
                        row.UnpaidBreakHours = res.BreakHours;
                        row.ActualWorkedHours = res.ActualWorkedHours;
                        row.Note = res.Note ?? (dayAtt.Count > 1 ? "Duplicate attendance records found - latest verified record used." : null);
                    }
                    else if (att == null) row.Note = kind == OtDayKind.WorkingDay && !fullLeave ? "No attendance." : null;
                    else row.Note = "No shift assigned.";

                    // Which day types count towards weekly worked / OT.
                    bool dayEligible = kind == OtDayKind.WorkingDay
                        || (kind == OtDayKind.WeekOff && policy.AllowOtOnWeekOff)
                        || (kind == OtDayKind.Holiday && policy.AllowOtOnHoliday);

                    var candidate = res != null && res.Verified && dayEligible ? res.OtCandidateHours : 0m;
                    if (res != null && res.Verified && !dayEligible && res.OtCandidateHours > 0)
                        row.Note = "Weekly-off/holiday hours are not OT under the current policy (see Comp Off).";
                    row.DailyOtCandidateHours = candidate;
                    if (res != null && res.Verified && dayEligible) worked += res.ActualWorkedHours;

                    // Requests for the day.
                    var dayReqs = requests.Where(r => r.EmployeeId == emp.Id && r.OtDate.Date == day)
                                          .OrderBy(r => r.PlannedStart).ThenBy(r => r.CreatedOn).ToList();
                    row.RequestedOtHours = dayReqs.Sum(r => r.RequestedHours);
                    row.PendingOtHours = dayReqs.Where(r => r.Status == OvertimeRequestStatus.Pending).Sum(r => r.RequestedHours);
                    var approvedReqs = dayReqs.Where(r => r.Status == OvertimeRequestStatus.Approved || r.Status == OvertimeRequestStatus.Completed).ToList();
                    row.ApprovedOtHours = approvedReqs.Sum(r => r.ApprovedHours);

                    var allocs = OvertimeMath.AllocateDay(candidate, approvedReqs.Select(r => r.ApprovedHours).ToList());
                    row.PayableOtHours = allocs.Sum();
                    row.UnapprovedExcessHours = OvertimeMath.Round2(Math.Max(0m, candidate - row.ApprovedOtHours));
                    for (var i = 0; i < approvedReqs.Count; i++)
                        perRequestDaily.Add((approvedReqs[i], allocs[i], candidate, i == approvedReqs.Count - 1 ? row.UnapprovedExcessHours : 0m));

                    if (approvedReqs.Count > 0) actualOtTotal += candidate;
                    candidateTotal += candidate; requestedTotal += row.RequestedOtHours; approvedTotal += row.ApprovedOtHours;
                    pendingTotal += row.PendingOtHours; dailyPayableTotal += row.PayableOtHours;
                    w.Days.Add(row);
                }

                var rec = OvertimeMath.ReconcileWeek(worked, policy.WeeklyStandardHours, dailyPayableTotal,
                    policy.WeeklyEligibilityMode == (int)OvertimeWeeklyEligibilityMode.CapAtWeeklyExcess);

                // Spread the weekly cap over requests chronologically so the
                // per-request Payable adds up to the weekly payable exactly.
                var remainingPayable = rec.PayableOt;
                foreach (var (req, alloc, candidate, excess) in perRequestDaily.OrderBy(x => x.req.OtDate).ThenBy(x => x.req.PlannedStart))
                {
                    var p = Math.Min(alloc, remainingPayable);
                    remainingPayable = OvertimeMath.Round2(remainingPayable - p);
                    ew.Alloc[req.Id] = (alloc, OvertimeMath.Round2(p), excess);
                }
                foreach (var d in w.Days)
                {
                    var dayPayable = perRequestDaily.Where(x => x.req.OtDate.Date == d.Date)
                        .Sum(x => ew.Alloc.TryGetValue(x.req.Id, out var a) ? a.payable : 0m);
                    d.PayableOtHours = OvertimeMath.Round2(dayPayable);
                }

                w.ScheduledWorkingHours = OvertimeMath.Round2(scheduled);
                w.ActualWorkedHours = rec.WeeklyWorked;
                w.WeeklyOtExcess = rec.WeeklyExcess;
                w.DailyOtCandidate = OvertimeMath.Round2(candidateTotal);
                w.RequestedOt = OvertimeMath.Round2(requestedTotal);
                w.ApprovedOt = OvertimeMath.Round2(approvedTotal);
                w.ActualOt = OvertimeMath.Round2(actualOtTotal);
                w.PendingOt = OvertimeMath.Round2(pendingTotal);
                w.PayableOt = rec.PayableOt;
                w.ReconciliationNote = rec.Note;

                if (persist)
                {
                    var summary = existingSummaries.FirstOrDefault(s => s.EmployeeId == emp.Id);
                    if (summary != null && summary.IsFinalized)
                    {
                        // Locked week: expose the stored (paid-basis) figures.
                        w.IsFinalized = true; w.PayableOt = summary.PayableOt; w.ReconciliationNote = summary.ReconciliationNote;
                    }
                    else
                    {
                        if (summary == null)
                        {
                            summary = new OvertimeWeeklySummary
                            {
                                Id = IDManager.GetNewId(new OvertimeWeeklySummary()), TenantId = tenantId, EmployeeId = emp.Id,
                                WeekStartDate = weekStart, CreatedBy = actingUserId ?? "System", CreatedOn = DateTime.UtcNow
                            };
                            _db.OvertimeWeeklySummaries.Add(summary);
                        }
                        else { summary.ModifiedBy = actingUserId; summary.ModifiedOn = DateTime.UtcNow; }
                        summary.WeekEndDate = weekEnd;
                        summary.ScheduledWorkingHours = w.ScheduledWorkingHours; summary.ActualWorkedHours = w.ActualWorkedHours;
                        summary.WeeklyStandardHours = w.WeeklyStandardHours; summary.WeeklyOtExcess = w.WeeklyOtExcess;
                        summary.DailyOtCandidate = w.DailyOtCandidate; summary.RequestedOt = w.RequestedOt;
                        summary.ApprovedOt = w.ApprovedOt; summary.ActualOt = w.ActualOt; summary.PayableOt = w.PayableOt;
                        summary.PendingOt = w.PendingOt; summary.ReconciliationNote = Trunc(w.ReconciliationNote, 400);
                        summary.CalculatedOn = DateTime.UtcNow;

                        // Write verified hours back to requests (never finalised / payroll-included ones).
                        foreach (var req in requests.Where(r => r.EmployeeId == emp.Id && !r.IsFinalized && r.PayrollId == null
                                     && (r.Status == OvertimeRequestStatus.Approved || r.Status == OvertimeRequestStatus.Completed)))
                        {
                            if (!ew.Alloc.TryGetValue(req.Id, out var a)) continue;
                            var dayVerified = w.Days.First(d => d.Date == req.OtDate.Date).IsVerified;
                            req.ActualOtHours = dayVerified ? a.actual : 0m;
                            req.PayableHours = dayVerified ? a.payable : 0m;
                            req.UnapprovedExcessHours = dayVerified ? a.excess : 0m;
                            req.VerifiedOn = DateTime.UtcNow; req.VerifiedBy = actingUserId ?? "System";
                            req.Status = dayVerified && req.OtDate.Date < today ? OvertimeRequestStatus.Completed : OvertimeRequestStatus.Approved;
                            req.ModifiedOn = DateTime.UtcNow; req.ModifiedBy = actingUserId;
                        }
                    }
                }
                output.Add(ew);
            }

            if (persist) await _db.SaveChangesAsync();
            return output;
        }

        // Out->next In gaps and BreakOut->BreakIn gaps (duplicate punches ignored).
        private static int PunchedGapMinutes(Attendance att)
        {
            if (att.Logs == null || att.Logs.Count == 0) return 0;
            var logs = att.Logs.Where(l => !l.IsDeleted)
                .GroupBy(l => new { l.PunchTime, l.PunchType }).Select(g => g.First())
                .OrderBy(l => l.PunchTime).ToList();

            double total = 0;
            DateTime? outAt = null, breakOutAt = null;
            foreach (var l in logs)
            {
                switch (l.PunchType)
                {
                    case PunchType.Out: outAt = l.PunchTime; break;
                    case PunchType.In:
                        if (outAt != null) { total += (l.PunchTime - outAt.Value).TotalMinutes; outAt = null; }
                        break;
                    case PunchType.BreakOut: breakOutAt = l.PunchTime; break;
                    case PunchType.BreakIn:
                        if (breakOutAt != null) { total += (l.PunchTime - breakOutAt.Value).TotalMinutes; breakOutAt = null; }
                        break;
                }
            }
            return (int)Math.Max(0, Math.Floor(total));
        }

        private async Task<OvertimeWeeklyDto> EmptyWeekAsync(string employeeId, DateTime anyDate, string tenantId)
        {
            var policy = await _policyService.GetEffectiveAsync(tenantId, null, anyDate);
            var (s, e) = OvertimeMath.GetWeek(anyDate, (DayOfWeek)policy.WeekStartDay);
            return new OvertimeWeeklyDto { EmployeeId = employeeId, WeekStartDate = s, WeekEndDate = e, WeeklyStandardHours = policy.WeeklyStandardHours };
        }

        private static string? Trunc(string? v, int n) => v == null ? null : (v.Length <= n ? v : v.Substring(0, n));

        #endregion
    }
}
