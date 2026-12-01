using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;

namespace Application.DTOs.Overtime
{
    public class CreateOvertimeRequestDto
    {
        [Required] public string EmployeeId { get; set; } = string.Empty;
        [Required] public DateTime OtDate { get; set; }
        [Required] public TimeSpan PlannedStart { get; set; }
        [Required] public TimeSpan PlannedEnd { get; set; }
        [Required, MaxLength(500)] public string Reason { get; set; } = string.Empty;
        [MaxLength(500)] public string? Remarks { get; set; }
        public string? SupportingDocumentPath { get; set; }
    }

    public class OvertimeApproveDto
    {
        // Optional: approve fewer hours than requested. Null = as requested.
        public decimal? ApprovedHours { get; set; }
        public string? Remarks { get; set; }
    }

    public class OvertimeRejectDto { public string? Reason { get; set; } }

    // HR-only: authorise hours beyond the original approval (documented in history).
    public class OvertimeAdditionalApprovalDto
    {
        public decimal ApprovedHours { get; set; }
        public string? Remarks { get; set; }
    }

    public class OvertimeRequestDto
    {
        public string Id { get; set; } = string.Empty;
        public string RequestNo { get; set; } = string.Empty;
        public string EmployeeId { get; set; } = string.Empty;
        public string? EmployeeCode { get; set; }
        public string? EmployeeName { get; set; }
        public string? DepartmentName { get; set; }
        public string? DesignationName { get; set; }
        public string? ReportingManagerName { get; set; }
        public string? ShiftName { get; set; }
        public DateTime OtDate { get; set; }
        public TimeSpan ScheduledStart { get; set; }
        public TimeSpan ScheduledEnd { get; set; }
        public TimeSpan PlannedStart { get; set; }
        public TimeSpan PlannedEnd { get; set; }
        public bool CrossesMidnight { get; set; }
        public int DayType { get; set; }
        public string DayTypeName { get; set; } = string.Empty;
        public decimal RequestedHours { get; set; }
        public decimal ApprovedHours { get; set; }
        public decimal ActualOtHours { get; set; }
        public decimal PayableHours { get; set; }
        public decimal UnapprovedExcessHours { get; set; }
        public string Reason { get; set; } = string.Empty;
        public string? Remarks { get; set; }
        public string? SupportingDocumentPath { get; set; }
        public int Status { get; set; }
        public string StatusName { get; set; } = string.Empty;
        public string? ApprovedByName { get; set; }
        public DateTime? ApprovedOn { get; set; }
        public string? ApprovalRemarks { get; set; }
        public string? RejectedReason { get; set; }
        public DateTime? RejectedOn { get; set; }
        public DateTime? CancelledOn { get; set; }
        public DateTime? VerifiedOn { get; set; }
        public bool IsFinalized { get; set; }
        public DateTime? FinalizedOn { get; set; }
        public string? PayrollId { get; set; }
        public DateTime? PayrollIncludedOn { get; set; }
        public DateTime CreatedOn { get; set; }
        public List<OvertimeHistoryDto> History { get; set; } = new();
    }

    public class OvertimeHistoryDto
    {
        public string Action { get; set; } = string.Empty;
        public string? FromStatus { get; set; }
        public string ToStatus { get; set; } = string.Empty;
        public decimal? HoursBefore { get; set; }
        public decimal? HoursAfter { get; set; }
        public string? ActedByName { get; set; }
        public DateTime ActedOn { get; set; }
        public string? Remarks { get; set; }
    }

    public class OvertimeRequestSummaryDto
    {
        public int TotalRequests { get; set; }
        public int Pending { get; set; }
        public int Approved { get; set; }
        public int Rejected { get; set; }
        public decimal TotalApprovedHours { get; set; }
    }

    public class OvertimeRequestListDto
    {
        public OvertimeRequestSummaryDto Summary { get; set; } = new();
        public List<OvertimeRequestDto> Items { get; set; } = new();
    }

    public class OvertimeRequestFilterDto
    {
        public string? Status { get; set; }
        public string? DepartmentId { get; set; }
        public string? Search { get; set; }
        public DateTime? FromDate { get; set; }
        public DateTime? ToDate { get; set; }
    }

    public class OvertimePolicyDto
    {
        public string? Id { get; set; }
        public string? CompanyId { get; set; }
        public string PolicyName { get; set; } = "Default Overtime Policy";
        public DateTime EffectiveFrom { get; set; }
        public decimal WeeklyStandardHours { get; set; } = 45m;
        public int WeekStartDay { get; set; } = (int)DayOfWeek.Monday;
        public string DailyOtRule { get; set; } = "After Scheduled Shift";
        public bool RequirePreApproval { get; set; } = true;
        public bool ExcludeUnpaidBreaks { get; set; } = true;
        public bool AllowPreShiftOt { get; set; }
        public bool AllowOtOnWeekOff { get; set; }
        public bool AllowOtOnHoliday { get; set; }
        public bool AllowSelfApproval { get; set; }
        public bool AllowRetroactiveRequests { get; set; }
        public int WeeklyEligibilityMode { get; set; } = 1;
        public decimal? WorkingDayMultiplier { get; set; }
        public decimal? WeekOffMultiplier { get; set; }
        public decimal? HolidayMultiplier { get; set; }
        public string? Remarks { get; set; }
        public bool IsDefaultFallback { get; set; }
    }

    // One employee-day, fully reconciled.
    public class OvertimeDailyDto
    {
        public string EmployeeId { get; set; } = string.Empty;
        public string? EmployeeCode { get; set; }
        public string? EmployeeName { get; set; }
        public string? DepartmentName { get; set; }
        public DateTime Date { get; set; }
        public string? ShiftName { get; set; }
        public string DayTypeName { get; set; } = "Working Day";
        public DateTime? FirstIn { get; set; }
        public DateTime? LastOut { get; set; }
        public decimal ScheduledWorkingHours { get; set; }
        public decimal UnpaidBreakHours { get; set; }
        public decimal ActualWorkedHours { get; set; }
        public decimal DailyOtCandidateHours { get; set; }
        public decimal RequestedOtHours { get; set; }
        public decimal ApprovedOtHours { get; set; }
        public decimal PendingOtHours { get; set; }
        public decimal PayableOtHours { get; set; }
        public decimal UnapprovedExcessHours { get; set; }
        public bool IsVerified { get; set; }
        public string? Note { get; set; }
    }

    public class OvertimeWeeklyDto
    {
        public string EmployeeId { get; set; } = string.Empty;
        public string? EmployeeCode { get; set; }
        public string? EmployeeName { get; set; }
        public string? DepartmentName { get; set; }
        public string? DesignationName { get; set; }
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
        public string? ReconciliationNote { get; set; }
        public bool IsFinalized { get; set; }
        public List<OvertimeDailyDto> Days { get; set; } = new();
    }

    // Verified, finalised, not-yet-in-payroll OT handed to payroll.
    public class OvertimePayrollEntryDto
    {
        public string OvertimeRequestId { get; set; } = string.Empty;
        public string RequestNo { get; set; } = string.Empty;
        public string EmployeeId { get; set; } = string.Empty;
        public string? EmployeeCode { get; set; }
        public string? EmployeeName { get; set; }
        public DateTime OtDate { get; set; }
        public string DayTypeName { get; set; } = string.Empty;
        public decimal PayableHours { get; set; }
        // Configured multiplier for the day type; null = HR has not configured one.
        public decimal? Multiplier { get; set; }
        public string? PayrollId { get; set; }
    }

    public class OvertimePayrollMarkDto
    {
        public string PayrollId { get; set; } = string.Empty;
        public List<string> OvertimeRequestIds { get; set; } = new();
    }

    public class OvertimeFinalizeDto
    {
        public DateTime WeekStartDate { get; set; }
        public string? EmployeeId { get; set; }   // null = every employee with OT that week
    }

    // Pre-filled context for the OT Apply form (employee + shift + day type).
    public class OvertimeContextDto
    {
        public string EmployeeId { get; set; } = string.Empty;
        public string? EmployeeCode { get; set; }
        public string? EmployeeName { get; set; }
        public string? DepartmentName { get; set; }
        public string? DesignationName { get; set; }
        public string? ShiftName { get; set; }
        public TimeSpan? ScheduledStart { get; set; }
        public TimeSpan? ScheduledEnd { get; set; }
        public decimal ScheduledWorkingHours { get; set; }
        public string DayTypeName { get; set; } = "Working Day";
        public bool Allowed { get; set; } = true;
        public string? Message { get; set; }
    }
}
