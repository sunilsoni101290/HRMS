using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;

namespace Domain.Entities
{
    // A reusable salary "master" (e.g. "Software Developer", "Accountant") -
    // NOT tied to any one employee. Applying it to employees (bulk or
    // single) creates/updates their per-employee SalaryStructure records
    // (see SalaryStructure.cs) by copying this template's component/amount
    // lines - it never assigns salary by itself. Updating a template later
    // does NOT retroactively change any employee who was already applied
    // from it (SalaryStructure rows are a point-in-time copy, not a live
    // reference) - see SalaryStructure.SourceTemplateId's remarks for why.
    //
    // Multiple structures: any number of templates may be Active at the
    // same time (there is deliberately NO unique/filtered index on
    // Status/IsActive). Only Code is unique (per tenant, among
    // non-deleted rows).
    public class SalaryTemplate : BaseEntity
    {
        [Required, MaxLength(150)]
        public string Name { get; set; }

        // Unique business key (per tenant, non-deleted). Always filled by
        // SalaryTemplateService; nullable here only so rows that pre-date
        // the column can be loaded before 07-SalaryStructure-MultiStructure.sql
        // back-fills them.
        [MaxLength(50)]
        public string? Code { get; set; }

        [MaxLength(500)]
        public string? Description { get; set; }

        // Management / Executive / Staff / Worker / Trainee / Intern /
        // Stipend / Department / Custom (see SalaryTemplateTypes).
        [Required, MaxLength(30)]
        public string SalaryType { get; set; } = SalaryTemplateTypes.Custom;

        // Optional for most types, required when SalaryType = Department.
        public string? DepartmentId { get; set; }
        public Department? Department { get; set; }

        // Optional link to the approved CTC policy that carries this
        // structure's PF / ESI / PT / deduction configuration. Purely a
        // reference - it never changes how CTC or payroll calculates.
        public string? CtcSalaryPolicyId { get; set; }
        public CtcSalaryPolicy? CtcSalaryPolicy { get; set; }

        // Informational default only - the actual effective date used when
        // applying this template to employees is chosen (and can be
        // overridden) on the Assign screen, since the same template is
        // typically applied to different employees on different dates.
        public DateTime EffectiveFrom { get; set; }

        // After this date the structure can no longer be applied to new
        // assignments. Existing assignments are never touched.
        public DateTime? EffectiveTo { get; set; }

        // Draft -> Active (needs SalaryTemplate Approve) -> Inactive /
        // Archived. IsActive (BaseEntity) always mirrors Status == Active so
        // every existing "IsActive" filter keeps working.
        [Required, MaxLength(20)]
        public string Status { get; set; } = SalaryTemplateStatuses.Draft;

        // Bumped on every edit; the previous state is kept in
        // SalaryTemplateVersion. Assignments remember the version they were
        // copied from (SalaryStructure.SourceTemplateVersion).
        public int Version { get; set; } = 1;

        // When false, Assign refuses per-employee amount overrides.
        public bool AllowEmployeeOverride { get; set; } = true;

        public string? ApprovedBy { get; set; }
        public DateTime? ApprovedOn { get; set; }

        public ICollection<SalaryTemplateDetail> Details { get; set; }
        public override string GetSequencePrefix() => "ST";
    }

    public class SalaryTemplateDetail : BaseEntity
    {
        public string SalaryTemplateId { get; set; }
        public SalaryTemplate SalaryTemplate { get; set; }

        public string SalaryComponentId { get; set; }
        public SalaryComponent SalaryComponent { get; set; }

        public decimal Amount { get; set; }

        // 1 = Fixed (only supported value today - every existing
        // SalaryComponent-based amount in this codebase, template or
        // employee-assignment, is a flat fixed amount). Kept as its own
        // column rather than hardcoded so a future Percentage-of-Basic
        // style calculation can be added without another migration.
        public int CalculationType { get; set; } = 1;

        public override string GetSequencePrefix() => "STD";
    }

    public static class SalaryTemplateStatuses
    {
        public const string Draft = "Draft";
        public const string Active = "Active";
        public const string Inactive = "Inactive";
        public const string Archived = "Archived";

        public static readonly string[] All = { Draft, Active, Inactive, Archived };
    }

    public static class SalaryTemplateTypes
    {
        public const string Management = "Management";
        public const string Executive = "Executive";
        public const string Staff = "Staff";
        public const string Worker = "Worker";
        public const string Trainee = "Trainee";
        public const string Intern = "Intern";
        public const string Stipend = "Stipend";
        public const string Department = "Department";
        public const string Custom = "Custom";

        public static readonly string[] All =
            { Management, Executive, Staff, Worker, Trainee, Intern, Stipend, Department, Custom };
    }
}
