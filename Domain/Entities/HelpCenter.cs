using System.ComponentModel.DataAnnotations;

namespace Domain.Entities
{
    /// <summary>Lifecycle of a documentation article: Draft -> UnderReview -> Approved -> Published -> Archived.</summary>
    public enum HelpArticleStatus { Draft = 1, UnderReview = 2, Approved = 3, Published = 4, Archived = 5 }

    /// <summary>Documentation category (one per module / manual section). Hierarchical through ParentCategoryId.</summary>
    public class HelpCategory : BaseEntity
    {
        [Required, MaxLength(150)] public string Name { get; set; } = "";
        [MaxLength(500)] public string? Description { get; set; }
        public string? ParentCategoryId { get; set; }
        [MaxLength(60)] public string? Icon { get; set; }
        public int DisplayOrder { get; set; }
        public override string GetSequencePrefix() => "HLC";
    }

    /// <summary>
    /// A guide / workflow / manual chapter. <see cref="Content"/> is the editable working copy; ordinary users only ever see the
    /// content of the <see cref="HelpArticleVersion"/> that matches <see cref="PublishedVersion"/>.
    /// </summary>
    public class HelpArticle : BaseEntity
    {
        [Required, MaxLength(250)] public string Title { get; set; } = "";
        [Required, MaxLength(200)] public string Slug { get; set; } = "";
        [MaxLength(500)] public string? ShortDescription { get; set; }
        public string Content { get; set; } = "";                         // sanitized HTML (working copy)
        public string? CategoryId { get; set; }
        [MaxLength(30)] public string ArticleType { get; set; } = "Guide";       // Guide | Workflow | Manual
        [MaxLength(30)] public string TargetAudience { get; set; } = "All";      // All | Employee | Manager | HR | Payroll | Admin
        public int EstimatedReadingMinutes { get; set; } = 1;
        public int DisplayOrder { get; set; }
        public HelpArticleStatus Status { get; set; } = HelpArticleStatus.Draft;
        public int? PublishedVersion { get; set; }
        public string? PublishedBy { get; set; }
        public DateTime? PublishedOn { get; set; }
        public DateTime? LastReviewedOn { get; set; }
        public string? LastReviewedBy { get; set; }
        [MaxLength(50)] public string? AppVersionDocumented { get; set; }        // application version this guide was last verified against
        public override string GetSequencePrefix() => "HLA";
    }

    /// <summary>Immutable snapshot taken when an article is approved. Published versions are preserved forever.</summary>
    public class HelpArticleVersion : BaseEntity
    {
        [Required] public string ArticleId { get; set; } = "";
        public int VersionNumber { get; set; }
        [MaxLength(250)] public string Title { get; set; } = "";
        public string Content { get; set; } = "";
        [MaxLength(500)] public string? ChangeSummary { get; set; }
        public string? ApprovedBy { get; set; }
        public DateTime? ApprovedOn { get; set; }
        public override string GetSequencePrefix() => "HLV";
    }

    /// <summary>
    /// Links an article to an application module and (optionally) a page route for context-sensitive help.
    /// ReviewedModuleVersion is the HelpModuleChange version the article was last checked against - this is what makes documentation version-aware.
    /// </summary>
    public class HelpArticleModuleMapping : BaseEntity
    {
        [Required] public string ArticleId { get; set; } = "";
        [Required, MaxLength(60)] public string ModuleKey { get; set; } = "";
        [MaxLength(200)] public string? PageRoute { get; set; }                  // e.g. "Employee/Create" (Controller/Action, no leading slash)
        [MaxLength(200)] public string? HelpContext { get; set; }
        public int ReviewedModuleVersion { get; set; }
        public override string GetSequencePrefix() => "HLM";
    }

    /// <summary>
    /// Register of module changes (UI or business logic). Every entry bumps the module's version; any article mapped to that module whose
    /// ReviewedModuleVersion is lower is reported as "needs review".
    /// </summary>
    public class HelpModuleChange : BaseEntity
    {
        [Required, MaxLength(60)] public string ModuleKey { get; set; } = "";
        public int Version { get; set; }
        [MaxLength(20)] public string ChangeType { get; set; } = "Both";          // UI | Logic | Both
        [Required, MaxLength(500)] public string Summary { get; set; } = "";
        [MaxLength(50)] public string? AppVersion { get; set; }
        [MaxLength(20)] public string Source { get; set; } = "Manual";            // Manual | Script
        public override string GetSequencePrefix() => "HMC";
    }

    /// <summary>State-change history for an article (submit, approve, publish, archive, rollback, review).</summary>
    public class HelpArticleAudit : BaseEntity
    {
        [Required] public string ArticleId { get; set; } = "";
        [MaxLength(40)] public string Action { get; set; } = "";
        [MaxLength(20)] public string? FromStatus { get; set; }
        [MaxLength(20)] public string? ToStatus { get; set; }
        public int? VersionNumber { get; set; }
        [MaxLength(500)] public string? Note { get; set; }
        public override string GetSequencePrefix() => "HLU";
    }

    /// <summary>"Was this helpful?" feedback for either an article or an FAQ item.</summary>
    public class HelpFeedback : BaseEntity
    {
        public string? ArticleId { get; set; }
        public string? FaqItemId { get; set; }
        public string? UserId { get; set; }
        public bool IsHelpful { get; set; }
        [MaxLength(1000)] public string? Comment { get; set; }
        public override string GetSequencePrefix() => "HLF";
    }

    public class HelpSearchLog : BaseEntity
    {
        [MaxLength(200)] public string SearchTerm { get; set; } = "";
        public string? UserId { get; set; }
        public int ResultCount { get; set; }
        public override string GetSequencePrefix() => "HLS";
    }
}
