using Application.DTOs.Statutory;
using Application.Services.Statutory;
using Domain.Entities;
using FluentAssertions;
using Infrastructure;
using Infrastructure.Interfaces;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Configuration;
using Moq;
using Xunit;

namespace APP.Tests.CtcSalaryTests
{
    /// <summary>Statutory identification: format rules, encryption at rest, uniqueness, PF history and the payroll reference.
    /// Authored without a compiler - run `dotnet test` first. (EF InMemory has no transactions or unique indexes, so those are covered by SQL.)</summary>
    public class StatutoryRulesTests
    {
        [Theory]
        [InlineData("123456789012", true)]
        [InlineData("1234 5678 9012", true)]
        [InlineData("12345678901", false)]
        [InlineData("1234567890123", false)]
        [InlineData("12345678901A", false)]
        public void Uan_must_be_exactly_12_digits(string value, bool valid) =>
            (StatutoryRules.ValidateUan(StatutoryRules.NormalizeDigits(value)) == null).Should().Be(valid);

        [Theory]
        [InlineData("12345678901234567", true)]
        [InlineData("1234567890", false)]          // legacy 10-digit numbers are not accepted
        [InlineData("1234567890123456A", false)]
        public void Esic_ip_must_be_17_digits(string value, bool valid) =>
            (StatutoryRules.ValidateEsic(StatutoryRules.NormalizeDigits(value)) == null).Should().Be(valid);

        [Fact]
        public void Pf_member_id_is_normalised_and_checked()
        {
            StatutoryRules.NormalizePfMemberId("mh/ban/0012345/000/0001234").Should().Be("MHBAN00123450000001234");
            StatutoryRules.ValidatePfMemberId("MHBAN00123450000001234").Should().BeNull();
            StatutoryRules.ValidatePfMemberId("AB1").Should().NotBeNull();
        }

        [Fact]
        public void Mask_shows_last_four_only() =>
            StatutoryRules.Mask("123456789012").Should().Be("XXXXXXXX9012");

        [Fact]
        public void Applicability_is_never_inferred_and_respects_the_effective_window()
        {
            var d = new DateTime(2026, 6, 15);
            StatutoryRules.IsEffective(null, null, null, d).Should().BeFalse();          // undetermined
            StatutoryRules.IsEffective(false, null, null, d).Should().BeFalse();
            StatutoryRules.IsEffective(true, new DateTime(2026, 7, 1), null, d).Should().BeFalse();   // not started
            StatutoryRules.IsEffective(true, new DateTime(2026, 1, 1), new DateTime(2026, 5, 31), d).Should().BeFalse(); // ended
            StatutoryRules.IsEffective(true, new DateTime(2026, 1, 1), null, d).Should().BeTrue();
        }

        [Fact]
        public void Applicable_without_effective_date_and_verified_without_number_are_rejected()
        {
            var errors = StatutoryRules.ValidateInput(new EmployeeStatutoryInputDto
            {
                IsPFApplicable = true,
                UANVerificationStatus = "Verified"
            }, canVerify: true);
            errors.Should().Contain(e => e.Contains("PF effective date"));
            errors.Should().Contain(e => e.Contains("Verified without a UAN"));
        }

        [Fact]
        public void A_number_with_undetermined_applicability_is_valid_pending_data() =>
            StatutoryRules.ValidateInput(new EmployeeStatutoryInputDto { UANNumber = "123456789012" }, canVerify: false).Should().BeEmpty();
    }

    public class EmployeeStatutoryServiceTests
    {
        private const string Tenant = "TEST-TENANT";

        private static (ApplicationDbContext Ctx, EmployeeStatutoryService Svc) New()
        {
            var options = new DbContextOptionsBuilder<ApplicationDbContext>()
                .UseInMemoryDatabase(Guid.NewGuid().ToString())
                .ConfigureWarnings(w => w.Ignore(InMemoryEventId.TransactionIgnoredWarning))
                .Options;
            var tenant = new Mock<ITenantService>();
            tenant.Setup(x => x.GetTenantId()).Returns(Tenant);
            var ctx = new ApplicationDbContext(options, tenant.Object);

            var cfg = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["StatutoryData:HashKey"] = "unit-test-key" }).Build();
            var protector = new StatutoryDataProtector(DataProtectionProvider.Create("StatutoryTests"), cfg);
            return (ctx, new EmployeeStatutoryService(ctx, protector));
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

        private static EmployeeStatutoryInputDto Input(string? uan = null, string? pf = null, string? esic = null) =>
            new() { Submitted = true, UANNumber = uan, PFMemberId = pf, ESICIPNumber = esic };

        [Fact]
        public async Task Identifiers_are_encrypted_at_rest_masked_in_reads_and_applicability_is_not_inferred()
        {
            var (ctx, svc) = New(); await Emp(ctx, "E1");
            await svc.SaveAsync("E1", Tenant, "hr", Input("123456789012", "MHBAN00123450000001234", "12345678901234567"), canVerify: false);

            var row = ctx.EmployeeStatutoryDetails.Single();
            row.UANEncrypted.Should().NotBeNullOrEmpty().And.NotContain("123456789012");
            row.PFMemberIdEncrypted.Should().NotContain("MHBAN");
            row.UANMasked.Should().Be("XXXXXXXX9012");
            row.IsPFApplicable.Should().BeNull();           // a number does NOT make PF applicable
            row.IsESICApplicable.Should().BeNull();

            var masked = await svc.GetAsync("E1", reveal: false);
            masked.UANNumber.Should().BeNull();
            masked.UANMasked.Should().Be("XXXXXXXX9012");
            (await svc.GetAsync("E1", reveal: true)).UANNumber.Should().Be("123456789012");
        }

        [Fact]
        public async Task Same_uan_for_another_employee_is_rejected_but_the_same_employee_may_resave()
        {
            var (ctx, svc) = New(); await Emp(ctx, "E1"); await Emp(ctx, "E2");
            await svc.SaveAsync("E1", Tenant, "hr", Input("123456789012"), false);

            var act = () => svc.SaveAsync("E2", Tenant, "hr", Input("123456789012"), false);
            (await act.Should().ThrowAsync<InvalidOperationException>()).WithMessage("*already assigned*");

            await svc.SaveAsync("E1", Tenant, "hr", Input("123456789012"), false);   // unchanged re-save is fine
        }

        [Fact]
        public async Task Changing_a_number_resets_verification_and_only_a_verifier_can_verify()
        {
            var (ctx, svc) = New(); await Emp(ctx, "E1");
            var input = Input("123456789012"); input.UANVerificationStatus = "Verified";

            await svc.SaveAsync("E1", Tenant, "hr", input, canVerify: false);
            (await svc.GetAsync("E1", false)).UANVerificationStatus.Should().Be("Pending");   // non-verifier cannot set Verified

            await svc.SaveAsync("E1", Tenant, "verifier", input, canVerify: true);
            (await svc.GetAsync("E1", false)).UANVerificationStatus.Should().Be("Verified");

            var changed = Input("210987654321"); changed.UANVerificationStatus = "Verified";
            await svc.SaveAsync("E1", Tenant, "hr", changed, canVerify: false);
            (await svc.GetAsync("E1", false)).UANVerificationStatus.Should().Be("Pending");   // new number = unverified again
        }

        [Fact]
        public async Task Pf_member_id_change_keeps_history_and_a_correction_does_not_add_a_row()
        {
            var (ctx, svc) = New(); await Emp(ctx, "E1");
            var first = Input(pf: "MHBAN00123450000001234"); first.PFMemberIdEffectiveFrom = new DateTime(2025, 4, 1);
            await svc.SaveAsync("E1", Tenant, "hr", first, false);

            var move = Input(pf: "MHPUN00987650000004321"); move.PFMemberIdEffectiveFrom = new DateTime(2026, 4, 1);
            move.PFChangeReason = "EstablishmentTransfer"; move.PFEstablishmentName = "Pune";
            await svc.SaveAsync("E1", Tenant, "hr", move, false);

            var history = await svc.GetPFHistoryAsync("E1", reveal: true);
            history.Should().HaveCount(2);
            history.Single(h => h.IsCurrent).PFMemberId.Should().Be("MHPUN00987650000004321");
            history.Single(h => !h.IsCurrent).EffectiveTo.Should().Be(new DateTime(2026, 3, 31));

            var fix = Input(pf: "MHPUN00987650000004322"); fix.PFChangeReason = "Correction";
            await svc.SaveAsync("E1", Tenant, "hr", fix, false);
            (await svc.GetPFHistoryAsync("E1", true)).Should().HaveCount(2);
            (await svc.GetAsync("E1", true)).PFMemberId.Should().Be("MHPUN00987650000004322");
        }

        [Fact]
        public async Task Payroll_reference_uses_explicit_applicability_and_the_pf_member_id_as_at_the_period()
        {
            var (ctx, svc) = New(); await Emp(ctx, "E1"); await Emp(ctx, "E2");

            var a = Input("123456789012", "MHBAN00123450000001234");
            a.PFMemberIdEffectiveFrom = new DateTime(2025, 4, 1);
            a.IsPFApplicable = true; a.PFEffectiveFrom = new DateTime(2025, 4, 1);
            await svc.SaveAsync("E1", Tenant, "hr", a, false);
            var b = Input("123456789012", "MHPUN00987650000004321"); b.PFMemberIdEffectiveFrom = new DateTime(2026, 4, 1);
            b.PFChangeReason = "EstablishmentTransfer"; b.IsPFApplicable = true; b.PFEffectiveFrom = new DateTime(2025, 4, 1);
            await svc.SaveAsync("E1", Tenant, "hr", b, false);

            // E2: number present but applicability never decided
            await svc.SaveAsync("E2", Tenant, "hr", Input("210987654321"), false);

            var may2025 = (await svc.GetPayrollReferencesAsync(new[] { "E1", "E2" }, new DateTime(2025, 5, 31), true));
            may2025["E1"].PFApplicable.Should().BeTrue();
            may2025["E1"].PFMemberId.Should().Be("MHBAN00123450000001234");       // the ID that applied then
            may2025["E2"].PFApplicable.Should().BeFalse();                        // not inferred from the UAN
            may2025["E2"].Warnings.Should().Contain(w => w.Contains("PF applicability not determined"));

            (await svc.GetPayrollReferencesAsync(new[] { "E1" }, new DateTime(2026, 6, 30), true))["E1"]
                .PFMemberId.Should().Be("MHPUN00987650000004321");

            var none = await svc.GetPayrollReferencesAsync(new[] { "NOBODY" }, DateTime.Today);
            none["NOBODY"].HasRecord.Should().BeFalse();
            none["NOBODY"].PFApplicable.Should().BeFalse();
        }

        [Fact]
        public async Task Pending_employee_can_be_saved_with_no_numbers_and_is_reported_pending()
        {
            var (ctx, svc) = New(); await Emp(ctx, "E1");
            var dto = await svc.SaveAsync("E1", Tenant, "hr", new EmployeeStatutoryInputDto { Submitted = true, IsPFApplicable = true, PFEffectiveFrom = new DateTime(2026, 1, 1) }, false);

            dto.PendingItems.Should().Contain(new[] { "UAN", "PF Member ID", "ESIC applicability" });
            var register = await svc.SearchAsync(Tenant, new EmployeeStatutoryFilterDto { Pending = "UAN" });
            register.Should().ContainSingle(r => r.EmployeeId == "E1");
            register.Single().UANMasked.Should().BeNull();
        }

        [Fact]
        public async Task Legacy_backfill_copies_valid_numbers_without_assuming_applicability()
        {
            var (ctx, svc) = New(); await Emp(ctx, "E1");
            ctx.EmployeePFDetails.Add(Fill(new EmployeePFDetail { Id = "PF1", TenantId = Tenant, EmployeeId = "E1", UANNumber = "123456789012", PFNumber = "MHBAN00123450000001234", CreatedBy = "t" }));
            ctx.EmployeeESICDetails.Add(Fill(new EmployeeESICDetail { Id = "ES1", TenantId = Tenant, EmployeeId = "E1", ESICNumber = "12345678901234567", CreatedBy = "t" }));
            await ctx.SaveChangesAsync();

            var result = await svc.BackfillFromLegacyAsync(Tenant, "hr", commit: true);

            result.Created.Should().Be(1);
            var dto = await svc.GetAsync("E1", true);
            dto.UANNumber.Should().Be("123456789012");
            dto.ESICIPNumber.Should().Be("12345678901234567");
            dto.IsPFApplicable.Should().BeNull();
            dto.IsESICApplicable.Should().BeNull();
            (await svc.BackfillFromLegacyAsync(Tenant, "hr", true)).SkippedExisting.Should().Be(1);   // safe to re-run
        }
    }
}
