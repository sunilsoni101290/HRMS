using Application.DTOs.Payroll;
using Application.Services.PayrollService;
using FluentAssertions;
using Xunit;

namespace APP.Tests.CtcSalaryTests
{
    /// <summary>
    /// Expected values were produced by recalculating Prosaec_Salary_Structure_2026.xlsx (LibreOffice) with
    /// 'Salary Structure'!C17 = 20000/30000/50000/70000/100000, Haryana, Unskilled, Ceiling policy, EPS member.
    /// Settings below are the workbook's Settings sheet = INITIAL reference data, not hardcoded law.
    /// </summary>
    public class CtcStatutoryEngineTests
    {
        static CtcStatutorySettings Cfg(Action<CtcStatutorySettings>? t = null)
        {
            var s = new CtcStatutorySettings
            {
                MinWageUnskilled = 15220.71m, MinWageSemiSkilled = 16780.74m, MinWageSkilled = 18500.81m, MinWageHighlySkilled = 19425.85m,
                BasicPctOfCtc = 0.5m, HraPctOfBasic = 0.4m, ConveyancePctOfBasic = 0.1m,
                MedicalBelowThreshold = 1250m, MedicalOtherwise = 2000m, MedicalCtcThreshold = 30000m, CodeWages = true, FixedDivisor = 31,
                PfWageCeiling = 25000m, EmployeePfRate = 0.12m, EmployerPfRate = 0.12m, EpsRate = 0.0833m, EdliRate = 0.005m, PfAdminRate = 0.005m, IncludeEdliAdminInCtc = true,
                EsiWageCeiling = 21000m, EsiWageCeilingDisabled = 25000m, EmployeeEsiRate = 0.0075m, EmployerEsiRate = 0.0325m,
                LwfApplicable = true, LwfEmployeeRate = 0.002m, LwfEmployeeCap = 35m, LwfEmployerMultiple = 2m, ProfessionalTaxMonthly = 0m,
                IncludeGratuityInCtc = true, GratuityDays = 15m, GratuityDivisor = 26m,
                IncludeBonusInCtc = true, BonusEligibilityLimit = 21000m, BonusCalcFloor = 7000m, BonusRate = 0.0833m,
                OvertimeMultiplier = 2m, OvertimeHoursPerMonth = 208m
            };
            t?.Invoke(s); return s;
        }
        static CtcStatutoryResult Run(decimal ctc, Action<CtcStatutoryInput>? t = null, Action<CtcStatutorySettings>? c = null)
        {
            var i = new CtcStatutoryInput { MonthlyCtc = ctc }; t?.Invoke(i);
            return CtcStatutoryEngine.Calculate(Cfg(c), i);
        }

        [Theory]
        //        ctc     basic     hra      med     conv    special  gross     epf  esi  lwf   erEpf eps  edli  adm  erEsi erLwf grat    bonus    employer
        [InlineData(20000, 15220.71, 244.41, 0, 0, 0, 15465.12, 1826, 115, 30.93, 558, 1268, 76.10, 76.10, 495, 61.86, 731.76, 1267.89, 4534.71)]
        [InlineData(30000, 15220.71, 6088.28, 2000, 1522.07, 169.15, 25000.21, 2087, 131, 35, 638, 1449, 86.95, 86.95, 566, 70, 836.05, 1267.89, 5000.84)]
        [InlineData(50000, 25000, 10000, 2000, 2500, 5612.11, 45112.11, 3000, 0, 35, 917, 2083, 125, 125, 0, 70, 1567.89, 0, 4887.89)]
        [InlineData(70000, 35000, 14000, 2000, 3500, 9924.04, 64424.04, 3000, 0, 35, 917, 2083, 125, 125, 0, 70, 2255.96, 0, 5575.96)]
        [InlineData(100000, 50000, 20000, 2000, 5000, 16391.93, 93391.93, 3000, 0, 35, 917, 2083, 125, 125, 0, 70, 3288.07, 0, 6608.07)]
        public void Matches_workbook(double ctc, double basic, double hra, double med, double conv, double sp, double gross,
            double epf, double esi, double lwf, double erEpf, double eps, double edli, double adm, double erEsi, double erLwf,
            double grat, double bonus, double employer)
        {
            var r = Run((decimal)ctc);
            r.Errors.Should().BeEmpty();
            r.Get("BASIC").Should().Be((decimal)basic); r.Get("HRA").Should().Be((decimal)hra);
            r.Get("MEDICAL").Should().Be((decimal)med); r.Get("CONV").Should().Be((decimal)conv);
            r.Get("SPECIAL").Should().Be((decimal)sp); r.Gross.Should().Be((decimal)gross);
            r.Get("EPF_EE").Should().Be((decimal)epf); r.Get("ESI_EE").Should().Be((decimal)esi); r.Get("LWF_EE").Should().Be((decimal)lwf);
            r.Get("EPF_ER").Should().Be((decimal)erEpf); r.Get("EPS_ER").Should().Be((decimal)eps);
            r.Get("EDLI_ER").Should().Be((decimal)edli); r.Get("PFADM_ER").Should().Be((decimal)adm);
            r.Get("ESI_ER").Should().Be((decimal)erEsi); r.Get("LWF_ER").Should().Be((decimal)erLwf);
            r.Get("GRATUITY").Should().Be((decimal)grat); r.Get("BONUS").Should().Be((decimal)bonus);
            r.EmployerCost.Should().Be((decimal)employer);
        }

        [Fact] public void Ctc_reconciles_gross_plus_employer_plus_rounding()
        {
            foreach (var c in new[] { 20000m, 30000m, 50000m, 70000m, 100000m })
            { var r = Run(c); (r.Gross + r.EmployerCost + r.RoundingAdjustment).Should().Be(r.CtcUsed); Math.Abs(r.RoundingAdjustment).Should().BeLessThan(2m); }
        }
        [Fact] public void Pf_capped_above_ceiling_and_not_double_counted_in_net()
        { var r = Run(100000m); r.Get("EPF_EE").Should().Be(3000m); r.NetMonthly.Should().Be(r.Gross - r.EmployeeDeductions); }
        [Fact] public void Pf_actual_policy_uses_full_wages()
        { var r = Run(100000m, i => i.PfPolicy = PfWagePolicy.Actual); r.Get("EPF_EE").Should().Be(Math.Round(r.StatutoryWages * 0.12m, 0, MidpointRounding.AwayFromZero)); }
        [Fact] public void Pf_not_applicable_when_wages_exceed_ceiling()
        { var r = Run(100000m, i => i.PfPolicy = PfWagePolicy.NotApplicable); r.PfApplied.Should().BeFalse(); r.Get("EPF_EE").Should().Be(0m); r.Get("EDLI_ER").Should().Be(0m); }
        [Fact] public void Existing_pf_member_with_ceiling_policy_still_covered()
        { var r = Run(70000m, i => i.PfPolicy = PfWagePolicy.Ceiling); r.PfApplied.Should().BeTrue(); }
        [Fact] public void Esi_applies_for_low_ctc_and_not_for_high()
        { Run(20000m).EsiApplied.Should().BeTrue(); Run(70000m).EsiApplied.Should().BeFalse(); }
        [Fact] public void Esi_continues_if_already_covered_in_contribution_period()
        { Run(70000m, i => i.AlreadyEsiCovered = true).EsiApplied.Should().BeTrue(); }
        [Fact] public void Disability_raises_esi_ceiling()
        { Run(30000m).EsiApplied.Should().BeTrue(); var r = Run(36000m, i => i.Disabled = true); r.Errors.Should().BeEmpty(); }
        [Fact] public void Ctc_below_minimum_lawful_is_raised_with_warning()
        { var r = Run(10000m); r.CtcUsed.Should().BeGreaterThan(10000m); r.Warnings.Should().Contain(w => w.Contains("raised")); r.Get("BASIC").Should().BeGreaterOrEqualTo(15220.71m); }
        [Fact] public void Basic_never_below_fifty_percent_of_ctc_config()
        { Run(70000m, null, c => c.BasicPctOfCtc = 0.4m).Errors.Should().Contain(e => e.Contains("50%")); }
        [Fact] public void Bonus_only_when_wages_within_limit()
        { Run(20000m).BonusApplied.Should().BeTrue(); Run(70000m).Get("BONUS").Should().Be(0m); }
        [Fact] public void Gratuity_is_wages_15_over_26_over_12()
        { var r = Run(70000m); r.Get("GRATUITY").Should().Be(Math.Round(r.StatutoryWages * 15m / 26m / 12m, 2, MidpointRounding.AwayFromZero)); }
        [Fact] public void Gratuity_excluded_when_policy_says_so()
        { Run(70000m, null, c => c.IncludeGratuityInCtc = false).Get("GRATUITY").Should().Be(0m); }
        [Fact] public void Lwf_employee_capped_and_employer_is_double()
        { var r = Run(70000m); r.Get("LWF_EE").Should().Be(35m); r.Get("LWF_ER").Should().Be(70m); }
        [Fact] public void Professional_tax_from_configuration_not_code()
        { Run(70000m, null, c => c.ProfessionalTaxMonthly = 200m).Get("PT").Should().Be(200m); Run(70000m).Get("PT").Should().Be(0m); }
        [Theory]
        [InlineData(2026, 2, 28)]
        [InlineData(2028, 2, 29)]
        [InlineData(2026, 4, 30)]
        [InlineData(2026, 12, 31)]
        public void Lop_uses_the_calendar_days_of_the_payroll_month(int year, int month, int days)
        {
            var r = Run(62000m, i => { i.LopDays = 5; i.PayrollYear = year; i.PayrollMonth = month; });
            r.FixedDivisor.Should().Be(days);
            r.LopDeduction.Should().Be(Math.Round(r.Gross / days * 5m, 2, MidpointRounding.AwayFromZero));
            r.Lines.First(l => l.Code == "BASIC").Earned.Should().Be(Math.Round(r.Get("BASIC") * (days - 5m) / days, 2, MidpointRounding.AwayFromZero));
        }
        [Fact] public void Lop_falls_back_to_the_configured_divisor_only_when_no_payroll_month_is_given()
        {
            var r = Run(62000m, i => i.LopDays = 5);
            r.LopDeduction.Should().Be(Math.Round(r.Gross / 31m * 5m, 2, MidpointRounding.AwayFromZero));
            r.Lines.First(l => l.Code == "BASIC").Earned.Should().Be(Math.Round(r.Get("BASIC") * 26m / 31m, 2, MidpointRounding.AwayFromZero));
        }
        [Fact] public void Full_month_has_no_lop_and_earned_equals_monthly()
        { var r = Run(70000m); r.Lines.Where(l => l.Group == "Earning").Should().OnlyContain(l => l.Earned == l.Monthly); }
        [Fact] public void Overtime_is_twice_wage_rate_and_separate_from_ctc()
        {
            var r = Run(70000m, i => i.OvertimeHours = 10);
            r.OvertimeAmount.Should().Be(Math.Round(2m * r.StatutoryWages / 208m * 10m, 2, MidpointRounding.AwayFromZero));
            r.Gross.Should().Be(64424.04m);
        }
        [Fact] public void Employer_contributions_are_not_in_take_home()
        { var r = Run(70000m); r.NetMonthly.Should().Be(r.Gross - 3035m); }
        [Fact] public void Revised_rates_change_result_without_code_change()
        { var a = Run(70000m); var b = Run(70000m, null, c => c.PfWageCeiling = 15000m); a.Get("EPF_EE").Should().NotBe(b.Get("EPF_EE")); }
        [Fact] public void Invalid_inputs_are_rejected()
        { Run(0m).Valid.Should().BeFalse(); Run(70000m, i => i.LopDays = 40).Valid.Should().BeFalse(); }
    }
}
