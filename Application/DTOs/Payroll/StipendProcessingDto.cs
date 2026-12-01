using System;
using System.Collections.Generic;

namespace Application.DTOs.Payroll
{
    public class StipendProcessingQuery
    {
        public int? Year { get; set; }
        public int? Month { get; set; }
        public string? Status { get; set; }
        public string? Employee { get; set; }
        public int Page { get; set; } = 1;
        public int PageSize { get; set; } = 20;
    }

    public class StipendProcessingSummary { public int Total { get; set; } public int Draft { get; set; } public int Pending { get; set; } public int Approved { get; set; } public int Processed { get; set; } public int Paid { get; set; } public decimal PaidAmount { get; set; } }

    public class StipendProcessingDto
    {
        public string Id { get; set; } = "";
        public string RunNumber { get; set; } = "";
        public int PeriodYear { get; set; }
        public int PeriodMonth { get; set; }
        public string PeriodText { get; set; } = "";
        public DateTime PeriodFrom { get; set; }
        public DateTime PeriodTo { get; set; }
        public int Status { get; set; }
        public string StatusText { get; set; } = "";
        public int TotalEmployees { get; set; }
        public decimal TotalGross { get; set; }
        public decimal TotalDeductions { get; set; }
        public decimal TotalNet { get; set; }
        public string? Remarks { get; set; }
        public string? CreatedByName { get; set; }
        public DateTime CreatedOn { get; set; }
        public string? SubmittedBy { get; set; }
        public DateTime? SubmittedOn { get; set; }
        public string? ApprovedBy { get; set; }
        public DateTime? ApprovedOn { get; set; }
        public string? ProcessedBy { get; set; }
        public DateTime? ProcessedOn { get; set; }
        public DateTime? PaidOn { get; set; }
        public string? PaymentReference { get; set; }
        public string? ApprovalRemarks { get; set; }
        public bool IsEditable { get; set; }
    }

    public class StipendProcessingListResult
    {
        public List<StipendProcessingDto> Items { get; set; } = new();
        public int TotalCount { get; set; }
        public int Page { get; set; }
        public int PageSize { get; set; }
        public StipendProcessingSummary Summary { get; set; } = new();
    }

    public class StipendDeductionDto
    {
        public string? Id { get; set; }
        public string DeductionType { get; set; } = "Other";
        public decimal Amount { get; set; }
        public string? Remarks { get; set; }
    }

    public class StipendProcessingLineDto
    {
        public string Id { get; set; } = "";
        public string EmployeeId { get; set; } = "";
        public string? EmployeeCode { get; set; }
        public string? EmployeeName { get; set; }
        public string? Department { get; set; }
        public string StructureCode { get; set; } = "";
        public int StructureVersion { get; set; }
        public int CalculationMethod { get; set; }
        public decimal Rate { get; set; }
        public string RateText { get; set; } = "";
        public string ProrationBasis { get; set; } = "";
        public decimal PeriodDays { get; set; }
        public decimal PayableDays { get; set; }
        public decimal AbsentDays { get; set; }
        public decimal Hours { get; set; }
        public decimal GrossAmount { get; set; }
        public decimal TotalDeductions { get; set; }
        public decimal NetAmount { get; set; }
        public string? Breakdown { get; set; }
        public string? Remarks { get; set; }
        public bool Excluded { get; set; }
        public string? ExcludeReason { get; set; }
        public string PaymentMethod { get; set; } = "";
        public string? BankAccountReference { get; set; }
        public string PaymentStatus { get; set; } = "";
        /// <summary>Deduction types the structure allows for this line (PT / TDS / Other / Recovery / Advance).</summary>
        public List<string> AllowedDeductions { get; set; } = new();
        public List<StipendDeductionDto> Deductions { get; set; } = new();
    }

    public class StipendProcessingDetailDto
    {
        public StipendProcessingDto Run { get; set; } = new();
        public List<StipendProcessingLineDto> Lines { get; set; } = new();
        public List<StipendHistoryDto> Events { get; set; } = new();
        public List<string> Warnings { get; set; } = new();
    }

    public class StipendProcessingCreateRequest
    {
        public int Year { get; set; }
        public int Month { get; set; }
        public string? Remarks { get; set; }
        /// <summary>Optional: restrict the run to these employees (otherwise every eligible assignment of the month).</summary>
        public List<string>? EmployeeIds { get; set; }
    }

    public class StipendLineUpdate
    {
        public bool Excluded { get; set; }
        public string? ExcludeReason { get; set; }
        public string? Remarks { get; set; }
        public List<StipendDeductionDto> Deductions { get; set; } = new();
    }

    public class StipendPayRequest
    {
        public DateTime PaidOn { get; set; } = DateTime.Today;
        public string? Reference { get; set; }
        public string? Remarks { get; set; }
    }

    public class StipendProcessingSaveResult { public string Id { get; set; } = ""; public string Message { get; set; } = ""; public List<string> Warnings { get; set; } = new(); }
}
