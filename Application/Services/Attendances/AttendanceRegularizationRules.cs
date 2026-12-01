using Domain.Entities;
using System;
using System.Collections.Generic;
using static Domain.Enums.EnumExtensions;

namespace Application.Services.Attendances
{
    // Pure (database-free) business rules for Attendance Regularization, kept
    // separate from AttendanceRegularizationService so every rule can be unit
    // tested without a DbContext. The service supplies the data (shift,
    // existing punches, policy numbers) and acts on the returned messages.
    public static class AttendanceRegularizationRules
    {
        public static string GetTypeName(RegularizationType? type) => type switch
        {
            RegularizationType.MissingIn => "Missing IN Punch",
            RegularizationType.MissingOut => "Missing OUT Punch",
            RegularizationType.MissingInAndOut => "Missing IN and OUT Punch",
            RegularizationType.IncorrectIn => "Incorrect IN Time",
            RegularizationType.IncorrectOut => "Incorrect OUT Time",
            RegularizationType.IncorrectInAndOut => "Incorrect IN and OUT Time",
            RegularizationType.BiometricDeviceFailure => "Biometric Device Failure",
            RegularizationType.AttendanceNotSynchronized => "Attendance Not Synchronized",
            RegularizationType.OtherAuthorizedReason => "Other Authorized Reason",
            _ => "-"
        };

        // Which requested times are mandatory for the type. The last three
        // types are free-form: no single side is mandatory, but at least one
        // must be supplied (checked separately).
        public static (bool RequireIn, bool RequireOut) RequiredTimes(RegularizationType type) => type switch
        {
            RegularizationType.MissingIn => (true, false),
            RegularizationType.IncorrectIn => (true, false),
            RegularizationType.MissingOut => (false, true),
            RegularizationType.IncorrectOut => (false, true),
            RegularizationType.MissingInAndOut => (true, true),
            RegularizationType.IncorrectInAndOut => (true, true),
            _ => (false, false)
        };

        // Rules 3, 4 and 5: only past dates, never future, and within the
        // HR-configured window (0 = no limit).
        public static string? ValidateDateEligibility(DateTime attendanceDate, DateTime today, int windowDays)
        {
            var date = attendanceDate.Date;

            if (date > today.Date)
                return "Future attendance dates cannot be regularized.";

            if (windowDays > 0 && (today.Date - date).TotalDays > windowDays)
                return $"Attendance older than {windowDays} day(s) can no longer be regularized.";

            return null;
        }

        // Rules 8 and 9: type-specific required times, IN before OUT
        // (overnight aware) and the span / calendar-day bounds of the shift.
        // existingIn/existingOut fill in whichever side the request leaves
        // unchanged, so "only correct the OUT" is still checked against the
        // IN that stays on record.
        public static string? ValidateTimes(
            RegularizationType type,
            DateTime attendanceDate,
            DateTime? requestedIn,
            DateTime? requestedOut,
            DateTime? existingIn,
            DateTime? existingOut,
            Shift? shift)
        {
            var (requireIn, requireOut) = RequiredTimes(type);

            if (requireIn && requestedIn == null)
                return "Requested IN time is required for this regularization type.";

            if (requireOut && requestedOut == null)
                return "Requested OUT time is required for this regularization type.";

            if (requestedIn == null && requestedOut == null)
                return "Please provide a requested IN and/or OUT time.";

            bool overnight = shift != null && shift.IsNightShift && shift.EndTime < shift.StartTime;

            var dayStart = attendanceDate.Date;
            var dayLimit = dayStart.AddDays(overnight ? 2 : 1);

            foreach (var t in new[] { requestedIn, requestedOut })
            {
                if (t.HasValue && (t.Value < dayStart || t.Value >= dayLimit))
                    return overnight
                        ? "Requested times must fall on the attendance date or the following day (overnight shift)."
                        : "Requested times must fall on the attendance date.";
            }

            var effectiveIn = requestedIn ?? existingIn;
            var effectiveOut = requestedOut ?? existingOut;

            if (effectiveIn.HasValue && effectiveOut.HasValue)
            {
                if (effectiveOut.Value <= effectiveIn.Value)
                    return "Requested IN time must be earlier than the OUT time.";

                var span = effectiveOut.Value - effectiveIn.Value;

                if (span.TotalHours > 24)
                    return "IN and OUT times cannot be more than 24 hours apart.";

                if (shift != null && shift.MaximumWorkingMinutes > 0 &&
                    span.TotalMinutes > shift.MaximumWorkingMinutes)
                    return $"The requested span exceeds the shift's maximum working time of {shift.MaximumWorkingMinutes} minutes.";
            }

            return null;
        }

        // Rule 10: attachment mandatory only when the policy says so.
        public static string? ValidateAttachment(bool attachmentRequired, string? supportingDocument)
        {
            if (attachmentRequired && string.IsNullOrWhiteSpace(supportingDocument))
                return "A supporting document is required for attendance regularization.";

            return null;
        }

        // The monthly cap on requests (AttendancePolicy.MaxRegularizationRequestsPerMonth,
        // 0 = unlimited). countThisMonth excludes cancelled/rejected requests.
        public static string? ValidateMonthlyLimit(int maxPerMonth, int countThisMonth)
        {
            if (maxPerMonth > 0 && countThisMonth >= maxPerMonth)
                return $"You have reached the limit of {maxPerMonth} regularization request(s) for this month.";

            return null;
        }

        // Rule 1/2: an employee may only act on their own attendance; HR
        // (approve permission) may file on behalf of someone else.
        public static bool CanRequestFor(string requestEmployeeId, string? actingEmployeeId, bool actingIsHr)
        {
            if (actingIsHr) return true;
            return !string.IsNullOrEmpty(actingEmployeeId) && actingEmployeeId == requestEmployeeId;
        }

        // Managers must not approve their own request (spec section 6).
        public static bool IsSelfApproval(string requestEmployeeId, string? actingEmployeeId)
            => !string.IsNullOrEmpty(actingEmployeeId) && actingEmployeeId == requestEmployeeId;

        // Statuses that still "occupy" a date: a second request for the same
        // date is a duplicate/overlap while one of these exists.
        public static readonly ApprovalStatus[] ActiveStatuses =
        {
            ApprovalStatus.Pending,
            ApprovalStatus.ReturnedToEmployee,
            ApprovalStatus.ReSubmitted
        };

        // Payroll that is already Processed or Paid must not be silently
        // changed by a late attendance correction.
        public static bool IsPayrollFinalized(string? payrollStatus)
            => string.Equals(payrollStatus, "Processed", StringComparison.OrdinalIgnoreCase)
            || string.Equals(payrollStatus, "Paid", StringComparison.OrdinalIgnoreCase);
    }
}
