using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.Text;
using static Domain.Enums.EnumExtensions;

namespace Domain.Entities
{
    public class SalaryComponent : BaseEntity
    {
        [Required, MaxLength(100)]
        public string Name { get; set; }   // Basic, HRA, Bonus

        [Required, MaxLength(50)]
        public string Code { get; set; }   // BASIC, HRA

        public SalaryComponentType ComponentType { get; set; } // Earning / Deduction

        public bool IsTaxable { get; set; } = false;
        public bool IsPFApplicable { get; set; } = false;
        public bool IsESICApplicable { get; set; } = false;

        // ---- Advanced CTC component master (all optional; defaults keep every existing component behaving as before) ----
        /// <summary>0 = legacy (derived from ComponentType), 1 Earning, 2 Employee deduction, 3 Employer contribution, 4 CTC provision.
        /// 3 and 4 are never payroll lines (never copied into SalaryDetail) and are hidden from the salary-line pickers.</summary>
        public int ComponentCategory { get; set; } = 0;
        /// <summary>1 Fixed, 2 Percentage, 3 % of Basic, 4 % of CTC, 5 % of Gross, 6 Balance, 7 Formula.</summary>
        public int CalculationMethod { get; set; } = 1;
        public decimal? DefaultValue { get; set; }          // amount, or percent for methods 2-5
        public decimal? MinAmount { get; set; }
        public decimal? MaxAmount { get; set; }
        [MaxLength(300)] public string? Formula { get; set; }   // safe expression (SafeFormula), never executed as code
        public bool IncludeInGross { get; set; } = true;
        public bool IncludeInCtc { get; set; } = true;
        public bool IsPfWage { get; set; } = false;
        public bool IsEsiWage { get; set; } = false;
        public bool IsGratuityWage { get; set; } = false;
        public bool IsBonusWage { get; set; } = false;
        public bool ShowOnPayslip { get; set; } = true;
        public bool IsProratable { get; set; } = true;
        /// <summary>0 none, 1 nearest rupee, 2 round up, 3 round down.</summary>
        public int RoundingMode { get; set; } = 0;
        public int SortOrder { get; set; } = 0;
        public DateTime? EffectiveFrom { get; set; }
        public DateTime? EffectiveTo { get; set; }
        public override string GetSequencePrefix() => "SC";
    }
}
