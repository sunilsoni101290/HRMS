using Application.Services.Overtime;
using FluentAssertions;
using Xunit;

namespace APP.Tests.OvertimeTests
{
    public class OvertimeMathTests
    {
        // Policy shift used throughout: 09:00-18:00 (9h span), scheduled working 480 min (1h unpaid break implied).
        private static readonly TimeSpan S = new(9, 0, 0), E = new(18, 0, 0);
        private const int Work = 480;
        private static readonly DateTime Mon = new(2026, 11, 16);   // a Monday

        private static OtDayResult Day(DateTime date, string? inT, string? outT, int punchedGap = 0,
            OtDayKind kind = OtDayKind.WorkingDay, bool verified = true, bool allowPre = false,
            TimeSpan? s = null, TimeSpan? e = null, int work = Work, int outDayOffset = 0)
        {
            DateTime? fi = inT == null ? null : date.Date.Add(TimeSpan.Parse(inT));
            DateTime? lo = outT == null ? null : date.Date.AddDays(outDayOffset).Add(TimeSpan.Parse(outT));
            return OvertimeMath.ComputeDay(new OtDayInput
            {
                Date = date, ShiftStart = s ?? S, ShiftEnd = e ?? E, ScheduledWorkingMinutes = work,
                FirstIn = fi, LastOut = lo, PunchedGapMinutes = punchedGap, DayKind = kind,
                IsVerified = verified, ExcludeUnpaidBreaks = true, AllowPreShiftOt = allowPre
            });
        }

        // ---- Spec example: 09:00-20:00, 1h unpaid break -> worked 10h, OT 2h (break not subtracted twice)
        [Fact]
        public void SpecExample_DailyOt_IsTwoHours()
        {
            var r = Day(Mon, "09:00", "20:00");
            r.ActualWorkedHours.Should().Be(10.00m);
            r.BreakHours.Should().Be(1.00m);
            r.ScheduledHours.Should().Be(8.00m);
            r.OtCandidateHours.Should().Be(2.00m);
        }

        [Fact] // case 4: OT only after scheduled shift completes
        public void NoOt_WhenLeavingAtShiftEnd()
        {
            var r = Day(Mon, "09:00", "18:00");
            r.ActualWorkedHours.Should().Be(8.00m);
            r.OtCandidateHours.Should().Be(0m);
        }

        [Fact] // early arrival is not OT unless policy allows
        public void EarlyArrival_NotCountedAsOt()
        {
            var r = Day(Mon, "07:00", "19:00");   // 2h early + 1h after shift end
            r.ActualWorkedHours.Should().Be(11.00m);         // all attended time counts as worked
            r.OtCandidateHours.Should().Be(1.00m);           // OT window starts at 09:00: (10h - 1h break) - 8h
        }

        [Fact]
        public void EarlyArrival_CountedWhenPolicyAllows()
        {
            var r = Day(Mon, "07:00", "19:00", allowPre: true);
            r.ActualWorkedHours.Should().Be(11.00m);         // 12h - 1h break
            r.OtCandidateHours.Should().Be(3.00m);
        }

        [Fact] // late arrival + late departure
        public void LateArrival_LateDeparture_FormulaHolds()
        {
            var r = Day(Mon, "10:00", "20:00");               // 10h gross - 1h = 9h, minus 8h = 1h
            r.ActualWorkedHours.Should().Be(9.00m);
            r.OtCandidateHours.Should().Be(1.00m);
        }

        [Fact] // early departure => no OT
        public void EarlyDeparture_NoOt()
        {
            var r = Day(Mon, "09:00", "16:00");
            r.OtCandidateHours.Should().Be(0m);
            r.ActualWorkedHours.Should().Be(7.00m);           // 7h gross > 8h? no -> no implied break
        }

        [Fact] // case 10: punched breaks win and the implied shift break is NOT also deducted
        public void PunchedBreak_UsedInsteadOfImplied_NeverTwice()
        {
            var r = Day(Mon, "09:00", "20:00", punchedGap: 30);
            r.BreakHours.Should().Be(0.50m);
            r.ActualWorkedHours.Should().Be(10.50m);
            r.OtCandidateHours.Should().Be(2.50m);
        }

        [Fact] // case 8: multiple IN/OUT punches => gaps between sessions excluded
        public void MultiplePunches_GapsExcluded()
        {
            var r = Day(Mon, "09:00", "19:00", punchedGap: 90);   // 10h gross - 1.5h of gaps
            r.ActualWorkedHours.Should().Be(8.50m);
            r.OtCandidateHours.Should().Be(0.50m);
        }

        [Fact] // case 13: missing punch => unverified, nothing counted
        public void MissingPunch_NotCounted()
        {
            var r = Day(Mon, "09:00", null);
            r.Verified.Should().BeFalse();
            r.ActualWorkedHours.Should().Be(0m);
            r.OtCandidateHours.Should().Be(0m);
        }

        [Fact]
        public void UnverifiedAttendance_NotCounted()
        {
            var r = Day(Mon, "09:00", "20:00", verified: false);
            r.Verified.Should().BeFalse();
            r.OtCandidateHours.Should().Be(0m);
        }

        [Fact]
        public void ClockOutBeforeClockIn_Invalid()
        {
            var r = Day(Mon, "20:00", "09:00");
            r.Verified.Should().BeFalse();
        }

        // case 9: overnight shift 22:00-07:00 (9h span, 8h working) worked until 09:00 next day
        [Fact]
        public void OvernightShift_GrossAndCandidate()
        {
            var r = Day(Mon, "22:00", "09:00", s: new TimeSpan(22, 0, 0), e: new TimeSpan(7, 0, 0), outDayOffset: 1);
            // gross 11h, implied break 1h => worked 10h, candidate = 10 - 8 = 2h
            r.ActualWorkedHours.Should().Be(10.00m);
            r.OtCandidateHours.Should().Be(2.00m);
        }

        [Fact] // case 11/12: weekly off & holiday - no scheduled hours, every verified hour is a candidate (payability is a policy gate)
        public void WeekOff_AllHoursAreCandidates_NoImpliedBreak()
        {
            var r = Day(Mon, "09:00", "13:00", kind: OtDayKind.WeekOff);
            r.ScheduledWorkingMinutes.Should().Be(0);
            r.ActualWorkedHours.Should().Be(4.00m);
            r.OtCandidateHours.Should().Be(4.00m);
        }

        [Fact]
        public void Holiday_AllHoursAreCandidates()
        {
            var r = Day(Mon, "10:00", "14:30", kind: OtDayKind.Holiday);
            r.OtCandidateHours.Should().Be(4.50m);
        }

        // ---- Weekly rule: 45 hours, Monday..Sunday
        [Theory] // cases 1-3
        [InlineData(45, 0)]       // exactly 45
        [InlineData(54, 9)]       // spec example: 6 x 9h
        [InlineData(40, 0)]       // below 45
        public void WeeklyExcess_OverStandard(int worked, int expectedExcess)
        {
            var rec = OvertimeMath.ReconcileWeek(worked, 45m, dailyPayableTotal: 100m, capAtWeeklyExcess: false);
            rec.WeeklyExcess.Should().Be(expectedExcess);
        }

        [Fact] // weekly cap: daily payable limited to weekly excess; never double counted
        public void WeeklyCap_LimitsPayableToExcess()
        {
            var rec = OvertimeMath.ReconcileWeek(47m, 45m, dailyPayableTotal: 5m, capAtWeeklyExcess: true);
            rec.WeeklyExcess.Should().Be(2m);
            rec.PayableOt.Should().Be(2m);
            rec.Note.Should().Contain("capped");
        }

        [Fact]
        public void WeeklyCap_NoCapWhenWithinExcess()
        {
            var rec = OvertimeMath.ReconcileWeek(54m, 45m, dailyPayableTotal: 3m, capAtWeeklyExcess: true);
            rec.PayableOt.Should().Be(3m);
        }

        [Fact]
        public void WeeklyCap_UnderStandard_NothingPayable()
        {
            OvertimeMath.ReconcileWeek(40m, 45m, 3m, true).PayableOt.Should().Be(0m);
        }

        [Fact]
        public void DailyOnlyMode_IgnoresCap_ButReportsExcess()
        {
            var rec = OvertimeMath.ReconcileWeek(40m, 45m, 3m, false);
            rec.PayableOt.Should().Be(3m);
            rec.WeeklyExcess.Should().Be(0m);
        }

        // ---- Approved vs actual vs payable (cases 6, 7)
        [Theory]
        [InlineData(3.0, 2.5, 2.5)]   // approved 3, actual 2.5 -> payable 2.5
        [InlineData(2.0, 3.5, 2.0)]   // actual exceeds approved -> payable capped at approved
        [InlineData(0.0, 2.0, 0.0)]   // nothing approved (OT without pre-approval) -> not payable
        public void Payable_IsMinOfApprovedAndActual(double approved, double actual, double expected)
            => OvertimeMath.Payable((decimal)approved, (decimal)actual).Should().Be((decimal)expected);

        [Fact] // case 7 detail: excess over approval is retained, not paid
        public void AllocateDay_SplitsActualAcrossRequests_WithoutDoubleCounting()
        {
            var alloc = OvertimeMath.AllocateDay(3.0m, new List<decimal> { 2.0m, 2.0m });
            alloc.Should().Equal(2.0m, 1.0m);
            alloc.Sum().Should().Be(3.0m);
        }

        [Fact]
        public void AllocateDay_NoActual_NoPayable()
            => OvertimeMath.AllocateDay(0m, new List<decimal> { 2m }).Should().Equal(0m);

        // ---- Week boundaries (cases 15, 16)
        [Theory]
        [InlineData("2026-11-16", "2026-11-16", "2026-11-22")]   // Monday
        [InlineData("2026-11-22", "2026-11-16", "2026-11-22")]   // Sunday belongs to the week that started Monday
        [InlineData("2026-11-18", "2026-11-16", "2026-11-22")]   // midweek
        [InlineData("2026-11-30", "2026-11-30", "2026-12-06")]   // month-end week spills into next month
        [InlineData("2026-12-31", "2026-12-28", "2027-01-03")]   // year-end week spills into next year
        public void Week_IsMondayToSunday(string date, string start, string end)
        {
            var (s, e) = OvertimeMath.GetWeek(DateTime.Parse(date), DayOfWeek.Monday);
            s.Should().Be(DateTime.Parse(start));
            e.Should().Be(DateTime.Parse(end));
        }

        [Fact]
        public void Week_RespectsConfiguredStartDay()
        {
            var (s, e) = OvertimeMath.GetWeek(new DateTime(2026, 11, 18), DayOfWeek.Sunday);
            s.Should().Be(new DateTime(2026, 11, 15));
            e.Should().Be(new DateTime(2026, 11, 21));
        }

        // ---- Duplicate / overlapping requests (case 14)
        [Theory]
        [InlineData("18:00", "20:00", "19:00", "21:00", true)]    // partial overlap
        [InlineData("18:00", "20:00", "18:00", "20:00", true)]    // exact duplicate
        [InlineData("18:00", "20:00", "20:00", "22:00", false)]   // back-to-back is fine
        [InlineData("22:00", "02:00", "01:00", "03:00", false)]   // overnight vs next-day window starting inside it? see note
        public void Overlap_Detection(string s1, string e1, string s2, string e2, bool expected)
        {
            // Note: the last row compares two same-day windows - 01:00-03:00 is the EARLY morning of the OT date,
            // before the 22:00 window of the same date, so they do not overlap.
            OvertimeMath.Overlaps(Mon, TimeSpan.Parse(s1), TimeSpan.Parse(e1), TimeSpan.Parse(s2), TimeSpan.Parse(e2))
                .Should().Be(expected);
        }

        [Fact]
        public void PlannedHours_HandlesOvernight()
        {
            OvertimeMath.PlannedHours(new TimeSpan(18, 0, 0), new TimeSpan(21, 30, 0)).Should().Be(3.50m);
            OvertimeMath.PlannedHours(new TimeSpan(22, 0, 0), new TimeSpan(2, 0, 0)).Should().Be(4.00m);
        }

        [Fact]
        public void ScheduledWorking_UsesShiftMinimumWorkingMinutes_AndImpliedBreak()
        {
            OvertimeMath.ScheduledWorking(S, E, 480).Should().Be(480);
            OvertimeMath.ImpliedBreak(S, E, 480).Should().Be(60);
            OvertimeMath.ScheduledWorking(S, E, 0).Should().Be(540);   // no config => whole span, no break
            OvertimeMath.ImpliedBreak(S, E, 0).Should().Be(0);
        }
    }
}
