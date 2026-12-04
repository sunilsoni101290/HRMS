using Application.DTOs.Payroll;
using Application.Interfaces.Payroll;
using Domain.Entities;
using Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace Application.Services.PayrollService
{
    /// <summary>
    /// Pure slab logic - no database, no I/O - so it can be unit tested with verified statutory fixtures.
    /// All amounts come from ProfessionalTaxSlab rows; nothing is hardcoded here.
    /// </summary>
    public static class ProfessionalTaxEvaluator
    {
        private static bool GenderMatches(string? slabGender, string? employeeGender)
        {
            if (string.IsNullOrWhiteSpace(slabGender) || slabGender.Equals("All", StringComparison.OrdinalIgnoreCase)) return true;
            return !string.IsNullOrWhiteSpace(employeeGender) && slabGender.Trim().Equals(employeeGender.Trim(), StringComparison.OrdinalIgnoreCase);
        }

        public static ProfessionalTaxSlab? FindSlab(IEnumerable<ProfessionalTaxSlab> slabs, decimal salary, string? gender, DateTime period)
        {
            var matches = slabs
                .Where(s => !s.IsDeleted && s.IsActive
                            && (s.EffectiveFrom == null || s.EffectiveFrom.Value.Date <= period.Date)
                            && (s.EffectiveTo == null || s.EffectiveTo.Value.Date >= period.Date)
                            && salary >= s.MinimumSalary && (s.MaximumSalary == null || salary <= s.MaximumSalary)
                            && GenderMatches(s.ApplicableGender, gender))
                .ToList();
            if (matches.Count == 0) return null;
            bool Specific(ProfessionalTaxSlab s) => !string.IsNullOrWhiteSpace(s.ApplicableGender) && !s.ApplicableGender!.Equals("All", StringComparison.OrdinalIgnoreCase);
            return matches.OrderByDescending(Specific).ThenByDescending(s => s.MinimumSalary).First();
        }

        public static IReadOnlyList<int> CollectionMonths(ProfessionalTaxSlab s)
        {
            switch (s.CollectionFrequency)
            {
                case PtFrequencies.HalfYearly:
                    if (s.SpecialMonth is null or < 1 or > 12) return Array.Empty<int>();
                    return new[] { s.SpecialMonth.Value, ((s.SpecialMonth.Value - 1 + 6) % 12) + 1 };
                case PtFrequencies.Annual:
                    if (s.SpecialMonth is null or < 1 or > 12) return Array.Empty<int>();
                    return new[] { s.SpecialMonth.Value };
                default:
                    return Enumerable.Range(1, 12).ToArray();
            }
        }

        public static bool IsConfigured(ProfessionalTaxSlab s)
            => s.CollectionFrequency == PtFrequencies.Monthly || CollectionMonths(s).Count > 0;

        /// <summary>Amount deducted in the given calendar month (0 when the slab does not collect in that month).</summary>
        public static decimal AmountForMonth(ProfessionalTaxSlab s, int month)
        {
            if (!CollectionMonths(s).Contains(month)) return 0m;
            if (s.CollectionFrequency == PtFrequencies.Monthly && s.SpecialMonth == month && s.SpecialMonthAmount.HasValue)
                return s.SpecialMonthAmount.Value;
            return s.TaxAmount;
        }

        /// <summary>Total over the 12 months of the financial year (April..March).</summary>
        public static decimal AnnualTotal(ProfessionalTaxSlab s)
            => Enumerable.Range(0, 12).Sum(i => AmountForMonth(s, ((3 + i) % 12) + 1));

        /// <summary>The figure shown as "monthly PT": the regular-month amount, or annual/12 when collection is half-yearly / annual.</summary>
        public static decimal MonthlyFigure(ProfessionalTaxSlab s)
            => s.CollectionFrequency == PtFrequencies.Monthly ? s.TaxAmount : Math.Round(AnnualTotal(s) / 12m, 2, MidpointRounding.AwayFromZero);

        public static string Describe(ProfessionalTaxSlab s)
        {
            var range = s.MaximumSalary.HasValue ? $"{s.MinimumSalary:N0} - {s.MaximumSalary:N0}" : $"above {s.MinimumSalary:N0}";
            var g = string.IsNullOrWhiteSpace(s.ApplicableGender) || s.ApplicableGender!.Equals("All", StringComparison.OrdinalIgnoreCase) ? "" : $" ({s.ApplicableGender})";
            return $"Salary {range}{g}: {s.TaxAmount:N2} {s.CollectionFrequency.ToLowerInvariant()}";
        }
    }

    public class ProfessionalTaxCalculationService : IProfessionalTaxCalculationService
    {
        private readonly ApplicationDbContext _db;
        public ProfessionalTaxCalculationService(ApplicationDbContext db) => _db = db;

        private static decimal R(decimal v) => Math.Round(v, 2, MidpointRounding.AwayFromZero);

        public async Task<CtcPtDetail> CalculateProfessionalTaxAsync(string employeeId, decimal applicableSalary, DateTime payrollPeriod, string? ctcSalaryPolicyId, string? tenantId = null)
        {
            string method = PtMethods.StateWise; decimal fixedAmt = 0m;
            if (!string.IsNullOrWhiteSpace(ctcSalaryPolicyId))
            {
                var pol = await _db.CtcSalaryPolicies.AsNoTracking().Where(p => p.Id == ctcSalaryPolicyId)
                    .Select(p => new { p.PtMethod, p.FixedPtMonthly }).FirstOrDefaultAsync();
                if (pol != null) { method = pol.PtMethod; fixedAmt = pol.FixedPtMonthly; }
            }
            return await CalculateAsync(employeeId, applicableSalary, payrollPeriod, method, fixedAmt, tenantId);
        }

        public async Task<CtcPtDetail> CalculateAsync(string? employeeId, decimal applicableSalary, DateTime payrollPeriod, string method, decimal fixedMonthly, string? tenantId)
        {
            var period = new DateTime(payrollPeriod.Year, payrollPeriod.Month, 1);
            var d = new CtcPtDetail { Method = method, PeriodStart = period, ApplicableSalary = R(applicableSalary) };

            if (method == PtMethods.NotApplicable)
            {
                d.Explanation = "Professional Tax is set to Not Applicable in the CTC policy.";
                return d;
            }

            if (method == PtMethods.Fixed)
            {
                d.Applicable = fixedMonthly > 0;
                d.Frequency = PtFrequencies.Monthly;
                d.PeriodAmount = d.MonthlyAmount = R(fixedMonthly);
                d.AnnualAmount = R(fixedMonthly * 12m);
                d.Explanation = "Fixed Professional Tax amount from the CTC policy (not state wise).";
                return d;
            }

            // ---- State wise automatic ----
            if (string.IsNullOrWhiteSpace(employeeId))
            {
                d.Warnings.Add("Select an employee to calculate state-wise Professional Tax.");
                d.Explanation = "State-wise PT needs the employee's work location.";
                return d;
            }

            var emp = await _db.Employees.AsNoTracking().Where(e => e.Id == employeeId)
                .Select(e => new { e.EmployeeCode, e.BranchId, e.Gender }).FirstOrDefaultAsync();
            if (emp == null) { d.Errors.Add("Employee not found."); return d; }
            if (string.IsNullOrWhiteSpace(emp.BranchId))
            {
                d.Errors.Add("The employee has no work location (branch). Assign a branch before calculating state-wise Professional Tax.");
                return d;
            }

            // Work location -> PT registration (explicit mapping) -> otherwise the branch's state.
            var regs = _db.ProfessionalTaxRegistrations.AsNoTracking()
                .Where(r => !r.IsDeleted && r.IsActive && r.BranchId == emp.BranchId
                            && r.EffectiveFrom <= period && (r.EffectiveTo == null || r.EffectiveTo >= period));
            if (!string.IsNullOrEmpty(tenantId)) regs = regs.Where(r => r.TenantId == tenantId);
            var regList = await regs.ToListAsync();

            string? stateId;
            if (regList.Select(r => r.StateId).Distinct().Count() > 1)
            {
                d.Errors.Add("Conflicting Professional Tax registrations exist for this work location in the selected period. Keep only one active registration.");
                return d;
            }
            if (regList.Count > 0) stateId = regList[0].StateId;
            else
            {
                stateId = await _db.Branches.AsNoTracking().Where(b => b.Id == emp.BranchId).Select(b => b.StateId).FirstOrDefaultAsync();
                if (string.IsNullOrWhiteSpace(stateId))
                {
                    d.Errors.Add("The employee's work location has no state. Set the branch state or add a Professional Tax registration for it.");
                    return d;
                }
            }

            var st = await _db.States.AsNoTracking().Where(s => s.Id == stateId).Select(s => new { s.Name, s.Code }).FirstOrDefaultAsync();
            d.StateId = stateId; d.StateName = st?.Name ?? stateId; d.StateCode = st?.Code;

            var rq = _db.ProfessionalTaxStateRules.AsNoTracking().Include(r => r.Slabs)
                .Where(r => !r.IsDeleted && r.IsActive && r.StateId == stateId && r.EffectiveFrom <= period
                            && (r.EffectiveTo == null || r.EffectiveTo >= period));
            if (!string.IsNullOrEmpty(tenantId)) rq = rq.Where(r => r.TenantId == tenantId);
            var rule = await rq.OrderByDescending(r => r.EffectiveFrom).ThenByDescending(r => r.Version).FirstOrDefaultAsync();

            if (rule == null)
            {
                d.Warnings.Add($"No active Professional Tax rule for {d.StateName} in {period:MMM yyyy}. PT is treated as not applicable - add a rule if the state levies PT.");
                d.Explanation = $"{d.StateName}: no PT rule configured for {period:MMM yyyy}.";
                return d;
            }

            d.RuleId = rule.Id; d.RuleName = rule.RuleName; d.RuleVersion = rule.Version; d.SalaryBasis = rule.SalaryBasis;
            var slab = ProfessionalTaxEvaluator.FindSlab(rule.Slabs, d.ApplicableSalary, emp.Gender.ToString(), period);
            if (slab == null)
            {
                d.Warnings.Add($"No PT slab matches salary {d.ApplicableSalary:N2} for this employee in {d.StateName}. PT is 0.");
                d.Explanation = $"{d.StateName} ({rule.RuleName}): no slab matched.";
                return d;
            }
            if (!ProfessionalTaxEvaluator.IsConfigured(slab))
            {
                d.Errors.Add($"The PT slab ({ProfessionalTaxEvaluator.Describe(slab)}) has no collection month configured.");
                return d;
            }

            d.Applicable = slab.TaxAmount > 0 || (slab.SpecialMonthAmount ?? 0m) > 0;
            d.ApplicableSlab = ProfessionalTaxEvaluator.Describe(slab);
            d.Frequency = slab.CollectionFrequency;
            d.PeriodAmount = R(ProfessionalTaxEvaluator.AmountForMonth(slab, period.Month));
            d.MonthlyAmount = R(ProfessionalTaxEvaluator.MonthlyFigure(slab));
            d.AnnualAmount = R(ProfessionalTaxEvaluator.AnnualTotal(slab));
            d.Explanation = $"{d.StateName} - {rule.RuleName} (v{rule.Version}, from {rule.EffectiveFrom:dd-MMM-yyyy}). {d.SalaryBasis} salary {d.ApplicableSalary:N2} falls in: {d.ApplicableSlab}."
                + (slab.CollectionFrequency == PtFrequencies.Monthly && slab.SpecialMonthAmount.HasValue
                    ? $" Month {slab.SpecialMonth}: {slab.SpecialMonthAmount:N2}. Annual total {d.AnnualAmount:N2}."
                    : slab.CollectionFrequency != PtFrequencies.Monthly
                        ? $" Collected {slab.CollectionFrequency.ToLowerInvariant()} (month(s) {string.Join(", ", ProfessionalTaxEvaluator.CollectionMonths(slab))}); shown monthly as annual {d.AnnualAmount:N2} / 12."
                        : $" Annual total {d.AnnualAmount:N2}.");
            return d;
        }
    }
}
