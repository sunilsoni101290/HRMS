namespace Application.DTOs.Help
{
    public class HelpPage<T>
    {
        public List<T> Items { get; set; } = new();
        public int Total { get; set; }
        public int Page { get; set; } = 1;
        public int PageSize { get; set; } = 20;
    }

    public class HelpActionResult
    {
        public bool Success { get; set; }
        public string Message { get; set; } = "";
        public string? Id { get; set; }
        public static HelpActionResult Ok(string msg, string? id = null) => new() { Success = true, Message = msg, Id = id };
        public static HelpActionResult Fail(string msg) => new() { Success = false, Message = msg };
    }

    public class HelpCategoryDto
    {
        public string? Id { get; set; }
        public string Name { get; set; } = "";
        public string? Description { get; set; }
        public string? ParentCategoryId { get; set; }
        public string? Icon { get; set; }
        public int DisplayOrder { get; set; }
        public bool IsActive { get; set; } = true;
        public int ArticleCount { get; set; }
    }

    public class HelpMappingDto
    {
        public string ModuleKey { get; set; } = "";
        public string? PageRoute { get; set; }
        public string? HelpContext { get; set; }
    }

    public class HelpArticleListItem
    {
        public string Id { get; set; } = "";
        public string Title { get; set; } = "";
        public string Slug { get; set; } = "";
        public string? ShortDescription { get; set; }
        public string? CategoryId { get; set; }
        public string? CategoryName { get; set; }
        public string ArticleType { get; set; } = "Guide";
        public string TargetAudience { get; set; } = "All";
        public string Status { get; set; } = "Draft";
        public int? PublishedVersion { get; set; }
        public DateTime? PublishedOn { get; set; }
        public DateTime? ModifiedOn { get; set; }
        public int ReadingMinutes { get; set; }
        public List<string> Modules { get; set; } = new();
        /// <summary>True when a mapped module changed after the guide was last reviewed.</summary>
        public bool NeedsReview { get; set; }
        public string? ReviewReason { get; set; }
    }

    public class HelpFaqLite
    {
        public string Id { get; set; } = "";
        public string Question { get; set; } = "";
        public string Category { get; set; } = "";
    }

    public class HelpArticleView
    {
        public string Id { get; set; } = "";
        public string Title { get; set; } = "";
        public string Slug { get; set; } = "";
        public string? ShortDescription { get; set; }
        public string Content { get; set; } = "";
        public string? CategoryName { get; set; }
        public string ArticleType { get; set; } = "Guide";
        public string TargetAudience { get; set; } = "All";
        public int PublishedVersion { get; set; }
        public DateTime? PublishedOn { get; set; }
        public DateTime? LastReviewedOn { get; set; }
        public int ReadingMinutes { get; set; }
        public List<string> Modules { get; set; } = new();
        public bool NeedsReview { get; set; }
        public List<HelpFaqLite> RelatedFaqs { get; set; } = new();
        public List<HelpArticleListItem> RelatedArticles { get; set; } = new();
    }

    public class HelpArticleEdit
    {
        public string? Id { get; set; }
        public string Title { get; set; } = "";
        public string? Slug { get; set; }
        public string? ShortDescription { get; set; }
        public string Content { get; set; } = "";
        public string? CategoryId { get; set; }
        public string ArticleType { get; set; } = "Guide";
        public string TargetAudience { get; set; } = "All";
        public int DisplayOrder { get; set; }
        public string Status { get; set; } = "Draft";
        public int? PublishedVersion { get; set; }
        public string? ChangeSummary { get; set; }
        public bool NeedsReview { get; set; }
        public string? ReviewReason { get; set; }
        public List<HelpMappingDto> Mappings { get; set; } = new();
    }

    public class HelpVersionDto
    {
        public int VersionNumber { get; set; }
        public string Title { get; set; } = "";
        public string? ChangeSummary { get; set; }
        public string? CreatedBy { get; set; }
        public DateTime CreatedOn { get; set; }
        public string? ApprovedBy { get; set; }
        public DateTime? ApprovedOn { get; set; }
        public bool IsPublished { get; set; }
    }

    public class HelpSearchItem
    {
        public string Type { get; set; } = "Article";        // Article | FAQ
        public string Id { get; set; } = "";
        public string? Slug { get; set; }
        public string Title { get; set; } = "";
        public string Snippet { get; set; } = "";
        public string? ModuleKey { get; set; }
        public string? ModuleName { get; set; }
        public string? CategoryName { get; set; }
    }

    public class HelpHome
    {
        public List<HelpCategoryDto> Categories { get; set; } = new();
        public List<HelpArticleListItem> Recent { get; set; } = new();
        public List<HelpArticleListItem> Workflows { get; set; } = new();
        public List<HelpFaqLite> PopularFaqs { get; set; } = new();
    }

    public class HelpModuleChangeRequest
    {
        public string ModuleKey { get; set; } = "";
        public string ChangeType { get; set; } = "Both";
        public string Summary { get; set; } = "";
        public string? AppVersion { get; set; }
    }

    public class HelpModuleChangeDto
    {
        public string Id { get; set; } = "";
        public string ModuleKey { get; set; } = "";
        public string ModuleName { get; set; } = "";
        public int Version { get; set; }
        public string ChangeType { get; set; } = "";
        public string Summary { get; set; } = "";
        public string? AppVersion { get; set; }
        public DateTime ChangedOn { get; set; }
        public string? ChangedBy { get; set; }
    }

    public class HelpModuleStatus
    {
        public string ModuleKey { get; set; } = "";
        public string ModuleName { get; set; } = "";
        public int CurrentVersion { get; set; }
        public int Articles { get; set; }
        public int PublishedArticles { get; set; }
        public int NeedsReview { get; set; }
    }

    public class HelpContextResult
    {
        public bool Found { get; set; }
        public string? Slug { get; set; }
        public string? Title { get; set; }
    }

    public class HelpFeedbackRequest
    {
        public string? ArticleId { get; set; }
        public string? FaqItemId { get; set; }
        public bool IsHelpful { get; set; }
        public string? Comment { get; set; }
    }

    public class HelpReviewRequest
    {
        public string? Note { get; set; }
        public string? AppVersion { get; set; }
    }

    public class HelpRollbackRequest { public int VersionNumber { get; set; } }
}
