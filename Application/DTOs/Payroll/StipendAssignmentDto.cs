using System;
using System.Collections.Generic;

namespace Application.DTOs.Payroll
{
    public class StipendAssignmentDto
    {
        public string? Id { get; set; }
        public string EmployeeId { get; set; } = "";
        public string StructureId { get; set; } = "";
        public DateTime EffectiveFrom { get; set; } = DateTime.Today;
        public DateTime? EffectiveTo { get; set; }
        public string PaymentMethod { get; set; } = "BankTransfer";
        public string? BankAccountId { get; set; }
        public string? Remarks { get; set; }
        /// <summary>Request to override overlap / eligibility rules. Only honoured for users holding the Approve permission.</summary>
        public bool OverrideRules { get; set; }
        public string? OverrideReason { get; set; }

        // ---- read-only
        public string? EmployeeCode { get; set; }
        public string? EmployeeName { get; set; }
        public string? Department { get; set; }
        public string? Designation { get; set; }
        public string? Branch { get; set; }
        public DateTime? JoiningDate { get; set; }
        public string? EmploymentType { get; set; }
        public string StructureCode { get; set; } = "";
        public int StructureVersion { get; set; }
        public string? StructureName { get; set; }
        public string? StipendType { get; set; }
        public int CalculationMethod { get; set; }
        public decimal Amount { get; set; }
        public string RateText { get; set; } = "";
        public string PaymentFrequency { get; set; } = "";
        public string? BankAccountReference { get; set; }
        public int Status { get; set; } = 1;
        public string DisplayStatus { get; set; } = "Active";   // Upcoming / Active / Ended / Cancelled
        public string? RevisionOfId { get; set; }
        public string? OverrideBy { get; set; }
        public DateTime? CreatedOn { get; set; }
        public string? CreatedByName { get; set; }
    }

    public class StipendAssignmentQuery
    {
        public string? Employee { get; set; }      // code or name
        public string? EmployeeId { get; set; }
        public string? StructureId { get; set; }
        public string? Type { get; set; }
        public string? Status { get; set; }        // Upcoming, Active, Ended, Cancelled
        public DateTime? EffectiveDate { get; set; }
        public int Page { get; set; } = 1;
        public int PageSize { get; set; } = 20;
    }

    public class StipendAssignmentSummary { public int Total { get; set; } public int Active { get; set; } public int Upcoming { get; set; } public int Ended { get; set; } public int Cancelled { get; set; } }

    public class StipendAssignmentListResult
    {
        public List<StipendAssignmentDto> Items { get; set; } = new();
        public int TotalCount { get; set; }
        public int Page { get; set; }
        public int PageSize { get; set; }
        public StipendAssignmentSummary Summary { get; set; } = new();
    }

    public class StipendRevisionDto
    {
        public string? OldStructureCode { get; set; }
        public string? NewStructureCode { get; set; }
        public decimal OldAmount { get; set; }
        public decimal NewAmount { get; set; }
        public DateTime EffectiveFrom { get; set; }
        public string? Reason { get; set; }
        public string? RevisedBy { get; set; }
        public DateTime RevisedOn { get; set; }
    }

    public class StipendAssignmentDetailDto
    {
        public StipendAssignmentDto Assignment { get; set; } = new();
        /// <summary>Every assignment of this employee, newest first (assignment history).</summary>
        public List<StipendAssignmentDto> History { get; set; } = new();
        public List<StipendRevisionDto> Revisions { get; set; } = new();
        public List<StipendHistoryDto> Events { get; set; } = new();
        public StipendPreviewDto Preview { get; set; } = new();
    }

    public class StipendBankOptionDto { public string Id { get; set; } = ""; public string Reference { get; set; } = ""; public bool IsPrimary { get; set; } }

    public class EmployeeStipendInfoDto
    {
        public string Id { get; set; } = "";
        public string EmployeeCode { get; set; } = "";
        public string FullName { get; set; } = "";
        public string? Department { get; set; }
        public string? Designation { get; set; }
        public string? Branch { get; set; }
        public DateTime JoiningDate { get; set; }
        public string EmploymentType { get; set; } = "";
        public bool IsEligible { get; set; }
        public List<string> Warnings { get; set; } = new();
        public List<StipendBankOptionDto> BankAccounts { get; set; } = new();
        public List<StipendAssignmentDto> Assignments { get; set; } = new();
    }

    public class StipendStructureOptionDto
    {
        public string Id { get; set; } = "";
        public string Code { get; set; } = "";
        public int Version { get; set; }
        public string Name { get; set; } = "";
        public string StipendType { get; set; } = "";
        public string RateText { get; set; } = "";
        public string PaymentFrequency { get; set; } = "";
        public DateTime EffectiveFrom { get; set; }
        public DateTime? EffectiveTo { get; set; }
        public string Basis { get; set; } = "";
        public decimal GrossFullMonth { get; set; }
        public string? ProratedNote { get; set; }
        public decimal ProratedExample { get; set; }
    }

    public class StipendReviseRequest
    {
        public string StructureId { get; set; } = "";
        public DateTime EffectiveFrom { get; set; }
        public DateTime? EffectiveTo { get; set; }
        public string? Reason { get; set; }
        public bool OverrideRules { get; set; }
        public string? OverrideReason { get; set; }
    }

    public class StipendDetailsUpdate { public string PaymentMethod { get; set; } = "BankTransfer"; public string? BankAccountId { get; set; } public string? Remarks { get; set; } }
    public class StipendEndRequest { public DateTime EndDate { get; set; } public string? Remarks { get; set; } }
    public class StipendAssignmentSaveResult { public string Id { get; set; } = ""; public string Message { get; set; } = ""; }
}
