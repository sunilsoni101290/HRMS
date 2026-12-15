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
using static Domain.Enums.EnumExtensions;

namespace APP.Tests.CtcSalaryTests
{
    /// <summary>SafeFormula + component master rules. Authored without a compiler: run `dotnet test` first.</summary>
    public class ComponentMasterTests
    {
        private const string Tenant = "T1";
        static readonly string[] Names = { "BASIC", "GROSS", "CTC", "WAGES", "HRA" };
        static Dictionary<string, decimal> V() => new() { ["BASIC"] = 35000m, ["GROSS"] = 64424m, ["CTC"] = 70000m, ["WAGES"] = 46924m };

        [Theory]
        [InlineData("BASIC * 0.4", 14000)]
        [InlineData("MIN(BASIC * 0.4, GROSS - BASIC)", 14000)]
        [InlineData("MAX(1, 2, 3)", 3)]
        [InlineData("ROUND(10 / 3, 2)", 3.33)]
        [InlineData("-(2 + 3) * 2", -10)]
        [InlineData("ABS(0 - 7)", 7)]
        [InlineData("basic / 2", 17500)]
        public void Evaluates(string f, double expected) => SafeFormula.Evaluate(f, V()).Should().Be((decimal)expected);

        [Theory]
        [InlineData("BASIC +")]
        [InlineData("BASIC * (2")]
        [InlineData("foo(1)")]
        [InlineData("System.Exit(0)")]
        [InlineData("1; DROP TABLE x")]
        [InlineData("BASIC $ 2")]
        public void Rejects_bad_or_dangerous_text(string f) => SafeFormula.Validate(f, Names).Should().NotBeEmpty();

        [Fact] public void Unknown_name_is_an_error() => SafeFormula.Validate("BASIC + BONUSX", Names).Should().Contain(e => e.Contains("BONUSX"));
        [Fact] public void Valid_formula_passes() => SafeFormula.Validate("MIN(BASIC * 0.4, GROSS - BASIC)", Names).Should().BeEmpty();
        [Fact] public void Division_by_zero_throws_at_evaluation() { Action a = () => SafeFormula.Evaluate("BASIC / 0", V()); a.Should().Throw<DivideByZeroException>(); }
        [Fact] public void Very_long_formula_is_rejected() => SafeFormula.Validate(new string('1', 400), Names).Should().NotBeEmpty();
        [Fact] public void Deep_nesting_is_rejected() => SafeFormula.Validate(new string('(', 60) + "1" + new string(')', 60), Names).Should().NotBeEmpty();

        private static ComponentMasterService NewSvc()
        {
            var o = new DbContextOptionsBuilder<ApplicationDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString())
                .ConfigureWarnings(w => w.Ignore(InMemoryEventId.TransactionIgnoredWarning)).Options;
            var t = new Mock<ITenantService>(); t.Setup(x => x.GetTenantId()).Returns(Tenant);
            return new ComponentMasterService(new ApplicationDbContext(o, t.Object));
        }
        static ComponentMasterDto Dto(Action<ComponentMasterDto>? t = null)
        {
            var d = new ComponentMasterDto { TenantId = Tenant, CreatedBy = "u", Name = "Basic", Code = "BASIC", ComponentCategory = 1, CalculationMethod = 4, DefaultValue = 50, IsPfWage = true };
            t?.Invoke(d); return d;
        }

        [Fact] public async Task Saves_and_reads_back_all_fields()
        {
            var s = NewSvc(); var id = await s.SaveAsync(Dto(d => { d.MinAmount = 100; d.MaxAmount = 90000; d.RoundingMode = 1; d.SortOrder = 5; }));
            var r = (await s.GetAsync(id))!; r.Code.Should().Be("BASIC"); r.CategoryText.Should().Be("Earning"); r.MethodText.Should().Be("% of CTC"); r.IsPfWage.Should().BeTrue(); r.SortOrder.Should().Be(5);
        }
        [Fact] public async Task Duplicate_code_is_rejected()
        {
            var s = NewSvc(); await s.SaveAsync(Dto());
            await FluentActions.Awaiting(() => s.SaveAsync(Dto(d => d.Name = "Other"))).Should().ThrowAsync<InvalidOperationException>().WithMessage("*already exists*");
        }
        [Fact] public async Task Only_one_balancing_component()
        {
            var s = NewSvc(); await s.SaveAsync(Dto(d => { d.Code = "SPECIAL"; d.Name = "Special"; d.CalculationMethod = 6; d.DefaultValue = null; }));
            await FluentActions.Awaiting(() => s.SaveAsync(Dto(d => { d.Code = "OTHER"; d.Name = "Other"; d.CalculationMethod = 6; d.DefaultValue = null; })))
                .Should().ThrowAsync<InvalidOperationException>().WithMessage("*balancing*");
        }
        [Fact] public async Task Employer_contribution_cannot_be_in_gross_and_wage_flags_are_earning_only()
        {
            var s = NewSvc();
            (await s.ValidateAsync(Dto(d => { d.ComponentCategory = 3; d.IncludeInGross = true; d.IsPfWage = false; }))).Should().Contain(e => e.Contains("Gross"));
            (await s.ValidateAsync(Dto(d => { d.ComponentCategory = 3; d.IncludeInGross = false; d.IsPfWage = true; }))).Should().Contain(e => e.Contains("Earnings only"));
        }
        [Fact] public async Task Employee_deduction_is_not_part_of_ctc()
            => (await NewSvc().ValidateAsync(Dto(d => { d.ComponentCategory = 2; d.IsPfWage = false; d.IncludeInCtc = true; }))).Should().Contain(e => e.Contains("CTC"));
        [Fact] public async Task Percentage_must_be_0_to_100_and_min_not_above_max()
        {
            var s = NewSvc();
            (await s.ValidateAsync(Dto(d => d.DefaultValue = 150))).Should().Contain(e => e.Contains("Percentage"));
            (await s.ValidateAsync(Dto(d => { d.MinAmount = 10; d.MaxAmount = 5; }))).Should().Contain(e => e.Contains("Minimum"));
        }
        [Fact] public async Task Formula_component_validates_names_and_blocks_self_reference()
        {
            var s = NewSvc(); await s.SaveAsync(Dto());
            var ok = Dto(d => { d.Code = "HRA"; d.Name = "HRA"; d.CalculationMethod = 7; d.DefaultValue = null; d.Formula = "BASIC * 0.4"; d.IsPfWage = false; });
            (await s.ValidateAsync(ok)).Should().BeEmpty();
            (await s.ValidateAsync(Dto(d => { d.Code = "HRA"; d.CalculationMethod = 7; d.Formula = "HRA * 2"; d.IsPfWage = false; }))).Should().Contain(e => e.Contains("circular"));
            (await s.ValidateAsync(Dto(d => { d.Code = "HRA"; d.CalculationMethod = 7; d.Formula = "NOPE + 1"; d.IsPfWage = false; }))).Should().Contain(e => e.Contains("NOPE"));
        }
        [Fact] public async Task Invalid_code_is_rejected()
            => (await NewSvc().ValidateAsync(Dto(d => d.Code = "1 bad"))).Should().Contain(e => e.Contains("Code"));
        [Fact] public async Task Deactivate_and_delete_unused_component()
        {
            var s = NewSvc(); var id = await s.SaveAsync(Dto());
            await s.SetActiveAsync(id, false, "u"); (await s.GetAsync(id))!.IsActive.Should().BeFalse();
            await s.DeleteAsync(id, "u"); (await s.GetAsync(id)).Should().BeNull();
        }
        [Fact] public async Task Legacy_component_is_mapped_by_component_type()
        {
            var o = new DbContextOptionsBuilder<ApplicationDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options;
            var t = new Mock<ITenantService>(); t.Setup(x => x.GetTenantId()).Returns(Tenant);
            var ctx = new ApplicationDbContext(o, t.Object);
            ctx.SalaryComponents.Add(new SalaryComponent { Id = "L1", TenantId = Tenant, Name = "Old PF", Code = "OLDPF", ComponentType = SalaryComponentType.Deduction, CreatedBy = "t" });
            await ctx.SaveChangesAsync();
            (await new ComponentMasterService(ctx).GetAsync("L1"))!.CategoryText.Should().Be("Employee Deduction");
        }
    }
}
