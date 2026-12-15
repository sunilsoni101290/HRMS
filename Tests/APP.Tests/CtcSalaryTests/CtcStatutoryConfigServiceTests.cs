using Application.DTOs.Payroll;
using Application.Services.PayrollService;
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
    /// <summary>Statutory configuration lifecycle + resolution + engine hand-off. EF InMemory; authored without a compiler.</summary>
    public class CtcStatutoryConfigServiceTests
    {
        private const string Tenant = "T1";
        private static CtcStatutoryConfigService NewSvc()
        {
            var o = new DbContextOptionsBuilder<ApplicationDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString())
                .ConfigureWarnings(w => w.Ignore(InMemoryEventId.TransactionIgnoredWarning)).Options;
            var t = new Mock<ITenantService>(); t.Setup(x => x.GetTenantId()).Returns(Tenant);
            return new CtcStatutoryConfigService(new ApplicationDbContext(o, t.Object));
        }

        // Workbook values, percent units
        private static CtcStatutoryConfigDto Dto(DateTime from, string? state = "Haryana", Action<CtcStatutoryConfigDto>? tweak = null)
        {
            var d = new CtcStatutoryConfigDto
            {
                TenantId = Tenant, CreatedBy = "u", Name = "Haryana", StateName = state, EffectiveFrom = from,
                MinWageUnskilled = 15220.71m, MinWageSemiSkilled = 16780.74m, MinWageSkilled = 18500.81m, MinWageHighlySkilled = 19425.85m,
                BasicPctOfCtc = 50, HraPctOfBasic = 40, ConveyancePctOfBasic = 10, FixedDivisor = 31,
                PfWageCeiling = 25000, EmployeePfRate = 12, EmployerPfRate = 12, EpsRate = 8.33m, EdliRate = 0.5m, PfAdminRate = 0.5m, IncludeEdliAdminInCtc = true,
                EsiWageCeiling = 21000, EsiWageCeilingDisabled = 25000, EmployeeEsiRate = 0.75m, EmployerEsiRate = 3.25m,
                LwfApplicable = true, LwfEmployeeRate = 0.2m, LwfEmployeeCap = 35, LwfEmployerMultiple = 2,
                IncludeGratuityInCtc = true, IncludeBonusInCtc = true, BonusEligibilityLimit = 21000, BonusCalcFloor = 7000, BonusRate = 8.33m
            };
            tweak?.Invoke(d); return d;
        }

        [Fact] public async Task Save_creates_draft_and_draft_is_editable()
        {
            var s = NewSvc(); var id = await s.SaveAsync(Dto(new DateTime(2026, 4, 1)));
            (await s.GetAsync(id))!.StatusText.Should().Be("Draft");
            var d = (await s.GetAsync(id))!; d.PfWageCeiling = 30000; d.ModifiedBy = "u";
            await s.SaveAsync(d); (await s.GetAsync(id))!.PfWageCeiling.Should().Be(30000);
        }
        [Fact] public async Task Approved_config_is_immutable()
        {
            var s = NewSvc(); var id = await s.SaveAsync(Dto(new DateTime(2026, 4, 1))); await s.ApproveAsync(id, "a", null);
            var d = (await s.GetAsync(id))!; d.PfWageCeiling = 1;
            await FluentActions.Awaiting(() => s.SaveAsync(d)).Should().ThrowAsync<InvalidOperationException>();
        }
        [Fact] public async Task Approving_new_version_closes_previous_without_changing_its_values()
        {
            var s = NewSvc();
            var a = await s.SaveAsync(Dto(new DateTime(2026, 4, 1))); await s.ApproveAsync(a, "u", null);
            var b = await s.SaveAsync(Dto(new DateTime(2026, 9, 17), "Haryana", x => x.PfWageCeiling = 30000)); await s.ApproveAsync(b, "u", null);
            var old = (await s.GetAsync(a))!; old.EffectiveTo.Should().Be(new DateTime(2026, 9, 16)); old.PfWageCeiling.Should().Be(25000);
        }
        [Fact] public async Task Overlapping_or_earlier_approval_is_rejected()
        {
            var s = NewSvc();
            var a = await s.SaveAsync(Dto(new DateTime(2026, 9, 1))); await s.ApproveAsync(a, "u", null);
            var b = await s.SaveAsync(Dto(new DateTime(2026, 4, 1)));
            await FluentActions.Awaiting(() => s.ApproveAsync(b, "u", null)).Should().ThrowAsync<InvalidOperationException>();
        }
        [Fact] public async Task Resolve_uses_effective_date_and_ignores_drafts()
        {
            var s = NewSvc();
            var a = await s.SaveAsync(Dto(new DateTime(2026, 4, 1))); await s.ApproveAsync(a, "u", null);
            var b = await s.SaveAsync(Dto(new DateTime(2026, 9, 17), "Haryana", x => x.PfWageCeiling = 30000)); await s.ApproveAsync(b, "u", null);
            await s.SaveAsync(Dto(new DateTime(2027, 1, 1), "Haryana", x => x.PfWageCeiling = 99999)); // draft
            (await s.ResolveAsync(Tenant, "Haryana", new DateTime(2026, 8, 1)))!.PfWageCeiling.Should().Be(25000);
            (await s.ResolveAsync(Tenant, "Haryana", new DateTime(2026, 10, 1)))!.PfWageCeiling.Should().Be(30000);
            (await s.ResolveAsync(Tenant, "Haryana", new DateTime(2027, 2, 1)))!.PfWageCeiling.Should().Be(30000);
            (await s.ResolveAsync(Tenant, "Haryana", new DateTime(2026, 3, 1))).Should().BeNull();
        }
        [Fact] public async Task State_specific_beats_default_and_default_is_fallback()
        {
            var s = NewSvc();
            var d = await s.SaveAsync(Dto(new DateTime(2026, 4, 1), null, x => x.ProfessionalTaxMonthly = 0)); await s.ApproveAsync(d, "u", null);
            var m = await s.SaveAsync(Dto(new DateTime(2026, 4, 1), "Maharashtra", x => x.ProfessionalTaxMonthly = 200)); await s.ApproveAsync(m, "u", null);
            (await s.ResolveAsync(Tenant, "Maharashtra", new DateTime(2026, 6, 1)))!.ProfessionalTaxMonthly.Should().Be(200);
            (await s.ResolveAsync(Tenant, "Goa", new DateTime(2026, 6, 1)))!.ProfessionalTaxMonthly.Should().Be(0);
        }
        [Fact] public async Task Percent_units_are_converted_for_the_engine()
        {
            var s = NewSvc(); var id = await s.SaveAsync(Dto(new DateTime(2026, 4, 1))); await s.ApproveAsync(id, "u", null);
            var st = (await s.ResolveAsync(Tenant, "Haryana", new DateTime(2026, 6, 1)))!;
            st.EmployeePfRate.Should().Be(0.12m); st.EmployerEsiRate.Should().Be(0.0325m); st.BasicPctOfCtc.Should().Be(0.5m); st.EpsRate.Should().Be(0.0833m);
        }
        [Fact] public async Task Calculate_from_stored_config_matches_workbook_for_70000()
        {
            var s = NewSvc(); var id = await s.SaveAsync(Dto(new DateTime(2026, 4, 1))); await s.ApproveAsync(id, "u", null);
            var r = await s.CalculateAsync(Tenant, "Haryana", new DateTime(2026, 11, 1), new CtcStatutoryInput { MonthlyCtc = 70000 });
            r.Errors.Should().BeEmpty(); r.Gross.Should().Be(64424.04m); r.EmployerCost.Should().Be(5575.96m); r.Get("SPECIAL").Should().Be(9924.04m);
        }
        [Fact] public async Task Calculate_without_approved_config_returns_error_not_defaults()
        {
            var r = await NewSvc().CalculateAsync(Tenant, "Haryana", DateTime.Today, new CtcStatutoryInput { MonthlyCtc = 70000 });
            r.Valid.Should().BeFalse();
        }
        [Fact] public void Validation_blocks_basic_below_50_percent_and_bad_ceilings()
        {
            var s = NewSvc();
            s.Validate(Dto(DateTime.Today, "X", d => d.BasicPctOfCtc = 40)).Should().Contain(e => e.Contains("50%"));
            s.Validate(Dto(DateTime.Today, "X", d => d.EsiWageCeilingDisabled = 10000)).Should().Contain(e => e.Contains("ESI"));
            s.Validate(Dto(DateTime.Today, "X", d => d.EpsRate = 20)).Should().Contain(e => e.Contains("EPS"));
        }
        [Fact] public async Task Duplicate_creates_draft_copy_and_deactivate_blocks_resolution()
        {
            var s = NewSvc(); var id = await s.SaveAsync(Dto(new DateTime(2026, 4, 1))); await s.ApproveAsync(id, "u", null);
            var copy = await s.DuplicateAsync(id, "u"); (await s.GetAsync(copy))!.StatusText.Should().Be("Draft");
            await s.DeactivateAsync(id, "u", "x");
            (await s.ResolveAsync(Tenant, "Haryana", new DateTime(2026, 6, 1))).Should().BeNull();
        }
    }
}
