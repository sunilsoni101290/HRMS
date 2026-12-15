using Application.Services.Taxation;
using Domain.Entities;
using FluentAssertions;
using Xunit;
using static Domain.Enums.EnumExtensions;

namespace APP.Tests.TaxationTests
{
    /// <summary>New Regime slabs of FY 2026-27 (the same values the TaxSlab seed script inserts). Rates come in as data, not code.</summary>
    public class IncomeTaxCalculatorTests
    {
        static readonly List<SlabBand> New = new()
        {
            new(0, 400000, 0), new(400000, 800000, 5), new(800000, 1200000, 10), new(1200000, 1600000, 15),
            new(1600000, 2000000, 20), new(2000000, 2400000, 25), new(2400000, null, 30)
        };
        static IncomeTaxResult Calc(decimal income, TaxRules? rules = null) => IncomeTaxCalculator.Calculate(income, New, rules ?? TaxRules.Default(TaxRegime.New, rounding: false));

        [Fact]
        public void Excel_example_matches()
        {
            var r = Calc(2204418.72m);
            r.TaxOnSlabs.Should().Be(251104.68m);
            r.Rebate.Should().Be(0);
            r.Surcharge.Should().Be(0);
            r.Cess.Should().Be(10044.19m);
            r.AnnualTax.Should().Be(261148.87m);
            r.Monthly(12).Should().Be(21762.41m);
        }

        [Theory]
        [InlineData(300000, 0)]       // below 4L
        [InlineData(600000, 0)]       // 5% slab, fully rebated
        [InlineData(1200000, 0)]      // at the 87A limit
        [InlineData(1210000, 10400)]  // marginal relief: 10,000 + 4% cess
        [InlineData(2000000, 208000)] // 2,00,000 + 4% cess
        [InlineData(2500000, 343200)] // above 24L
        [InlineData(5000000, 1123200)]// exactly 50L: no surcharge yet
        public void Annual_tax_by_income(decimal income, decimal expected) => Calc(income).AnnualTax.Should().Be(expected);

        // ---- Prosaec_Salary_Structure_2026 workbook, sheet "TDS": rounding + employer-PF perquisite ----
        static TdsEstimate Est(decimal gross, decimal bonus, decimal erPf) => IncomeTaxCalculator.EstimateFromCtc(gross, bonus, erPf, New, TaxRules.Default(TaxRegime.New));

        [Fact]
        public void Workbook_ctc_70000_has_no_tds()
        {
            var e = Est(64424.04m, 0m, 3000m);            // workbook values for monthly CTC 70,000
            e.AnnualSalary.Should().Be(773088.48m);
            e.Tax.TaxableIncome.Should().Be(698090m);     // rounded to 10, as in the workbook
            e.Tax.TaxOnSlabs.Should().Be(14904.5m);
            e.MonthlyTds.Should().Be(0m);
        }

        [Fact]
        public void Workbook_rounding_makes_annual_tax_and_monthly_tds_whole_rupees()
        {
            var e = Est(200000m, 0m, 0m);                 // 24,00,000 - 75,000 = 23,25,000
            e.Tax.AnnualTax.Should().Be(292500m);
            e.MonthlyTds.Should().Be(24375m);
            var spec = IncomeTaxCalculator.Calculate(2204418.72m, New, TaxRules.Default(TaxRegime.New));
            spec.TaxableIncome.Should().Be(2204420m);
            spec.AnnualTax.Should().Be(261149m);
            spec.Monthly(12, 1m).Should().Be(21762m);
        }

        [Fact]
        public void Workbook_employer_pf_above_7_5_lakh_is_taxable_perquisite()
        {
            var e = Est(100000m, 0m, 70000m);             // 8,40,000 employer PF a year -> 90,000 taxable
            e.EmployerPfTaxable.Should().Be(90000m);
            e.Tax.TaxableIncome.Should().Be(1215000m);
            e.Tax.AnnualTax.Should().Be(15600m);          // marginal relief: 15,000 + 4% cess
            e.MonthlyTds.Should().Be(1300m);
        }

        [Fact]
        public void Surcharge_marginal_relief_just_above_50_lakh()
        {
            var r = Calc(5100000m);
            r.Surcharge.Should().Be(70000m);       // capped so tax+surcharge = 10,80,000 + 1,00,000 income over the threshold
            r.Cess.Should().Be(47200m);
            r.AnnualTax.Should().Be(1227200m);
        }

        [Fact]
        public void Surcharge_15_percent_above_one_crore_without_relief()
        {
            var r = Calc(15000000m);
            r.TaxOnSlabs.Should().Be(4080000m);
            r.Surcharge.Should().Be(612000m);
            r.Cess.Should().Be(187680m);
            r.AnnualTax.Should().Be(4879680m);
        }

        [Fact]
        public void Rules_come_from_settings_not_code()
        {
            var rules = TaxRules.FromSetting(new TaxSetting { StandardDeduction = 0, RebateIncomeLimit = 0, RebateMaxAmount = 0, CessRatePercent = 3m,
                SurchargeTiersJson = "[{\"Above\":5000000,\"RatePercent\":10}]" });
            var r = Calc(600000m, rules);          // no rebate configured -> 10,000 tax, 3% cess
            r.Rebate.Should().Be(0);
            r.AnnualTax.Should().Be(10300m);
        }

        [Fact]
        public void Old_regime_default_has_its_own_rebate_without_marginal_relief()
        {
            var old = new List<SlabBand> { new(0, 250000, 0), new(250000, 500000, 5), new(500000, 1000000, 20), new(1000000, null, 30) };
            var rules = TaxRules.Default(TaxRegime.Old, rounding: false);
            IncomeTaxCalculator.Calculate(500000m, old, rules).AnnualTax.Should().Be(0);
            IncomeTaxCalculator.Calculate(510000m, old, rules).Rebate.Should().Be(0);
        }
    }
}
