using System;
using System.Collections.Generic;

namespace Application.DTOs.Training
{
    // ------------------------------------------------------------------ completion
    public class CompletionRowDto
    {
        public string Id { get; set; } = "";
        public string TraineeId { get; set; } = "";
        public string TraineeCode { get; set; } = "";
        public string TraineeName { get; set; } = "";
        public string TraineeStatus { get; set; } = "";
        public string Status { get; set; } = "";
        public int SessionsHeld { get; set; }
        public int SessionsAttended { get; set; }
        public int PendingSessions { get; set; }
        public decimal AttendancePercentage { get; set; }
        public int AssessmentsTotal { get; set; }
        public int AssessmentsPassed { get; set; }
        public bool AttendanceMet { get; set; }
        public bool SessionsMet { get; set; }
        public bool AssessmentMet { get; set; }
        public bool PracticalMet { get; set; }
        public bool AllCriteriaMet { get; set; }
        public bool TrainerApproved { get; set; }
        public string? TrainerRemarks { get; set; }
        public DateTime? CompletionDate { get; set; }
        public string? Grade { get; set; }
        public string? DecisionRemarks { get; set; }
        public bool HasCertificate { get; set; }
        public DateTime? EvaluatedOn { get; set; }
    }

    public class CompletionBatchDto
    {
        public string BatchId { get; set; } = "";
        public string BatchCode { get; set; } = "";
        public string BatchName { get; set; } = "";
        public string ProgramName { get; set; } = "";
        public string BatchStatus { get; set; } = "";
        public decimal? MinAttendancePercentage { get; set; }
        public bool RequirePractical { get; set; }
        public List<CompletionRowDto> Rows { get; set; } = new();
    }

    public class CompletionDecisionRequest { public string? Decision { get; set; } public string? Grade { get; set; } public DateTime? CompletionDate { get; set; } public string? Remarks { get; set; } }
    public class CompletionTrainerRequest { public bool Approved { get; set; } public string? Remarks { get; set; } }

    // ------------------------------------------------------------------ certificates
    public class CertificateQuery
    {
        public string? Search { get; set; }
        public string? Status { get; set; }
        public int Page { get; set; } = 1;
        public int PageSize { get; set; } = 25;
    }

    public class CertificateDto
    {
        public string? Id { get; set; }
        public string? CertificateNumber { get; set; }
        public string? VerificationCode { get; set; }
        public string? TraineeId { get; set; }
        public string? TraineeCode { get; set; }
        public string? TraineeName { get; set; }
        public string? ProgramName { get; set; }
        public string? BatchName { get; set; }
        public DateTime TrainingFrom { get; set; }
        public DateTime TrainingTo { get; set; }
        public DateTime CompletionDate { get; set; }
        public string? Grade { get; set; }
        public string? TrainerName { get; set; }
        public string? AuthorizedSignatory { get; set; }
        public string? Status { get; set; }
        public DateTime IssuedOn { get; set; }
        public string? IssuedBy { get; set; }
        public string? CancelReason { get; set; }
        public bool IsReissue { get; set; }
        // ---- certificate branding / signatures (display only; filled by the service, never stored on the certificate)
        public string? CompanyName { get; set; }
        public string? CompanyLogoUrl { get; set; }
        public string? TrainerDesignation { get; set; }
        public string? TrainerSignatureUrl { get; set; }
        public string? AuthorizedSignatoryDesignation { get; set; }
        public string? AuthorizedSignatureUrl { get; set; }
    }

    public class CertificateSummary { public int Total { get; set; } public int Issued { get; set; } public int Cancelled { get; set; } public int Pending { get; set; } }
    public class CertificateListResult : TrainingPagedResult<CertificateDto> { public CertificateSummary Summary { get; set; } = new(); }
    public class CertificateIssueRequest { public string? CompletionId { get; set; } public string? AuthorizedSignatory { get; set; } }
    public class CertificateReasonRequest { public string? Remarks { get; set; } public string? AuthorizedSignatory { get; set; } }

    // ------------------------------------------------------------------ conversion
    public class ConversionQuery
    {
        public string? Search { get; set; }
        public string? Status { get; set; }
        public int Page { get; set; } = 1;
        public int PageSize { get; set; } = 25;
    }

    public class ConversionDto
    {
        public string? Id { get; set; }
        public string? TraineeId { get; set; }
        public string? TraineeCode { get; set; }
        public string? TraineeName { get; set; }
        public string? Status { get; set; }
        public string? BranchId { get; set; }
        public string? BranchName { get; set; }
        public string? DepartmentId { get; set; }
        public string? DepartmentName { get; set; }
        public string? DesignationId { get; set; }
        public string? DesignationName { get; set; }
        public DateTime? ProposedJoiningDate { get; set; }
        public bool InitiateProbation { get; set; }
        public string? Remarks { get; set; }
        public string? EmployeeId { get; set; }
        public string? EmployeeCode { get; set; }
        public string? EmployeeName { get; set; }
        public DateTime? ConvertedOn { get; set; }
        public string? CancelReason { get; set; }
        /// <summary>Verification data for the HR screen (read only).</summary>
        public int EducationCount { get; set; }
        public int DocumentCount { get; set; }
        public string? Mobile { get; set; }
        public string? Email { get; set; }
        public DateTime? TraineeEndDate { get; set; }
    }

    public class ConversionSummary { public int Eligible { get; set; } public int Initiated { get; set; } public int Converted { get; set; } public int Cancelled { get; set; } }
    public class ConversionListResult : TrainingPagedResult<ConversionDto> { public ConversionSummary Summary { get; set; } = new(); }
    public class ConversionLinkRequest { public string? EmployeeId { get; set; } public string? Remarks { get; set; } }
    public class ConversionLookups { public List<EligibleTraineeItem> Trainees { get; set; } = new(); }
}
