using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;

namespace Domain.Entities
{
    public static class PtMethods
    {
        public const string Fixed = "Fixed";
        public const string StateWise = "StateWise";
        public const string NotApplicable = "NotApplicable";
    }

    public static class PtFrequencies
    {
        public const string Monthly = "Monthly";
        public const string HalfYearly = "HalfYearly";
        public const string Annual = "Annual";
    }

    /// <summary>One effective-dated Professional Tax rule set for a state (reuses the State master).</summary>
    public class ProfessionalTaxStateRule : BaseEntity
    {
        [Required] public string StateId { get; set; } = "";
        [MaxLength(10)] public string? StateCode { get; set; }
        [Required, MaxLength(150)] public string RuleName { get; set; } = "";
        public DateTime EffectiveFrom { get; set; }
        public DateTime? EffectiveTo { get; set; }
        public int Version { get; set; } = 1;

        /// <summary>Which salary figure the state's slabs are tested against: Gross (default) or Basic.</summary>
        [MaxLength(20)] public string SalaryBasis { get; set; } = "Gross";

        [MaxLength(300)] public string? Source { get; set; }   // notification / act reference

        public virtual ICollection<ProfessionalTaxSlab> Slabs { get; set; } = new List<ProfessionalTaxSlab>();
        public override string GetSequencePrefix() => "PTR";
    }

    public class ProfessionalTaxSlab : BaseEntity
    {
        [Required] public string RuleId { get; set; } = "";
        public virtual ProfessionalTaxStateRule? Rule { get; set; }

        /// <summary>Slab applies when salary &gt;= MinimumSalary and (MaximumSalary is null or salary &lt;= MaximumSalary).</summary>
        public decimal MinimumSalary { get; set; }
        public decimal? MaximumSalary { get; set; }

        /// <summary>null / "All" = any gender; otherwise "Male" / "Female" / "Other".</summary>
        [MaxLength(10)] public string? ApplicableGender { get; set; }

        public decimal TaxAmount { get; set; }

        [MaxLength(20)] public string CollectionFrequency { get; set; } = PtFrequencies.Monthly;

        /// <summary>Monthly: month that takes SpecialMonthAmount (e.g. 2 = February). HalfYearly/Annual: first collection month.</summary>
        public int? SpecialMonth { get; set; }
        public decimal? SpecialMonthAmount { get; set; }

        public DateTime? EffectiveFrom { get; set; }
        public DateTime? EffectiveTo { get; set; }

        public override string GetSequencePrefix() => "PTS";
    }

    /// <summary>Employer PT registration: maps a branch (work location) to the state whose PT applies, effective-dated.</summary>
    public class ProfessionalTaxRegistration : BaseEntity
    {
        [Required] public string BranchId { get; set; } = "";
        [Required] public string StateId { get; set; } = "";
        [MaxLength(50)] public string? RegistrationNumber { get; set; }
        public DateTime EffectiveFrom { get; set; }
        public DateTime? EffectiveTo { get; set; }
        public override string GetSequencePrefix() => "PTG";
    }

    /// <summary>Why a particular PT amount was calculated (written when a CTC structure is saved).</summary>
    public class ProfessionalTaxCalculationAudit : BaseEntity
    {
        [Required] public string EmployeeId { get; set; } = "";
        [MaxLength(50)] public string? EmployeeCode { get; set; }
        public string? SalaryStructureId { get; set; }
        [MaxLength(20)] public string Method { get; set; } = PtMethods.StateWise;
        public string? StateId { get; set; }
        [MaxLength(100)] public string? StateName { get; set; }
        public string? RuleId { get; set; }
        public int RuleVersion { get; set; }
        public decimal ApplicableSalary { get; set; }
        [MaxLength(300)] public string? ApplicableSlab { get; set; }
        public DateTime PeriodStart { get; set; }
        public decimal CalculatedMonthlyPt { get; set; }
        public decimal CalculatedAnnualPt { get; set; }
        public DateTime CalculatedOn { get; set; } = DateTime.UtcNow;
        public string? CtcPolicyId { get; set; }
        public int CtcPolicyVersion { get; set; }
        public string? DetailsJson { get; set; }
        public override string GetSequencePrefix() => "PTA";
    }
}
