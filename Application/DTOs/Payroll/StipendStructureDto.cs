using System;
using System.Collections.Generic;

namespace Application.DTOs.Payroll
{
    /// <summary>Save request and read model for a stipend structure. Server-set fields are ignored on save.</summary>
    public class StipendStructureDto
    {
        public string? Id { get; set; }
        public string? TenantId { get; set; }
        public string? CompanyId { get; set; }
        public string? CreatedBy { get; set; }
        public string? ModifiedBy { get; set; }

        public string? StructureCode { get; set; }
        public int Version { get; set; } = 1;
        public string? Name { get; set; }
        public string? Description { get; set; }
        public string StipendType { get; set; } = "Internship";
        public string? RevisionOfId { get; set; }
        public int Status { get; set; } = 1;
        public DateTime EffectiveFrom { get; set; } = DateTime.Today;
        public DateTime? EffectiveTo { get; set; }

        public int CalculationMethod { get; set; } = 1;
        public decimal MonthlyAmount { get; set; }
        public decimal DailyRate { get; set; }
        public decimal HourlyRate { get; set; }
        public string PaymentFrequency { get; set; } = "Monthly";
        public string Currency { get; set; } = "INR";
        public decimal? MinAmount { get; set; }
        public decimal? MaxAmount { get; set; }
        public string RoundingRule { get; set; } = "Nearest";
        public int RoundingPrecision { get; set; } = 1;

        public string PaymentCycle { get; set; } = "Monthly";
        public int PaymentDay { get; set; }
        public bool ProrationApplicable { get; set; }
        public string ProrationBasis { get; set; } = "CalendarDays";
        public bool AttendanceBased { get; set; }
        public bool UnpaidAbsenceDeduction { get; set; }
        public bool JoiningDateProration { get; set; }
        public bool ExitDateProration { get; set; }
        public string HolidayTreatment { get; set; } = "PaidHolidaysAndWeeklyOff";

        public bool PtApplicable { get; set; }
        public bool TdsApplicable { get; set; }
        public bool OtherDeductionsApplicable { get; set; }
        public bool RecoveryApplicable { get; set; }
        public bool AdvanceAdjustmentApplicable { get; set; }

        public bool ApprovalRequired { get; set; } = true;
        public string? ApprovalAuthority { get; set; }
        public int ApprovalLevel { get; set; } = 1;

        // ---- read-only (filled by the service)
        public string StatusText { get; set; } = "Draft";
        public string DisplayStatus { get; set; } = "Draft";   // Draft / Pending / Rejected / Inactive / Expired / Upcoming / Active
        public string MethodText { get; set; } = "";
        public string RateText { get; set; } = "";
        public string? CreatedByName { get; set; }
        public DateTime? CreatedOn { get; set; }
        public string? SubmittedBy { get; set; }
        public DateTime? SubmittedOn { get; set; }
        public string? ApprovedBy { get; set; }
        public DateTime? ApprovedOn { get; set; }
        public string? RejectedBy { get; set; }
        public DateTime? RejectedOn { get; set; }
        public string? ApprovalRemarks { get; set; }
        public bool IsLocked { get; set; }   // Pending / Approved / Inactive => not editable in place
    }

    public class StipendListQuery
    {
        public string? Code { get; set; }
        public string? Name { get; set; }
        public string? Type { get; set; }
        public string? Frequency { get; set; }
        /// <summary>Draft, Pending, Rejected, Active, Upcoming, Inactive (also covers expired).</summary>
        public string? Status { get; set; }
        public DateTime? EffectiveDate { get; set; }
        public int Page { get; set; } = 1;
        public int PageSize { get; set; } = 20;
    }

    public class StipendSummaryDto
    {
        public int Total { get; set; }
        public int Active { get; set; }
        public int Draft { get; set; }
        public int Upcoming { get; set; }
        public int Inactive { get; set; }
        public int Pending { get; set; }
    }

    public class StipendListResult
    {
        public List<StipendStructureDto> Items { get; set; } = new();
        public int TotalCount { get; set; }
        public int Page { get; set; }
        public int PageSize { get; set; }
        public StipendSummaryDto Summary { get; set; } = new();
    }

    public class StipendHistoryDto
    {
        public string Action { get; set; } = "";
        public string? PreviousStatus { get; set; }
        public string NewStatus { get; set; } = "";
        public string? Remarks { get; set; }
        public string? ActionBy { get; set; }
        public DateTime ActionOn { get; set; }
        public int Version { get; set; }
    }

    public class StipendDetailDto
    {
        public StipendStructureDto Structure { get; set; } = new();
        public List<StipendHistoryDto> History { get; set; } = new();
        public List<StipendStructureDto> Versions { get; set; } = new();
        public StipendPreviewDto Preview { get; set; } = new();
    }

    public class StipendValidationResult
    {
        public List<string> Errors { get; set; } = new();
        public List<string> Warnings { get; set; } = new();
        public bool IsValid => Errors.Count == 0;
    }

    public class StipendSaveResult
    {
        public string Id { get; set; } = "";
        public string StructureCode { get; set; } = "";
        public int Version { get; set; }
        public bool IsRevision { get; set; }
        public string Message { get; set; } = "";
    }

    public class StipendActionRequest { public string? Remarks { get; set; } }

    /// <summary>Sample calculation for the structure's own rules (full-month, no deductions).</summary>
    public class StipendPreviewDto
    {
        public string Basis { get; set; } = "";
        public decimal GrossFullMonth { get; set; }
        public decimal ProratedExample { get; set; }
        public string? ProratedNote { get; set; }
    }
}
