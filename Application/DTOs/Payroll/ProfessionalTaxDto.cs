using System;
using System.Collections.Generic;

namespace Application.DTOs.Payroll
{
    /// <summary>Everything the CTC screens show about the PT figure. Produced only by ProfessionalTaxCalculationService.</summary>
    public class CtcPtDetail
    {
        public string Method { get; set; } = "StateWise";
        public bool Applicable { get; set; }
        public string? StateId { get; set; }
        public string? StateName { get; set; }
        public string? StateCode { get; set; }
        public string? RuleId { get; set; }
        public string? RuleName { get; set; }
        public int RuleVersion { get; set; }
        public string SalaryBasis { get; set; } = "Gross";
        public decimal ApplicableSalary { get; set; }
        public string? ApplicableSlab { get; set; }
        public string? Frequency { get; set; }
        /// <summary>Amount due in the calculation month (0 in a non-collection month).</summary>
        public decimal PeriodAmount { get; set; }
        /// <summary>The figure used as monthly PT in the structure (regular month amount, or annual / 12 for half-yearly / annual collection).</summary>
        public decimal MonthlyAmount { get; set; }
        /// <summary>Sum over the 12 months of the financial year starting April of the period.</summary>
        public decimal AnnualAmount { get; set; }
        public DateTime PeriodStart { get; set; }
        public string? Explanation { get; set; }
        public List<string> Errors { get; set; } = new();
        public List<string> Warnings { get; set; } = new();
    }
}
