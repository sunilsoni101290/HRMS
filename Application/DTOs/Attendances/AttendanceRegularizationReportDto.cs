using System;
using System.Collections.Generic;
using static Domain.Enums.EnumExtensions;

namespace Application.DTOs.Attendances
{
    // ReportType: employee | department | pending | approved | rejected |
    // history | manager | monthly
    public class RegularizationReportRequestDto
    {
        public string? ReportType { get; set; }
        public DateTime? FromDate { get; set; }
        public DateTime? ToDate { get; set; }
        public string? EmployeeId { get; set; }
        public string? DepartmentId { get; set; }
        public string? BranchId { get; set; }
        public ApprovalStatus? Status { get; set; }
    }

    // One regularization request (employee/department/pending/approved/
    // rejected reports) or one applied correction (history report).
    public class RegularizationReportRowDto
    {
        public string? RequestNumber { get; set; }
        public string? EmployeeCode { get; set; }
        public string? EmployeeName { get; set; }
        public string? DepartmentName { get; set; }
        public DateTime Date { get; set; }
        public string? RegularizationType { get; set; }

        public DateTime? OriginalFirstIn { get; set; }
        public DateTime? OriginalLastOut { get; set; }
        public DateTime? RequestedFirstIn { get; set; }
        public DateTime? RequestedLastOut { get; set; }
        public DateTime? ApprovedFirstIn { get; set; }
        public DateTime? ApprovedLastOut { get; set; }

        public string? Status { get; set; }
        public string? Reason { get; set; }
        public DateTime SubmittedOn { get; set; }
        public string? ApprovedByName { get; set; }
        public DateTime? AppliedDate { get; set; }

        // History report only.
        public string? OriginalStatus { get; set; }
        public string? CorrectedStatus { get; set; }
        public decimal? OriginalWorkingHours { get; set; }
        public decimal? CorrectedWorkingHours { get; set; }
        public bool PayrollAdjustmentRequired { get; set; }
    }

    // Grouped counts (manager-wise and monthly summary reports).
    public class RegularizationReportSummaryRowDto
    {
        public string Group { get; set; } = string.Empty;
        public int Total { get; set; }
        public int Pending { get; set; }
        public int Approved { get; set; }
        public int Rejected { get; set; }
        public int Returned { get; set; }
        public int Cancelled { get; set; }
    }

    public class RegularizationReportDto
    {
        public string Title { get; set; } = string.Empty;
        public string ReportType { get; set; } = string.Empty;
        public List<RegularizationReportRowDto> Rows { get; set; } = new();
        public List<RegularizationReportSummaryRowDto> Summary { get; set; } = new();
    }
}
