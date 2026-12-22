using Application.DTOs.Ess;
using Application.Interfaces.Attendances;
using Application.Interfaces.Ess;
using Domain.Entities;
using Infrastructure;
using Microsoft.EntityFrameworkCore;
using static Domain.Enums.EnumExtensions;

namespace Application.Services.Ess
{
    /// <summary>
    /// ESS attendance calendar. Day classification, holidays, week-offs, approved leave and regularization state come from the existing
    /// <see cref="IAttendanceService.GetCalendarAsync"/> so this screen can never disagree with the rest of the app; this class only adds
    /// per-day punch detail and the month roll-ups.
    /// </summary>
    public class EssAttendanceService : IEssAttendanceService
    {
        private static readonly HashSet<string> Attended = new() { "Present", "Late", "EarlyExit", "WorkFromHome", "OnDuty", "Overtime", "CompOff", "HalfDay" };
        private static readonly HashSet<string> NotWorking = new() { "WeekOff", "Holiday", "None" };

        private readonly ApplicationDbContext _db;
        private readonly IAttendanceService _attendance;
        private readonly IProfileChangeService _profile;

        public EssAttendanceService(ApplicationDbContext db, IAttendanceService attendance, IProfileChangeService profile)
        { _db = db; _attendance = attendance; _profile = profile; }

        private static string? T(TimeSpan? t) => t.HasValue ? $"{(int)t.Value.TotalHours:00}:{t.Value.Minutes:00}" : null;
        private static string? T(DateTime? t) => t.HasValue ? t.Value.ToString("HH:mm") : null;

        public async Task<EssAttendanceCalendarDto> CalendarAsync(string userId, string tenantId, int year, int month, CancellationToken ct = default)
            => await CalendarForEmployeeAsync(await _profile.ResolveEmployeeIdAsync(userId, ct), tenantId, year, month, ct);

        /// <summary>Same calendar for an explicit employee. Callers (HR portal) must have authorised the caller for that employee first.</summary>
        public async Task<EssAttendanceCalendarDto> CalendarForEmployeeAsync(string? empId, string tenantId, int year, int month, CancellationToken ct = default)
        {
            while (month < 1) { month += 12; year--; }
            while (month > 12) { month -= 12; year++; }
            year = Math.Clamp(year, 2000, 2100);
            var res = new EssAttendanceCalendarDto { Year = year, Month = month, MonthName = new DateTime(year, month, 1).ToString("MMMM yyyy"), Today = DateTime.Today.ToString("yyyy-MM-dd") };

            if (string.IsNullOrEmpty(empId)) return res;
            res.HasEmployee = true;

            var cal = await _attendance.GetCalendarAsync(empId, month, year, tenantId);
            var from = new DateTime(year, month, 1); var to = from.AddMonths(1);
            var rows = await _db.Attendances.AsNoTracking()
                .Where(a => a.EmployeeId == empId && a.Date >= from && a.Date < to && !a.IsDeleted)
                .Select(a => new
                {
                    a.Date, a.FirstIn, a.LastOut, a.BreakHours, a.OvertimeHours, a.IsLate, a.IsEarlyExit, a.Remarks, a.Status,
                    ShiftStart = a.Shift != null ? (TimeSpan?)a.Shift.StartTime : null, ShiftEnd = a.Shift != null ? (TimeSpan?)a.Shift.EndTime : null,
                    Grace = a.Shift != null ? a.Shift.GraceInMinutes : 0
                }).ToListAsync(ct);
            var byDate = rows.GroupBy(r => r.Date.Date).ToDictionary(g => g.Key, g => g.First());
            var today = DateTime.Today;

            foreach (var c in cal.OrderBy(x => x.Date))
            {
                byDate.TryGetValue(c.Date.Date, out var a);
                int? lateMin = null;
                if (a != null && a.IsLate && a.FirstIn.HasValue && a.ShiftStart.HasValue)
                {
                    var m = (int)Math.Round((a.FirstIn.Value.TimeOfDay - a.ShiftStart.Value).TotalMinutes);
                    if (m > 0) lateMin = m;
                }
                bool missing = a != null && (c.Status == "MissPunch" || (a.FirstIn.HasValue != a.LastOut.HasValue)
                                             || (a.FirstIn.HasValue && !a.LastOut.HasValue && c.Date.Date < today));
                res.Days.Add(new EssDayDto
                {
                    Date = c.Date.ToString("yyyy-MM-dd"), Day = c.Date.Day, Weekday = c.Date.ToString("ddd"), Status = c.Status,
                    FirstIn = T(c.FirstIn), LastOut = T(c.LastOut), WorkingHours = c.TotalWorkingHours ?? 0,
                    BreakHours = a?.BreakHours ?? 0, OvertimeHours = a?.OvertimeHours ?? 0,
                    IsLate = a?.IsLate ?? false, LateMinutes = lateMin, IsEarlyExit = a?.IsEarlyExit ?? false, MissingPunch = missing,
                    ShiftName = c.ShiftName, ShiftTime = a?.ShiftStart != null ? $"{T(a.ShiftStart)} - {T(a.ShiftEnd)}" : null,
                    RegularizationStatus = c.RegularizationStatus, RegularizationRequestNo = c.RegularizationRequestNumber,
                    IsRegularized = c.IsRegularized, CanRegularize = c.CanRegularize,
                    OriginalFirstIn = T(c.OriginalFirstIn), OriginalLastOut = T(c.OriginalLastOut), Remarks = a?.Remarks
                });
            }

            var d = res.Days;
            var working = d.Where(x => !NotWorking.Contains(x.Status)).ToList();
            res.Kpis = new EssAttendanceKpis
            {
                PresentDays = d.Count(x => Attended.Contains(x.Status)),
                AbsentDays = d.Count(x => x.Status == "Absent"),
                LeaveDays = d.Count(x => x.Status == "Leave"),
                WeekOffDays = d.Count(x => x.Status == "WeekOff"),
                Holidays = d.Count(x => x.Status == "Holiday"),
                LateArrivals = d.Count(x => x.IsLate || x.Status == "Late"),
                OvertimeHours = d.Sum(x => x.OvertimeHours),
            };
            res.Kpis.AttendancePercent = working.Count > 0 ? Math.Round(res.Kpis.PresentDays * 100m / working.Count, 1) : 0;

            var worked = d.Where(x => x.WorkingHours > 0).ToList();
            res.Insights = new EssAttendanceInsights
            {
                WorkingDays = working.Count,
                TotalWorkingHours = worked.Sum(x => x.WorkingHours),
                AvgDailyHours = worked.Count > 0 ? Math.Round(worked.Sum(x => x.WorkingHours) / worked.Count, 2) : 0,
                LateDays = res.Kpis.LateArrivals,
                EarlyDepartureDays = d.Count(x => x.IsEarlyExit || x.Status == "EarlyExit"),
                OvertimeHours = res.Kpis.OvertimeHours,
                MissingPunchDays = d.Count(x => x.MissingPunch),
                PendingRegularization = d.Count(x => x.RegularizationStatus == "Pending" || x.RegularizationStatus == "Returned")
            };
            return res;
        }

        public async Task<List<EssTrendPoint>> TrendAsync(string userId, string tenantId, int months, CancellationToken ct = default)
            => await TrendForEmployeeAsync(await _profile.ResolveEmployeeIdAsync(userId, ct), tenantId, months, ct);

        public async Task<List<EssTrendPoint>> TrendForEmployeeAsync(string? empId, string tenantId, int months, CancellationToken ct = default)
        {
            months = Math.Clamp(months, 1, 12);
            var list = new List<EssTrendPoint>();
            if (string.IsNullOrEmpty(empId)) return list;
            for (int i = months - 1; i >= 0; i--)
            {
                var m = DateTime.Today.AddMonths(-i);
                var cal = await _attendance.GetCalendarAsync(empId, m.Month, m.Year, tenantId);
                var working = cal.Count(x => !NotWorking.Contains(x.Status));
                var present = cal.Count(x => Attended.Contains(x.Status));
                list.Add(new EssTrendPoint { Label = m.ToString("MMM"), PresentDays = present, Percent = working > 0 ? Math.Round(present * 100m / working, 1) : 0 });
            }
            return list;
        }
    }
}
