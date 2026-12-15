using System;
using System.Collections.Generic;

namespace Application.DTOs.EmployeeProfile
{
    /// <summary>Everything the profile header shows. All values come from the employee record (and its organisation links).</summary>
    public class ProfileSummaryDto
    {
        public string Id { get; set; } = "";
        public string EmployeeCode { get; set; } = "";
        public string FullName { get; set; } = "";
        public string Status { get; set; } = "Active";           // Active / Inactive / On Hold / Resigned
        public string? StatusReason { get; set; }
        public string? Designation { get; set; }
        public string? Department { get; set; }
        public string? Company { get; set; }
        public string? Location { get; set; }                    // branch
        public string? ReportingManager { get; set; }
        public string? ReportingManagerId { get; set; }
        public DateTime JoiningDate { get; set; }
        public DateTime? RelievingDate { get; set; }
        public string? EmploymentType { get; set; }
        public string Tenure { get; set; } = "";
        public bool CanChangeStatus { get; set; }
    }

    public class ProfilePersonalDto
    {
        public string? FatherName { get; set; }
        public string? MotherName { get; set; }
        public string? Category { get; set; }
        public string? BloodGroup { get; set; }
        public string? Religion { get; set; }
        public string? Languages { get; set; }
    }

    public class ProfileContactDto
    {
        public string? AlternateMobile { get; set; }
        public string? PersonalEmail { get; set; }
        public string? CurrentAddress { get; set; }
        public string? PermanentAddress { get; set; }
        public string? City { get; set; }
        public string? State { get; set; }
        /// <summary>True when AlternateMobile / PersonalEmail are returned masked (caller may not edit).</summary>
        public bool Masked { get; set; }
    }

    public class ProfileExtrasDto
    {
        public ProfilePersonalDto Personal { get; set; } = new();
        public ProfileContactDto Contact { get; set; } = new();
    }

    public class ChangeStatusRequest
    {
        public string Status { get; set; } = "";
        public string? Reason { get; set; }
    }

    public class KycItemDto
    {
        public string Key { get; set; } = "";               // aadhaar / pan
        public string Label { get; set; } = "";
        public string? Masked { get; set; }
        public bool Present { get; set; }
        /// <summary>Verification of the matching uploaded document (Pending / Verified / Rejected), or "No document".</summary>
        public string Verification { get; set; } = "No document";
    }

    public class AttendanceSummaryDto
    {
        public int Year { get; set; }
        public int Month { get; set; }
        public Dictionary<string, int> StatusCounts { get; set; } = new();
        public int LateCount { get; set; }
        public decimal TotalWorkingHours { get; set; }
        public decimal OvertimeHours { get; set; }
        public List<AttendanceRowDto> Recent { get; set; } = new();
        public List<LeaveRowDto> Leaves { get; set; } = new();
    }

    public class AttendanceRowDto
    {
        public DateTime Date { get; set; }
        public string Status { get; set; } = "";
        public DateTime? FirstIn { get; set; }
        public DateTime? LastOut { get; set; }
        public decimal Hours { get; set; }
        public bool IsLate { get; set; }
    }

    public class LeaveRowDto
    {
        public string LeaveType { get; set; } = "";
        public DateTime FromDate { get; set; }
        public DateTime ToDate { get; set; }
        public decimal Days { get; set; }
        public string? Reason { get; set; }
    }

    public class PayrollSummaryDto
    {
        public bool HasStructure { get; set; }
        public DateTime? EffectiveFrom { get; set; }
        public DateTime? EffectiveTo { get; set; }
        public string? TemplateName { get; set; }
        public int? TemplateVersion { get; set; }
        public decimal MonthlyEarnings { get; set; }
        public decimal MonthlyDeductions { get; set; }
        public decimal AnnualGross { get; set; }
        public List<PayrollComponentDto> Components { get; set; } = new();
        public List<PayrollStructureHistoryDto> History { get; set; } = new();
        public List<PayrollRunDto> RecentPayrolls { get; set; } = new();
    }

    public class PayrollComponentDto { public string Name { get; set; } = ""; public bool IsEarning { get; set; } public decimal Amount { get; set; } }
    public class PayrollStructureHistoryDto { public DateTime EffectiveFrom { get; set; } public DateTime? EffectiveTo { get; set; } public string? Template { get; set; } public string? Remarks { get; set; } }
    public class PayrollRunDto { public int Year { get; set; } public int Month { get; set; } public decimal Gross { get; set; } public decimal Net { get; set; } public string Status { get; set; } = ""; }

    public class ProfileHistoryItemDto
    {
        public DateTime Date { get; set; }
        public string Category { get; set; } = "";
        public string Action { get; set; } = "";
        public string? Details { get; set; }
        public string? By { get; set; }
    }
}
