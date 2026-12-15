using Application.DTOs.Help;
using Application.Services.Help;
using Domain.Entities;
using FluentAssertions;
using Infrastructure;
using Infrastructure.Interfaces;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Moq;
using Xunit;

namespace APP.Tests.CtcSalaryTests
{
    /// <summary>Help Center: sanitizer, publishing lifecycle, version-aware review, search. Authored without a compiler: run `dotnet test` first.</summary>
    public class HelpServiceTests
    {
        private const string T = "T1";
        private const string U = "U1";

        private static HelpService NewSvc(out ApplicationDbContext db)
        {
            var o = new DbContextOptionsBuilder<ApplicationDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString())
                .ConfigureWarnings(w => w.Ignore(InMemoryEventId.TransactionIgnoredWarning)).Options;
            var t = new Mock<ITenantService>(); t.Setup(x => x.GetTenantId()).Returns(T);
            db = new ApplicationDbContext(o, t.Object);
            return new HelpService(db);
        }

        private static HelpArticleEdit Draft(string title = "Apply for leave", string content = "<p>Open Leave and click Apply.</p>", string audience = "All", params string[] modules)
            => new()
            {
                Title = title, Content = content, ArticleType = "Guide", TargetAudience = audience,
                Mappings = modules.Select(m => new HelpMappingDto { ModuleKey = m }).ToList()
            };

        private static async Task<string> Publish(HelpService s, HelpArticleEdit d)
        {
            var id = (await s.SaveDraftAsync(T, U, d)).Id!;
            (await s.SubmitForReviewAsync(T, U, id)).Success.Should().BeTrue();
            (await s.ApproveAsync(T, U, id, "first")).Success.Should().BeTrue();
            (await s.PublishAsync(T, U, id)).Success.Should().BeTrue();
            return id;
        }

        // ---- sanitizer ----
        [Theory]
        [InlineData("<p>ok</p><script>alert(1)</script>", "script")]
        [InlineData("<a href=\"javascript:alert(1)\">x</a>", "javascript")]
        [InlineData("<img src=x onerror=alert(1)>", "onerror")]
        [InlineData("<iframe src=\"https://evil\"></iframe>", "iframe")]
        [InlineData("<a href=\"data:text/html;base64,AAA\">x</a>", "data:")]
        [InlineData("<p style=\"x\" onclick=\"y()\">t</p>", "onclick")]
        public void Sanitizer_removes_dangerous_markup(string html, string forbidden)
            => HelpHtmlSanitizer.Sanitize(html).ToLowerInvariant().Should().NotContain(forbidden);

        [Fact]
        public void Sanitizer_keeps_basic_formatting()
        {
            var r = HelpHtmlSanitizer.Sanitize("<h3>Steps</h3><ol><li><b>One</b></li></ol><a href=\"https://example.com\">link</a>");
            r.Should().Contain("<h3>").And.Contain("<ol>").And.Contain("<b>One</b>").And.Contain("https://example.com");
        }

        // ---- lifecycle & visibility ----
        [Fact]
        public async Task Draft_is_not_visible_to_readers()
        {
            var s = NewSvc(out _);
            var id = (await s.SaveDraftAsync(T, U, Draft())).Id!;
            (await s.GetPublishedAsync(T, "apply-for-leave", null)).Should().BeNull();
            (await s.ListPublishedAsync(T, null, null, null, null, 1, 20)).Total.Should().Be(0);
            (await s.SearchAsync(T, U, "leave", null, 1, 10)).Total.Should().Be(0);
            id.Should().NotBeNullOrEmpty();
        }

        [Fact]
        public async Task Published_article_is_visible_and_slug_is_generated()
        {
            var s = NewSvc(out _);
            await Publish(s, Draft());
            var a = await s.GetPublishedAsync(T, "apply-for-leave", null);
            a.Should().NotBeNull();
            a!.PublishedVersion.Should().Be(1);
        }

        [Fact]
        public async Task Editing_a_published_article_keeps_the_published_version_live()
        {
            var s = NewSvc(out _);
            var id = await Publish(s, Draft());
            var edit = (await s.GetForEditAsync(T, id))!;
            edit.Content = "<p>NEW unapproved text</p>";
            (await s.SaveDraftAsync(T, U, edit)).Success.Should().BeTrue();

            var live = await s.GetPublishedAsync(T, id, null);
            live!.Content.Should().Contain("Open Leave").And.NotContain("NEW unapproved");
        }

        [Fact]
        public async Task Approve_creates_new_version_and_rollback_republishes_old_one()
        {
            var s = NewSvc(out _);
            var id = await Publish(s, Draft());
            var edit = (await s.GetForEditAsync(T, id))!; edit.Content = "<p>Version two text</p>";
            await s.SaveDraftAsync(T, U, edit);
            await s.SubmitForReviewAsync(T, U, id); await s.ApproveAsync(T, U, id, "v2"); await s.PublishAsync(T, U, id);
            (await s.GetPublishedAsync(T, id, null))!.Content.Should().Contain("Version two");

            (await s.GetVersionsAsync(T, id)).Select(v => v.VersionNumber).Should().BeEquivalentTo(new[] { 2, 1 });
            (await s.RollbackAsync(T, U, id, 1)).Success.Should().BeTrue();
            (await s.GetPublishedAsync(T, id, null))!.Content.Should().Contain("Open Leave");
        }

        [Fact]
        public async Task Cannot_publish_or_approve_out_of_order()
        {
            var s = NewSvc(out _);
            var id = (await s.SaveDraftAsync(T, U, Draft())).Id!;
            (await s.ApproveAsync(T, U, id, null)).Success.Should().BeFalse();
            (await s.PublishAsync(T, U, id)).Success.Should().BeFalse();
        }

        [Fact]
        public async Task Archived_article_disappears_for_readers_and_can_be_restored_as_draft()
        {
            var s = NewSvc(out _);
            var id = await Publish(s, Draft());
            (await s.ArchiveAsync(T, U, id)).Success.Should().BeTrue();
            (await s.GetPublishedAsync(T, id, null)).Should().BeNull();
            (await s.RestoreAsync(T, U, id)).Success.Should().BeTrue();
            (await s.GetPublishedAsync(T, id, null)).Should().BeNull();   // draft again, needs re-publish
        }

        [Fact]
        public async Task Audience_filter_hides_admin_only_articles_from_employees()
        {
            var s = NewSvc(out _);
            await Publish(s, Draft("Payroll close", "<p>Admin steps</p>", "Admin"));
            (await s.GetPublishedAsync(T, "payroll-close", new[] { "Employee", "Manager" })).Should().BeNull();
            (await s.GetPublishedAsync(T, "payroll-close", null)).Should().NotBeNull();
        }

        [Fact]
        public async Task Duplicate_titles_get_unique_slugs()
        {
            var s = NewSvc(out _);
            var a = (await s.SaveDraftAsync(T, U, Draft())).Id!; var b = (await s.SaveDraftAsync(T, U, Draft())).Id!;
            (await s.GetForEditAsync(T, a))!.Slug.Should().NotBe((await s.GetForEditAsync(T, b))!.Slug);
        }

        // ---- version-aware documentation ----
        [Fact]
        public async Task Module_change_flags_linked_guides_and_mark_reviewed_clears_it()
        {
            var s = NewSvc(out _);
            var id = await Publish(s, Draft(modules: "LEAVE"));
            var other = await Publish(s, Draft("Asset guide", "<p>Assets</p>", "All", "ASSETS"));
            (await s.ListPublishedAsync(T, null, null, null, null, 1, 20)).Items.Should().OnlyContain(i => !i.NeedsReview);

            var chg = await s.RegisterModuleChangeAsync(T, U, new HelpModuleChangeRequest { ModuleKey = "LEAVE", ChangeType = "UI", Summary = "New approval screen" });
            chg.Version.Should().Be(1);

            var items = (await s.ListPublishedAsync(T, null, null, null, null, 1, 20)).Items;
            items.Single(i => i.Id == id).NeedsReview.Should().BeTrue();
            items.Single(i => i.Id == other).NeedsReview.Should().BeFalse();
            (await s.ListForManagementAsync(T, null, null, true, null, 1, 20)).Items.Should().ContainSingle(i => i.Id == id);

            await s.MarkReviewedAsync(T, U, id, new HelpReviewRequest());
            (await s.GetPublishedAsync(T, id, null))!.NeedsReview.Should().BeFalse();
        }

        [Fact]
        public async Task Mapping_added_after_a_change_starts_current_not_stale()
        {
            var s = NewSvc(out _);
            await s.RegisterModuleChangeAsync(T, U, new HelpModuleChangeRequest { ModuleKey = "LEAVE", Summary = "old change" });
            var id = await Publish(s, Draft(modules: "LEAVE"));
            (await s.GetPublishedAsync(T, id, null))!.NeedsReview.Should().BeFalse();
        }

        [Fact]
        public async Task Unknown_module_is_rejected()
        {
            var s = NewSvc(out _);
            (await s.SaveDraftAsync(T, U, Draft(modules: "NOPE"))).Success.Should().BeFalse();
            await FluentActions.Awaiting(() => s.RegisterModuleChangeAsync(T, U, new HelpModuleChangeRequest { ModuleKey = "NOPE", Summary = "x" }))
                .Should().ThrowAsync<ArgumentException>();
        }

        // ---- search, context, feedback ----
        [Fact]
        public async Task Search_finds_published_content_and_active_faq_and_logs_the_term()
        {
            var s = NewSvc(out var db);
            await Publish(s, Draft("Apply for leave", "<p>Choose the leave type and dates.</p>"));
            db.FaqItems.Add(new FaqItem { Id = "F1", TenantId = T, Question = "How many leave days do I get?", Answer = "<p>See policy.</p>", Category = "Leave", IsActive = true, CreatedBy = U });
            db.FaqItems.Add(new FaqItem { Id = "F2", TenantId = T, Question = "Hidden leave question", Answer = "x", Category = "Leave", IsActive = false, CreatedBy = U });
            await db.SaveChangesAsync();

            var r = await s.SearchAsync(T, U, "leave", null, 1, 10);
            r.Items.Select(i => i.Type).Should().Contain(new[] { "Article", "FAQ" });
            r.Items.Should().NotContain(i => i.Id == "F2");
            (await db.HelpSearchLogs.CountAsync()).Should().Be(1);
        }

        [Fact]
        public async Task Context_help_returns_mapped_article_or_not_found()
        {
            var s = NewSvc(out _);
            var d = Draft(modules: "LEAVE"); d.Mappings[0].PageRoute = "LeaveApplication/Create";
            await Publish(s, d);
            (await s.GetContextAsync(T, "LeaveApplication/Create", null)).Found.Should().BeTrue();
            (await s.GetContextAsync(T, "Unknown/Page", null)).Found.Should().BeFalse();
        }

        [Fact]
        public async Task Feedback_is_one_per_user_per_article_and_can_change()
        {
            var s = NewSvc(out var db);
            var id = await Publish(s, Draft());
            (await s.SubmitFeedbackAsync(T, "U9", new HelpFeedbackRequest { ArticleId = id, IsHelpful = true })).Success.Should().BeTrue();
            (await s.SubmitFeedbackAsync(T, "U9", new HelpFeedbackRequest { ArticleId = id, IsHelpful = false })).Success.Should().BeTrue();
            (await db.HelpFeedbacks.CountAsync()).Should().Be(1);
            (await db.HelpFeedbacks.SingleAsync()).IsHelpful.Should().BeFalse();
            (await s.SubmitFeedbackAsync(T, "U9", new HelpFeedbackRequest())).Success.Should().BeFalse();
        }
    }
}
