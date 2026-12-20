using System;
using System.Collections.Generic;

namespace Application.DTOs.Training
{
    public class StipendLookups
    {
        /// <summary>Approved stipend structure versions of the tenant (Name = "CODE v1 - name").</summary>
        public List<TrainingLookupItem> Structures { get; set; } = new();
        /// <summary>Trainees who can still receive a stipend (not Completed / Failed / Discontinued), in the caller's branch scope.</summary>
        public List<EligibleTraineeItem> Trainees { get; set; } = new();
    }

    // ------------------------------------------------------------------ assignments
    public class StipendAssignmentQuery
    {
        public string? Search { get; set; }
        public string? Status { get; set; }       // Upcoming / Active / Ended / Cancelled
        public string? TraineeId { get; set; }
        public int Page { get; set; } = 1;
        public int PageSize { get; set; } = 25;
    }

    public class StipendAssignmentDto
    {
        public string? Id { get; set; }
        public string? TraineeId { get; set; }
        public string? TraineeCode { get; set; }
        public string? TraineeName { get; set; }
        public string? StructureId { get; set; }
        public string? StructureCode { get; set; }
        public int StructureVersion { get; set; }
        public string? StructureName { get; set; }
        public int CalculationMethod { get; set; }
        public string? RateText { get; set; }
        public decimal Amount { get; set; }
        public string? PaymentFrequency { get; set; }
        public DateTime? EffectiveFrom { get; set; }
        public DateTime? EffectiveTo { get; set; }
        public string? PaymentMethod { get; set; }
        public string? Remarks { get; set; }
        public string? Status { get; set; }
        public string? CancelReason { get; set; }
        /// <summary>True when no run line references it, so it can still be edited / cancelled in place.</summary>
        public bool Unused { get; set; }
    }

    public class StipendAssignmentSummary { public int Total { get; set; } public int Active { get; set; } public int Upcoming { get; set; } public int Ended { get; set; } public int Cancelled { get; set; } }
    public class StipendAssignmentListResult : TrainingPagedResult<StipendAssignmentDto> { public StipendAssignmentSummary Summary { get; set; } = new(); }
    public class StipendAssignmentEndRequest { public DateTime? EffectiveTo { get; set; } public string? Remarks { get; set; } }
    public class StipendReasonRequest { public string? Remarks { get; set; } }

    // ------------------------------------------------------------------ runs
    public class StipendRunQuery
    {
        public int? Year { get; set; }
        public int? Month { get; set; }
        public string? Status { get; set; }
        public int Page { get; set; } = 1;
        public int PageSize { get; set; } = 25;
    }

    public class StipendRunLineDto
    {
        public string Id { get; set; } = "";
        public string TraineeId { get; set; } = "";
        public string TraineeCode { get; set; } = "";
        public string TraineeName { get; set; } = "";
        public string? StructureCode { get; set; }
        public string? RateText { get; set; }
        public decimal PeriodDays { get; set; }
        public decimal PayableDays { get; set; }
        public decimal AbsentDays { get; set; }
        public decimal Hours { get; set; }
        public decimal GrossAmount { get; set; }
        public decimal DeductionAmount { get; set; }
        public decimal NetAmount { get; set; }
        public string? DeductionRemarks { get; set; }
        public string? Breakdown { get; set; }
        public string? Remarks { get; set; }
        public bool Excluded { get; set; }
        public string? ExcludeReason { get; set; }
        public bool CanDeduct { get; set; }
        public string? PaymentStatus { get; set; }
    }

    public class StipendRunDto
    {
        public string? Id { get; set; }
        public string? RunNumber { get; set; }
        public int PeriodYear { get; set; }
        public int PeriodMonth { get; set; }
        public DateTime PeriodFrom { get; set; }
        public DateTime PeriodTo { get; set; }
        public string? Status { get; set; }
        public int TotalTrainees { get; set; }
        public decimal TotalGross { get; set; }
        public decimal TotalDeductions { get; set; }
        public decimal TotalNet { get; set; }
        public string? Remarks { get; set; }
        public string? ApprovedBy { get; set; }
        public DateTime? ApprovedOn { get; set; }
        public string? ApprovalRemarks { get; set; }
        public DateTime? PaidOn { get; set; }
        public string? PaymentReference { get; set; }
        public string? CancelReason { get; set; }
        public List<StipendRunLineDto> Lines { get; set; } = new();
    }

    public class StipendRunSummary { public int Total { get; set; } public int Draft { get; set; } public int Approved { get; set; } public int Paid { get; set; } public decimal PaidNet { get; set; } }
    public class StipendRunListResult : TrainingPagedResult<StipendRunDto> { public StipendRunSummary Summary { get; set; } = new(); }
    public class StipendRunCreateRequest { public int Year { get; set; } public int Month { get; set; } public string? Remarks { get; set; } }
    public class StipendLineUpdateRequest { public decimal DeductionAmount { get; set; } public string? DeductionRemarks { get; set; } public bool Excluded { get; set; } public string? ExcludeReason { get; set; } public string? Remarks { get; set; } }
    public class StipendRunActionRequest { public string? Remarks { get; set; } public DateTime? PaidOn { get; set; } public string? PaymentReference { get; set; } }
    public class StipendRunResult { public string Id { get; set; } = ""; public string Message { get; set; } = ""; public List<string> Warnings { get; set; } = new(); }
}
