using System;

namespace Domain.Helper
{
    /// <summary>
    /// The ONE place that defines the salary divisor and the day-based salary formulas.
    /// Business rule: the divisor is the number of CALENDAR days of the payroll month (28 / 29 / 30 / 31) - never a hard-coded 30 or 31
    /// and never the scheduled working days. Every caller (salary calculation, preview, payslip, tests) must go through this class.
    ///
    ///   Daily rate     = Monthly gross / Calendar days
    ///   LOP deduction  = Daily rate x LOP days
    ///   Payable gross  = Monthly gross - LOP deduction = Monthly gross x (Paid days / Calendar days)
    ///   Paid days      = Calendar days - LOP days (weekly offs and holidays are paid days, only LOP days are not)
    /// </summary>
    public static class PayrollPolicy
    {
        /// <summary>Stored on the calculation so a payroll can later be explained with the formula it was run under.</summary>
        public const string FormulaVersion = "CALENDAR-DAYS-v1";

        public const string BasisLabel = "Calendar days of the month";

        /// <summary>The salary divisor for a payroll month: the actual number of days in that month (Feb = 28/29, Apr = 30, Dec = 31 ...).</summary>
        public static int CalendarDays(int year, int month) => DateTime.DaysInMonth(year, month);

        /// <summary>Money rounding used everywhere: 2 decimals, half away from zero, rounded once per amount.</summary>
        public static decimal Round(decimal v) => Math.Round(v, 2, MidpointRounding.AwayFromZero);

        private static decimal RequireDays(int calendarDays)
        {
            if (calendarDays < 28 || calendarDays > 31)
                throw new ArgumentOutOfRangeException(nameof(calendarDays), calendarDays, "Calendar days of a month must be between 28 and 31.");
            return calendarDays;
        }

        /// <summary>DailyRate = M / calendar days (display value, rounded to 2 decimals; amounts below never use this rounded figure).</summary>
        public static decimal DailyRate(decimal monthly, int calendarDays) => Round(monthly / RequireDays(calendarDays));

        /// <summary>Amount for N days of a monthly component: M x N / calendar days, rounded once.</summary>
        public static decimal AmountForDays(decimal monthly, decimal days, int calendarDays) =>
            days <= 0 ? 0m : Round(monthly * days / RequireDays(calendarDays));

        /// <summary>EligibleDays = calendar days - J (joining / exit days outside employment), never below 0 or above the calendar days.</summary>
        public static decimal EligibleDays(decimal joiningExitNonPayableDays, int calendarDays) =>
            Math.Clamp(RequireDays(calendarDays) - Math.Max(0m, joiningExitNonPayableDays), 0m, calendarDays);

        /// <summary>Total paid days = eligible days - LOP days (LOP capped at the eligible days). With no joining/exit this is calendar days - LOP days.</summary>
        public static decimal PaidDays(decimal joiningExitNonPayableDays, decimal lopDays, int calendarDays)
        {
            var eligible = EligibleDays(joiningExitNonPayableDays, calendarDays);
            return eligible - Math.Clamp(Math.Max(0m, lopDays), 0m, eligible);
        }

        /// <summary>
        /// Paid weekly offs / holidays = paid days that are neither attended days nor paid-leave days. Derived (not counted from attendance rows,
        /// which are sparse) so the payslip always adds up: attended + paid leave + weekly offs = total paid days.
        /// </summary>
        public static decimal PaidWeeklyOffDays(decimal totalPaidDays, decimal attendedDays, decimal paidLeaveDays) =>
            Math.Max(0m, totalPaidDays - Math.Max(0m, attendedDays) - Math.Max(0m, paidLeaveDays));

        /// <summary>
        /// Splits one monthly earning into: joining/exit deduction, LOP deduction (applied once, only on eligible days) and the payable amount.
        /// A full eligible month with no LOP returns the complete monthly amount in every calendar month.
        /// </summary>
        public static ComponentSplit Split(decimal monthly, decimal joiningExitNonPayableDays, decimal lopDays, int calendarDays)
        {
            var divisor = RequireDays(calendarDays);
            var eligible = EligibleDays(joiningExitNonPayableDays, calendarDays);
            var lop = Math.Clamp(Math.Max(0m, lopDays), 0m, eligible);

            var joinExit = joiningExitNonPayableDays <= 0 ? 0m : Round(monthly * (divisor - eligible) / divisor);
            var lopAmount = lop <= 0 ? 0m : Round(monthly * lop / divisor);
            var payable = Math.Max(0m, monthly - joinExit - lopAmount);
            return new ComponentSplit(payable, joinExit, lopAmount);
        }

        public readonly record struct ComponentSplit(decimal Payable, decimal JoiningExitDeduction, decimal LopDeduction);
    }
}
