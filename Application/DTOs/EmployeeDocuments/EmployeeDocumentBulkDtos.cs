namespace Application.DTOs.EmployeeDocuments
{
    /// <summary>Server-side search / paging / sorting for the Employee Documents register. All filters are optional.</summary>
    public class EmployeeDocumentFilterDto
    {
        public string? Search { get; set; }              // employee code or name
        public string? EmployeeId { get; set; }
        public string? DepartmentId { get; set; }
        public int? DocumentType { get; set; }
        public string? DocumentStatus { get; set; }      // Active / Inactive / Archived
        public string? Validity { get; set; }            // All / Valid / Expiring / Expired / NoExpiry
        public string? VerificationStatus { get; set; }  // Pending / Verified / Rejected
        public DateTime? IssueFrom { get; set; }
        public DateTime? IssueTo { get; set; }
        public DateTime? ExpiryFrom { get; set; }
        public DateTime? ExpiryTo { get; set; }
        public int ExpiringDays { get; set; } = 30;
        public string? SortBy { get; set; }
        public string? SortDir { get; set; }             // asc / desc
        public int Skip { get; set; }
        public int Take { get; set; } = 10;
        public List<string>? Ids { get; set; }           // export of selected rows
    }

    public class EmployeeDocumentListItemDto
    {
        public string Id { get; set; } = "";
        public string EmployeeId { get; set; } = "";
        public string EmployeeCode { get; set; } = "";
        public string EmployeeName { get; set; } = "";
        public string? DepartmentName { get; set; }
        public string? DesignationName { get; set; }
        public int DocumentType { get; set; }
        public string DocumentTypeText { get; set; } = "";
        public string? DocumentName { get; set; }
        /// <summary>Masked for identity / statutory / bank document types. The full value is only available through the audited reveal action.</summary>
        public string? DocumentNumberMasked { get; set; }
        public bool IsSensitive { get; set; }
        public DateTime? IssueDate { get; set; }
        public DateTime? ExpiryDate { get; set; }
        public string DocumentStatus { get; set; } = "Active";
        public string VerificationStatus { get; set; } = "Pending";
        /// <summary>Single badge value: Active / Expiring Soon / Expired / Pending Verification / Rejected / Inactive / Archived.</summary>
        public string DisplayStatus { get; set; } = "Active";
        public string ValidityStatus { get; set; } = "NoExpiry";
        public string? FileName { get; set; }
        public long? FileSize { get; set; }
        public string? FileExtension { get; set; }
        public bool HasFile { get; set; }
        /// <summary>Internal API-to-web-tier value used for ZIP download; the web tier never sends it to the browser.</summary>
        public string? FilePath { get; set; }
        public DateTime UploadedOn { get; set; }
    }

    public class PagedDocumentsDto
    {
        public List<EmployeeDocumentListItemDto> Items { get; set; } = new();
        public int FilteredCount { get; set; }
        public int TotalCount { get; set; }
    }

    public class EmployeeDocumentSummaryDto
    {
        public int Total { get; set; }
        public int Active { get; set; }
        public int ExpiringSoon { get; set; }
        public int Expired { get; set; }
        public int PendingVerification { get; set; }
        public int ExpiringDays { get; set; } = 30;
    }

    /// <summary>Common fields a bulk update may change. A null field means "leave as is" - document numbers and files are never touched.</summary>
    public class BulkDocumentFieldsDto
    {
        public int? DocumentType { get; set; }
        public DateTime? IssueDate { get; set; }
        public DateTime? ExpiryDate { get; set; }
        public bool ClearExpiry { get; set; }
        public string? VerificationStatus { get; set; }
        public string? DocumentStatus { get; set; }
        public string? Remarks { get; set; }
        /// <summary>true = append to existing remarks, false = replace them.</summary>
        public bool AppendRemarks { get; set; } = true;
        public bool? ExpiryReminderEnabled { get; set; }
    }

    public class BulkDocumentRequestDto
    {
        public List<string> Ids { get; set; } = new();
        public BulkDocumentFieldsDto Fields { get; set; } = new();
        /// <summary>true = validate and report what would happen, change nothing.</summary>
        public bool Preview { get; set; }
        public string? Reason { get; set; }
    }

    public class BulkItemResultDto
    {
        public string Id { get; set; } = "";
        public string Label { get; set; } = "";
        public bool Success { get; set; }
        public string Message { get; set; } = "";
    }

    public class BulkResultDto
    {
        public string Operation { get; set; } = "";
        public bool Preview { get; set; }
        public string BatchId { get; set; } = "";
        public int Total => Items.Count;
        public int Succeeded => Items.Count(x => x.Success);
        public int Failed => Items.Count(x => !x.Success);
        public List<BulkItemResultDto> Items { get; set; } = new();
    }

    /// <summary>One file already stored by the web tier, to be registered as a document (or to replace an existing one when Replace is set).</summary>
    public class BulkCreateItemDto
    {
        public int Key { get; set; }
        public string EmployeeId { get; set; } = "";
        public int DocumentType { get; set; }
        public string? DocumentNumber { get; set; }
        public string? DocumentName { get; set; }
        public DateTime? IssueDate { get; set; }
        public DateTime? ExpiryDate { get; set; }
        public string? IssuedBy { get; set; }
        public string? Remarks { get; set; }
        public bool Replace { get; set; }
        public bool ExpiryReminderEnabled { get; set; }
        public bool ApplyToCompliance { get; set; }
        public string? VerificationStatus { get; set; }
        public string FileName { get; set; } = "";
        public string FilePath { get; set; } = "";
        public string? FileExtension { get; set; }
        public long FileSize { get; set; }
    }

    public class BulkCreateResultItemDto
    {
        public int Key { get; set; }
        public bool Success { get; set; }
        public string Message { get; set; } = "";
        public string? DocumentId { get; set; }
        public string Action { get; set; } = "";   // Created / Replaced
        /// <summary>The file this row displaced (kept on disk for history) - the web tier does not delete anything.</summary>
        public string? PreviousFilePath { get; set; }
    }

    public class BulkCreateRequestDto
    {
        public List<BulkCreateItemDto> Items { get; set; } = new();
    }

    /// <summary>Pre-flight check of a planned upload (no files yet): employee, type, dates, duplicates.</summary>
    public class ValidateUploadItemDto
    {
        public int Key { get; set; }
        public string? EmployeeId { get; set; }
        public string? EmployeeCode { get; set; }
        public int? DocumentType { get; set; }
        public string? DocumentTypeText { get; set; }
        public string? DocumentNumber { get; set; }
        public DateTime? IssueDate { get; set; }
        public DateTime? ExpiryDate { get; set; }
        public bool Replace { get; set; }
        public string? FileName { get; set; }
    }

    public class ValidateUploadResultDto
    {
        public int Key { get; set; }
        public string? EmployeeId { get; set; }
        public string? EmployeeName { get; set; }
        public string? EmployeeCode { get; set; }
        public int? DocumentType { get; set; }
        public string? DocumentTypeText { get; set; }
        public bool WillReplace { get; set; }
        public List<string> Errors { get; set; } = new();
        public List<string> Warnings { get; set; } = new();
        public bool IsValid => Errors.Count == 0;
    }

    public class DocumentAuditDto
    {
        public string Action { get; set; } = "";
        public string? OldValue { get; set; }
        public string? NewValue { get; set; }
        public string? Details { get; set; }
        public string? PerformedBy { get; set; }
        public DateTime PerformedOn { get; set; }
    }

    public class DocumentTemplateDto
    {
        public int Value { get; set; }
        public string Name { get; set; } = "";
        public bool IsSensitive { get; set; }
        public string NumberRule { get; set; } = "";
        public int Count { get; set; }
        public int Expiring { get; set; }
        public int Expired { get; set; }
    }
}
