using System;
using static Domain.Enums.EnumExtensions;

namespace Domain.Entities
{
    // One immutable row per approved correction that was applied to an
    // Attendance record: the values BEFORE and AFTER, who applied it and
    // when. Written in the same transaction as the Attendance update, so
    // the original punches are always recoverable. Raw
    // BiometricAttendanceLogs are never touched by regularization.
    public class AttendanceRegularizationAudit : BaseEntity
    {
        public string AttendanceRegularizationId { get; set; }
        public AttendanceRegularization AttendanceRegularization { get; set; }

        public string AttendanceId { get; set; }
        public Attendance Attendance { get; set; }

        public string EmployeeId { get; set; }
        public DateTime AttendanceDate { get; set; }

        public DateTime? OriginalFirstIn { get; set; }
        public DateTime? OriginalLastOut { get; set; }
        public DateTime? CorrectedFirstIn { get; set; }
        public DateTime? CorrectedLastOut { get; set; }

        public AttendanceStatus OriginalStatus { get; set; }
        public AttendanceStatus CorrectedStatus { get; set; }

        public decimal OriginalWorkingHours { get; set; }
        public decimal CorrectedWorkingHours { get; set; }

        // True when the Attendance row did not exist and was created by the
        // correction.
        public bool AttendanceCreated { get; set; }

        // True when payroll for the attendance month was already Processed /
        // Paid at apply time. The correction is still recorded (attendance
        // must be right) but payroll is NOT reopened - HR must run the normal
        // payroll adjustment for this employee/month.
        public bool PayrollAdjustmentRequired { get; set; }

        // "Regularization" - distinguishes manual corrections from device
        // ("Biometric") punches.
        public string Source { get; set; } = "Regularization";

        public string AppliedBy { get; set; }
        public DateTime AppliedDate { get; set; }

        public string? ChangeReason { get; set; }

        public override string GetSequencePrefix() => "ARA";
    }
}
