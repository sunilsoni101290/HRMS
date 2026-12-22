using System.ComponentModel.DataAnnotations;

namespace Domain.Entities
{
    public static class ProfileChangeStatus
    {
        public const string Pending = "Pending", Approved = "Approved", Rejected = "Rejected", Cancelled = "Cancelled";
        public static readonly string[] All = { Pending, Approved, Rejected, Cancelled };
    }

    public static class ProfileChangeCategory
    {
        public const string Personal = "Personal", Contact = "Contact";
        public static readonly string[] All = { Personal, Contact };
    }

    /// <summary>An employee's request (made from ESS) to change their own profile details. HR approves before anything is written to the profile.</summary>
    public class EmployeeProfileChangeRequest : BaseEntity
    {
        [Required, MaxLength(40)] public string RequestNo { get; set; } = "";
        [Required] public string EmployeeId { get; set; } = "";
        public Employee? Employee { get; set; }
        [Required, MaxLength(20)] public string Category { get; set; } = ProfileChangeCategory.Personal;
        [MaxLength(500)] public string? Reason { get; set; }
        [Required, MaxLength(20)] public string Status { get; set; } = ProfileChangeStatus.Pending;
        public DateTime SubmittedOn { get; set; } = DateTime.UtcNow;
        public string? ReviewedByUserId { get; set; }
        public DateTime? ReviewedOn { get; set; }
        [MaxLength(500)] public string? ReviewRemarks { get; set; }
        public ICollection<EmployeeProfileChangeItem> Items { get; set; } = new List<EmployeeProfileChangeItem>();
        public override string GetSequencePrefix() => "EPC";
    }

    /// <summary>One field of a change request. Contact values (mobile / e-mail) are stored in full because HR must see what is being applied.</summary>
    public class EmployeeProfileChangeItem : BaseEntity
    {
        [Required] public string RequestId { get; set; } = "";
        public EmployeeProfileChangeRequest? Request { get; set; }
        [Required, MaxLength(40)] public string FieldKey { get; set; } = "";
        [Required, MaxLength(80)] public string FieldLabel { get; set; } = "";
        [MaxLength(600)] public string? OldValue { get; set; }
        [MaxLength(600)] public string? NewValue { get; set; }
        public override string GetSequencePrefix() => "EPI";
    }
}
