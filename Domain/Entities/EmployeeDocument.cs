using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using System.Text;
using static Domain.Enums.EnumExtensions;

namespace Domain.Entities
{
    public class EmployeeDocument : BaseEntity
    {
        [Required]
        public string EmployeeId { get; set; }

        [ForeignKey(nameof(EmployeeId))]
        public virtual Employee Employee { get; set; }

        /// <summary>
        /// Aadhaar, PAN, Passport, Resume, etc.
        /// </summary>
        [Required]
        public EmployeeDocumentType DocumentType { get; set; }

        /// <summary>
        /// Document Number (Aadhaar/PAN/Passport/etc.)
        /// </summary>
        [StringLength(100)]
        public string? DocumentNumber { get; set; }

        [StringLength(200)]
        public string? DocumentName { get; set; }

        /// <summary>
        /// Original uploaded file name
        /// </summary>
        [StringLength(300)]
        public string? FileName { get; set; }

        /// <summary>
        /// Physical path or blob path
        /// </summary>
        [Required]
        [StringLength(500)]
        public string FilePath { get; set; }

        [StringLength(20)]
        public string? FileExtension { get; set; }

        public long? FileSize { get; set; }

        public DateTime? IssueDate { get; set; }

        public DateTime? ExpiryDate { get; set; }

        [StringLength(200)]
        public string? IssuedBy { get; set; }

        public bool IsVerified { get; set; }

        public DateTime? VerifiedOn { get; set; }

        [StringLength(100)]
        public string? VerifiedBy { get; set; }

        [StringLength(500)]
        public string? Remarks { get; set; }

        /// <summary>Active / Inactive / Archived (see <see cref="EmployeeDocumentStatuses"/>). Independent of expiry, which is derived from ExpiryDate.</summary>
        [StringLength(20)]
        public string DocumentStatus { get; set; } = EmployeeDocumentStatuses.Active;

        /// <summary>Pending / Verified / Rejected. IsVerified is kept in step (true only when Verified) for older code.</summary>
        [StringLength(20)]
        public string VerificationStatus { get; set; } = DocumentVerificationStatuses.Pending;

        /// <summary>When set, the document is included in expiry-reminder runs.</summary>
        public bool ExpiryReminderEnabled { get; set; }

        public DateTime? LastReminderSentOn { get; set; }

        /// <summary>Flags a document that backs a PF / ESIC / KYC compliance record.</summary>
        public bool ApplyToCompliance { get; set; }

        public override string GetSequencePrefix() => "ED";

    }
}

namespace Domain.Entities
{
    public static class EmployeeDocumentStatuses
    {
        public const string Active = "Active";
        public const string Inactive = "Inactive";
        public const string Archived = "Archived";
        public static readonly string[] All = { Active, Inactive, Archived };
    }

    public static class DocumentVerificationStatuses
    {
        public const string Pending = "Pending";
        public const string Verified = "Verified";
        public const string Rejected = "Rejected";
        public static readonly string[] All = { Pending, Verified, Rejected };
    }

    /// <summary>Who did what to an employee document (create, edit, replace, verify, status/expiry change, download, reveal, delete).
    /// Deliberately has no FK so the history survives the document being soft-deleted.</summary>
    public class EmployeeDocumentAuditLog : BaseEntity
    {
        [Required, StringLength(450)] public string DocumentId { get; set; } = "";
        [StringLength(450)] public string? EmployeeId { get; set; }
        [Required, StringLength(40)] public string Action { get; set; } = "";
        [StringLength(500)] public string? OldValue { get; set; }
        [StringLength(500)] public string? NewValue { get; set; }
        [StringLength(1000)] public string? Details { get; set; }
        /// <summary>Groups the rows written by one bulk operation.</summary>
        [StringLength(50)] public string? BatchId { get; set; }
        [StringLength(450)] public string? PerformedBy { get; set; }
        public DateTime PerformedOn { get; set; } = DateTime.UtcNow;

        public override string GetSequencePrefix() => "EDA";
    }
}
