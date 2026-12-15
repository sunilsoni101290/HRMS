using Application.Services.Attendances;
using Domain.Entities;
using FluentAssertions;
using Xunit;
using static Domain.Enums.EnumExtensions;

namespace APP.Tests.AttendanceRegularizationTests.Unit
{
    public class AttendanceRegularizationRulesTests
    {
        private static readonly DateTime Day = new(2026, 11, 20);

        private static Shift DayShift() => new()
        {
            Name = "General", StartTime = new TimeSpan(9, 0, 0), EndTime = new TimeSpan(18, 0, 0),
            IsNightShift = false, MaximumWorkingMinutes = 720
        };

        private static Shift NightShift() => new()
        {
            Name = "Night", StartTime = new TimeSpan(22, 0, 0), EndTime = new TimeSpan(6, 0, 0),
            IsNightShift = true, MaximumWorkingMinutes = 720
        };

        // ---- required times per type (scenarios 1-6) ----

        [Fact]
        public void MissingIn_RequiresIn_NotOut()
        {
            AttendanceRegularizationRules.RequiredTimes(RegularizationType.MissingIn).Should().Be((true, false));

            AttendanceRegularizationRules.ValidateTimes(RegularizationType.MissingIn, Day,
                null, Day.AddHours(9), null, Day.AddHours(18), DayShift())
                .Should().Contain("IN time is required");
        }

        [Fact]
        public void MissingOut_RequiresOut_NotIn()
        {
            AttendanceRegularizationRules.RequiredTimes(RegularizationType.MissingOut).Should().Be((false, true));

            AttendanceRegularizationRules.ValidateTimes(RegularizationType.MissingOut, Day,
                null, null, Day.AddHours(9), null, DayShift())
                .Should().Contain("OUT time is required");

            AttendanceRegularizationRules.ValidateTimes(RegularizationType.MissingOut, Day,
                null, Day.AddHours(18).AddMinutes(30), Day.AddHours(9).AddMinutes(15), null, DayShift())
                .Should().BeNull();
        }

        [Fact]
        public void MissingBoth_RequiresBothTimes()
        {
            AttendanceRegularizationRules.RequiredTimes(RegularizationType.MissingInAndOut).Should().Be((true, true));

            AttendanceRegularizationRules.ValidateTimes(RegularizationType.MissingInAndOut, Day,
                Day.AddHours(9), null, null, null, DayShift()).Should().NotBeNull();

            AttendanceRegularizationRules.ValidateTimes(RegularizationType.MissingInAndOut, Day,
                Day.AddHours(9), Day.AddHours(18), null, null, DayShift()).Should().BeNull();
        }

        [Theory]
        [InlineData(RegularizationType.IncorrectIn, true, false)]
        [InlineData(RegularizationType.IncorrectOut, false, true)]
        [InlineData(RegularizationType.IncorrectInAndOut, true, true)]
        [InlineData(RegularizationType.BiometricDeviceFailure, false, false)]
        [InlineData(RegularizationType.AttendanceNotSynchronized, false, false)]
        [InlineData(RegularizationType.OtherAuthorizedReason, false, false)]
        public void RequiredTimes_MatchTheSpecTable(RegularizationType type, bool needIn, bool needOut)
        {
            AttendanceRegularizationRules.RequiredTimes(type).Should().Be((needIn, needOut));
        }

        [Fact]
        public void FreeFormTypes_NeedAtLeastOneTime()
        {
            AttendanceRegularizationRules.ValidateTimes(RegularizationType.BiometricDeviceFailure, Day,
                null, null, null, null, DayShift()).Should().Contain("IN and/or OUT");

            AttendanceRegularizationRules.ValidateTimes(RegularizationType.BiometricDeviceFailure, Day,
                Day.AddHours(9), null, null, null, DayShift()).Should().BeNull();
        }

        // ---- IN before OUT, overnight ----

        [Fact]
        public void OutBeforeIn_IsRejected()
        {
            AttendanceRegularizationRules.ValidateTimes(RegularizationType.IncorrectInAndOut, Day,
                Day.AddHours(18), Day.AddHours(9), null, null, DayShift())
                .Should().Contain("earlier than the OUT");
        }

        [Fact]
        public void OnlyOutRequested_IsCheckedAgainstTheInThatStaysOnRecord()
        {
            // existing IN 09:15 stays; an OUT of 08:00 is before it.
            AttendanceRegularizationRules.ValidateTimes(RegularizationType.MissingOut, Day,
                null, Day.AddHours(8), Day.AddHours(9).AddMinutes(15), null, DayShift())
                .Should().Contain("earlier than the OUT");
        }

        [Fact]
        public void OvernightShift_OutOnNextDay_IsValid()
        {
            AttendanceRegularizationRules.ValidateTimes(RegularizationType.MissingInAndOut, Day,
                Day.AddHours(22), Day.AddDays(1).AddHours(6), null, null, NightShift())
                .Should().BeNull();
        }

        [Fact]
        public void DayShift_OutOnNextDay_IsRejected()
        {
            AttendanceRegularizationRules.ValidateTimes(RegularizationType.MissingInAndOut, Day,
                Day.AddHours(9), Day.AddDays(1).AddHours(1), null, null, DayShift())
                .Should().Contain("attendance date");
        }

        [Fact]
        public void SpanBeyondShiftMaximum_IsRejected()
        {
            // 09:00 -> 22:30 = 13.5h > 720 min
            AttendanceRegularizationRules.ValidateTimes(RegularizationType.MissingInAndOut, Day,
                Day.AddHours(9), Day.AddHours(22).AddMinutes(30), null, null, DayShift())
                .Should().Contain("maximum working time");
        }

        // ---- date eligibility (rules 3-5) ----

        [Fact]
        public void FutureDate_IsRejected()
        {
            AttendanceRegularizationRules.ValidateDateEligibility(Day.AddDays(1), Day, 0)
                .Should().Contain("Future");
        }

        [Fact]
        public void Today_IsAllowed()
        {
            AttendanceRegularizationRules.ValidateDateEligibility(Day, Day, 0).Should().BeNull();
        }

        [Theory]
        [InlineData(0, 400, true)]    // 0 = no limit
        [InlineData(7, 7, true)]      // exactly at the window
        [InlineData(7, 8, false)]     // one day too old
        public void Window_IsConfigurable_NotHardcoded(int windowDays, int ageDays, bool allowed)
        {
            var result = AttendanceRegularizationRules.ValidateDateEligibility(Day.AddDays(-ageDays), Day, windowDays);
            (result == null).Should().Be(allowed);
        }

        // ---- attachment / monthly limit / access ----

        [Fact]
        public void Attachment_OnlyMandatoryWhenPolicySaysSo()
        {
            AttendanceRegularizationRules.ValidateAttachment(false, null).Should().BeNull();
            AttendanceRegularizationRules.ValidateAttachment(true, null).Should().NotBeNull();
            AttendanceRegularizationRules.ValidateAttachment(true, "/RegularizationDocument/a.pdf").Should().BeNull();
        }

        [Fact]
        public void MonthlyLimit_ZeroMeansUnlimited()
        {
            AttendanceRegularizationRules.ValidateMonthlyLimit(0, 99).Should().BeNull();
            AttendanceRegularizationRules.ValidateMonthlyLimit(3, 2).Should().BeNull();
            AttendanceRegularizationRules.ValidateMonthlyLimit(3, 3).Should().NotBeNull();
        }

        [Fact]
        public void EmployeeCanOnlyRequestForSelf_HrCanRequestForOthers()
        {
            AttendanceRegularizationRules.CanRequestFor("E1", "E1", false).Should().BeTrue();
            AttendanceRegularizationRules.CanRequestFor("E1", "E2", false).Should().BeFalse();
            AttendanceRegularizationRules.CanRequestFor("E1", null, false).Should().BeFalse();
            AttendanceRegularizationRules.CanRequestFor("E1", "E2", true).Should().BeTrue();
        }

        [Fact]
        public void SelfApproval_IsDetected()
        {
            AttendanceRegularizationRules.IsSelfApproval("E1", "E1").Should().BeTrue();
            AttendanceRegularizationRules.IsSelfApproval("E1", "E2").Should().BeFalse();
            AttendanceRegularizationRules.IsSelfApproval("E1", null).Should().BeFalse();
        }

        [Theory]
        [InlineData("Draft", false)]
        [InlineData("Processed", true)]
        [InlineData("Paid", true)]
        [InlineData("paid", true)]
        [InlineData(null, false)]
        public void PayrollFinalized_OnlyForProcessedOrPaid(string? status, bool expected)
        {
            AttendanceRegularizationRules.IsPayrollFinalized(status).Should().Be(expected);
        }
    }
}
