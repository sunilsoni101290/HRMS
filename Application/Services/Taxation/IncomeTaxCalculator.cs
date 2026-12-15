using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using Domain.Entities;
using Infrastructure;
using Microsoft.EntityFrameworkCore;
using static Domain.Enums.EnumExtensions;

namespace Application.Services.Taxation
{
    public sealed record SurchargeTier(decimal Above, decimal RatePercent);
    public sealed record SlabBand(decimal MinIncome, decimal? MaxIncome, decimal RatePercent);

    /// <summary>The configurable parameters of one (tax year, regime). Loaded from TaxSetting; Default() is only the fallback.</summary>
    public sealed class TaxRules
    {
        public decimal StandardDeduction { get; init; }
        public decimal RebateIncomeLimit { get; init; }
        public decimal RebateMaxAmount { get; init; }
        public bool RebateMarginalRelief { get; init; }
        public decimal CessRatePercent { get; init; } = 4m;
        public IReadOnlyList<SurchargeTier> SurchargeTiers { get; init; } = Array.Empty<SurchargeTier>();
        public decimal Section80CCap { get; init; }
        public decimal Section80CCD1BCap { get; init; }
        public decimal Section80DCap { get; init; }
        public decimal Section24BCap { get; init; }

        // Rounding / perquisite rules of the Prosaec TDS workbook (Section 288A/288B style). 0 = no rounding.
        public decimal TaxableIncomeRoundTo { get; init; } = 10m;
        public decimal AnnualTaxRoundTo { get; init; } = 1m;
        public decimal MonthlyTdsRoundTo { get; init; } = 1m;
        /// <summary>Employer PF/EPS contribution above this per year is a taxable perquisite (Rs 7.5 lakh).</summary>
        public decimal EmployerPfTaxFreeLimit { get; init; } = 750_000m;

        /// <summary>Fallback used only when a tenant has no TaxSettings row for the year (FY 2025-26 / 2026-27 law).</summary>
        public static TaxRules Default(TaxRegime regime, bool rounding = true)
        {
            var r = DefaultCore(regime);
            return rounding ? r : new TaxRules { StandardDeduction = r.StandardDeduction, RebateIncomeLimit = r.RebateIncomeLimit, RebateMaxAmount = r.RebateMaxAmount,
                RebateMarginalRelief = r.RebateMarginalRelief, CessRatePercent = r.CessRatePercent, SurchargeTiers = r.SurchargeTiers, Section80CCap = r.Section80CCap,
                Section80CCD1BCap = r.Section80CCD1BCap, Section80DCap = r.Section80DCap, Section24BCap = r.Section24BCap, TaxableIncomeRoundTo = 0, AnnualTaxRoundTo = 0, MonthlyTdsRoundTo = 0.01m };
        }

        static TaxRules DefaultCore(TaxRegime regime)
        {
            var common = new List<SurchargeTier> { new(5_000_000m, 10m), new(10_000_000m, 15m), new(20_000_000m, 25m) };
            if (regime == TaxRegime.Old)
            {
                common.Add(new(50_000_000m, 37m));
                return new TaxRules { StandardDeduction = 50_000m, RebateIncomeLimit = 500_000m, RebateMaxAmount = 12_500m, RebateMarginalRelief = false,
                    CessRatePercent = 4m, SurchargeTiers = common, Section80CCap = 150_000m, Section80CCD1BCap = 50_000m, Section80DCap = 25_000m, Section24BCap = 200_000m };
            }
            return new TaxRules { StandardDeduction = 75_000m, RebateIncomeLimit = 1_200_000m, RebateMaxAmount = 60_000m, RebateMarginalRelief = true,
                CessRatePercent = 4m, SurchargeTiers = common };
        }

        public static TaxRules FromSetting(TaxSetting s)
        {
            var tiers = new List<SurchargeTier>();
            if (!string.IsNullOrWhiteSpace(s.SurchargeTiersJson))
            {
                try
                {
                    var parsed = JsonSerializer.Deserialize<List<SurchargeTier>>(s.SurchargeTiersJson, new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
                    if (parsed != null) tiers = parsed;
                }
                catch (JsonException) { throw new InvalidOperationException("TaxSettings.SurchargeTiersJson is not valid JSON."); }
            }
            return new TaxRules { StandardDeduction = s.StandardDeduction, RebateIncomeLimit = s.RebateIncomeLimit, RebateMaxAmount = s.RebateMaxAmount,
                RebateMarginalRelief = s.RebateMarginalRelief, CessRatePercent = s.CessRatePercent, SurchargeTiers = tiers,
                Section80CCap = s.Section80CCap, Section80CCD1BCap = s.Section80CCD1BCap, Section80DCap = s.Section80DCap, Section24BCap = s.Section24BCap };
        }
    }

    public sealed record IncomeTaxResult(decimal TaxableIncome, decimal TaxOnSlabs, decimal Rebate, decimal Surcharge, decimal Cess, decimal AnnualTax)
    {
        public decimal Monthly(int months, decimal roundTo = 0.01m) => months <= 0 ? 0m : IncomeTaxCalculator.RoundTo(AnnualTax / months, roundTo);
    }

    /// <summary>TDS estimate from a CTC / salary structure (same steps as the TDS sheet of the Prosaec salary workbook).</summary>
    public sealed record TdsEstimate(decimal AnnualSalary, decimal EmployerPfTaxable, decimal StandardDeduction, IncomeTaxResult Tax, decimal MonthlyTds);

    public static class TaxRulesLoader
    {
        /// <summary>TaxSetting row for (tenant, FY, regime) else the built-in default. A missing TaxSettings table also falls back.</summary>
        public static async Task<TaxRules> LoadAsync(ApplicationDbContext ctx, string financialYearId, TaxRegime regime, string tenantId)
        {
            try
            {
                var s = await ctx.TaxSettings.AsNoTracking()
                    .FirstOrDefaultAsync(x => x.FinancialYearId == financialYearId && x.Regime == regime && x.TenantId == tenantId && !x.IsDeleted && x.IsActive);
                return s == null ? TaxRules.Default(regime) : TaxRules.FromSetting(s);
            }
            catch (System.Data.Common.DbException) { return TaxRules.Default(regime); }
        }
    }

    /// <summary>
    /// The single income-tax formula (pure, no DB). Used by TaxComputationService, and therefore by CTC, salary structure, payroll and payslip.
    /// Order: slab tax -> 87A rebate (+marginal relief) -> surcharge (+marginal relief) -> cess on (tax + surcharge).
    /// </summary>
    public static class IncomeTaxCalculator
    {
        static decimal R(decimal v) => Math.Round(v, 2, MidpointRounding.AwayFromZero);

        /// <summary>Round to the nearest multiple of step (half away from zero); step 0 = unchanged.</summary>
        public static decimal RoundTo(decimal v, decimal step) => step <= 0 ? v : Math.Round(v / step, 0, MidpointRounding.AwayFromZero) * step;

        /// <summary>Annual salary (+ taxable employer PF above the limit) less standard deduction -> tax -> monthly TDS over 12 months.</summary>
        public static TdsEstimate EstimateFromCtc(decimal monthlyGross, decimal monthlyBonusAccrual, decimal monthlyEmployerPf, IReadOnlyList<SlabBand> slabs, TaxRules rules, int months = 12)
        {
            var annual = (monthlyGross + monthlyBonusAccrual) * 12m;
            var perq = Math.Max(0m, monthlyEmployerPf * 12m - rules.EmployerPfTaxFreeLimit);
            var tax = Calculate(Math.Max(0m, annual + perq - rules.StandardDeduction), slabs, rules);
            return new TdsEstimate(annual, perq, rules.StandardDeduction, tax, tax.Monthly(months, rules.MonthlyTdsRoundTo));
        }

        public static IncomeTaxResult Calculate(decimal taxableIncome, IReadOnlyList<SlabBand> slabs, TaxRules rules)
        {
            if (taxableIncome < 0) taxableIncome = 0;
            taxableIncome = RoundTo(taxableIncome, rules.TaxableIncomeRoundTo);
            var tax = SlabTax(taxableIncome, slabs);
            var rebate = Rebate(taxableIncome, tax, rules);
            var net = tax - rebate;
            var surcharge = Surcharge(taxableIncome, net, slabs, rules);
            var cess = R((net + surcharge) * rules.CessRatePercent / 100m);
            return new IncomeTaxResult(taxableIncome, tax, rebate, surcharge, cess, RoundTo(net + surcharge + cess, rules.AnnualTaxRoundTo));
        }

        public static decimal SlabTax(decimal income, IReadOnlyList<SlabBand> slabs)
        {
            decimal tax = 0;
            foreach (var s in slabs.OrderBy(x => x.MinIncome))
            {
                if (income <= s.MinIncome) continue;
                var upper = s.MaxIncome ?? decimal.MaxValue;
                var inSlab = Math.Min(income, upper) - s.MinIncome;
                if (inSlab > 0) tax += inSlab * s.RatePercent / 100m;
            }
            return R(tax);
        }

        static decimal Rebate(decimal income, decimal tax, TaxRules r)
        {
            if (r.RebateIncomeLimit <= 0 || r.RebateMaxAmount <= 0) return 0;
            if (income <= r.RebateIncomeLimit) return Math.Min(tax, r.RebateMaxAmount);
            if (!r.RebateMarginalRelief) return 0;
            var excess = income - r.RebateIncomeLimit;
            return tax > excess ? tax - excess : 0;
        }

        static decimal Surcharge(decimal income, decimal netTax, IReadOnlyList<SlabBand> slabs, TaxRules r)
        {
            if (netTax <= 0 || r.SurchargeTiers.Count == 0) return 0;
            var tiers = r.SurchargeTiers.OrderBy(t => t.Above).ToList();
            var tier = tiers.LastOrDefault(t => income > t.Above);
            if (tier == null) return 0;

            var surcharge = R(netTax * tier.RatePercent / 100m);

            // Marginal relief: tax + surcharge may not exceed (tax at the threshold incl. the lower tier's surcharge) + income above the threshold.
            var prevRate = tiers.LastOrDefault(t => t.Above < tier.Above)?.RatePercent ?? 0m;
            var taxAtThreshold = SlabTax(tier.Above, slabs);
            var netAtThreshold = taxAtThreshold - Rebate(tier.Above, taxAtThreshold, r);
            var allowed = netAtThreshold * (1m + prevRate / 100m) + (income - tier.Above);
            if (netTax + surcharge > allowed) surcharge = Math.Max(0m, R(allowed - netTax));
            return surcharge;
        }
    }
}
