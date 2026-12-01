using System;
using System.Collections.Generic;
using System.Linq;

namespace Application.Services.Overtime
{
    public enum OtDayKind { WorkingDay = 1, WeekOff = 2, Holiday = 3 }

    public class OtDayInput
    {
        public DateTime Date { get; set; }
        public TimeSpan ShiftStart { get; set; }
        public TimeSpan ShiftEnd { get; set; }
        // Shift.MinimumWorkingMinutes (existing config) - the scheduled WORKING
        // minutes (break excluded). 0/unset => shift span is used.
        public int ScheduledWorkingMinutes { get; set; }
        public DateTime? FirstIn { get; set; }
        public DateTime? LastOut { get; set; }
        // Minutes the employee was actually punched out (BreakOut->BreakIn and
        // Out->next In gaps). 0 when no break punches exist.
        public int PunchedGapMinutes { get; set; }
        public OtDayKind DayKind { get; set; } = OtDayKind.WorkingDay;
        // false for Absent/Leave/MissPunch/duplicate/unverified days.
        public bool IsVerified { get; set; } = true;
        public bool ExcludeUnpaidBreaks { get; set; } = true;
        public bool AllowPreShiftOt { get; set; }
    }

    public class OtDayResult
    {
        public bool Verified { get; set; }
        public string? Note { get; set; }
        public int ScheduledWorkingMinutes { get; set; }
        public int UnpaidBreakMinutes { get; set; }
        public int ActualWorkedMinutes { get; set; }
        public int OtCandidateMinutes { get; set; }
        public decimal ScheduledHours => OvertimeMath.ToHours(ScheduledWorkingMinutes);
        public decimal BreakHours => OvertimeMath.ToHours(UnpaidBreakMinutes);
        public decimal ActualWorkedHours => OvertimeMath.ToHours(ActualWorkedMinutes);
        public decimal OtCandidateHours => OvertimeMath.ToHours(OtCandidateMinutes);
    }

    public class OtWeekReconciliation
    {
        public decimal WeeklyWorked { get; set; }
        public decimal WeeklyStandard { get; set; }
        public decimal WeeklyExcess { get; set; }
        public decimal DailyPayableTotal { get; set; }
        public decimal PayableOt { get; set; }
        public string Note { get; set; } = string.Empty;
    }

    // All OT arithmetic lives here as pure, side-effect-free functions so the
    // single centralized OvertimeCalculationService (and the unit tests) share
    // one implementation. Minutes are integers internally; hours are rounded
    // to 2 dp (AwayFromZero) only at the edge.
    public static class OvertimeMath
    {
        public static decimal ToHours(int minutes)
            => Math.Round(minutes / 60m, 2, MidpointRounding.AwayFromZero);

        public static decimal Round2(decimal v)
            => Math.Round(v, 2, MidpointRounding.AwayFromZero);

        // Shift window for the attendance date; end rolls to next day for
        // overnight shifts (End <= Start).
        public static (DateTime start, DateTime end) ShiftWindow(DateTime date, TimeSpan start, TimeSpan end)
        {
            var s = date.Date + start;
            var e = date.Date + end;
            if (end <= start) e = e.AddDays(1);
            return (s, e);
        }

        public static int ShiftSpanMinutes(TimeSpan start, TimeSpan end)
        {
            var (s, e) = ShiftWindow(DateTime.Today, start, end);
            return (int)(e - s).TotalMinutes;
        }

        // Scheduled WORKING minutes using the existing shift break config:
        // Shift.MinimumWorkingMinutes when set, otherwise the whole span.
        public static int ScheduledWorking(TimeSpan start, TimeSpan end, int minimumWorkingMinutes)
        {
            var span = ShiftSpanMinutes(start, end);
            return minimumWorkingMinutes > 0 ? Math.Min(minimumWorkingMinutes, span) : span;
        }

        // Break implied by the shift definition (span - scheduled working).
        public static int ImpliedBreak(TimeSpan start, TimeSpan end, int minimumWorkingMinutes)
            => Math.Max(0, ShiftSpanMinutes(start, end) - ScheduledWorking(start, end, minimumWorkingMinutes));

        public static OtDayResult ComputeDay(OtDayInput d)
        {
            var r = new OtDayResult();

            // WeekOff/Holiday have no scheduled working time: every verified
            // worked hour is a candidate (payability is a separate policy gate).
            r.ScheduledWorkingMinutes = d.DayKind == OtDayKind.WorkingDay
                ? ScheduledWorking(d.ShiftStart, d.ShiftEnd, d.ScheduledWorkingMinutes) : 0;

            if (!d.IsVerified) { r.Note = "Attendance not verified (absent, leave or missing punch)."; return r; }
            if (d.FirstIn == null || d.LastOut == null) { r.Note = "Missing punch - clock-in or clock-out absent."; return r; }
            if (d.LastOut <= d.FirstIn) { r.Note = "Invalid punches - clock-out is not after clock-in."; return r; }

            r.Verified = true;
            var grossMinutes = (int)Math.Floor((d.LastOut.Value - d.FirstIn.Value).TotalMinutes);

            // Unpaid break: actual punched gaps win; otherwise the break implied
            // by the shift is deducted once, and only when the employee stayed
            // beyond the scheduled working minutes (the break window must then
            // have been crossed). Never both -> the same break is not subtracted twice.
            var breakMin = 0;
            if (d.ExcludeUnpaidBreaks)
            {
                if (d.PunchedGapMinutes > 0)
                    breakMin = Math.Min(d.PunchedGapMinutes, grossMinutes);
                else if (d.DayKind == OtDayKind.WorkingDay && grossMinutes > r.ScheduledWorkingMinutes)
                    breakMin = Math.Min(ImpliedBreak(d.ShiftStart, d.ShiftEnd, d.ScheduledWorkingMinutes), grossMinutes);
            }
            r.UnpaidBreakMinutes = breakMin;
            r.ActualWorkedMinutes = Math.Max(0, grossMinutes - breakMin);

            // Candidate OT: time before the shift start is not OT unless allowed.
            var otFrom = d.FirstIn.Value;
            if (d.DayKind == OtDayKind.WorkingDay && !d.AllowPreShiftOt)
            {
                var (shiftStart, _) = ShiftWindow(d.Date, d.ShiftStart, d.ShiftEnd);
                if (otFrom < shiftStart) otFrom = shiftStart;
            }
            var otGross = (int)Math.Floor(Math.Max(0, (d.LastOut.Value - otFrom).TotalMinutes));
            var otWorked = Math.Max(0, otGross - breakMin);
            r.OtCandidateMinutes = Math.Max(0, otWorked - r.ScheduledWorkingMinutes);
            return r;
        }

        // Week containing `date` for the configured week-start day.
        public static (DateTime start, DateTime end) GetWeek(DateTime date, DayOfWeek weekStart = DayOfWeek.Monday)
        {
            var diff = ((int)date.DayOfWeek - (int)weekStart + 7) % 7;
            var start = date.Date.AddDays(-diff);
            return (start, start.AddDays(6));
        }

        // Payable = Min(Approved, VerifiedActual); never negative.
        public static decimal Payable(decimal approved, decimal verifiedActual)
            => Round2(Math.Max(0m, Math.Min(approved, verifiedActual)));

        // Allocate one day's verified OT across that day's approved requests
        // (in the given order) so the same hour is never paid twice.
        public static List<decimal> AllocateDay(decimal verifiedCandidate, IList<decimal> approvedPerRequest)
        {
            var remaining = Math.Max(0m, verifiedCandidate);
            var res = new List<decimal>();
            foreach (var a in approvedPerRequest)
            {
                var p = Payable(a, remaining);
                res.Add(p);
                remaining = Round2(remaining - p);
            }
            return res;
        }

        // Reconcile daily-OT payable with the weekly 45h rule. Daily and weekly
        // values are kept separate; they are never added together.
        public static OtWeekReconciliation ReconcileWeek(decimal weeklyWorked, decimal weeklyStandard,
            decimal dailyPayableTotal, bool capAtWeeklyExcess)
        {
            var excess = Round2(Math.Max(0m, weeklyWorked - weeklyStandard));
            var payable = dailyPayableTotal;
            string note;
            if (capAtWeeklyExcess && dailyPayableTotal > excess)
            {
                payable = excess;
                note = $"Daily payable {dailyPayableTotal:0.00}h capped at weekly excess {excess:0.00}h (worked {weeklyWorked:0.00}h vs standard {weeklyStandard:0.00}h).";
            }
            else if (capAtWeeklyExcess)
                note = $"Daily payable {dailyPayableTotal:0.00}h is within weekly excess {excess:0.00}h; no cap applied.";
            else
                note = $"Weekly eligibility not enforced (Daily-only mode); weekly excess {excess:0.00}h shown for information.";

            return new OtWeekReconciliation
            {
                WeeklyWorked = Round2(weeklyWorked),
                WeeklyStandard = weeklyStandard,
                WeeklyExcess = excess,
                DailyPayableTotal = Round2(dailyPayableTotal),
                PayableOt = Round2(payable),
                Note = note
            };
        }

        // Two OT windows overlap (supports overnight: end <= start rolls a day).
        public static bool Overlaps(DateTime date, TimeSpan s1, TimeSpan e1, TimeSpan s2, TimeSpan e2)
        {
            var (a1, b1) = ShiftWindow(date, s1, e1);
            var (a2, b2) = ShiftWindow(date, s2, e2);
            return a1 < b2 && a2 < b1;
        }

        public static decimal PlannedHours(TimeSpan start, TimeSpan end)
        {
            var (s, e) = ShiftWindow(DateTime.Today, start, end);
            return Round2((decimal)(e - s).TotalMinutes / 60m);
        }
    }
}
