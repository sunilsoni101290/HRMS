using Application.DTOs.Help;
using Application.Interfaces.Help;
using Domain.Entities;
using Infrastructure;
using Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using System.Text.RegularExpressions;

namespace Application.Services.Help
{
    /// <summary>
    /// Help Center / documentation service. Ordinary readers only ever receive the HelpArticleVersion that is currently published; drafts,
    /// reviews and approvals live on HelpArticle and are only reachable through the management methods (guarded in the API by permissions).
    /// </summary>
    public class HelpService : IHelpService
    {
        private readonly ApplicationDbContext _db;
        public HelpService(ApplicationDbContext db) { _db = db; }

        private static string NewId<T>(T e) where T : BaseEntity => IDManager.GetNewId(e);

        // ---------- shared helpers ----------
        private IQueryable<HelpArticle> Articles(string? t) => _db.HelpArticles.Where(a => a.TenantId == t && !a.IsDeleted);

        private static bool AudienceOk(string audience, IReadOnlyCollection<string>? allowed) =>
            allowed == null || allowed.Count == 0 || string.Equals(audience, "All", StringComparison.OrdinalIgnoreCase) || allowed.Contains(audience, StringComparer.OrdinalIgnoreCase);

        private IQueryable<HelpArticle> LiveArticles(string? t) =>
            Articles(t).Where(a => a.IsActive && a.PublishedVersion != null && a.Status != HelpArticleStatus.Archived);

        private async Task<Dictionary<string, int>> CurrentModuleVersionsAsync(string? t) =>
            await _db.HelpModuleChanges.Where(c => c.TenantId == t && !c.IsDeleted)
                .GroupBy(c => c.ModuleKey).Select(g => new { g.Key, V = g.Max(x => x.Version) })
                .ToDictionaryAsync(x => x.Key, x => x.V, StringComparer.OrdinalIgnoreCase);

        private async Task<Dictionary<string, string>> CategoryNamesAsync(string? t) =>
            await _db.HelpCategories.Where(c => c.TenantId == t && !c.IsDeleted).ToDictionaryAsync(c => c.Id, c => c.Name);

        private async Task<List<HelpArticleListItem>> ToListItemsAsync(string? t, List<HelpArticle> articles)
        {
            var ids = articles.Select(a => a.Id).ToList();
            var maps = await _db.HelpArticleModuleMappings.Where(m => m.TenantId == t && !m.IsDeleted && ids.Contains(m.ArticleId)).ToListAsync();
            var current = await CurrentModuleVersionsAsync(t);
            var cats = await CategoryNamesAsync(t);
            return articles.Select(a =>
            {
                var am = maps.Where(m => m.ArticleId == a.Id).ToList();
                var stale = am.Where(m => current.TryGetValue(m.ModuleKey, out var v) && v > m.ReviewedModuleVersion).ToList();
                return new HelpArticleListItem
                {
                    Id = a.Id, Title = a.Title, Slug = a.Slug, ShortDescription = a.ShortDescription, CategoryId = a.CategoryId,
                    CategoryName = a.CategoryId != null && cats.TryGetValue(a.CategoryId, out var cn) ? cn : null,
                    ArticleType = a.ArticleType, TargetAudience = a.TargetAudience, Status = a.Status.ToString(),
                    PublishedVersion = a.PublishedVersion, PublishedOn = a.PublishedOn, ModifiedOn = a.ModifiedOn ?? a.CreatedOn,
                    ReadingMinutes = a.EstimatedReadingMinutes, Modules = am.Select(m => m.ModuleKey).Distinct().ToList(),
                    NeedsReview = stale.Count > 0,
                    ReviewReason = stale.Count == 0 ? null : "Changed since last review: " + string.Join(", ", stale.Select(m => HelpModules.NameOf(m.ModuleKey)).Distinct())
                };
            }).ToList();
        }

        private static string Slugify(string title)
        {
            var s = Regex.Replace((title ?? "").ToLowerInvariant(), @"[^a-z0-9]+", "-").Trim('-');
            if (s.Length == 0) s = "article";
            return s.Length > 150 ? s[..150].Trim('-') : s;
        }

        private async Task<string> UniqueSlugAsync(string? t, string wanted, string? exceptId)
        {
            var slug = Slugify(wanted); var candidate = slug; int n = 2;
            while (await _db.HelpArticles.AnyAsync(a => a.TenantId == t && !a.IsDeleted && a.Slug == candidate && a.Id != exceptId)) candidate = $"{slug}-{n++}";
            return candidate;
        }

        private async Task AuditAsync(string? t, string? user, string articleId, string action, string? from, string? to, int? version, string? note)
        {
            await _db.HelpArticleAudits.AddAsync(new HelpArticleAudit
            {
                Id = NewId(new HelpArticleAudit()), TenantId = t, ArticleId = articleId, Action = action, FromStatus = from, ToStatus = to,
                VersionNumber = version, Note = note == null ? null : (note.Length > 500 ? note[..500] : note), CreatedBy = user ?? "system"
            });
        }

        // ---------- reading ----------
        public async Task<List<HelpCategoryDto>> GetCategoriesAsync(string? t, bool includeInactive)
        {
            var cats = await _db.HelpCategories.Where(c => c.TenantId == t && !c.IsDeleted && (includeInactive || c.IsActive)).OrderBy(c => c.DisplayOrder).ThenBy(c => c.Name).ToListAsync();
            var counts = await LiveArticles(t).Where(a => a.CategoryId != null).GroupBy(a => a.CategoryId!).Select(g => new { g.Key, N = g.Count() }).ToDictionaryAsync(x => x.Key, x => x.N);
            return cats.Select(c => new HelpCategoryDto
            {
                Id = c.Id, Name = c.Name, Description = c.Description, ParentCategoryId = c.ParentCategoryId, Icon = c.Icon,
                DisplayOrder = c.DisplayOrder, IsActive = c.IsActive, ArticleCount = counts.TryGetValue(c.Id, out var n) ? n : 0
            }).ToList();
        }

        public async Task<HelpHome> GetHomeAsync(string? t, IReadOnlyCollection<string>? audiences)
        {
            var live = await LiveArticles(t).ToListAsync();
            live = live.Where(a => AudienceOk(a.TargetAudience, audiences)).ToList();
            var cats = (await GetCategoriesAsync(t, false)).Where(c => c.ArticleCount > 0).ToList();   // module cards only for categories that really have published content

            var helpful = await _db.HelpFeedbacks.Where(f => f.TenantId == t && !f.IsDeleted && f.FaqItemId != null && f.IsHelpful)
                .GroupBy(f => f.FaqItemId!).Select(g => new { g.Key, N = g.Count() }).ToDictionaryAsync(x => x.Key, x => x.N);
            var faqs = await _db.FaqItems.Where(f => f.TenantId == t && !f.IsDeleted && f.IsActive).ToListAsync();
            var popular = faqs.OrderByDescending(f => helpful.TryGetValue(f.Id, out var n) ? n : 0).ThenBy(f => f.DisplayOrder).Take(6)
                .Select(f => new HelpFaqLite { Id = f.Id, Question = f.Question, Category = f.Category }).ToList();

            return new HelpHome
            {
                Categories = cats,
                Recent = await ToListItemsAsync(t, live.OrderByDescending(a => a.PublishedOn).Take(6).ToList()),
                Workflows = await ToListItemsAsync(t, live.Where(a => a.ArticleType == "Workflow").OrderBy(a => a.DisplayOrder).Take(6).ToList()),
                PopularFaqs = popular
            };
        }

        public async Task<HelpPage<HelpArticleListItem>> ListPublishedAsync(string? t, string? categoryId, string? moduleKey, string? articleType, IReadOnlyCollection<string>? audiences, int page, int pageSize)
        {
            page = Math.Max(1, page); pageSize = Math.Clamp(pageSize, 1, 100);
            var q = LiveArticles(t);
            if (!string.IsNullOrWhiteSpace(categoryId)) q = q.Where(a => a.CategoryId == categoryId);
            if (!string.IsNullOrWhiteSpace(articleType)) q = q.Where(a => a.ArticleType == articleType);
            if (!string.IsNullOrWhiteSpace(moduleKey))
                q = q.Where(a => _db.HelpArticleModuleMappings.Any(m => m.ArticleId == a.Id && !m.IsDeleted && m.ModuleKey == moduleKey));
            var all = (await q.OrderBy(a => a.DisplayOrder).ThenBy(a => a.Title).ToListAsync()).Where(a => AudienceOk(a.TargetAudience, audiences)).ToList();
            var items = await ToListItemsAsync(t, all.Skip((page - 1) * pageSize).Take(pageSize).ToList());
            return new HelpPage<HelpArticleListItem> { Items = items, Total = all.Count, Page = page, PageSize = pageSize };
        }

        public async Task<HelpArticleView?> GetPublishedAsync(string? t, string slugOrId, IReadOnlyCollection<string>? audiences)
        {
            var a = await LiveArticles(t).FirstOrDefaultAsync(x => x.Slug == slugOrId || x.Id == slugOrId);
            if (a == null || !AudienceOk(a.TargetAudience, audiences)) return null;
            return await BuildViewAsync(t, a, a.PublishedVersion!.Value, includeRelated: true);
        }

        public async Task<HelpArticleView?> GetVersionAsync(string? t, string id, int versionNumber)
        {
            var a = await Articles(t).FirstOrDefaultAsync(x => x.Id == id);
            return a == null ? null : await BuildViewAsync(t, a, versionNumber, includeRelated: false);
        }

        private async Task<HelpArticleView?> BuildViewAsync(string? t, HelpArticle a, int versionNumber, bool includeRelated)
        {
            var v = await _db.HelpArticleVersions.FirstOrDefaultAsync(x => x.TenantId == t && !x.IsDeleted && x.ArticleId == a.Id && x.VersionNumber == versionNumber);
            if (v == null) return null;
            var item = (await ToListItemsAsync(t, new List<HelpArticle> { a })).First();
            var view = new HelpArticleView
            {
                Id = a.Id, Title = v.Title, Slug = a.Slug, ShortDescription = a.ShortDescription, Content = v.Content, CategoryName = item.CategoryName,
                ArticleType = a.ArticleType, TargetAudience = a.TargetAudience, PublishedVersion = versionNumber, PublishedOn = v.ApprovedOn ?? a.PublishedOn,
                LastReviewedOn = a.LastReviewedOn, ReadingMinutes = a.EstimatedReadingMinutes, Modules = item.Modules, NeedsReview = item.NeedsReview
            };
            if (includeRelated && item.Modules.Count > 0)
            {
                var keys = item.Modules;
                view.RelatedFaqs = (await _db.FaqItems.Where(f => f.TenantId == t && !f.IsDeleted && f.IsActive && f.ModuleKey != null && keys.Contains(f.ModuleKey))
                    .OrderBy(f => f.DisplayOrder).Take(6).ToListAsync()).Select(f => new HelpFaqLite { Id = f.Id, Question = f.Question, Category = f.Category }).ToList();
                var relIds = await _db.HelpArticleModuleMappings.Where(m => m.TenantId == t && !m.IsDeleted && keys.Contains(m.ModuleKey) && m.ArticleId != a.Id).Select(m => m.ArticleId).Distinct().ToListAsync();
                var rel = await LiveArticles(t).Where(x => relIds.Contains(x.Id)).OrderBy(x => x.DisplayOrder).Take(5).ToListAsync();
                view.RelatedArticles = await ToListItemsAsync(t, rel);
            }
            return view;
        }

        public async Task<HelpPage<HelpSearchItem>> SearchAsync(string? t, string? userId, string term, IReadOnlyCollection<string>? audiences, int page, int pageSize)
        {
            page = Math.Max(1, page); pageSize = Math.Clamp(pageSize, 1, 50);
            term = (term ?? "").Trim();
            var tokens = term.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Where(x => x.Length > 1).Take(5).Select(x => x.ToLowerInvariant()).ToList();
            var result = new HelpPage<HelpSearchItem> { Page = page, PageSize = pageSize };
            if (tokens.Count == 0) return result;

            var moduleHits = HelpModules.All.Where(m => tokens.All(k => m.Name.ToLower().Contains(k) || m.Key.ToLower().Contains(k))).Select(m => m.Key).ToList();

            // published article content = the published HelpArticleVersion
            var aq = from a in LiveArticles(t)
                     join v in _db.HelpArticleVersions.Where(x => x.TenantId == t && !x.IsDeleted) on new { a.Id, V = a.PublishedVersion!.Value } equals new { Id = v.ArticleId, V = v.VersionNumber }
                     select new { a, v };
            foreach (var k in tokens)
            {
                var kk = k;
                aq = aq.Where(x => x.a.Title.ToLower().Contains(kk) || (x.a.ShortDescription != null && x.a.ShortDescription.ToLower().Contains(kk)) || x.v.Content.ToLower().Contains(kk)
                    || _db.HelpArticleModuleMappings.Any(m => m.ArticleId == x.a.Id && !m.IsDeleted && moduleHits.Contains(m.ModuleKey)));
            }
            var arts = await aq.Take(200).ToListAsync();
            var cats = await CategoryNamesAsync(t);
            var firstModule = await _db.HelpArticleModuleMappings.Where(m => m.TenantId == t && !m.IsDeleted).ToListAsync();

            var items = new List<(int Rank, HelpSearchItem Item)>();
            foreach (var x in arts.Where(x => AudienceOk(x.a.TargetAudience, audiences)))
            {
                var text = HelpHtmlSanitizer.ToText(x.v.Content);
                var mk = firstModule.FirstOrDefault(m => m.ArticleId == x.a.Id)?.ModuleKey;
                items.Add((tokens.All(k => x.a.Title.ToLower().Contains(k)) ? 0 : 1, new HelpSearchItem
                {
                    Type = "Article", Id = x.a.Id, Slug = x.a.Slug, Title = x.a.Title, Snippet = Snippet(text, tokens, x.a.ShortDescription),
                    ModuleKey = mk, ModuleName = mk == null ? null : HelpModules.NameOf(mk), CategoryName = x.a.CategoryId != null && cats.TryGetValue(x.a.CategoryId, out var cn) ? cn : null
                }));
            }

            var fq = _db.FaqItems.Where(f => f.TenantId == t && !f.IsDeleted && f.IsActive);
            foreach (var k in tokens)
            {
                var kk = k;
                fq = fq.Where(f => f.Question.ToLower().Contains(kk) || f.Answer.ToLower().Contains(kk) || (f.Keywords != null && f.Keywords.ToLower().Contains(kk)) || (f.ModuleKey != null && moduleHits.Contains(f.ModuleKey)));
            }
            foreach (var f in await fq.Take(200).ToListAsync())
                items.Add((tokens.All(k => f.Question.ToLower().Contains(k)) ? 0 : 2, new HelpSearchItem
                {
                    Type = "FAQ", Id = f.Id, Title = f.Question, Snippet = Snippet(HelpHtmlSanitizer.ToText(f.Answer), tokens, null), ModuleKey = f.ModuleKey,
                    ModuleName = f.ModuleKey == null ? null : HelpModules.NameOf(f.ModuleKey), CategoryName = f.Category
                }));

            var ordered = items.OrderBy(i => i.Rank).ThenBy(i => i.Item.Title).Select(i => i.Item).ToList();
            result.Total = ordered.Count;
            result.Items = ordered.Skip((page - 1) * pageSize).Take(pageSize).ToList();

            if (page == 1)
            {
                await _db.HelpSearchLogs.AddAsync(new HelpSearchLog { Id = NewId(new HelpSearchLog()), TenantId = t, SearchTerm = term.Length > 200 ? term[..200] : term, UserId = userId, ResultCount = result.Total, CreatedBy = userId ?? "system" });
                await _db.SaveChangesAsync();
            }
            return result;
        }

        private static string Snippet(string text, List<string> tokens, string? fallback)
        {
            if (string.IsNullOrEmpty(text)) return fallback ?? "";
            var lower = text.ToLowerInvariant(); int idx = -1;
            foreach (var k in tokens) { idx = lower.IndexOf(k, StringComparison.Ordinal); if (idx >= 0) break; }
            if (idx < 0) return fallback ?? (text.Length > 180 ? text[..180] + "…" : text);
            var start = Math.Max(0, idx - 60); var len = Math.Min(180, text.Length - start);
            return (start > 0 ? "…" : "") + text.Substring(start, len) + (start + len < text.Length ? "…" : "");
        }

        public async Task<HelpContextResult> GetContextAsync(string? t, string route, IReadOnlyCollection<string>? audiences)
        {
            var parts = (route ?? "").Trim('/', ' ').Split('/', StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length == 0) return new HelpContextResult();
            var exact = string.Join("/", parts.Take(2)).ToLowerInvariant();
            var controller = parts[0].ToLowerInvariant();
            var maps = await _db.HelpArticleModuleMappings.Where(m => m.TenantId == t && !m.IsDeleted && m.PageRoute != null).ToListAsync();
            var live = (await LiveArticles(t).ToListAsync()).Where(a => AudienceOk(a.TargetAudience, audiences)).ToDictionary(a => a.Id);

            HelpArticle? Pick(Func<HelpArticleModuleMapping, bool> pred) => maps.Where(pred).Select(m => live.GetValueOrDefault(m.ArticleId)).FirstOrDefault(a => a != null);
            var hit = Pick(m => string.Equals(m.PageRoute!.Trim('/'), exact, StringComparison.OrdinalIgnoreCase))
                   ?? Pick(m => string.Equals(m.PageRoute!.Trim('/'), controller, StringComparison.OrdinalIgnoreCase));
            return hit == null ? new HelpContextResult { Found = false } : new HelpContextResult { Found = true, Slug = hit.Slug, Title = hit.Title };
        }

        public async Task<HelpActionResult> SubmitFeedbackAsync(string? t, string? userId, HelpFeedbackRequest r)
        {
            if (string.IsNullOrWhiteSpace(r.ArticleId) == string.IsNullOrWhiteSpace(r.FaqItemId)) return HelpActionResult.Fail("Provide either an article or an FAQ item.");
            if (!string.IsNullOrWhiteSpace(r.ArticleId) && !await LiveArticles(t).AnyAsync(a => a.Id == r.ArticleId)) return HelpActionResult.Fail("Article not found.");
            if (!string.IsNullOrWhiteSpace(r.FaqItemId) && !await _db.FaqItems.AnyAsync(f => f.TenantId == t && !f.IsDeleted && f.Id == r.FaqItemId)) return HelpActionResult.Fail("FAQ item not found.");
            var existing = await _db.HelpFeedbacks.FirstOrDefaultAsync(f => f.TenantId == t && !f.IsDeleted && f.UserId == userId && f.ArticleId == r.ArticleId && f.FaqItemId == r.FaqItemId);
            if (existing != null) { existing.IsHelpful = r.IsHelpful; existing.Comment = Trunc(r.Comment, 1000); existing.ModifiedOn = DateTime.UtcNow; existing.ModifiedBy = userId; }
            else await _db.HelpFeedbacks.AddAsync(new HelpFeedback { Id = NewId(new HelpFeedback()), TenantId = t, ArticleId = r.ArticleId, FaqItemId = r.FaqItemId, UserId = userId, IsHelpful = r.IsHelpful, Comment = Trunc(r.Comment, 1000), CreatedBy = userId ?? "system" });
            await _db.SaveChangesAsync();
            return HelpActionResult.Ok("Thank you for your feedback.");
        }

        private static string? Trunc(string? s, int n) => s == null ? null : (s.Length > n ? s[..n] : s);

        // ---------- authoring ----------
        public async Task<HelpActionResult> SaveCategoryAsync(string? t, string? userId, HelpCategoryDto dto)
        {
            if (string.IsNullOrWhiteSpace(dto.Name)) return HelpActionResult.Fail("Category name is required.");
            HelpCategory? c = string.IsNullOrWhiteSpace(dto.Id) ? null : await _db.HelpCategories.FirstOrDefaultAsync(x => x.TenantId == t && !x.IsDeleted && x.Id == dto.Id);
            if (c == null) { c = new HelpCategory { Id = NewId(new HelpCategory()), TenantId = t, CreatedBy = userId ?? "system" }; await _db.HelpCategories.AddAsync(c); }
            else { c.ModifiedOn = DateTime.UtcNow; c.ModifiedBy = userId; }
            c.Name = dto.Name.Trim(); c.Description = Trunc(dto.Description, 500); c.ParentCategoryId = string.IsNullOrWhiteSpace(dto.ParentCategoryId) ? null : dto.ParentCategoryId;
            c.Icon = Trunc(dto.Icon, 60); c.DisplayOrder = dto.DisplayOrder; c.IsActive = dto.IsActive;
            await _db.SaveChangesAsync();
            return HelpActionResult.Ok("Category saved.", c.Id);
        }

        public async Task<HelpPage<HelpArticleListItem>> ListForManagementAsync(string? t, string? status, string? moduleKey, bool onlyNeedsReview, string? search, int page, int pageSize)
        {
            page = Math.Max(1, page); pageSize = Math.Clamp(pageSize, 1, 100);
            var q = Articles(t);
            if (!string.IsNullOrWhiteSpace(status) && Enum.TryParse<HelpArticleStatus>(status, true, out var st)) q = q.Where(a => a.Status == st);
            if (!string.IsNullOrWhiteSpace(moduleKey)) q = q.Where(a => _db.HelpArticleModuleMappings.Any(m => m.ArticleId == a.Id && !m.IsDeleted && m.ModuleKey == moduleKey));
            if (!string.IsNullOrWhiteSpace(search)) { var s = search.Trim().ToLower(); q = q.Where(a => a.Title.ToLower().Contains(s) || a.Slug.Contains(s)); }
            var all = await ToListItemsAsync(t, await q.OrderBy(a => a.Title).ToListAsync());
            if (onlyNeedsReview) all = all.Where(a => a.NeedsReview).ToList();
            return new HelpPage<HelpArticleListItem> { Total = all.Count, Page = page, PageSize = pageSize, Items = all.Skip((page - 1) * pageSize).Take(pageSize).ToList() };
        }

        public async Task<HelpArticleEdit?> GetForEditAsync(string? t, string id)
        {
            var a = await Articles(t).FirstOrDefaultAsync(x => x.Id == id);
            if (a == null) return null;
            var item = (await ToListItemsAsync(t, new List<HelpArticle> { a })).First();
            var maps = await _db.HelpArticleModuleMappings.Where(m => m.TenantId == t && !m.IsDeleted && m.ArticleId == id).ToListAsync();
            return new HelpArticleEdit
            {
                Id = a.Id, Title = a.Title, Slug = a.Slug, ShortDescription = a.ShortDescription, Content = a.Content, CategoryId = a.CategoryId, ArticleType = a.ArticleType,
                TargetAudience = a.TargetAudience, DisplayOrder = a.DisplayOrder, Status = a.Status.ToString(), PublishedVersion = a.PublishedVersion,
                NeedsReview = item.NeedsReview, ReviewReason = item.ReviewReason,
                Mappings = maps.Select(m => new HelpMappingDto { ModuleKey = m.ModuleKey, PageRoute = m.PageRoute, HelpContext = m.HelpContext }).ToList()
            };
        }

        private static readonly string[] Types = { "Guide", "Workflow", "Manual" };
        private static readonly string[] Audiences = { "All", "Employee", "Manager", "HR", "Payroll", "Admin" };

        public async Task<HelpActionResult> SaveDraftAsync(string? t, string? userId, HelpArticleEdit dto)
        {
            if (string.IsNullOrWhiteSpace(dto.Title)) return HelpActionResult.Fail("Title is required.");
            if (!Types.Contains(dto.ArticleType, StringComparer.OrdinalIgnoreCase)) return HelpActionResult.Fail("Article type must be Guide, Workflow or Manual.");
            if (!Audiences.Contains(dto.TargetAudience, StringComparer.OrdinalIgnoreCase)) return HelpActionResult.Fail("Unknown target audience.");
            foreach (var m in dto.Mappings) if (HelpModules.Find(m.ModuleKey) == null) return HelpActionResult.Fail($"Unknown module '{m.ModuleKey}'.");

            HelpArticle? a = string.IsNullOrWhiteSpace(dto.Id) ? null : await Articles(t).FirstOrDefaultAsync(x => x.Id == dto.Id);
            if (!string.IsNullOrWhiteSpace(dto.Id) && a == null) return HelpActionResult.Fail("Article not found.");
            if (a?.Status == HelpArticleStatus.UnderReview) return HelpActionResult.Fail("The article is under review. Reject it or wait for the decision before editing.");

            var isNew = a == null;
            if (isNew) { a = new HelpArticle { Id = NewId(new HelpArticle()), TenantId = t, CreatedBy = userId ?? "system", Status = HelpArticleStatus.Draft }; await _db.HelpArticles.AddAsync(a); }
            var from = a!.Status.ToString();

            var clean = HelpHtmlSanitizer.Sanitize(dto.Content);
            a.Title = dto.Title.Trim(); a.ShortDescription = Trunc(dto.ShortDescription?.Trim(), 500); a.Content = clean;
            a.CategoryId = string.IsNullOrWhiteSpace(dto.CategoryId) ? null : dto.CategoryId;
            a.ArticleType = Types.First(x => x.Equals(dto.ArticleType, StringComparison.OrdinalIgnoreCase));
            a.TargetAudience = Audiences.First(x => x.Equals(dto.TargetAudience, StringComparison.OrdinalIgnoreCase));
            a.DisplayOrder = dto.DisplayOrder;
            a.EstimatedReadingMinutes = Math.Max(1, (int)Math.Ceiling(HelpHtmlSanitizer.ToText(clean).Split(' ', StringSplitOptions.RemoveEmptyEntries).Length / 200.0));
            a.Slug = await UniqueSlugAsync(t, string.IsNullOrWhiteSpace(dto.Slug) ? (isNew ? dto.Title : a.Slug) : dto.Slug, a.Id);
            if (!isNew) { a.ModifiedOn = DateTime.UtcNow; a.ModifiedBy = userId; if (a.Status != HelpArticleStatus.Archived) a.Status = HelpArticleStatus.Draft; }

            // module mappings: keep the review marker of modules that stay, start new modules at the current module version
            var current = await CurrentModuleVersionsAsync(t);
            var existing = isNew ? new List<HelpArticleModuleMapping>() : await _db.HelpArticleModuleMappings.Where(m => m.TenantId == t && !m.IsDeleted && m.ArticleId == a.Id).ToListAsync();
            var wanted = dto.Mappings.Where(m => !string.IsNullOrWhiteSpace(m.ModuleKey)).GroupBy(m => (m.ModuleKey.ToUpperInvariant(), (m.PageRoute ?? "").Trim('/').ToLowerInvariant())).Select(g => g.First()).ToList();
            foreach (var old in existing.Where(o => !wanted.Any(w => w.ModuleKey.Equals(o.ModuleKey, StringComparison.OrdinalIgnoreCase) && (w.PageRoute ?? "").Trim('/').Equals((o.PageRoute ?? "").Trim('/'), StringComparison.OrdinalIgnoreCase))))
                _db.HelpArticleModuleMappings.Remove(old);
            foreach (var w in wanted)
            {
                var route = string.IsNullOrWhiteSpace(w.PageRoute) ? null : w.PageRoute.Trim().Trim('/');
                var keep = existing.FirstOrDefault(o => o.ModuleKey.Equals(w.ModuleKey, StringComparison.OrdinalIgnoreCase) && (o.PageRoute ?? "").Trim('/').Equals(route ?? "", StringComparison.OrdinalIgnoreCase));
                if (keep != null) { keep.HelpContext = Trunc(w.HelpContext, 200); continue; }
                var sibling = existing.FirstOrDefault(o => o.ModuleKey.Equals(w.ModuleKey, StringComparison.OrdinalIgnoreCase));
                await _db.HelpArticleModuleMappings.AddAsync(new HelpArticleModuleMapping
                {
                    Id = NewId(new HelpArticleModuleMapping()), TenantId = t, ArticleId = a.Id, ModuleKey = HelpModules.Find(w.ModuleKey)!.Key, PageRoute = route, HelpContext = Trunc(w.HelpContext, 200),
                    ReviewedModuleVersion = sibling?.ReviewedModuleVersion ?? (current.TryGetValue(HelpModules.Find(w.ModuleKey)!.Key, out var v) ? v : 0), CreatedBy = userId ?? "system"
                });
            }
            await AuditAsync(t, userId, a.Id, isNew ? "Created" : "Edited", from, a.Status.ToString(), null, dto.ChangeSummary);
            await _db.SaveChangesAsync();
            return HelpActionResult.Ok(isNew ? "Draft created." : "Draft saved.", a.Id);
        }

        public async Task<HelpActionResult> SubmitForReviewAsync(string? t, string? userId, string id)
        {
            var a = await Articles(t).FirstOrDefaultAsync(x => x.Id == id);
            if (a == null) return HelpActionResult.Fail("Article not found.");
            if (a.Status != HelpArticleStatus.Draft) return HelpActionResult.Fail("Only a draft can be submitted for review.");
            if (string.IsNullOrWhiteSpace(HelpHtmlSanitizer.ToText(a.Content))) return HelpActionResult.Fail("The article has no content.");
            a.Status = HelpArticleStatus.UnderReview; a.ModifiedOn = DateTime.UtcNow; a.ModifiedBy = userId;
            await AuditAsync(t, userId, id, "Submitted", "Draft", "UnderReview", null, null);
            await _db.SaveChangesAsync();
            return HelpActionResult.Ok("Submitted for review.", id);
        }

        public async Task<HelpActionResult> RejectAsync(string? t, string? userId, string id, string? note)
        {
            var a = await Articles(t).FirstOrDefaultAsync(x => x.Id == id);
            if (a == null) return HelpActionResult.Fail("Article not found.");
            if (a.Status != HelpArticleStatus.UnderReview) return HelpActionResult.Fail("Only an article under review can be returned to draft.");
            a.Status = HelpArticleStatus.Draft; a.ModifiedOn = DateTime.UtcNow; a.ModifiedBy = userId;
            await AuditAsync(t, userId, id, "Rejected", "UnderReview", "Draft", null, note);
            await _db.SaveChangesAsync();
            return HelpActionResult.Ok("Returned to draft.", id);
        }

        public async Task<HelpActionResult> ApproveAsync(string? t, string? userId, string id, string? note)
        {
            var a = await Articles(t).FirstOrDefaultAsync(x => x.Id == id);
            if (a == null) return HelpActionResult.Fail("Article not found.");
            if (a.Status != HelpArticleStatus.UnderReview) return HelpActionResult.Fail("Only an article under review can be approved.");
            var next = (await _db.HelpArticleVersions.Where(v => v.TenantId == t && v.ArticleId == id).Select(v => (int?)v.VersionNumber).MaxAsync() ?? 0) + 1;
            await _db.HelpArticleVersions.AddAsync(new HelpArticleVersion
            {
                Id = NewId(new HelpArticleVersion()), TenantId = t, ArticleId = id, VersionNumber = next, Title = a.Title, Content = a.Content,
                ChangeSummary = Trunc(note, 500), ApprovedBy = userId, ApprovedOn = DateTime.UtcNow, CreatedBy = a.ModifiedBy ?? a.CreatedBy
            });
            a.Status = HelpArticleStatus.Approved; a.ModifiedOn = DateTime.UtcNow; a.ModifiedBy = userId;
            await AuditAsync(t, userId, id, "Approved", "UnderReview", "Approved", next, note);
            await _db.SaveChangesAsync();
            return HelpActionResult.Ok($"Approved as version {next}.", id);
        }

        public async Task<HelpActionResult> PublishAsync(string? t, string? userId, string id)
        {
            var a = await Articles(t).FirstOrDefaultAsync(x => x.Id == id);
            if (a == null) return HelpActionResult.Fail("Article not found.");
            if (a.Status != HelpArticleStatus.Approved) return HelpActionResult.Fail("Only an approved article can be published.");
            var latest = await _db.HelpArticleVersions.Where(v => v.TenantId == t && v.ArticleId == id && v.ApprovedOn != null).MaxAsync(v => (int?)v.VersionNumber);
            if (latest == null) return HelpActionResult.Fail("There is no approved version to publish.");
            a.PublishedVersion = latest; a.PublishedBy = userId; a.PublishedOn = DateTime.UtcNow; a.Status = HelpArticleStatus.Published; a.ModifiedOn = DateTime.UtcNow; a.ModifiedBy = userId;
            await AuditAsync(t, userId, id, "Published", "Approved", "Published", latest, null);
            await _db.SaveChangesAsync();
            return HelpActionResult.Ok($"Version {latest} is now published.", id);
        }

        public async Task<HelpActionResult> ArchiveAsync(string? t, string? userId, string id)
        {
            var a = await Articles(t).FirstOrDefaultAsync(x => x.Id == id);
            if (a == null) return HelpActionResult.Fail("Article not found.");
            if (a.Status == HelpArticleStatus.Archived) return HelpActionResult.Fail("Already archived.");
            var from = a.Status.ToString(); a.Status = HelpArticleStatus.Archived; a.ModifiedOn = DateTime.UtcNow; a.ModifiedBy = userId;
            await AuditAsync(t, userId, id, "Archived", from, "Archived", null, null);
            await _db.SaveChangesAsync();
            return HelpActionResult.Ok("Archived. Readers no longer see it.", id);
        }

        public async Task<HelpActionResult> RestoreAsync(string? t, string? userId, string id)
        {
            var a = await Articles(t).FirstOrDefaultAsync(x => x.Id == id);
            if (a == null) return HelpActionResult.Fail("Article not found.");
            if (a.Status != HelpArticleStatus.Archived) return HelpActionResult.Fail("Only an archived article can be restored.");
            a.Status = HelpArticleStatus.Draft; a.ModifiedOn = DateTime.UtcNow; a.ModifiedBy = userId;
            await AuditAsync(t, userId, id, "Restored", "Archived", "Draft", null, null);
            await _db.SaveChangesAsync();
            return HelpActionResult.Ok("Restored as a draft.", id);
        }

        public async Task<HelpActionResult> RollbackAsync(string? t, string? userId, string id, int versionNumber)
        {
            var a = await Articles(t).FirstOrDefaultAsync(x => x.Id == id);
            if (a == null) return HelpActionResult.Fail("Article not found.");
            var v = await _db.HelpArticleVersions.FirstOrDefaultAsync(x => x.TenantId == t && !x.IsDeleted && x.ArticleId == id && x.VersionNumber == versionNumber && x.ApprovedOn != null);
            if (v == null) return HelpActionResult.Fail("That approved version does not exist.");
            if (a.Status == HelpArticleStatus.UnderReview) return HelpActionResult.Fail("The article is under review - decide on it first.");
            var from = a.Status.ToString();
            a.Content = v.Content; a.Title = v.Title; a.PublishedVersion = versionNumber; a.PublishedBy = userId; a.PublishedOn = DateTime.UtcNow; a.Status = HelpArticleStatus.Published; a.ModifiedOn = DateTime.UtcNow; a.ModifiedBy = userId;
            await AuditAsync(t, userId, id, "RolledBack", from, "Published", versionNumber, null);
            await _db.SaveChangesAsync();
            return HelpActionResult.Ok($"Version {versionNumber} is published again.", id);
        }

        public async Task<List<HelpVersionDto>> GetVersionsAsync(string? t, string id)
        {
            var a = await Articles(t).FirstOrDefaultAsync(x => x.Id == id);
            if (a == null) return new();
            return (await _db.HelpArticleVersions.Where(v => v.TenantId == t && !v.IsDeleted && v.ArticleId == id).OrderByDescending(v => v.VersionNumber).ToListAsync())
                .Select(v => new HelpVersionDto { VersionNumber = v.VersionNumber, Title = v.Title, ChangeSummary = v.ChangeSummary, CreatedBy = v.CreatedBy, CreatedOn = v.CreatedOn, ApprovedBy = v.ApprovedBy, ApprovedOn = v.ApprovedOn, IsPublished = a.PublishedVersion == v.VersionNumber }).ToList();
        }

        // ---------- version-aware documentation ----------
        public async Task<HelpActionResult> MarkReviewedAsync(string? t, string? userId, string id, HelpReviewRequest r)
        {
            var a = await Articles(t).FirstOrDefaultAsync(x => x.Id == id);
            if (a == null) return HelpActionResult.Fail("Article not found.");
            var current = await CurrentModuleVersionsAsync(t);
            var maps = await _db.HelpArticleModuleMappings.Where(m => m.TenantId == t && !m.IsDeleted && m.ArticleId == id).ToListAsync();
            foreach (var m in maps) if (current.TryGetValue(m.ModuleKey, out var v)) m.ReviewedModuleVersion = v;
            a.LastReviewedOn = DateTime.UtcNow; a.LastReviewedBy = userId; a.AppVersionDocumented = Trunc(r.AppVersion, 50) ?? a.AppVersionDocumented;
            await AuditAsync(t, userId, id, "Reviewed", a.Status.ToString(), a.Status.ToString(), null, r.Note ?? "Confirmed the guide matches the current module behaviour.");
            await _db.SaveChangesAsync();
            return HelpActionResult.Ok("Marked as reviewed against the current module version.", id);
        }

        public async Task<HelpModuleChangeDto> RegisterModuleChangeAsync(string? t, string? userId, HelpModuleChangeRequest r, string source = "Manual")
        {
            var mod = HelpModules.Find(r.ModuleKey) ?? throw new ArgumentException($"Unknown module '{r.ModuleKey}'.");
            if (string.IsNullOrWhiteSpace(r.Summary)) throw new ArgumentException("A short change summary is required.");
            var type = new[] { "UI", "Logic", "Both" }.FirstOrDefault(x => x.Equals(r.ChangeType, StringComparison.OrdinalIgnoreCase)) ?? "Both";
            var next = (await _db.HelpModuleChanges.Where(c => c.TenantId == t && c.ModuleKey == mod.Key).Select(c => (int?)c.Version).MaxAsync() ?? 0) + 1;
            var e = new HelpModuleChange { Id = NewId(new HelpModuleChange()), TenantId = t, ModuleKey = mod.Key, Version = next, ChangeType = type, Summary = Trunc(r.Summary.Trim(), 500)!, AppVersion = Trunc(r.AppVersion, 50), Source = source, CreatedBy = userId ?? "system" };
            await _db.HelpModuleChanges.AddAsync(e);
            await _db.SaveChangesAsync();
            return new HelpModuleChangeDto { Id = e.Id, ModuleKey = e.ModuleKey, ModuleName = mod.Name, Version = e.Version, ChangeType = e.ChangeType, Summary = e.Summary, AppVersion = e.AppVersion, ChangedOn = e.CreatedOn, ChangedBy = e.CreatedBy };
        }

        public async Task<List<HelpModuleChangeDto>> GetModuleChangesAsync(string? t, string? moduleKey, int take)
        {
            var q = _db.HelpModuleChanges.Where(c => c.TenantId == t && !c.IsDeleted);
            if (!string.IsNullOrWhiteSpace(moduleKey)) q = q.Where(c => c.ModuleKey == moduleKey);
            return (await q.OrderByDescending(c => c.CreatedOn).Take(Math.Clamp(take, 1, 500)).ToListAsync())
                .Select(e => new HelpModuleChangeDto { Id = e.Id, ModuleKey = e.ModuleKey, ModuleName = HelpModules.NameOf(e.ModuleKey), Version = e.Version, ChangeType = e.ChangeType, Summary = e.Summary, AppVersion = e.AppVersion, ChangedOn = e.CreatedOn, ChangedBy = e.CreatedBy }).ToList();
        }

        public async Task<List<HelpModuleStatus>> GetModuleStatusAsync(string? t)
        {
            var current = await CurrentModuleVersionsAsync(t);
            var arts = await Articles(t).Where(a => a.Status != HelpArticleStatus.Archived).ToListAsync();
            var items = await ToListItemsAsync(t, arts);
            return HelpModules.All.Select(m => new HelpModuleStatus
            {
                ModuleKey = m.Key, ModuleName = m.Name, CurrentVersion = current.TryGetValue(m.Key, out var v) ? v : 0,
                Articles = items.Count(i => i.Modules.Contains(m.Key, StringComparer.OrdinalIgnoreCase)),
                PublishedArticles = items.Count(i => i.PublishedVersion != null && i.Modules.Contains(m.Key, StringComparer.OrdinalIgnoreCase)),
                NeedsReview = items.Count(i => i.NeedsReview && i.Modules.Contains(m.Key, StringComparer.OrdinalIgnoreCase))
            }).ToList();
        }
    }
}
