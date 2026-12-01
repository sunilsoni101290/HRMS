using System;
using System.ComponentModel.DataAnnotations;
using static Domain.Enums.EnumExtensions;

namespace Domain.Entities
{
    // Company Overtime (OT) policy. One ACTIVE row per tenant/company is
    // used by OvertimeCalculationService; when none exists the service falls
    // back to OvertimePolicyDefaults (the confirmed company policy:
    // 45 h week, Monday-Sunday, OT after scheduled shift, pre-approval
    // mandatory, unpaid breaks excluded).
    //
    // OT pay multipliers are deliberately NULLABLE with NO default - the
    // business has not supplied rates, so none are invented. Payroll only
    // receives a multiplier when HR has configured one.
    public class OvertimePolicy : BaseEntity
    {
        public string? CompanyId { get; set; }
        public virtual Company? Company { get; set; }

        [Required, MaxLength(150)]
        public string PolicyName { get; set; } = "Default Overtime Policy";

        public DateTime EffectiveFrom { get; set; }

        public decimal WeeklyStandardHours { get; set; } = 45m;

        // Week boundary. Default Monday (week = Monday..Sunday).
        public DayOfWeek WeekStartDay { get; set; } = DayOfWeek.Monday;

        public OvertimeDailyRule DailyOtRule { get; set; } = OvertimeDailyRule.AfterScheduledShift;

        public bool RequirePreApproval { get; set; } = true;
        public bool ExcludeUnpaidBreaks { get; set; } = true;

        // Time worked BEFORE the scheduled shift start is not OT unless HR
        // explicitly allows it.
        public bool AllowPreShiftOt { get; set; } = false;

        // Weekly-off / holiday OT follows the existing company policy
        // (those days already feed Comp Off). Off by default so hours are
        // never automatically payable OT.
        public bool AllowOtOnWeekOff { get; set; } = false;
        public bool AllowOtOnHoliday { get; set; } = false;

        // Whether a user may approve their own request (HR/Admin only, and
        // only when explicitly enabled).
        public bool AllowSelfApproval { get; set; } = false;

        // Emergency / unapproved OT is never silently paid. When true, HR
        // may raise a request retroactively (OT date in the past).
        public bool AllowRetroactiveRequests { get; set; } = false;

        public OvertimeWeeklyEligibilityMode WeeklyEligibilityMode { get; set; } = OvertimeWeeklyEligibilityMode.CapAtWeeklyExcess;

        // Configured pay multipliers - null = not configured (no default).
        public decimal? WorkingDayMultiplier { get; set; }
        public decimal? WeekOffMultiplier { get; set; }
        public decimal? HolidayMultiplier { get; set; }

        [MaxLength(500)]
        public string? Remarks { get; set; }

        public override string GetSequencePrefix() => "OTP";
    }
}
