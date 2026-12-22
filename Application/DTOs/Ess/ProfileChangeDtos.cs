using Application.DTOs.EmployeeProfile;

namespace Application.DTOs.Ess
{
    public class EssProfileDto
    {
        public bool HasEmployee { get; set; }
        public ProfileSummaryDto? Summary { get; set; }
        public ProfilePersonalDto Personal { get; set; } = new();
        public ProfileContactDto Contact { get; set; } = new();
        public List<KycItemDto> Kyc { get; set; } = new();
        public bool PendingPersonal { get; set; }
        public bool PendingContact { get; set; }
        public int PendingRequests { get; set; }
        public int DocumentCount { get; set; }
        public int DocumentsExpiring { get; set; }
    }

    public class ProfileChangeSubmit
    {
        public string Category { get; set; } = "";
        public string? Reason { get; set; }
        /// <summary>Field key -> new value. Only fields that differ from the current value are kept.</summary>
        public Dictionary<string, string?> Fields { get; set; } = new();
    }

    public class ProfileChangeItemDto
    {
        public string FieldKey { get; set; } = "";
        public string FieldLabel { get; set; } = "";
        public string? OldValue { get; set; }
        public string? NewValue { get; set; }
    }

    public class ProfileChangeListItem
    {
        public string Id { get; set; } = "";
        public string RequestNo { get; set; } = "";
        public string EmployeeId { get; set; } = "";
        public string EmployeeCode { get; set; } = "";
        public string EmployeeName { get; set; } = "";
        public string? Department { get; set; }
        public string Category { get; set; } = "";
        public string Status { get; set; } = "";
        public int FieldCount { get; set; }
        public DateTime SubmittedOn { get; set; }
        public DateTime? ReviewedOn { get; set; }
    }

    public class ProfileChangeDetailDto : ProfileChangeListItem
    {
        public string? Reason { get; set; }
        public string? ReviewRemarks { get; set; }
        public List<ProfileChangeItemDto> Items { get; set; } = new();
        public bool CanReview { get; set; }
        public bool IsOwn { get; set; }
    }

    public class ProfileChangeQuery
    {
        public string? Status { get; set; }
        public string? Category { get; set; }
        public string? Search { get; set; }
        public int Page { get; set; } = 1;
        public int PageSize { get; set; } = 20;
    }

    public class ProfileChangePage
    {
        public List<ProfileChangeListItem> Items { get; set; } = new();
        public int Total { get; set; }
        public int Page { get; set; }
        public int PageSize { get; set; }
    }

    public class ProfileChangeReview
    {
        public bool Approve { get; set; }
        public string? Remarks { get; set; }
    }

    public class EssResult
    {
        public bool Success { get; set; } = true;
        public string Message { get; set; } = "";
        public string? Id { get; set; }
    }
}
