using Application.DTOs.Help;

namespace Application.Interfaces.Help
{
    public interface IHelpService
    {
        // ---- reading (published content only) ----
        Task<HelpHome> GetHomeAsync(string? tenantId, IReadOnlyCollection<string>? audiences);
        Task<List<HelpCategoryDto>> GetCategoriesAsync(string? tenantId, bool includeInactive);
        Task<HelpPage<HelpArticleListItem>> ListPublishedAsync(string? tenantId, string? categoryId, string? moduleKey, string? articleType, IReadOnlyCollection<string>? audiences, int page, int pageSize);
        Task<HelpArticleView?> GetPublishedAsync(string? tenantId, string slugOrId, IReadOnlyCollection<string>? audiences);
        Task<HelpPage<HelpSearchItem>> SearchAsync(string? tenantId, string? userId, string term, IReadOnlyCollection<string>? audiences, int page, int pageSize);
        Task<HelpContextResult> GetContextAsync(string? tenantId, string route, IReadOnlyCollection<string>? audiences);
        Task<HelpActionResult> SubmitFeedbackAsync(string? tenantId, string? userId, HelpFeedbackRequest request);

        // ---- authoring / lifecycle ----
        Task<HelpActionResult> SaveCategoryAsync(string? tenantId, string? userId, HelpCategoryDto dto);
        Task<HelpPage<HelpArticleListItem>> ListForManagementAsync(string? tenantId, string? status, string? moduleKey, bool onlyNeedsReview, string? search, int page, int pageSize);
        Task<HelpArticleEdit?> GetForEditAsync(string? tenantId, string id);
        Task<HelpActionResult> SaveDraftAsync(string? tenantId, string? userId, HelpArticleEdit dto);
        Task<HelpActionResult> SubmitForReviewAsync(string? tenantId, string? userId, string id);
        Task<HelpActionResult> ApproveAsync(string? tenantId, string? userId, string id, string? note);
        Task<HelpActionResult> PublishAsync(string? tenantId, string? userId, string id);
        Task<HelpActionResult> RejectAsync(string? tenantId, string? userId, string id, string? note);
        Task<HelpActionResult> ArchiveAsync(string? tenantId, string? userId, string id);
        Task<HelpActionResult> RestoreAsync(string? tenantId, string? userId, string id);
        Task<HelpActionResult> RollbackAsync(string? tenantId, string? userId, string id, int versionNumber);
        Task<List<HelpVersionDto>> GetVersionsAsync(string? tenantId, string id);
        Task<HelpArticleView?> GetVersionAsync(string? tenantId, string id, int versionNumber);

        // ---- version-aware documentation ----
        Task<HelpActionResult> MarkReviewedAsync(string? tenantId, string? userId, string id, HelpReviewRequest request);
        Task<HelpModuleChangeDto> RegisterModuleChangeAsync(string? tenantId, string? userId, HelpModuleChangeRequest request, string source = "Manual");
        Task<List<HelpModuleChangeDto>> GetModuleChangesAsync(string? tenantId, string? moduleKey, int take);
        Task<List<HelpModuleStatus>> GetModuleStatusAsync(string? tenantId);
    }
}
