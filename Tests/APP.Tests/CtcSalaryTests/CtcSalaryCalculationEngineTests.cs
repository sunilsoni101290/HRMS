using Application.DTOs.Payroll;
using Application.Services.PayrollService;
using FluentAssertions;
using Xunit;

namespace APP.Tests.CtcSalaryTests
{
    /// <summary>
    /// The policy below is a TEST FIXTURE (Basic 50% of gross, HRA 40% of basic, fixed
    /// transport/medical). These are NOT production rules - production values must be
    /// entered and approved by HR. Expected figures were derived independently from the
    /// closed-form equations in the analysis doc, not by running the engine.
    /// </summary>
    public class CtcSalaryCalculationEngineTests
    {
        private static CtcPolicySettings Policy(Action<CtcPolicySettings>? tweak = null)
        {
            var p = new CtcPolicySettings
            {
                Version = 1,
                BasicMethod = CtcBasicMethod.PercentOfGross, BasicPercent = 50m,
                HraMethod = CtcHraMethod.PercentOfBasic, HraPercent = 40m,
                TransportMonthly = 1600m, MedicalMonthly = 1250m, SpecialMonthly = 0m
            };
            tweak?.Invoke(p);
            return p;
        }

        private static CtcCalculationResult Calc(decimal ctc, CtcPolicySettings? p = null, decimal pt = 0m, decimal tds = 0m)
            => CtcSalaryCalculationEngine.Calculate(ctc, p ?? Policy(), pt, tds);

        private static decimal Line(IEnumerable<CtcComponentLine> l, string code) => l.First(x => x.Code == code).Monthly;

        // ---------- reconciliation across CTC bands ----------
        [Theory]
        [InlineData(300000)] [InlineData(500000)] [InlineData(800000)]
        [InlineData(1250000)] [InlineData(2000000)] [InlineData(5000000)]
        public void Annual_ctc_reconciles_for_all_bands(decimal ctc)
        {
            var r = Calc(ctc);
            r.IsValid.Should().BeTrue(string.Join(";", r.Errors));
            r.Reconciled.Should().BeTrue();
            Math.Abs(r.Difference).Should().BeLessOrEqualTo(1m);
            r.CalculatedAnnualCtc.Should().Be(r.AnnualGross + r.AnnualEmployerBenefits);
            r.AnnualEmployerBenefits.Should().Be(r.MonthlyEmployerBenefits * 12m);
        }

        [Theory]
        [InlineData(300000)] [InlineData(1250000)] [InlineData(5000000)]
        public void Net_is_gross_minus_employee_deductions_and_employer_benefits_are_excluded(decimal ctc)
        {
            var r = Calc(ctc, pt: 200m);
            r.MonthlyNet.Should().Be(r.MonthlyGross - r.MonthlyEmployeeDeductions);
            r.MonthlyEmployeeDeductions.Should().Be(r.Deductions.Sum(d => d.Monthly));
            r.Deductions.Should().NotContain(d => d.Code.EndsWith("_ER") || d.Code == "GRATUITY");
        }

        // ---------- PF ceiling on BASIC ----------
        [Fact]
        public void Pf_is_percentage_when_basic_below_ceiling()
        {
            var r = Calc(500000); // basic ~19,465 would be capped; use 3L: basic ~11,327
            var low = Calc(300000);
            low.PfCapped.Should().BeFalse();
            Line(low.Deductions, "EPF").Should().Be(Math.Round(Line(low.Earnings, "BASIC") * 0.12m, 2));
            Line(low.EmployerBenefits, "EPF_ER").Should().Be(Line(low.Deductions, "EPF"));
        }

        [Fact]
        public void Pf_is_capped_when_basic_above_ceiling()
        {
            var r = Calc(1250000);
            r.PfCapped.Should().BeTrue();
            Line(r.Deductions, "EPF").Should().Be(1800m);
            Line(r.EmployerBenefits, "EPF_ER").Should().Be(1800m);
            Line(r.Earnings, "BASIC").Should().BeGreaterOrEqualTo(15000m);
        }

        [Fact]
        public void Pf_applies_at_exact_ceiling_as_capped_amount()
        {
            // basic fixed exactly at the ceiling: Sheet1 IF(basic<15000, ..., 1800)
            var p = Policy(x => { x.BasicMethod = CtcBasicMethod.FixedMonthly; x.BasicFixedMonthly = 15000m; });
            var r = Calc(1200000, p);
            Line(r.Deductions, "EPF").Should().Be(1800m);
        }

        // ---------- exact figures (independent derivation) ----------
        [Fact]
        public void Ctc_12_5_lakh_matches_closed_form()
        {
            var r = Calc(1250000);
            // gross = (104166.666.. - 1800) / (1 + 0.0481*0.5) = 99,962.57
            Math.Abs(r.MonthlyGross - 99962.57m).Should().BeLessOrEqualTo(0.02m);
            Math.Abs(Line(r.Earnings, "BASIC") - 49981.28m).Should().BeLessOrEqualTo(0.02m);
            r.EsiApplied.Should().BeFalse();
        }

        [Fact]
        public void Ctc_20_lakh_and_50_lakh_match_closed_form()
        {
            Math.Abs(Calc(2000000).MonthlyGross - 160994.74m).Should().BeLessOrEqualTo(0.02m);
            Math.Abs(Calc(5000000).MonthlyGross - 405123.45m).Should().BeLessOrEqualTo(0.02m);
        }

        // ---------- ESI ----------
        [Fact]
        public void Esi_applies_below_limit_with_employee_and_employer_shares()
        {
            // 2.4L -> monthly 20,000 -> gross = 20000 / (1 + .0481*.5 + .12*.5 + .0325) = 17,912.32
            var r = Calc(240000);
            r.IsValid.Should().BeTrue(string.Join(";", r.Errors));
            r.EsiApplied.Should().BeTrue();
            r.MonthlyGross.Should().BeLessThan(21000m);
            Math.Abs(r.MonthlyGross - 17912.32m).Should().BeLessOrEqualTo(0.02m);
            Line(r.Deductions, "ESI").Should().Be(Math.Round(r.MonthlyGross * 0.0075m, 2));
            Line(r.EmployerBenefits, "ESI_ER").Should().Be(Math.Round(r.MonthlyGross * 0.0325m, 2));
        }

        [Fact]
        public void Esi_is_zero_above_limit()
        {
            var r = Calc(500000);
            r.EsiApplied.Should().BeFalse();
            Line(r.Deductions, "ESI").Should().Be(0m);
            Line(r.EmployerBenefits, "ESI_ER").Should().Be(0m);
        }

        [Fact]
        public void Esi_boundary_is_stable_no_circularity()
        {
            // sweep CTC around the ESI cut-off: every result must reconcile and
            // be self-consistent (ESI applied <=> gross < limit)
            for (decimal ctc = 270000m; ctc <= 330000m; ctc += 1000m)
            {
                var r = Calc(ctc);
                r.IsValid.Should().BeTrue($"ctc {ctc}: {string.Join(";", r.Errors)}");
                (r.MonthlyGross < 21000m).Should().Be(r.EsiApplied, $"ctc {ctc}");
            }
        }

        [Fact]
        public void Esi_can_be_disabled_by_policy()
        {
            var r = Calc(240000, Policy(x => x.EsiEnabled = false));
            r.EsiApplied.Should().BeFalse();
            Line(r.Deductions, "ESI").Should().Be(0m);
        }

        // ---------- gratuity ----------
        [Fact]
        public void Gratuity_is_policy_rate_of_basic()
        {
            var r = Calc(1250000);
            Line(r.EmployerBenefits, "GRATUITY").Should().Be(Math.Round(Line(r.Earnings, "BASIC") * 0.0481m, 2));
        }

        // ---------- other allowance ----------
        [Fact]
        public void Other_allowance_balances_gross()
        {
            var r = Calc(1250000);
            r.Earnings.Sum(e => e.Monthly).Should().Be(r.MonthlyGross);
            Line(r.Earnings, "OTHER").Should().BeGreaterOrEqualTo(0m);
        }

        [Fact]
        public void Negative_other_allowance_is_rejected()
        {
            var p = Policy(x => { x.TransportMonthly = 60000m; });
            var r = Calc(500000, p);
            r.IsValid.Should().BeFalse();
        }

        // ---------- PT / TDS ----------
        [Fact]
        public void Professional_tax_applied_only_when_supplied()
        {
            Line(Calc(1250000).Deductions, "PT").Should().Be(0m);
            var r = Calc(1250000, pt: 200m);
            Line(r.Deductions, "PT").Should().Be(200m);
            r.MonthlyEmployeeDeductions.Should().Be(r.Deductions.Sum(d => d.Monthly));
        }

        [Fact]
        public void Tds_is_taken_as_input_never_invented()
        {
            Line(Calc(1250000).Deductions, "TDS").Should().Be(0m);
            Line(Calc(1250000, tds: 5000m).Deductions, "TDS").Should().Be(5000m);
        }

        // ---------- validation ----------
        [Theory]
        [InlineData(0)] [InlineData(-100)]
        public void Invalid_ctc_is_rejected(decimal ctc) => Calc(ctc).IsValid.Should().BeFalse();

        [Fact]
        public void Missing_basic_or_hra_rule_is_rejected_not_assumed()
        {
            var p = Policy(x => { x.BasicPercent = null; });
            Calc(500000, p).Errors.Should().Contain(e => e.Contains("Basic"));
            var q = Policy(x => { x.HraPercent = null; });
            Calc(500000, q).Errors.Should().Contain(e => e.Contains("HRA"));
        }

        [Fact]
        public void Too_low_ctc_for_fixed_components_is_rejected()
        {
            Calc(24000).IsValid.Should().BeFalse();
        }

        // ---------- rounding ----------
        [Theory]
        [InlineData(333333)] [InlineData(777777.77)] [InlineData(1234567.89)]
        public void All_amounts_are_rounded_to_two_decimals_and_still_reconcile(decimal ctc)
        {
            var r = Calc(ctc);
            r.IsValid.Should().BeTrue(string.Join(";", r.Errors));
            foreach (var l in r.Earnings.Concat(r.Deductions).Concat(r.EmployerBenefits))
                l.Monthly.Should().Be(Math.Round(l.Monthly, 2));
        }

        [Fact]
        public void Calculation_is_deterministic()
        {
            var a = Calc(987654m); var b = Calc(987654m);
            a.MonthlyGross.Should().Be(b.MonthlyGross);
            a.MonthlyNet.Should().Be(b.MonthlyNet);
        }

        // ---------- parity with the HR workbook (Sheet1, CTC 12,50,000) ----------
        // Workbook values: Basic 5,62,500 (=45% of CTC), HRA 2,25,000 (=40% of Basic),
        // Transport 19,200, Medical 15,000, Special 54,000, Other 3,25,643.75, Gross 12,01,343.75,
        // EE PF 21,600, Gratuity 27,056.25, ER benefits 48,656.25, EE deductions (PF + PT 200) 24,000,
        // Net 11,77,343.75. Annual figures are 12 x a 2-decimal monthly figure, so +/- 0.05 is allowed.
        private static CtcPolicySettings Sheet1Policy() => new()
        {
            Version = 1,
            BasicMethod = CtcBasicMethod.PercentOfCtc, BasicPercent = 45m,
            HraMethod = CtcHraMethod.PercentOfBasic, HraPercent = 40m,
            TransportMonthly = 1600m, MedicalMonthly = 1250m, SpecialMonthly = 4500m
        };

        [Fact]
        public void Matches_workbook_sheet1_for_12_5_lakh()
        {
            var r = CtcSalaryCalculationEngine.Calculate(1250000m, Sheet1Policy(), professionalTaxMonthly: 200m);
            r.IsValid.Should().BeTrue(string.Join(";", r.Errors));

            void Near(decimal actual, decimal expected) => Math.Abs(actual - expected).Should().BeLessOrEqualTo(0.05m);
            var e = r.Earnings; var d = r.Deductions; var b = r.EmployerBenefits;

            Near(e.First(x => x.Code == "BASIC").Annual, 562500m);
            Near(e.First(x => x.Code == "HRA").Annual, 225000m);
            Near(e.First(x => x.Code == "TRANSPORT").Annual, 19200m);
            Near(e.First(x => x.Code == "MEDICAL").Annual, 15000m);
            Near(e.First(x => x.Code == "SPECIAL").Annual, 54000m);
            Near(e.First(x => x.Code == "OTHER").Annual, 325643.75m);
            Near(r.AnnualGross, 1201343.75m);
            Near(d.First(x => x.Code == "EPF").Annual, 21600m);
            Near(b.First(x => x.Code == "GRATUITY").Annual, 27056.25m);
            Near(r.AnnualEmployerBenefits, 48656.25m);
            Near(r.AnnualEmployeeDeductions, 24000m);
            Near(r.AnnualNet, 1177343.75m);
            Near(r.CalculatedAnnualCtc, 1250000m);
        }

        [Theory]
        // ctc, monthly basic, monthly gross, monthly gratuity (independent replica of the Sheet1 rules)
        [InlineData(300000, 11250.00, 23108.88, 541.12)]
        [InlineData(500000, 18750.00, 38964.79, 901.88)]
        [InlineData(800000, 30000.00, 63423.67, 1443.00)]
        [InlineData(2000000, 75000.00, 161259.17, 3607.50)]
        [InlineData(5000000, 187500.00, 405847.92, 9018.75)]
        public void Sheet1_rules_hold_across_ctc_bands(decimal ctc, decimal basic, decimal gross, decimal gratuity)
        {
            var r = CtcSalaryCalculationEngine.Calculate(ctc, Sheet1Policy());
            r.IsValid.Should().BeTrue(string.Join(";", r.Errors));
            Math.Abs(Line(r.Earnings, "BASIC") - basic).Should().BeLessOrEqualTo(0.02m);
            Math.Abs(r.MonthlyGross - gross).Should().BeLessOrEqualTo(0.02m);
            Math.Abs(Line(r.EmployerBenefits, "GRATUITY") - gratuity).Should().BeLessOrEqualTo(0.02m);
        }

        [Fact]
        public void Pf_basic_below_ceiling_uses_percentage_in_workbook_policy()
        {
            // 3L: basic 11,250 < 15,000 -> PF = 12% = 1,350 (not the 1,800 cap)
            var r = CtcSalaryCalculationEngine.Calculate(300000m, Sheet1Policy());
            Line(r.Deductions, "EPF").Should().Be(1350m);
            r.PfCapped.Should().BeFalse();
        }

        [Fact]
        public void Ctc_too_low_for_workbook_fixed_allowances_is_rejected_with_a_clear_reason()
        {
            // 2L: fixed allowances (7,350) + 45% basic + 40% HRA exceed the available gross
            var r = CtcSalaryCalculationEngine.Calculate(200000m, Sheet1Policy());
            r.IsValid.Should().BeFalse();
            r.Errors.Should().Contain(x => x.Contains("Other Allowance"));
        }

        // ---------- policy consistency ----------
        [Fact]
        public void Pf_max_that_does_not_match_ceiling_times_rate_is_rejected()
        {
            // ceiling 16,000 with max 1,800 would let PF exceed the cap just below the ceiling
            var r = Calc(1250000, Policy(x => x.PfBasicCeiling = 16000m));
            r.IsValid.Should().BeFalse();
            r.Errors.Should().Contain(x => x.Contains("PF max"));
        }
    }
}
