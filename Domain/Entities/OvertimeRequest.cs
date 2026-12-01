using System;
using System.ComponentModel.DataAnnotations;
using static Domain.Enums.EnumExtensions;

namespace Domain.Entities
{
    // Employee OT pre-approval request. Hour columns are kept SEPARATE on
    // purpose (Requested / Approved / Actual / Payable) and are never
    // summed together:
    //   RequestedHours  - planned OT window (PlannedStart..PlannedEnd)
    //   ApprovedHours   - what the approver authorised (<= RequestedHours
    //                     unless HR approved an additional amount)
    //   ActualOtHours   - verified OT for the day from biometric attendance
    //                     (the day's candidate, allocated to this request)
    //   PayableHours    - Min(ApprovedHours, ActualOtHours allocated)
    // Pending/Rejected/Cancelled requests can never carry PayableHours.
    public class OvertimeRequest : BaseEntity
    {
        [Required, MaxLength(30)]
        public string RequestNo { get; set; }

        [Required]
        public string EmployeeId { get; set; }
        public virtual Employee Employee { get; set; }

        public string? ShiftId { get; set; }
        public virtual Shift? Shift { get; set; }

        [Required]
        public DateTime OtDate { get; set; }

        // Snapshots of the shift at request time (audit).
        public TimeSpan ScheduledStart { get; set; }
        public TimeSpan ScheduledEnd { get; set; }

        public TimeSpan PlannedStart { get; set; }
        public TimeSpan PlannedEnd { get; set; }

        // True when PlannedEnd falls on the next calendar day.
        public bool CrossesMidnight { get; set; }

        public OvertimeDayType DayType { get; set; } = OvertimeDayType.WorkingDay;

        public decimal RequestedHours { get; set; }
        public decimal ApprovedHours { get; set; }
        public decimal ActualOtHours { get; set; }
        public decimal PayableHours { get; set; }

        // Verified OT worked beyond what was approved (kept for audit, never
        // payable without additional authorised approval).
        public decimal UnapprovedExcessHours { get; set; }

        [Required, MaxLength(500)]
        public string Reason { get; set; }

        [MaxLength(500)]
        public string? Remarks { get; set; }

        [MaxLength(300)]
        public string? SupportingDocumentPath { get; set; }

        public OvertimeRequestStatus Status { get; set; } = OvertimeRequestStatus.Pending;

        public string? ApprovedBy { get; set; }
        public DateTime? ApprovedOn { get; set; }
        [MaxLength(500)]
        public string? ApprovalRemarks { get; set; }

        public string? RejectedBy { get; set; }
        public DateTime? RejectedOn { get; set; }
        [MaxLength(500)]
        public string? RejectedReason { get; set; }

        public string? CancelledBy { get; set; }
        public DateTime? CancelledOn { get; set; }

        // Actual-OT verification (attendance cross-check).
        public DateTime? VerifiedOn { get; set; }
        public string? VerifiedBy { get; set; }

        // Finalisation = hours locked and eligible for payroll.
        public bool IsFinalized { get; set; }
        public DateTime? FinalizedOn { get; set; }
        public string? FinalizedBy { get; set; }

        // Payroll inclusion - set exactly once (duplicate prevention).
        public string? PayrollId { get; set; }
        public DateTime? PayrollIncludedOn { get; set; }
        public decimal? AppliedMultiplier { get; set; }

        public override string GetSequencePrefix() => "OTR";
    }

    // Append-only approval / lifecycle audit trail for an OvertimeRequest.
    public class OvertimeApprovalHistory : BaseEntity
    {
        [Required]
        public string OvertimeRequestId { get; set; }
        public virtual OvertimeRequest OvertimeRequest { get; set; }

        [Required, MaxLength(40)]
        public string Action { get; set; }   // Submitted/Approved/Rejected/Cancelled/Verified/Finalized/...

        public OvertimeRequestStatus? FromStatus { get; set; }
        public OvertimeRequestStatus ToStatus { get; set; }

        public decimal? HoursBefore { get; set; }
        public decimal? HoursAfter { get; set; }

        public string? ActedBy { get; set; }
        public DateTime ActedOn { get; set; } = DateTime.UtcNow;

        [MaxLength(500)]
        public string? Remarks { get; set; }

        public override string GetSequencePrefix() => "OTH";
    }

    // Persisted Monday..Sunday result per employee. Recomputed idempotently
    // (unique on EmployeeId + WeekStartDate); a finalised week is never
    // silently overwritten.
    public class OvertimeWeeklySummary : BaseEntity
    {
        [Required]
        public string EmployeeId { get; set; }
        public virtual Employee Employee { get; set; }

        public DateTime WeekStartDate { get; set; }
        public DateTime WeekEndDate { get; set; }

        public decimal ScheduledWorkingHours { get; set; }
        public decimal ActualWorkedHours { get; set; }
        public decimal WeeklyStandardHours { get; set; }
        public decimal WeeklyOtExcess { get; set; }
        public decimal DailyOtCandidate { get; set; }
        public decimal RequestedOt { get; set; }
        public decimal ApprovedOt { get; set; }
        public decimal ActualOt { get; set; }
        public decimal PayableOt { get; set; }
        public decimal PendingOt { get; set; }

        // How daily and weekly figures were reconciled (documentation).
        [MaxLength(400)]
        public string? ReconciliationNote { get; set; }

        public bool IsFinalized { get; set; }
        public DateTime? FinalizedOn { get; set; }
        public string? FinalizedBy { get; set; }

        public DateTime CalculatedOn { get; set; } = DateTime.UtcNow;

        public override string GetSequencePrefix() => "OWS";
    }
}
