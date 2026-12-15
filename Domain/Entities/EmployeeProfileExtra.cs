using System;
using System.ComponentModel.DataAnnotations;

namespace Domain.Entities
{
    /// <summary>
    /// Profile details the Employee record never carried (parents, blood group, religion, category, languages, second mobile, personal e-mail,
    /// current / permanent address, city, state) plus the "On Hold" flag. One row per employee, created on first save; the Employee table
    /// itself is not changed, so existing records and the existing Create / Edit pages are untouched.
    /// </summary>
    public class EmployeeProfileExtra : BaseEntity
    {
        [Required, StringLength(450)] public string EmployeeId { get; set; } = "";

        [StringLength(100)] public string? FatherName { get; set; }
        [StringLength(100)] public string? MotherName { get; set; }
        [StringLength(30)] public string? Category { get; set; }
        [StringLength(10)] public string? BloodGroup { get; set; }
        [StringLength(50)] public string? Religion { get; set; }
        [StringLength(200)] public string? Languages { get; set; }

        [StringLength(20)] public string? AlternateMobile { get; set; }
        [StringLength(150)] public string? PersonalEmail { get; set; }
        [StringLength(500)] public string? CurrentAddress { get; set; }
        [StringLength(500)] public string? PermanentAddress { get; set; }
        [StringLength(100)] public string? City { get; set; }
        [StringLength(100)] public string? State { get; set; }

        /// <summary>Employee is temporarily on hold (shown as "On Hold"). Independent of IsActive and of a relieving date.</summary>
        public bool OnHold { get; set; }
        [StringLength(300)] public string? HoldReason { get; set; }
        public DateTime? HoldSince { get; set; }

        public override string GetSequencePrefix() => "EPX";
    }

    /// <summary>Who changed which profile field / status, and who viewed a full identifier. No FK so history outlives the employee row.</summary>
    public class EmployeeProfileAuditLog : BaseEntity
    {
        [Required, StringLength(450)] public string EmployeeId { get; set; } = "";
        [Required, StringLength(40)] public string Action { get; set; } = "";
        [StringLength(60)] public string? Field { get; set; }
        [StringLength(500)] public string? OldValue { get; set; }
        [StringLength(500)] public string? NewValue { get; set; }
        [StringLength(450)] public string? PerformedBy { get; set; }
        public DateTime PerformedOn { get; set; } = DateTime.UtcNow;

        public override string GetSequencePrefix() => "EPA";
    }

    public static class EmployeeProfileStatuses
    {
        public const string Active = "Active", Inactive = "Inactive", OnHold = "On Hold", Resigned = "Resigned";
    }
}
