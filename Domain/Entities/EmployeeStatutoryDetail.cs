using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace Domain.Entities
{
    /// <summary>
    /// Employee statutory identification and eligibility reference (UAN, PF Member ID, ESIC IP Number).
    /// One live row per employee; kept apart from the Employee master so existing Employee records are untouched.
    ///
    /// Sensitive identifiers are stored ENCRYPTED (ASP.NET Data Protection) in *Encrypted columns. Because
    /// that ciphertext is not comparable, each identifier also has a keyed HMAC in *Hash (uniqueness / lookup)
    /// and a display-safe *Masked copy (listings). The plain value is never stored.
    ///
    /// IsPFApplicable / IsESICApplicable are nullable on purpose: null = "not yet determined". Applicability is
    /// NEVER inferred from the presence of an identification number. Payroll treats only an explicit true,
    /// inside the effective window, as applicable; actual contributions still come from the statutory policies.
    /// </summary>
    public class EmployeeStatutoryDetail : BaseEntity
    {
        [Required]
        public string EmployeeId { get; set; } = string.Empty;

        [ForeignKey(nameof(EmployeeId))]
        public virtual Employee? Employee { get; set; }

        // ---- UAN ----
        [MaxLength(600)] public string? UANEncrypted { get; set; }
        [MaxLength(64)] public string? UANHash { get; set; }
        [MaxLength(20)] public string? UANMasked { get; set; }
        [MaxLength(20)] public string UANVerificationStatus { get; set; } = StatutoryVerificationStatuses.Pending;
        public DateTime? UANVerifiedOn { get; set; }
        [MaxLength(450)] public string? UANVerifiedBy { get; set; }

        // ---- PF (current membership; full history lives in EmployeePFMembership) ----
        public bool? IsPFApplicable { get; set; }
        public DateTime? PFEffectiveFrom { get; set; }
        public DateTime? PFEffectiveTo { get; set; }

        [MaxLength(600)] public string? PFMemberIdEncrypted { get; set; }
        [MaxLength(64)] public string? PFMemberIdHash { get; set; }
        [MaxLength(40)] public string? PFMemberIdMasked { get; set; }
        [MaxLength(50)] public string? PFEstablishmentCode { get; set; }
        [MaxLength(150)] public string? PFEstablishmentName { get; set; }

        // ---- ESIC ----
        public bool? IsESICApplicable { get; set; }
        public DateTime? ESICEffectiveFrom { get; set; }
        public DateTime? ESICEffectiveTo { get; set; }

        [MaxLength(600)] public string? ESICIPEncrypted { get; set; }
        [MaxLength(64)] public string? ESICIPHash { get; set; }
        [MaxLength(20)] public string? ESICIPMasked { get; set; }
        [MaxLength(20)] public string ESICVerificationStatus { get; set; } = StatutoryVerificationStatuses.Pending;
        public DateTime? ESICVerifiedOn { get; set; }
        [MaxLength(450)] public string? ESICVerifiedBy { get; set; }

        [MaxLength(500)] public string? Remarks { get; set; }

        public virtual ICollection<EmployeePFMembership> PFMemberships { get; set; } = new List<EmployeePFMembership>();

        public override string GetSequencePrefix() => "ESD";
    }

    /// <summary>
    /// PF Member ID history. A new row is written (and the previous one closed the day before) whenever the
    /// Member ID or establishment changes - job change, establishment transfer, rejoining or a correction.
    /// The row with EffectiveTo = null is the current membership.
    /// </summary>
    public class EmployeePFMembership : BaseEntity
    {
        [Required]
        public string StatutoryDetailId { get; set; } = string.Empty;

        [ForeignKey(nameof(StatutoryDetailId))]
        public virtual EmployeeStatutoryDetail? StatutoryDetail { get; set; }

        /// <summary>Scalar copy of the employee id for queries (no second FK to Employee).</summary>
        [Required]
        public string EmployeeId { get; set; } = string.Empty;

        [MaxLength(600)] public string? PFMemberIdEncrypted { get; set; }
        [MaxLength(64)] public string? PFMemberIdHash { get; set; }
        [MaxLength(40)] public string? PFMemberIdMasked { get; set; }

        [MaxLength(50)] public string? EstablishmentCode { get; set; }
        [MaxLength(150)] public string? EstablishmentName { get; set; }

        public DateTime EffectiveFrom { get; set; }
        public DateTime? EffectiveTo { get; set; }

        [MaxLength(30)] public string ChangeReason { get; set; } = PFChangeReasons.Initial;
        [MaxLength(500)] public string? Remarks { get; set; }

        public override string GetSequencePrefix() => "PFM";
    }

    /// <summary>Who changed which statutory field and when. Details never contain a raw identifier (masked only).</summary>
    public class EmployeeStatutoryAuditLog : BaseEntity
    {
        [Required] public string EmployeeId { get; set; } = string.Empty;
        [Required, MaxLength(40)] public string Action { get; set; } = string.Empty;
        [MaxLength(1000)] public string? Details { get; set; }
        [MaxLength(450)] public string? PerformedBy { get; set; }
        public DateTime PerformedOn { get; set; } = DateTime.UtcNow;

        public override string GetSequencePrefix() => "ESA";
    }

    public static class StatutoryVerificationStatuses
    {
        public const string Pending = "Pending";
        public const string Verified = "Verified";
        public const string Rejected = "Rejected";
        public static readonly string[] All = { Pending, Verified, Rejected };
    }

    public static class PFChangeReasons
    {
        public const string Initial = "Initial";
        public const string EmploymentChange = "EmploymentChange";
        public const string EstablishmentTransfer = "EstablishmentTransfer";
        public const string Rejoining = "Rejoining";
        public const string Correction = "Correction";
        public static readonly string[] All = { Initial, EmploymentChange, EstablishmentTransfer, Rejoining, Correction };
    }
}
