using Application.Services.PayrollService;
using Domain.Entities;
using FluentAssertions;
using Xunit;

namespace APP.Tests.CtcSalaryTests
{
    /// <summary>
    /// Pure slab logic. Fixtures mirror the published schedules (Maharashtra, Karnataka, West Bengal old and
    /// from 1-Oct-2026). They are test data only - production values live in ProfessionalTaxSlabs.
    /// </summary>
    public class ProfessionalTaxEvaluatorTests
    {
        private static ProfessionalTaxSlab S(decimal min, decimal? max, string? gender, decimal amt, string freq = "Monthly", int? month = null, decimal? monthAmt = null)
            => new() { MinimumSalary = min, MaximumSalary = max, ApplicableGender = gender, TaxAmount = amt, CollectionFrequency = freq, SpecialMonth = month, SpecialMonthAmount = monthAmt };

        private static readonly List<ProfessionalTaxSlab> Mh = new()
        {
            S(0, 7500, "Male", 0), S(7500.01m, 10000, "Male", 175), S(10000.01m, null, "Male", 200, "Monthly", 2, 300),
            S(0, 25000, "Female", 0), S(25000.01m, null, "Female", 200, "Monthly", 2, 300)
        };
        private static readonly List<ProfessionalTaxSlab> Ka = new() { S(0, 24999.99m, null, 0), S(25000, null, null, 200, "Monthly", 2, 300) };
        private static readonly List<ProfessionalTaxSlab> WbOld = new()
        {
            S(0, 10000, null, 0), S(10000.01m, 15000, null, 110), S(15000.01m, 25000, null, 130), S(25000.01m, 40000, null, 150), S(40000.01m, null, null, 200)
        };
        private static readonly List<ProfessionalTaxSlab> WbNew = new()
        {
            S(0, 20000, null, 0), S(20000.01m, 30000, null, 100), S(30000.01m, 50000, null, 140), S(50000.01m, 100000, null, 170), S(100000.01m, null, null, 208)
        };
        private static readonly DateTime Apr = new(2026, 4, 1);

        private static decimal Pt(List<ProfessionalTaxSlab> slabs, decimal salary, string? gender, int month)
        {
            var s = ProfessionalTaxEvaluator.FindSlab(slabs, salary, gender, new DateTime(2026, month, 1));
            return s == null ? 0m : ProfessionalTaxEvaluator.AmountForMonth(s, month);
        }

        [Theory]
        [InlineData(7000, "Male", 4, 0)]
        [InlineData(9000, "Male", 4, 175)]
        [InlineData(10001, "Male", 4, 200)]
        [InlineData(10001, "Male", 2, 300)]      // February special month
        [InlineData(20000, "Female", 4, 0)]      // gender exemption up to 25,000
        [InlineData(25000, "Female", 4, 0)]
        [InlineData(30000, "Female", 4, 200)]
        [InlineData(30000, "Female", 2, 300)]
        public void Maharashtra(decimal salary, string gender, int month, decimal expected) => Pt(Mh, salary, gender, month).Should().Be(expected);

        [Fact]
        public void Maharashtra_annual_total_is_2500_for_top_slab()
        {
            var s = ProfessionalTaxEvaluator.FindSlab(Mh, 50000, "Male", Apr)!;
            ProfessionalTaxEvaluator.AnnualTotal(s).Should().Be(2500m);   // 11 x 200 + 300
            ProfessionalTaxEvaluator.MonthlyFigure(s).Should().Be(200m);
        }

        [Fact]
        public void Maharashtra_unknown_gender_matches_no_gendered_slab() => ProfessionalTaxEvaluator.FindSlab(Mh, 50000, "Other", Apr).Should().BeNull();

        [Theory]
        [InlineData(24999.99, 4, 0)]
        [InlineData(25000, 4, 200)]
        [InlineData(25000, 2, 300)]
        public void Karnataka(decimal salary, int month, decimal expected) => Pt(Ka, salary, null, month).Should().Be(expected);

        [Theory]
        [InlineData(10000, 0)] [InlineData(12000, 110)] [InlineData(20000, 130)] [InlineData(28000, 150)] [InlineData(45000, 200)]
        public void WestBengal_old_schedule(decimal salary, decimal expected) => Pt(WbOld, salary, null, 8).Should().Be(expected);

        [Theory]
        [InlineData(12000, 0)] [InlineData(28000, 100)] [InlineData(45000, 140)] [InlineData(75000, 170)] [InlineData(120000, 208)]
        public void WestBengal_new_schedule_from_oct_2026(decimal salary, decimal expected) => Pt(WbNew, salary, null, 11).Should().Be(expected);

        [Fact]
        public void Salary_revision_moves_to_a_higher_slab()
        {
            Pt(WbNew, 29000, null, 11).Should().Be(100m);
            Pt(WbNew, 31000, null, 11).Should().Be(140m);
        }

        [Fact]
        public void Effective_dated_slab_is_ignored_outside_its_window()
        {
            var slabs = new List<ProfessionalTaxSlab> { S(0, null, null, 100) };
            slabs[0].EffectiveFrom = new DateTime(2026, 10, 1);
            ProfessionalTaxEvaluator.FindSlab(slabs, 30000, null, new DateTime(2026, 9, 1)).Should().BeNull();
            ProfessionalTaxEvaluator.FindSlab(slabs, 30000, null, new DateTime(2026, 10, 1)).Should().NotBeNull();
        }

        [Fact]
        public void Half_yearly_collects_only_in_its_two_months_and_is_shown_as_annual_over_12()
        {
            var s = S(0, null, null, 1250, "HalfYearly", 9);
            ProfessionalTaxEvaluator.CollectionMonths(s).Should().BeEquivalentTo(new[] { 9, 3 });
            ProfessionalTaxEvaluator.AmountForMonth(s, 9).Should().Be(1250m);
            ProfessionalTaxEvaluator.AmountForMonth(s, 5).Should().Be(0m);
            ProfessionalTaxEvaluator.AnnualTotal(s).Should().Be(2500m);
            ProfessionalTaxEvaluator.MonthlyFigure(s).Should().Be(208.33m);
        }

        [Fact]
        public void Annual_collects_once_and_incomplete_config_is_detected()
        {
            var s = S(0, null, null, 2500, "Annual", 6);
            ProfessionalTaxEvaluator.AnnualTotal(s).Should().Be(2500m);
            ProfessionalTaxEvaluator.IsConfigured(S(0, null, null, 2500, "Annual", null)).Should().BeFalse();
        }

        [Fact]
        public void Gender_specific_slab_wins_over_an_all_gender_slab()
        {
            var slabs = new List<ProfessionalTaxSlab> { S(0, null, null, 200), S(0, null, "Female", 0) };
            ProfessionalTaxEvaluator.FindSlab(slabs, 30000, "Female", Apr)!.TaxAmount.Should().Be(0m);
            ProfessionalTaxEvaluator.FindSlab(slabs, 30000, "Male", Apr)!.TaxAmount.Should().Be(200m);
        }
    }
}
