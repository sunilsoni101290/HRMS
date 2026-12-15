using System.ComponentModel.DataAnnotations;
using static Domain.Enums.EnumExtensions;

namespace Domain.Entities
{
    // Configurable income-tax PARAMETERS for one (FinancialYear, Regime): standard deduction, Section 87A
    // rebate, cess, surcharge tiers and Chapter VI-A caps. Slab rates stay in TaxSlab. One row per
    // (TenantId, FinancialYearId, Regime), so a Budget change = a new row for the new year and historical
    // years are never affected. If no row exists, TaxRules.Default(regime) is used as a safe fallback.
    public class TaxSetting : BaseEntity
    {
        [Required]
        public string FinancialYearId { get; set; }
        public virtual FinancialYear FinancialYear { get; set; }

        public TaxRegime Regime { get; set; }

        public decimal StandardDeduction { get; set; }

        // Section 87A: full rebate (capped at RebateMaxAmount) while taxable income <= RebateIncomeLimit.
        public decimal RebateIncomeLimit { get; set; }
        public decimal RebateMaxAmount { get; set; }
        // Just above the limit, tax payable cannot exceed the income earned over the limit.
        public bool RebateMarginalRelief { get; set; }

        // Health & Education Cess, in percent (4 = 4%).
        public decimal CessRatePercent { get; set; } = 4m;

        // JSON: [{"Above":5000000,"RatePercent":10},{"Above":10000000,"RatePercent":15}, ...]. Null/empty = no surcharge.
        public string? SurchargeTiersJson { get; set; }

        // Chapter VI-A caps (Old Regime only).
        public decimal Section80CCap { get; set; }
        public decimal Section80CCD1BCap { get; set; }
        public decimal Section80DCap { get; set; }
        public decimal Section24BCap { get; set; }

        public override string GetSequencePrefix() => "TST";
    }
}
