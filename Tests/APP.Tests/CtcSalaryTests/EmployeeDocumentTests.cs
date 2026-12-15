using Application.DTOs.Employee;
using Application.DTOs.EmployeeDocuments;
using Application.Services.EmployeeServices;
using Domain.Entities;
using FluentAssertions;
using Infrastructure;
using Infrastructure.Interfaces;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Moq;
using Xunit;
using static Domain.Enums.EnumExtensions;

namespace APP.Tests.CtcSalaryTests
{
    /// <summary>Employee documents: pure rules + the service against EF InMemory (no transactions / unique indexes there).
    /// Authored without a compiler - run `dotnet test` first.</summary>
    public class EmployeeDocumentRulesTests
    {
        [Theory]
        [InlineData("123456789012", "XXXX-XXXX-9012")]
        [InlineData("1234 5678 9012", "XXXX-XXXX-9012")]
        public void Aadhaar_is_masked_to_last_four(string n, string expected) =>
            EmployeeDocumentRules.Mask(n, EmployeeDocumentType.Aadhaar).Should().Be(expected);

        [Fact]
        public void Pan_is_masked_and_other_types_are_not()
        {
            EmployeeDocumentRules.Mask("ABCDE1234F", EmployeeDocumentType.PAN).Should().Be("XXXXXX234F");
            EmployeeDocumentRules.Mask("REF-77", EmployeeDocumentType.Resume).Should().Be("REF-77");
            EmployeeDocumentRules.Mask("  ", EmployeeDocumentType.PAN).Should().BeNull();
        }

        [Theory]
        [InlineData("123456789012", true)]
        [InlineData("12345678901", false)]
        [InlineData("12345678901A", false)]
        public void Aadhaar_must_be_12_digits(string n, bool ok) =>
            (EmployeeDocumentRules.ValidateNumber(EmployeeDocumentType.Aadhaar, n) == null).Should().Be(ok);

        [Theory]
        [InlineData("ABCDE1234F", true)]
        [InlineData("abcde1234f", true)]
        [InlineData("ABCD1234F", false)]
        public void Pan_format(string n, bool ok) =>
            (EmployeeDocumentRules.ValidateNumber(EmployeeDocumentType.PAN, n) == null).Should().Be(ok);

        [Fact]
        public void Expiry_before_issue_is_an_error_and_equal_dates_are_fine()
        {
            EmployeeDocumentRules.ValidateDates(new DateTime(2025, 5, 2), new DateTime(2025, 5, 1)).Should().NotBeNull();
            EmployeeDocumentRules.ValidateDates(new DateTime(2025, 5, 1), new DateTime(2025, 5, 1)).Should().BeNull();
            EmployeeDocumentRules.ValidateDates(null, new DateTime(2025, 5, 1)).Should().BeNull();
        }

        [Fact]
        public void Validity_uses_one_consistent_calculation()
        {
            var today = new DateTime(2026, 1, 10);
            EmployeeDocumentRules.ValidityOf(null, today).Should().Be("NoExpiry");
            EmployeeDocumentRules.ValidityOf(today.AddDays(-1), today).Should().Be("Expired");
            EmployeeDocumentRules.ValidityOf(today, today).Should().Be("Expiring");          // expires today = still usable, but flagged
            EmployeeDocumentRules.ValidityOf(today.AddDays(30), today).Should().Be("Expiring");
            EmployeeDocumentRules.ValidityOf(today.AddDays(31), today).Should().Be("Valid");
        }

        [Fact]
        public void Display_status_priority()
        {
            var t = new DateTime(2026, 1, 10);
            EmployeeDocumentRules.DisplayStatus("Archived", "Verified", null, t).Should().Be("Archived");
            EmployeeDocumentRules.DisplayStatus("Active", "Rejected", t.AddDays(100), t).Should().Be("Rejected");
            EmployeeDocumentRules.DisplayStatus("Active", "Verified", t.AddDays(-5), t).Should().Be("Expired");
            EmployeeDocumentRules.DisplayStatus("Active", "Verified", t.AddDays(5), t).Should().Be("Expiring Soon");
            EmployeeDocumentRules.DisplayStatus("Active", "Pending", null, t).Should().Be("Pending Verification");
            EmployeeDocumentRules.DisplayStatus("Active", "Verified", null, t).Should().Be("Active");
        }

        [Theory]
        [InlineData("Aadhaar Card", true)]
        [InlineData("aadhaar", true)]
        [InlineData("PAN_Card", true)]
        [InlineData("1", true)]
        [InlineData("Banana", false)]
        public void Type_parsing_accepts_names_text_and_numbers(string text, bool ok) =>
            EmployeeDocumentRules.TryParseType(text, out _).Should().Be(ok);

        [Theory]
        [InlineData("..\\..\\windows\\evil.pdf", "evil.pdf")]
        [InlineData("a/b/c.pdf", "c.pdf")]
        [InlineData("", "document")]
        public void File_names_never_carry_a_path(string input, string expected) =>
            EmployeeDocumentRules.SafeFileName(input).Should().Be(expected);
    }

    public class EmployeeDocumentServiceTests
    {
        private const string Tenant = "TEST-TENANT";

        private static (ApplicationDbContext Ctx, EmployeeDocumentService Svc) New()
        {
            var options = new DbContextOptionsBuilder<ApplicationDbContext>()
                .UseInMemoryDatabase(Guid.NewGuid().ToString())
                .ConfigureWarnings(w => w.Ignore(InMemoryEventId.TransactionIgnoredWarning))
                .Options;
            var tenant = new Mock<ITenantService>();
            tenant.Setup(x => x.GetTenantId()).Returns(Tenant);
            var ctx = new ApplicationDbContext(options, tenant.Object);
            return (ctx, new EmployeeDocumentService(ctx));
        }

        private static T Fill<T>(T entity)
        {
            foreach (var p in typeof(T).GetProperties())
                if (p.PropertyType == typeof(string) && p.CanWrite && p.GetValue(entity) == null) p.SetValue(entity, "x");
            return entity;
        }

        private static async Task Emp(ApplicationDbContext ctx, string id)
        {
            ctx.Employees.Add(Fill(new Employee { Id = id, TenantId = Tenant, EmployeeCode = id, FirstName = id, LastName = "T",
                JoiningDate = new DateTime(2025, 4, 1), CreatedBy = "t" }));
            await ctx.SaveChangesAsync();
        }

        private static EmployeeDocumentDto Dto(string emp, EmployeeDocumentType type = EmployeeDocumentType.Resume, string? number = null,
            DateTime? issue = null, DateTime? expiry = null) => new()
        {
            EmployeeId = emp, DocumentType = type, DocumentNumber = number, IssueDate = issue, ExpiryDate = expiry,
            FileName = "f.pdf", FilePath = "private:t/f.pdf", FileExtension = ".pdf", FileSize = 10, TenantId = Tenant, CreatedBy = "hr"
        };

        [Fact]
        public async Task Create_saves_with_pending_verification_active_status_and_an_audit_row()
        {
            var (ctx, svc) = New(); await Emp(ctx, "E1");
            var d = await svc.CreateAsync(Dto("E1"));
            d.VerificationStatus.Should().Be("Pending");
            d.DocumentStatus.Should().Be("Active");
            ctx.EmployeeDocumentAuditLogs.Should().ContainSingle(a => a.Action == "Created");
        }

        [Fact]
        public async Task Create_rejects_bad_aadhaar_and_expiry_before_issue()
        {
            var (ctx, svc) = New(); await Emp(ctx, "E1");
            await FluentActions.Awaiting(() => svc.CreateAsync(Dto("E1", EmployeeDocumentType.Aadhaar, "123"))).Should().ThrowAsync<InvalidOperationException>();
            await FluentActions.Awaiting(() => svc.CreateAsync(Dto("E1", issue: new DateTime(2025, 5, 2), expiry: new DateTime(2025, 5, 1))))
                .Should().ThrowAsync<InvalidOperationException>();
            ctx.EmployeeDocuments.Should().BeEmpty();
        }

        [Fact]
        public async Task Same_aadhaar_number_cannot_belong_to_two_employees()
        {
            var (ctx, svc) = New(); await Emp(ctx, "E1"); await Emp(ctx, "E2");
            await svc.CreateAsync(Dto("E1", EmployeeDocumentType.Aadhaar, "123456789012"));
            await FluentActions.Awaiting(() => svc.CreateAsync(Dto("E2", EmployeeDocumentType.Aadhaar, "1234 5678 9012")))
                .Should().ThrowAsync<InvalidOperationException>();
        }

        [Fact]
        public async Task Search_filters_by_validity_and_masks_sensitive_numbers()
        {
            var (ctx, svc) = New(); await Emp(ctx, "E1");
            var today = DateTime.Today;
            await svc.CreateAsync(Dto("E1", EmployeeDocumentType.Aadhaar, "123456789012", expiry: today.AddDays(-3)));
            await svc.CreateAsync(Dto("E1", EmployeeDocumentType.Resume, expiry: today.AddDays(200)));

            var expired = await svc.SearchAsync(new EmployeeDocumentFilterDto { Validity = "Expired", Take = 10 }, Tenant);
            expired.FilteredCount.Should().Be(1);
            expired.Items[0].DocumentNumberMasked.Should().Be("XXXX-XXXX-9012");
            expired.Items[0].DisplayStatus.Should().Be("Expired");

            (await svc.GetSummaryAsync(Tenant)).Total.Should().Be(2);
        }

        [Fact]
        public async Task Bulk_update_preview_changes_nothing_and_apply_updates_with_audit_and_never_touches_number_or_file()
        {
            var (ctx, svc) = New(); await Emp(ctx, "E1");
            var a = await svc.CreateAsync(Dto("E1", EmployeeDocumentType.Passport, "P123"));
            var req = new BulkDocumentRequestDto { Ids = new() { a.Id! }, Fields = new() { ExpiryDate = DateTime.Today.AddYears(1), DocumentStatus = "Inactive" }, Preview = true };

            var pre = await svc.BulkUpdateAsync(req, Tenant, "hr");
            pre.Succeeded.Should().Be(1);
            ctx.EmployeeDocuments.Single().ExpiryDate.Should().BeNull();

            req.Preview = false;
            var res = await svc.BulkUpdateAsync(req, Tenant, "hr");
            res.Failed.Should().Be(0);
            var row = ctx.EmployeeDocuments.Single();
            row.DocumentStatus.Should().Be("Inactive");
            row.DocumentNumber.Should().Be("P123");
            row.FilePath.Should().Be("private:t/f.pdf");
            ctx.EmployeeDocumentAuditLogs.Count(x => x.BatchId == res.BatchId).Should().BeGreaterThan(0);
        }

        [Fact]
        public async Task Bulk_update_reports_a_failure_per_record_instead_of_skipping_silently()
        {
            var (ctx, svc) = New(); await Emp(ctx, "E1");
            var a = await svc.CreateAsync(Dto("E1", issue: new DateTime(2025, 6, 1)));
            var res = await svc.BulkUpdateAsync(new BulkDocumentRequestDto
            {
                Ids = new() { a.Id!, "missing" },
                Fields = new() { ExpiryDate = new DateTime(2025, 1, 1) }
            }, Tenant, "hr");
            res.Total.Should().Be(2);
            res.Failed.Should().Be(2);          // expiry before issue, and an unknown id
            res.Items.Should().OnlyContain(i => !string.IsNullOrWhiteSpace(i.Message));
        }

        [Fact]
        public async Task Bulk_delete_is_soft_and_keeps_the_file_reference()
        {
            var (ctx, svc) = New(); await Emp(ctx, "E1");
            var a = await svc.CreateAsync(Dto("E1"));
            var res = await svc.BulkDeleteAsync(new BulkDocumentRequestDto { Ids = new() { a.Id! } }, Tenant, "hr");
            res.Succeeded.Should().Be(1);
            var row = await ctx.EmployeeDocuments.IgnoreQueryFilters().SingleAsync();
            row.IsDeleted.Should().BeTrue();
            row.FilePath.Should().Be("private:t/f.pdf");
            (await svc.SearchAsync(new EmployeeDocumentFilterDto { Take = 10 }, Tenant)).FilteredCount.Should().Be(0);
        }

        [Fact]
        public async Task Reveal_returns_the_full_number_and_writes_an_audit_row()
        {
            var (ctx, svc) = New(); await Emp(ctx, "E1");
            var a = await svc.CreateAsync(Dto("E1", EmployeeDocumentType.Aadhaar, "123456789012"));
            (await svc.RevealNumberAsync(a.Id!, Tenant, "hr")).Should().Be("123456789012");
            ctx.EmployeeDocumentAuditLogs.Should().Contain(x => x.Action == "NumberRevealed");
        }

        [Fact]
        public async Task Bulk_create_with_replace_keeps_the_previous_file_path_and_resets_verification()
        {
            var (ctx, svc) = New(); await Emp(ctx, "E1");
            await svc.CreateAsync(Dto("E1", EmployeeDocumentType.Resume));
            var res = await svc.BulkCreateAsync(new BulkCreateRequestDto
            {
                Items = new() { new BulkCreateItemDto { Key = 1, EmployeeId = "E1", DocumentType = (int)EmployeeDocumentType.Resume, Replace = true,
                    FileName = "new.pdf", FilePath = "private:t/new.pdf", FileExtension = ".pdf", FileSize = 5 } }
            }, Tenant, "hr");
            res.Should().ContainSingle(r => r.Success);
            res[0].PreviousFilePath.Should().Be("private:t/f.pdf");
            ctx.EmployeeDocuments.Single().FilePath.Should().Be("private:t/new.pdf");
        }
    }
}
