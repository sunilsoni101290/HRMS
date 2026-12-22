using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;

namespace Domain.Entities
{
    // Training & Development - master data (Phase 1).
    // All rows are tenant scoped, soft deleted through the central SoftDeleteProcessor and unique per (TenantId, Code).

    /// <summary>Shape shared by the simple lookup masters (Category / Type / Skill).</summary>
    public abstract class TrainingLookupBase : BaseEntity
    {
        [Required, MaxLength(30)] public string Code { get; set; } = "";
        [Required, MaxLength(150)] public string Name { get; set; } = "";
        [MaxLength(500)] public string? Description { get; set; }
        public int SortOrder { get; set; }
    }

    /// <summary>Industrial Trainee, Apprentice, Intern, Safety Training ... (configurable, never hard-coded in logic).</summary>
    public class TrainingCategory : TrainingLookupBase
    {
        public override string GetSequencePrefix() => "TCT";
    }

    /// <summary>Classroom, On-the-Job, Workshop, E-Learning ... Separate from category and from legal classification.</summary>
    public class TrainingType : TrainingLookupBase
    {
        public override string GetSequencePrefix() => "TTY";
    }

    public class TrainingSkill : TrainingLookupBase
    {
        /// <summary>Optional grouping, e.g. Technical / Safety / Soft Skill.</summary>
        [MaxLength(100)] public string? SkillGroup { get; set; }
        public override string GetSequencePrefix() => "TSK";
    }

    public class TrainingLocation : BaseEntity
    {
        [Required, MaxLength(30)] public string Code { get; set; } = "";
        [Required, MaxLength(150)] public string Name { get; set; } = "";
        /// <summary>Classroom / Lab / Workshop / Plant / Online / Other.</summary>
        [MaxLength(30)] public string LocationType { get; set; } = "Classroom";
        public string? BranchId { get; set; }
        public virtual Branch? Branch { get; set; }
        [MaxLength(500)] public string? Address { get; set; }
        public int? Capacity { get; set; }
        [MaxLength(500)] public string? Facilities { get; set; }
        public override string GetSequencePrefix() => "TLC";
    }

    public class TrainingTrainer : BaseEntity
    {
        [Required, MaxLength(30)] public string Code { get; set; } = "";
        /// <summary>Internal (an existing employee) or External.</summary>
        [Required, MaxLength(20)] public string TrainerType { get; set; } = "Internal";
        /// <summary>Set for internal trainers; the Employee Master stays the single source of employee data.</summary>
        public string? EmployeeId { get; set; }
        public virtual Employee? Employee { get; set; }
        [Required, MaxLength(150)] public string Name { get; set; } = "";
        [MaxLength(150)] public string? Email { get; set; }
        [MaxLength(20)] public string? Phone { get; set; }
        [MaxLength(150)] public string? Organization { get; set; }
        [MaxLength(300)] public string? Expertise { get; set; }
        [MaxLength(150)] public string? Qualification { get; set; }
        public decimal? ExperienceYears { get; set; }
        public decimal? HourlyRate { get; set; }
        public override string GetSequencePrefix() => "TTR";
    }

    /// <summary>Append-only audit trail of Training & Development changes (profile history, status, master edits).</summary>
    public class TrainingAuditLog : BaseEntity
    {
        [Required, MaxLength(50)] public string EntityType { get; set; } = "";
        [Required, MaxLength(450)] public string EntityId { get; set; } = "";
        [Required, MaxLength(50)] public string Action { get; set; } = "";
        [MaxLength(1000)] public string? Summary { get; set; }
        public string? ActionBy { get; set; }
        public DateTime ActionOn { get; set; } = DateTime.UtcNow;
        public override string GetSequencePrefix() => "TAL";
    }
}
