using Application.DTOs.EmployeeProfile;
using Application.Services.EmployeeServices;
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
    /// <summary>Employee Profile dashboard: pure rules + service against EF InMemory. Authored without a compiler - run `dotnet test` first.</summary>
    public class EmployeeProfileRulesTests
    {
        [Theory]
        [InlineData("2024-01-15", "2026-01-15", "2 Y 0 M")]
        [InlineData("2024-01-15", "2026-01-14", "1 Y 11 M")]
        [InlineData("2025-06-01", "2025-06-20", "0 Y 0 M")]
        [InlineData("2020-02-29", "2026-02-28", "5 Y 11 M")]
        public void Tenure_is_whole_years_and_months(string join, string today, string expected) =>
            EmployeeProfileService.TenureText(DateTime.Parse(join), null, DateTime.Parse(today)).Should().Be(expected);

        [Fact]
        public void Tenure_stops_at_the_relieving_date_and_future_joiners_have_not_started()
        {
            EmployeeProfileService.TenureText(new DateTime(2024, 1, 1), new DateTime(2025, 1, 1), new DateTime(2026, 1, 1)).Should().Be("1 Y 0 M");
            EmployeeProfileService.TenureText(new DateTime(2027, 1, 1), null, new DateTime(2026, 1, 1)).Should().Be("Not started");
        }

        [Theory]
        [InlineData(true, false, null, "Active")]
        [InlineData(false, false, null, "Inactive")]
        [InlineData(true, true, null, "On Hold")]
        public void Status_is_derived_from_flags(bool active, bool hold, string? rel, string expected) =>
            EmployeeProfileService.StatusOf(active, hold, rel == null ? null : DateTime.Parse(rel), new DateTime(2026, 6, 1)).Should().Be(expected);

        [Fact]
        public void A_past_relieving_date_wins_over_everything_and_a_future_one_does_not()
        {
            EmployeeProfileService.StatusOf(true, true, new DateTime(2026, 5, 1), new DateTime(2026, 6, 1)).Should().Be("Resigned");
            EmployeeProfileService.StatusOf(true, false, new DateTime(2026, 7, 1), new DateTime(2026, 6, 1)).Should().Be("Active");
        }

        [Fact]
        public void Mobile_and_email_masks_never_leak_the_full_value()
        {
            EmployeeProfileService.MaskMobile("9876543210").Should().Be("XXXXXX3210");
            EmployeeProfileService.MaskMobile(null).Should().Be("");
            var m = EmployeeProfileService.MaskEmail("sunil.kumar@example.com");
            m.Should().NotContain("sunil.kumar").And.Contain("@");
        }
    }

    public class EmployeeProfileServiceTests
    {
        private const string Tenant = "TEST-TENANT";

        private static (ApplicationDbContext Ctx, EmployeeProfileService Svc) New()
        {
            var options = new DbContextOptionsBuilder<ApplicationDbContext>()
                .UseInMemoryDatabase(Guid.NewGuid().ToString())
                .ConfigureWarnings(w => w.Ignore(InMemoryEventId.TransactionIgnoredWarning))
                .Options;
            var tenant = new Mock<ITenantService>();
            tenant.Setup(x => x.GetTenantId()).Returns(Tenant);
            var ctx = new ApplicationDbContext(options, tenant.Object);
            return (ctx, new EmployeeProfileService(ctx));
        }

        private static T Fill<T>(T entity)
        {
            foreach (var p in typeof(T).GetProperties())
                if (p.PropertyType == typeof(string) && p.CanWrite && p.GetValue(entity) == null) p.SetValue(entity, "x");
            return entity;
        }

        private static async Task Emp(ApplicationDbContext ctx, string id, DateTime? relieving = null)
        {
            ctx.Employees.Add(Fill(new Employee { Id = id, TenantId = Tenant, EmployeeCode = id, FirstName = id, LastName = "T",
                JoiningDate = new DateTime(2025, 4, 1), RelievingDate = relieving, IsActive = true, CreatedBy = "t" }));
            await ctx.SaveChangesAsync();
        }

        [Fact]
        public async Task Saving_personal_details_creates_one_row_and_audits_each_changed_field()
        {
            var (ctx, svc) = New(); await Emp(ctx, "E1");
            await svc.SavePersonalAsync("E1", new ProfilePersonalDto { FatherName = "Ram", BloodGroup = "b+" }, Tenant, "u1");
            await svc.SavePersonalAsync("E1", new ProfilePersonalDto { FatherName = "Ram", BloodGroup = "B+", Religion = "X" }, Tenant, "u1");
            ctx.EmployeeProfileExtras.Count().Should().Be(1);
            ctx.EmployeeProfileExtras.Single().BloodGroup.Should().Be("B+");
            ctx.EmployeeProfileAuditLogs.Count(a => a.Field == "Religion").Should().Be(1);
        }

        [Fact]
        public async Task Invalid_blood_group_mobile_and_email_are_rejected()
        {
            var (ctx, svc) = New(); await Emp(ctx, "E1");
            await FluentActions.Awaiting(() => svc.SavePersonalAsync("E1", new ProfilePersonalDto { BloodGroup = "Z+" }, Tenant, "u")).Should().ThrowAsync<InvalidOperationException>();
            await FluentActions.Awaiting(() => svc.SaveContactAsync("E1", new ProfileContactDto { AlternateMobile = "12" }, Tenant, "u")).Should().ThrowAsync<InvalidOperationException>();
            await FluentActions.Awaiting(() => svc.SaveContactAsync("E1", new ProfileContactDto { PersonalEmail = "nope" }, Tenant, "u")).Should().ThrowAsync<InvalidOperationException>();
        }

        [Fact]
        public async Task Contact_audit_never_stores_the_full_mobile()
        {
            var (ctx, svc) = New(); await Emp(ctx, "E1");
            await svc.SaveContactAsync("E1", new ProfileContactDto { AlternateMobile = "9876543210" }, Tenant, "u");
            ctx.EmployeeProfileAuditLogs.Where(a => a.Field == "Alternate Mobile").Select(a => a.NewValue).Single().Should().Be("XXXXXX3210");
        }

        [Fact]
        public async Task Status_change_needs_a_reason_for_inactive_and_on_hold_and_rejects_no_ops()
        {
            var (ctx, svc) = New(); await Emp(ctx, "E1");
            await FluentActions.Awaiting(() => svc.ChangeStatusAsync("E1", new ChangeStatusRequest { Status = "Inactive" }, Tenant, "u")).Should().ThrowAsync<InvalidOperationException>();
            await FluentActions.Awaiting(() => svc.ChangeStatusAsync("E1", new ChangeStatusRequest { Status = "Active" }, Tenant, "u")).Should().ThrowAsync<InvalidOperationException>();
            await FluentActions.Awaiting(() => svc.ChangeStatusAsync("E1", new ChangeStatusRequest { Status = "Resigned", Reason = "x" }, Tenant, "u")).Should().ThrowAsync<InvalidOperationException>();
        }

        [Fact]
        public async Task Status_round_trip_updates_flags_and_writes_history()
        {
            var (ctx, svc) = New(); await Emp(ctx, "E1");
            await svc.ChangeStatusAsync("E1", new ChangeStatusRequest { Status = "On Hold", Reason = "Investigation" }, Tenant, "u");
            (await svc.GetSummaryAsync("E1", Tenant))!.Status.Should().Be("On Hold");
            await svc.ChangeStatusAsync("E1", new ChangeStatusRequest { Status = "Inactive", Reason = "Long leave" }, Tenant, "u");
            (await svc.GetSummaryAsync("E1", Tenant))!.Status.Should().Be("Inactive");
            await svc.ChangeStatusAsync("E1", new ChangeStatusRequest { Status = "Active" }, Tenant, "u");
            (await svc.GetSummaryAsync("E1", Tenant))!.Status.Should().Be("Active");
            ctx.EmployeeProfileAuditLogs.Count(a => a.Action == "StatusChanged").Should().Be(3);
        }

        [Fact]
        public async Task A_resigned_employee_cannot_have_status_changed()
        {
            var (ctx, svc) = New(); await Emp(ctx, "E1", DateTime.Today.AddDays(-5));
            await FluentActions.Awaiting(() => svc.ChangeStatusAsync("E1", new ChangeStatusRequest { Status = "Inactive", Reason = "x" }, Tenant, "u")).Should().ThrowAsync<InvalidOperationException>();
        }

        [Fact]
        public async Task Extras_are_masked_for_viewers_and_clear_for_editors()
        {
            var (ctx, svc) = New(); await Emp(ctx, "E1");
            await svc.SaveContactAsync("E1", new ProfileContactDto { AlternateMobile = "9876543210", PersonalEmail = "a.b@example.com" }, Tenant, "u");
            var masked = await svc.GetExtrasAsync("E1", Tenant, mask: true);
            masked!.Contact.Masked.Should().BeTrue();
            masked.Contact.AlternateMobile.Should().Be("XXXXXX3210");
            (await svc.GetExtrasAsync("E1", Tenant, mask: false))!.Contact.AlternateMobile.Should().Be("9876543210");
        }

        [Fact]
        public async Task Other_tenants_employees_are_invisible()
        {
            var (ctx, svc) = New(); await Emp(ctx, "E1");
            (await svc.GetSummaryAsync("E1", "OTHER")).Should().BeNull();
        }

        [Fact]
        public async Task Kyc_lists_aadhaar_and_pan_with_no_document_by_default_and_reveal_of_missing_returns_null()
        {
            var (ctx, svc) = New(); await Emp(ctx, "E1");
            var e = ctx.Employees.IgnoreQueryFilters().Single(x => x.Id == "E1"); e.AadharNumber = null; e.PANNumber = null; await ctx.SaveChangesAsync();
            var k = await svc.GetKycAsync("E1", Tenant);
            k.Select(x => x.Key).Should().Contain(new[] { "aadhaar", "pan" });
            k.Should().OnlyContain(x => !x.Present);
            (await svc.RevealKycAsync("E1", "aadhaar", Tenant, "u")).Should().BeNull();
        }

        [Fact]
        public async Task History_is_newest_first_and_includes_profile_changes()
        {
            var (ctx, svc) = New(); await Emp(ctx, "E1");
            await svc.SavePersonalAsync("E1", new ProfilePersonalDto { Religion = "X" }, Tenant, "u");
            var h = await svc.GetHistoryAsync("E1", Tenant, 50);
            h.Should().NotBeEmpty();
            h.Select(x => x.Date).Should().BeInDescendingOrder();
            h.Should().Contain(x => x.Action.Contains("Religion"));
        }
    }
}
