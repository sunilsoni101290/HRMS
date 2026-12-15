using System.ComponentModel.DataAnnotations;
using static APP.Helpers.EnumExtensions;

namespace APP.Models.DTOs
{
    public class EmployeeDocumentDto : IValidatableObject
    {
        public string? Id { get; set; }

        #region Employee

        [Required(ErrorMessage = "Employee is required.")]
        [Display(Name = "Employee")]
        public string EmployeeId { get; set; }

        public string? EmployeeName { get; set; }
        public string? EmployeeCode { get; set; }

        #endregion

        #region Document

        [Required(ErrorMessage = "Document Type is required.")]
        [Display(Name = "Document Type")]
        public EmployeeDocumentType DocumentType { get; set; }

        public string? DocumentTypeText { get; set; }

        [Display(Name = "Document Number")]
        [StringLength(100)]
        public string? DocumentNumber { get; set; }

        [Display(Name = "Document Name")]
        [StringLength(200)]
        public string? DocumentName { get; set; }

        #endregion

        #region File

        [Display(Name = "Upload Document")]
        public IFormFile? UploadFile { get; set; }

        public string? FileName { get; set; }

        public string? FilePath { get; set; }

        public string? FileExtension { get; set; }

        public long? FileSize { get; set; }

        #endregion

        #region Validity

        [Display(Name = "Issue Date")]
        [DataType(DataType.Date)]
        public DateTime? IssueDate { get; set; }

        [Display(Name = "Expiry Date")]
        [DataType(DataType.Date)]
        public DateTime? ExpiryDate { get; set; }

        [Display(Name = "Issued By")]
        [StringLength(100)]
        public string? IssuedBy { get; set; }

        #endregion

        #region Verification

        [Display(Name = "Verified")]
        public bool IsVerified { get; set; }

        [Display(Name = "Verified On")]
        public DateTime? VerifiedOn { get; set; }

        [Display(Name = "Verified By")]
        public string? VerifiedBy { get; set; }

        #endregion

        [Display(Name = "Verification Status")]
        public string? VerificationStatus { get; set; }

        #region Status / options

        [Display(Name = "Document Status")]
        public string? DocumentStatus { get; set; } = "Active";

        [Display(Name = "Set Expiry Reminder")]
        public bool ExpiryReminderEnabled { get; set; }

        [Display(Name = "Apply to Compliance")]
        public bool ApplyToCompliance { get; set; }

        public DateTime? LastReminderSentOn { get; set; }

        public string? DisplayStatus { get; set; }

        public string? DocumentNumberMasked { get; set; }

        #endregion

        #region Remarks

        [StringLength(500)]
        public string? Remarks { get; set; }

        #endregion

        #region Audit

        public string? TenantId { get; set; }

        public string? CreatedBy { get; set; }

        public DateTime CreatedOn { get; set; }

        public DateTime? ModifiedOn { get; set; }

        public string? ModifiedBy { get; set; }

        #endregion

        public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
        {
            // Expiry may equal the issue date but never precede it.
            if (IssueDate.HasValue && ExpiryDate.HasValue && ExpiryDate.Value.Date < IssueDate.Value.Date)
            {
                yield return new ValidationResult(
                    "Expiry Date cannot be earlier than Issue Date.",
                    new[] { nameof(ExpiryDate) });
            }

            // File type / size / content are validated by IEmployeeDocumentFileStore (configurable limits, content check).
        }
    }
}
