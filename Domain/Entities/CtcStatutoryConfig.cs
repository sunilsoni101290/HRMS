using System;
using System.ComponentModel.DataAnnotations;

namespace Domain.Entities
{
    /// <summary>
    /// Effective-dated statutory + structure configuration used by CtcStatutoryEngine.
    /// One row = one set of rules for (tenant, work state) from EffectiveFrom. Values are DATA, never code:
    /// when a law/notification changes, add a new row with a new EffectiveFrom (rows are never edited once Approved).
    /// UNITS: every *Pct* / *Rate* field is stored as a PERCENT (12 = 12%, 0.75 = 0.75%); the service divides by 100 for the engine.
    /// Initial values come from Prosaec_Salary_Structure_2026.xlsx (Settings sheet) and must be confirmed by a labour-law consultant.
    /// </summary>
    public class CtcStatutoryConfig : BaseEntity
    {
        [Required, MaxLength(120)] public string Name { get; set; } = "";
        [MaxLength(60)] public string? StateName { get; set; }          // work state, e.g. Haryana
        public DateTime EffectiveFrom { get; set; }
        public DateTime? EffectiveTo { get; set; }
        public int ConfigStatus { get; set; } = 1;                      // 1 Draft, 2 Approved, 3 Inactive
        [MaxLength(200)] public string? SourceNote { get; set; }
        public string? ApprovedBy { get; set; }
        public DateTime? ApprovedOn { get; set; }
        [MaxLength(500)] public string? ApprovalRemarks { get; set; }

        // Minimum wage by skill category (monthly)
        public decimal MinWageUnskilled { get; set; }
        public decimal MinWageSemiSkilled { get; set; }
        public decimal MinWageSkilled { get; set; }
        public decimal MinWageHighlySkilled { get; set; }

        // Structure rules
        public decimal BasicPctOfCtc { get; set; } = 50m;               // minimum 50 (Code on Wages)
        public decimal HraPctOfBasic { get; set; } = 40m;
        public decimal ConveyancePctOfBasic { get; set; } = 10m;
        public decimal MedicalBelowThreshold { get; set; } = 1250m;
        public decimal MedicalOtherwise { get; set; } = 2000m;
        public decimal MedicalCtcThreshold { get; set; } = 30000m;
        [MaxLength(20)] public string WageBase { get; set; } = "CodeWages";   // CodeWages | BasicOnly
        public int FixedDivisor { get; set; } = 31;                     // LOP divisor (PayrollPolicy)

        // PF
        public decimal PfWageCeiling { get; set; }
        public decimal EmployeePfRate { get; set; }
        public decimal EmployerPfRate { get; set; }
        public decimal EpsRate { get; set; }
        public decimal EdliRate { get; set; }
        public decimal PfAdminRate { get; set; }
        public bool IncludeEdliAdminInCtc { get; set; }

        // ESI
        public decimal EsiWageCeiling { get; set; }
        public decimal EsiWageCeilingDisabled { get; set; }
        public decimal EmployeeEsiRate { get; set; }
        public decimal EmployerEsiRate { get; set; }

        // LWF / PT
        public bool LwfApplicable { get; set; }
        public decimal LwfEmployeeRate { get; set; }
        public decimal LwfEmployeeCap { get; set; }
        public decimal LwfEmployerMultiple { get; set; } = 2m;
        public decimal ProfessionalTaxMonthly { get; set; }             // 0 where the state levies none

        // Gratuity / Bonus / OT
        public bool IncludeGratuityInCtc { get; set; }
        public decimal GratuityDays { get; set; } = 15m;
        public decimal GratuityDivisor { get; set; } = 26m;
        public bool IncludeBonusInCtc { get; set; }
        public decimal BonusEligibilityLimit { get; set; }
        public decimal BonusCalcFloor { get; set; }
        public decimal BonusRate { get; set; }
        public decimal OvertimeMultiplier { get; set; } = 2m;
        public decimal OvertimeHoursPerMonth { get; set; } = 208m;

        public override string GetSequencePrefix() => "CSC";
    }
}
