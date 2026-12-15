namespace Application.DTOs.Statutory
{
    /// <summary>What the Employee Create/Edit "Statutory Information" section posts. Plain identifiers appear ONLY here (input).</summary>
    public class EmployeeStatutoryInputDto
    {
        /// <summary>Hidden field the form always posts when the section was rendered; stops a missing section from being read as "clear everything".</summary>
        public bool Submitted { get; set; }

        public string? UANNumber { get; set; }
        public string? PFMemberId { get; set; }
        public string? PFEstablishmentCode { get; set; }
        public string? PFEstablishmentName { get; set; }
        /// <summary>Date the (new) PF Member ID / establishment applies from. Used when a PF history row is opened.</summary>
        public DateTime? PFMemberIdEffectiveFrom { get; set; }
        public string? PFChangeReason { get; set; }
        public string? ESICIPNumber { get; set; }

        /// <summary>null = not yet determined. Never inferred from an identifier.</summary>
        public bool? IsPFApplicable { get; set; }
        public DateTime? PFEffectiveFrom { get; set; }
        public DateTime? PFEffectiveTo { get; set; }
        public bool? IsESICApplicable { get; set; }
        public DateTime? ESICEffectiveFrom { get; set; }
        public DateTime? ESICEffectiveTo { get; set; }

        /// <summary>Applied only when the caller holds the Approve (verify) permission.</summary>
        public string? UANVerificationStatus { get; set; }
        public string? ESICVerificationStatus { get; set; }

        public string? Remarks { get; set; }

        public bool HasAnyValue =>
            !string.IsNullOrWhiteSpace(UANNumber) || !string.IsNullOrWhiteSpace(PFMemberId) ||
            !string.IsNullOrWhiteSpace(ESICIPNumber) || IsPFApplicable.HasValue || IsESICApplicable.HasValue ||
            !string.IsNullOrWhiteSpace(PFEstablishmentCode) || !string.IsNullOrWhiteSpace(PFEstablishmentName) ||
            !string.IsNullOrWhiteSpace(Remarks);
    }

    /// <summary>Read model. Identifiers are masked; the plain values are filled only when the caller may reveal them.</summary>
    public class EmployeeStatutoryDto
    {
        public bool Exists { get; set; }
        public string EmployeeId { get; set; } = string.Empty;

        public string? UANMasked { get; set; }
        public string? PFMemberIdMasked { get; set; }
        public string? ESICIPMasked { get; set; }

        // Populated only when reveal was requested AND allowed.
        public string? UANNumber { get; set; }
        public string? PFMemberId { get; set; }
        public string? ESICIPNumber { get; set; }

        public bool? IsPFApplicable { get; set; }
        public DateTime? PFEffectiveFrom { get; set; }
        public DateTime? PFEffectiveTo { get; set; }
        public bool? IsESICApplicable { get; set; }
        public DateTime? ESICEffectiveFrom { get; set; }
        public DateTime? ESICEffectiveTo { get; set; }

        public string? PFEstablishmentCode { get; set; }
        public string? PFEstablishmentName { get; set; }
        public DateTime? PFMemberIdEffectiveFrom { get; set; }

        public string UANVerificationStatus { get; set; } = "Pending";
        public DateTime? UANVerifiedOn { get; set; }
        public string ESICVerificationStatus { get; set; } = "Pending";
        public DateTime? ESICVerifiedOn { get; set; }

        public string? Remarks { get; set; }
        public DateTime? ModifiedOn { get; set; }
        public string? ModifiedBy { get; set; }
        public DateTime CreatedOn { get; set; }
        public string? CreatedBy { get; set; }

        /// <summary>Items still outstanding, e.g. "UAN", "PF Member ID", "PF applicability".</summary>
        public List<string> PendingItems { get; set; } = new();
    }

    public class PFMembershipDto
    {
        public string Id { get; set; } = string.Empty;
        public string? PFMemberIdMasked { get; set; }
        public string? PFMemberId { get; set; }
        public string? EstablishmentCode { get; set; }
        public string? EstablishmentName { get; set; }
        public DateTime EffectiveFrom { get; set; }
        public DateTime? EffectiveTo { get; set; }
        public string ChangeReason { get; set; } = string.Empty;
        public string? Remarks { get; set; }
        public bool IsCurrent => EffectiveTo == null;
    }

    public class EmployeeStatutoryAuditDto
    {
        public string Action { get; set; } = string.Empty;
        public string? Details { get; set; }
        public string? PerformedBy { get; set; }
        public DateTime PerformedOn { get; set; }
    }

    public class EmployeeStatutoryFilterDto
    {
        public string? Search { get; set; }
        public string? DepartmentId { get; set; }
        /// <summary>Applicable | NotApplicable | Undetermined</summary>
        public string? PFApplicability { get; set; }
        public string? ESICApplicability { get; set; }
        /// <summary>Any | UAN | PF | ESIC - employees with that item pending.</summary>
        public string? Pending { get; set; }
        /// <summary>Pending | Verified | Rejected (UAN or ESIC)</summary>
        public string? Verification { get; set; }
    }

    /// <summary>Masked register row for the statutory / compliance report.</summary>
    public class EmployeeStatutoryListDto
    {
        public string EmployeeId { get; set; } = string.Empty;
        public string EmployeeCode { get; set; } = string.Empty;
        public string EmployeeName { get; set; } = string.Empty;
        public string? DepartmentName { get; set; }
        public string? DesignationName { get; set; }
        public DateTime? JoiningDate { get; set; }
        public bool HasRecord { get; set; }
        public string? UANMasked { get; set; }
        public string? PFMemberIdMasked { get; set; }
        public string? ESICIPMasked { get; set; }
        public bool? IsPFApplicable { get; set; }
        public bool? IsESICApplicable { get; set; }
        public DateTime? PFEffectiveFrom { get; set; }
        public DateTime? ESICEffectiveFrom { get; set; }
        public string UANVerificationStatus { get; set; } = "Pending";
        public string ESICVerificationStatus { get; set; } = "Pending";
        public List<string> PendingItems { get; set; } = new();
    }

    public class EmployeeStatutorySummaryDto
    {
        public int TotalEmployees { get; set; }
        public int WithRecord { get; set; }
        public int PFApplicable { get; set; }
        public int ESICApplicable { get; set; }
        public int Undetermined { get; set; }
        public int UANPending { get; set; }
        public int PFMemberPending { get; set; }
        public int ESICPending { get; set; }
    }

    /// <summary>
    /// Payroll / PF / ESIC / compliance reference for one employee as at a date. Applicability is only true when the flag is an
    /// explicit true inside its effective window. It is an eligibility reference - contributions are still calculated from the
    /// applicable statutory policies, never from this record.
    /// </summary>
    public class StatutoryPayrollReferenceDto
    {
        public string EmployeeId { get; set; } = string.Empty;
        public DateTime AsOf { get; set; }
        public bool HasRecord { get; set; }

        public bool PFApplicable { get; set; }
        public bool PFDetermined { get; set; }
        public bool ESICApplicable { get; set; }
        public bool ESICDetermined { get; set; }

        public bool UANAvailable { get; set; }
        public bool PFMemberIdAvailable { get; set; }
        public bool ESICIPAvailable { get; set; }
        public string UANVerificationStatus { get; set; } = "Pending";
        public string ESICVerificationStatus { get; set; } = "Pending";

        public string? UANMasked { get; set; }
        public string? PFMemberIdMasked { get; set; }
        public string? ESICIPMasked { get; set; }

        /// <summary>Plain identifiers: filled by the in-process service for payslip documents only; never by the HTTP API.</summary>
        public string? UAN { get; set; }
        public string? PFMemberId { get; set; }
        public string? ESICIPNumber { get; set; }

        public List<string> Warnings { get; set; } = new();
    }

    public class StatutoryBackfillResultDto
    {
        public bool Committed { get; set; }
        public int EmployeesScanned { get; set; }
        public int Created { get; set; }
        public int SkippedExisting { get; set; }
        public int SkippedInvalid { get; set; }
        public int SkippedDuplicate { get; set; }
        public List<string> Messages { get; set; } = new();
    }
}
