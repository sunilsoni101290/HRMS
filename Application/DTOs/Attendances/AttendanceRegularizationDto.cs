using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.Text;
using static Domain.Enums.EnumExtensions;

namespace Application.DTOs.Attendances
{
    public class AttendanceRegularizationDto
    {
        public string? Id { get; set; }

        [Required(ErrorMessage = "Employee is required")]
        [Display(Name = "Employee")]
        public string EmployeeId { get; set; }

        public string? EmployeeName { get; set; }

        [Required(ErrorMessage = "Date is required")]
        [DataType(DataType.Date)]
        [Display(Name = "Attendance Date")]
        public DateTime Date { get; set; }

        public string? AttendanceId { get; set; }

        [Display(Name = "Original First In")]
        public DateTime? OriginalFirstIn { get; set; }

        [Display(Name = "Original Last Out")]
        public DateTime? OriginalLastOut { get; set; }

        [Display(Name = "Requested First In")]
        public DateTime? RequestedFirstIn { get; set; }

        [Display(Name = "Requested Last Out")]
        public DateTime? RequestedLastOut { get; set; }

        [StringLength(500, ErrorMessage = "Reason cannot exceed 500 characters")]
        public string? Reason { get; set; }

        public string? RequestNumber { get; set; }

        public RegularizationType? RegularizationType { get; set; }

        public string? RegularizationTypeName { get; set; }

        public string? ShiftId { get; set; }

        public string? ShiftName { get; set; }

        // Scheduled shift timing, formatted "hh:mm tt" for display.
        public string? ScheduledIn { get; set; }

        public string? ScheduledOut { get; set; }

        public string? SupportingDocument { get; set; }

        [Display(Name = "Approved First In")]
        public DateTime? ApprovedFirstIn { get; set; }

        [Display(Name = "Approved Last Out")]
        public DateTime? ApprovedLastOut { get; set; }

        public string? FinalApprovalRemarks { get; set; }

        // Set once the approved correction has been written to Attendance.
        public DateTime? AppliedDate { get; set; }

        public bool IsApplied { get; set; }

        public ApprovalStatus Status { get; set; }

        public string? ApprovedBy { get; set; }

        public string? ApprovedByName { get; set; }

        public DateTime? ApprovedDate { get; set; }

        [StringLength(500)]
        public string? RejectedReason { get; set; }

        // Multi-level approval chain (1 = Reporting Manager, 2 = Department
        // Head, 3 = HR) - only meaningful while Status == Pending. Same
        // chain as Leave.
        public int CurrentLevel { get; set; }

        public string? CurrentLevelName { get; set; }

        // The specific employee who can currently act, when the level maps
        // to one (Level 1/2). Null for Level 3, which is role-based (any HR
        // user) rather than tied to one person.
        public string? CurrentApproverEmployeeId { get; set; }

        [StringLength(500)]
        public string? SendBackReason { get; set; }

        public DateTime CreatedOn { get; set; }

        public string? CreatedBy { get; set; }

        public DateTime? ModifiedOn { get; set; }

        public string? ModifiedBy { get; set; }
    }

    public class RequestRegularizationDto
    {
        public string? TenantId { get; set; }

        [Required(ErrorMessage = "Employee is required")]
        public string EmployeeId { get; set; }

        [Required(ErrorMessage = "Date is required")]
        [DataType(DataType.Date)]
        public DateTime Date { get; set; }

        public DateTime? RequestedFirstIn { get; set; }

        public DateTime? RequestedLastOut { get; set; }

        [Required(ErrorMessage = "Regularization type is required")]
        [Display(Name = "Regularization Type")]
        public RegularizationType? RegularizationType { get; set; }

        // Relative path / file name of an uploaded supporting document.
        public string? SupportingDocument { get; set; }

        [Required(ErrorMessage = "Reason is required")]
        [StringLength(500, ErrorMessage = "Reason cannot exceed 500 characters")]
        public string? Reason { get; set; }

        public DateTime CreatedOn { get; set; }

        public string? CreatedBy { get; set; }

        public DateTime? ModifiedOn { get; set; }

        public string? ModifiedBy { get; set; }
    }

    public class ApproveRegularizationRequestDto
    {
        [Required(ErrorMessage = "Attendance Correction is required")]
        public string AttendanceRegularizationId { get; set; }

        [Required(ErrorMessage = "Approver is required")]
        public string ApprovedBy { get; set; }

        [StringLength(500)]
        public string? Remarks { get; set; }

        // Optional: the final approver may correct the requested times.
        // Null = approve exactly what was requested.
        public DateTime? ApprovedFirstIn { get; set; }

        public DateTime? ApprovedLastOut { get; set; }

        public DateTime CreatedOn { get; set; }

        public string? CreatedBy { get; set; }
    }

    public class RejectRegularizationRequestDto
    {
        [Required(ErrorMessage = "Attendance Correction is required")]
        public string AttendanceRegularizationId { get; set; }

        [Required(ErrorMessage = "Rejected By is required")]
        public string RejectedBy { get; set; }

        [Required(ErrorMessage = "Rejected Reason is required")]
        [StringLength(500, ErrorMessage = "Rejected Reason cannot exceed 500 characters")]
        public string RejectedReason { get; set; }

        public DateTime RejectedOn { get; set; }
    }

    public class SendBackRegularizationRequestDto
    {
        [Required(ErrorMessage = "Attendance Correction is required")]
        public string AttendanceRegularizationId { get; set; }

        [Required(ErrorMessage = "Acting user is required")]
        public string ActionBy { get; set; }

        [Required(ErrorMessage = "Please explain why this is being sent back.")]
        [StringLength(500, ErrorMessage = "Reason cannot exceed 500 characters")]
        public string SendBackReason { get; set; }
    }

    public class CancelRegularizationRequestDto
    {
        [Required(ErrorMessage = "Attendance Correction is required")]
        public string AttendanceRegularizationId { get; set; }

        [Required(ErrorMessage = "Cancelled By is required")]
        public string CancelledBy { get; set; }

        public DateTime CancelledOn { get; set; }
    }

    public class AttendanceRegularizationFilterRequestDto
    {
        [Display(Name = "Employee")]
        public string? EmployeeId { get; set; }

        [Display(Name = "Status")]
        public ApprovalStatus? Status { get; set; }

        [DataType(DataType.Date)]
        [Display(Name = "From Date")]
        public DateTime? FromDate { get; set; }

        [DataType(DataType.Date)]
        [Display(Name = "To Date")]
        public DateTime? ToDate { get; set; }
    }

    public class AttendanceRegularizationApprovalHistoryDetailDto
    {
        public string? Id { get; set; }

        public string AttendanceRegularizationId { get; set; }

        public string? AttendanceRegularizationNo { get; set; }

        public string EmployeeId { get; set; }

        public string? EmployeeName { get; set; }

        public DateTime Date { get; set; }

        public DateTime? RequestedFirstIn { get; set; }

        public DateTime? RequestedLastOut { get; set; }

        public string ActionBy { get; set; }

        public string? ActionByName { get; set; }

        public ApprovalStatus Action { get; set; }

        public string? Remarks { get; set; }

        public DateTime ActionDate { get; set; }

        public DateTime CreatedOn { get; set; }

        public string? CreatedBy { get; set; }
    }

    // One punch on the attendance day a regularization request is about,
    // shown to approvers so they can compare device punches with the
    // requested correction. Read-only - regularization never edits these.
    public class RegularizationPunchLogDto
    {
        public DateTime PunchTime { get; set; }
        public string PunchType { get; set; }

        // Biometric | Regularization | Manual | Device
        public string Source { get; set; }

        public string? DeviceId { get; set; }
    }
}
