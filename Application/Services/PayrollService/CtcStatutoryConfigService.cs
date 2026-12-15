using Application.DTOs.Payroll;
using Application.Interfaces.Payroll;
using Application.Services.Taxation;
using Domain.Entities;
using Infrastructure;
using Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace Application.Services.PayrollService
{
    /// <summary>Effective-dated statutory configuration: CRUD + approval + resolution for CtcStatutoryEngine.</summary>
    public class CtcStatutoryConfigService : ICtcStatutoryConfigService
    {
        public const int Draft = 1, Approved = 2, Inactive = 3;
        private readonly ApplicationDbContext _context;
        public CtcStatutoryConfigService(ApplicationDbContext context) => _context = context;

        static string StatusText(CtcStatutoryConfig e, DateTime today) => e.ConfigStatus switch
        {
            Draft => "Draft",
            Inactive => "Inactive",
            _ => e.EffectiveFrom.Date <= today && (e.EffectiveTo == null || e.EffectiveTo.Value.Date >= today) ? "Active"
                 : e.EffectiveFrom.Date > today ? "Scheduled" : "Expired"
        };

        static void CopyProps(object from, object to)
        {
            var dst = to.GetType().GetProperties().Where(p => p.CanWrite).ToDictionary(p => p.Name);
            foreach (var s in from.GetType().GetProperties())
                if (dst.TryGetValue(s.Name, out var d) && d.PropertyType == s.PropertyType && s.CanRead)
                    d.SetValue(to, s.GetValue(from));
        }

        CtcStatutoryConfigDto ToDto(CtcStatutoryConfig e)
        {
            var d = new CtcStatutoryConfigDto(); CopyProps(e, d);
            d.StatusText = StatusText(e, DateTime.Today); return d;
        }

        public async Task<List<CtcStatutoryConfigDto>> GetAllAsync()
        {
            var list = await _context.CtcStatutoryConfigs.Where(x => !x.IsDeleted)
                .OrderBy(x => x.StateName).ThenByDescending(x => x.EffectiveFrom).ToListAsync();
            return list.Select(ToDto).ToList();
        }

        public async Task<CtcStatutoryConfigDto?> GetAsync(string id)
        {
            var e = await _context.CtcStatutoryConfigs.FirstOrDefaultAsync(x => x.Id == id && !x.IsDeleted);
            return e == null ? null : ToDto(e);
        }

        public List<string> Validate(CtcStatutoryConfigDto d)
        {
            var e = new List<string>();
            if (string.IsNullOrWhiteSpace(d.Name)) e.Add("Name is required.");
            if (d.MinWageUnskilled <= 0 || d.MinWageSemiSkilled <= 0 || d.MinWageSkilled <= 0 || d.MinWageHighlySkilled <= 0)
                e.Add("Minimum wage is required for every skill category.");
            if (d.BasicPctOfCtc < 50m || d.BasicPctOfCtc > 100m) e.Add("Basic must be between 50% and 100% of CTC (wage definition).");
            if (d.HraPctOfBasic < 0 || d.ConveyancePctOfBasic < 0) e.Add("HRA and Conveyance percentages cannot be negative.");
            if (d.WageBase != "CodeWages" && d.WageBase != "BasicOnly") e.Add("Wage base must be CodeWages or BasicOnly.");
            if (d.FixedDivisor <= 0 || d.FixedDivisor > 31) e.Add("Fixed divisor must be between 1 and 31.");
            if (d.PfWageCeiling <= 0) e.Add("PF wage ceiling is required.");
            if (d.EsiWageCeiling <= 0 || d.EsiWageCeilingDisabled < d.EsiWageCeiling) e.Add("ESI ceilings are invalid (disability ceiling must be >= normal ceiling).");
            if (d.GratuityDivisor <= 0) e.Add("Gratuity divisor must be greater than zero.");
            if (d.OvertimeHoursPerMonth <= 0) e.Add("Overtime hours per month must be greater than zero.");
            foreach (var (n, v) in new[] { ("Employee PF", d.EmployeePfRate), ("Employer PF", d.EmployerPfRate), ("EPS", d.EpsRate), ("EDLI", d.EdliRate),
                ("PF admin", d.PfAdminRate), ("Employee ESI", d.EmployeeEsiRate), ("Employer ESI", d.EmployerEsiRate), ("LWF", d.LwfEmployeeRate), ("Bonus", d.BonusRate) })
                if (v < 0 || v > 100) e.Add($"{n} rate must be between 0 and 100 (percent).");
            if (d.EpsRate > d.EmployerPfRate) e.Add("EPS rate cannot exceed the employer PF rate.");
            if (d.ProfessionalTaxMonthly < 0) e.Add("Professional Tax cannot be negative.");
            if (d.EffectiveTo != null && d.EffectiveTo.Value.Date < d.EffectiveFrom.Date) e.Add("Effective To cannot be before Effective From.");
            return e;
        }

        public async Task<string> SaveAsync(CtcStatutoryConfigDto d)
        {
            var errs = Validate(d);
            if (errs.Count > 0) throw new InvalidOperationException(string.Join(" ", errs));
            if (string.IsNullOrEmpty(d.Id))
            {
                var e = new CtcStatutoryConfig { Id = IDManager.GetNewId(new CtcStatutoryConfig()), TenantId = d.TenantId, CreatedBy = d.CreatedBy ?? "", ConfigStatus = Draft };
                var newId = e.Id; CopyProps(d, e); e.Id = newId; e.ConfigStatus = Draft; e.TenantId = d.TenantId; e.CreatedBy = d.CreatedBy ?? "";
                e.EffectiveFrom = d.EffectiveFrom.Date; e.EffectiveTo = null;
                e.ApprovedBy = null; e.ApprovedOn = null; e.ApprovalRemarks = null;
                await _context.CtcStatutoryConfigs.AddAsync(e);
                await _context.SaveChangesAsync();
                return e.Id;
            }
            var cur = await _context.CtcStatutoryConfigs.FirstOrDefaultAsync(x => x.Id == d.Id && !x.IsDeleted)
                      ?? throw new InvalidOperationException("Configuration not found.");
            if (cur.ConfigStatus != Draft)
                throw new InvalidOperationException("Only a Draft can be edited. Duplicate this configuration to create a new revision.");
            var keep = (cur.Id, cur.TenantId, cur.CreatedBy, cur.CreatedOn, cur.ConfigStatus);
            CopyProps(d, cur);
            (cur.Id, cur.TenantId, cur.CreatedBy, cur.CreatedOn, cur.ConfigStatus) = keep;
            cur.EffectiveFrom = d.EffectiveFrom.Date; cur.EffectiveTo = null;
            cur.ApprovedBy = null; cur.ApprovedOn = null; cur.ApprovalRemarks = null;
            cur.ModifiedBy = d.ModifiedBy; cur.ModifiedOn = DateTime.UtcNow;
            await _context.SaveChangesAsync();
            return cur.Id;
        }

        public async Task ApproveAsync(string id, string userId, string? remarks)
        {
            var e = await _context.CtcStatutoryConfigs.FirstOrDefaultAsync(x => x.Id == id && !x.IsDeleted)
                    ?? throw new InvalidOperationException("Configuration not found.");
            if (e.ConfigStatus != Draft) throw new InvalidOperationException("Only a Draft can be approved.");
            var errs = Validate(ToDto(e));
            if (errs.Count > 0) throw new InvalidOperationException(string.Join(" ", errs));

            var from = e.EffectiveFrom.Date;
            var peers = await _context.CtcStatutoryConfigs
                .Where(x => !x.IsDeleted && x.Id != e.Id && x.ConfigStatus == Approved && x.TenantId == e.TenantId && x.StateName == e.StateName).ToListAsync();
            if (peers.Any(x => x.EffectiveFrom.Date >= from))
                throw new InvalidOperationException("An approved configuration already exists with the same or a later effective date for this state. Use a later Effective From.");
            foreach (var p in peers.Where(x => x.EffectiveTo == null || x.EffectiveTo.Value.Date >= from))
                p.EffectiveTo = from.AddDays(-1);      // values untouched: history/payroll already run stay reproducible

            e.ConfigStatus = Approved; e.ApprovedBy = userId; e.ApprovedOn = DateTime.UtcNow; e.ApprovalRemarks = remarks;
            e.ModifiedBy = userId; e.ModifiedOn = DateTime.UtcNow;
            await _context.SaveChangesAsync();
        }

        public async Task DeactivateAsync(string id, string userId, string? remarks)
        {
            var e = await _context.CtcStatutoryConfigs.FirstOrDefaultAsync(x => x.Id == id && !x.IsDeleted)
                    ?? throw new InvalidOperationException("Configuration not found.");
            if (e.ConfigStatus != Approved) throw new InvalidOperationException("Only an approved configuration can be deactivated.");
            e.ConfigStatus = Inactive; e.ApprovalRemarks = remarks ?? e.ApprovalRemarks;
            e.ModifiedBy = userId; e.ModifiedOn = DateTime.UtcNow;
            await _context.SaveChangesAsync();
        }

        public async Task DeleteAsync(string id, string userId)
        {
            var e = await _context.CtcStatutoryConfigs.FirstOrDefaultAsync(x => x.Id == id && !x.IsDeleted)
                    ?? throw new InvalidOperationException("Configuration not found.");
            if (e.ConfigStatus == Approved)
                throw new InvalidOperationException($"'{e.Name}' is Approved and in use by the CTC engine. Deactivate it first, then delete.");
            e.ModifiedBy = userId; e.ModifiedOn = DateTime.UtcNow;
            _context.CtcStatutoryConfigs.Remove(e);   // converted to a soft delete + audit row by SoftDeleteProcessor
            await _context.SaveChangesAsync();
        }

        public async Task<string> DuplicateAsync(string id, string userId)
        {
            var src = await GetAsync(id) ?? throw new InvalidOperationException("Configuration not found.");
            var tenant = await _context.CtcStatutoryConfigs.Where(x => x.Id == id).Select(x => x.TenantId).FirstAsync();
            src.Id = null; src.TenantId = tenant; src.CreatedBy = userId; src.Name = src.Name + " (copy)";
            src.EffectiveFrom = DateTime.Today.Date; src.EffectiveTo = null;
            return await SaveAsync(src);
        }

        public static CtcStatutorySettings ToSettings(CtcStatutoryConfigDto d) => new()
        {
            ConfigName = d.Name, ConfigEffectiveFrom = d.EffectiveFrom, ConfigState = d.StateName,
            MinWageUnskilled = d.MinWageUnskilled, MinWageSemiSkilled = d.MinWageSemiSkilled, MinWageSkilled = d.MinWageSkilled, MinWageHighlySkilled = d.MinWageHighlySkilled,
            BasicPctOfCtc = d.BasicPctOfCtc / 100m, HraPctOfBasic = d.HraPctOfBasic / 100m, ConveyancePctOfBasic = d.ConveyancePctOfBasic / 100m,
            MedicalBelowThreshold = d.MedicalBelowThreshold, MedicalOtherwise = d.MedicalOtherwise, MedicalCtcThreshold = d.MedicalCtcThreshold,
            CodeWages = d.WageBase != "BasicOnly", FixedDivisor = d.FixedDivisor,
            PfWageCeiling = d.PfWageCeiling, EmployeePfRate = d.EmployeePfRate / 100m, EmployerPfRate = d.EmployerPfRate / 100m, EpsRate = d.EpsRate / 100m,
            EdliRate = d.EdliRate / 100m, PfAdminRate = d.PfAdminRate / 100m, IncludeEdliAdminInCtc = d.IncludeEdliAdminInCtc,
            EsiWageCeiling = d.EsiWageCeiling, EsiWageCeilingDisabled = d.EsiWageCeilingDisabled,
            EmployeeEsiRate = d.EmployeeEsiRate / 100m, EmployerEsiRate = d.EmployerEsiRate / 100m,
            LwfApplicable = d.LwfApplicable, LwfEmployeeRate = d.LwfEmployeeRate / 100m, LwfEmployeeCap = d.LwfEmployeeCap, LwfEmployerMultiple = d.LwfEmployerMultiple,
            ProfessionalTaxMonthly = d.ProfessionalTaxMonthly,
            IncludeGratuityInCtc = d.IncludeGratuityInCtc, GratuityDays = d.GratuityDays, GratuityDivisor = d.GratuityDivisor,
            IncludeBonusInCtc = d.IncludeBonusInCtc, BonusEligibilityLimit = d.BonusEligibilityLimit, BonusCalcFloor = d.BonusCalcFloor, BonusRate = d.BonusRate / 100m,
            OvertimeMultiplier = d.OvertimeMultiplier, OvertimeHoursPerMonth = d.OvertimeHoursPerMonth
        };

        public async Task<CtcStatutorySettings?> ResolveAsync(string? tenantId, string? stateName, DateTime asOf)
        {
            var day = asOf.Date;
            var q = _context.CtcStatutoryConfigs.Where(x => !x.IsDeleted && x.ConfigStatus == Approved && x.TenantId == tenantId
                        && x.EffectiveFrom <= day && (x.EffectiveTo == null || x.EffectiveTo >= day));
            var list = await q.ToListAsync();
            var hit = list.Where(x => !string.IsNullOrEmpty(stateName) && string.Equals(x.StateName, stateName, StringComparison.OrdinalIgnoreCase))
                          .OrderByDescending(x => x.EffectiveFrom).FirstOrDefault()
                      ?? list.Where(x => string.IsNullOrEmpty(x.StateName)).OrderByDescending(x => x.EffectiveFrom).FirstOrDefault();
            return hit == null ? null : ToSettings(ToDto(hit));
        }

        /// <summary>
        /// Monthly PT from the state's Professional Tax master (ProfessionalTaxStateRules + slabs) for the salary just
        /// calculated; null when the state has no active rule (caller keeps the flat config figure).
        /// Gender is unknown in a CTC plan: "All" slabs are used; if only gender-specific slabs match, the higher one is shown with a warning.
        /// </summary>
        private async Task<decimal?> StatePtMonthlyAsync(string? tenantId, string? stateName, DateTime asOf, CtcStatutoryResult r)
        {
            if (string.IsNullOrWhiteSpace(stateName)) return null;
            var period = new DateTime(asOf.Year, asOf.Month, 1);
            var name = stateName.Trim();
            var stateId = await _context.States.AsNoTracking().Where(x => x.Name == name).Select(x => x.Id).FirstOrDefaultAsync();
            if (stateId == null) return null;

            // 1) CTC Salary > Professional Tax Rules (flat monthly amount per state, effective-dated)
            var ctcRq = _context.CtcProfessionalTaxRules.AsNoTracking()
                .Where(x => !x.IsDeleted && x.IsActive && x.StateId == stateId && x.EffectiveFrom <= asOf);
            if (!string.IsNullOrEmpty(tenantId)) ctcRq = ctcRq.Where(x => x.TenantId == tenantId);
            var ctcRule = await ctcRq.OrderByDescending(x => x.EffectiveFrom).FirstOrDefaultAsync();
            if (ctcRule != null) return Math.Round(ctcRule.MonthlyAmount, 2, MidpointRounding.AwayFromZero);

            // 2) Fallback: state-wise slab master
            var rq = _context.ProfessionalTaxStateRules.AsNoTracking().Include(x => x.Slabs)
                .Where(x => !x.IsDeleted && x.IsActive && x.StateId == stateId && x.EffectiveFrom <= period
                            && (x.EffectiveTo == null || x.EffectiveTo >= period));
            if (!string.IsNullOrEmpty(tenantId)) rq = rq.Where(x => x.TenantId == tenantId);
            var rule = await rq.OrderByDescending(x => x.EffectiveFrom).ThenByDescending(x => x.Version).FirstOrDefaultAsync();
            if (rule == null) return null;

            decimal salary = string.Equals(rule.SalaryBasis, "Basic", StringComparison.OrdinalIgnoreCase) ? r.Get("BASIC") : r.Gross;
            var slab = ProfessionalTaxEvaluator.FindSlab(rule.Slabs, salary, null, period);
            if (slab == null)
            {
                var cands = new[] { "Male", "Female" }
                    .Select(g => ProfessionalTaxEvaluator.FindSlab(rule.Slabs, salary, g, period))
                    .Where(x => x != null && ProfessionalTaxEvaluator.IsConfigured(x!)).Select(x => x!).ToList();
                slab = cands.OrderByDescending(x => ProfessionalTaxEvaluator.MonthlyFigure(x)).FirstOrDefault();
                if (slab != null)
                    r.Warnings.Add($"{rule.RuleName}: PT depends on the employee's gender; the higher applicable slab is shown ({ProfessionalTaxEvaluator.Describe(slab)}).");
            }
            if (slab == null || !ProfessionalTaxEvaluator.IsConfigured(slab)) return 0m;
            return Math.Round(ProfessionalTaxEvaluator.MonthlyFigure(slab), 2, MidpointRounding.AwayFromZero);
        }

        public Task<CtcStatutoryResult> PreviewAsync(CtcStatutoryPreviewRequest r)
        {
            var errs = Validate(r.Config);
            if (errs.Count > 0) { var x = new CtcStatutoryResult(); x.Errors.AddRange(errs); return Task.FromResult(x); }
            return Task.FromResult(CtcStatutoryEngine.Calculate(ToSettings(r.Config), r.Input));
        }

        public async Task<CtcStatutoryResult> CalculateAsync(string? tenantId, string? stateName, DateTime asOf, CtcStatutoryInput input)
        {
            var s = await ResolveAsync(tenantId, stateName, asOf);
            if (s == null)
            {
                var r = new CtcStatutoryResult { CtcEntered = input.MonthlyCtc };
                r.Errors.Add("No approved statutory configuration is effective on " + asOf.ToString("dd-MMM-yyyy") + (string.IsNullOrEmpty(stateName) ? "" : " for " + stateName) + ".");
                return r;
            }
            input.PtMonthlyOverride = null;
            var result = CtcStatutoryEngine.Calculate(s, input);
            if (!result.Valid) return result;

            // Professional Tax: the flat figure on the statutory config is only a fallback. When the state has an active
            // rule in the Professional Tax master (state-wise slabs), the slab for the computed salary decides.
            var statePt = await StatePtMonthlyAsync(tenantId, stateName, asOf, result);
            if (statePt.HasValue && statePt.Value != s.ProfessionalTaxMonthly)
            {
                var warnings = result.Warnings.ToList();
                input.PtMonthlyOverride = statePt.Value;
                result = CtcStatutoryEngine.Calculate(s, input);
                foreach (var w in warnings) if (!result.Warnings.Contains(w)) result.Warnings.Add(w);
                if (!result.Valid) return result;
            }
            else if (!statePt.HasValue && s.ProfessionalTaxMonthly == 0 && !string.IsNullOrWhiteSpace(stateName))
                result.Warnings.Add("Professional Tax is 0: no active PT rule for " + stateName + " in the Professional Tax master and the statutory configuration has no flat PT.");

            if (input.TdsMonthly > 0)
            {
                result.TdsSource = "Manual"; result.TdsMonthly = input.TdsMonthly;
                return result;
            }
            if (!input.AutoTds || string.IsNullOrWhiteSpace(tenantId)) return result;

            try
            {
                var est = await EstimateTdsAsync(tenantId!, input.PayrollYear is > 0 && input.PayrollMonth is >= 1 and <= 12
                    ? new DateTime(input.PayrollYear.Value, input.PayrollMonth.Value, 1) : asOf, result);
                if (est == null)
                {
                    result.Warnings.Add("TDS not estimated: no Financial Year / Tax Slabs (New Regime) are configured for the payroll month.");
                    return result;
                }
                // Re-run so the TDS line, deductions and net figures include it.
                input.TdsMonthly = est.MonthlyTds;
                var again = CtcStatutoryEngine.Calculate(s, input);
                input.TdsMonthly = 0;
                again.TdsSource = "Estimated from CTC";
                again.TdsAnnualSalary = est.AnnualSalary; again.TdsEmployerPfTaxable = est.EmployerPfTaxable; again.TdsStandardDeduction = est.StandardDeduction;
                again.TdsTaxableIncome = est.Tax.TaxableIncome; again.TdsAnnualTax = est.Tax.AnnualTax; again.TdsMonthly = est.MonthlyTds;
                return again;
            }
            catch (System.Data.Common.DbException)
            {
                result.Warnings.Add("TDS not estimated: tax tables are not available (run docs/Taxation/02-TaxSettings.sql).");
                return result;
            }
        }

        // Same steps as the TDS sheet of Prosaec_Salary_Structure_2026.xlsx: (gross + bonus accrual) x 12, employer PF above 7.5 lakh taxable,
        // standard deduction, new regime slabs of the financial year containing the payroll month.
        private async Task<TdsEstimate?> EstimateTdsAsync(string tenantId, DateTime month, CtcStatutoryResult r)
        {
            var fy = await _context.FinancialYears.AsNoTracking()
                .Where(x => x.TenantId == tenantId && !x.IsDeleted && x.StartDate.Date <= month.Date && x.EndDate.Date >= month.Date)
                .FirstOrDefaultAsync();
            if (fy == null) return null;
            var slabs = await _context.TaxSlabs.AsNoTracking()
                .Where(x => x.FinancialYearId == fy.Id && x.Regime == Domain.Enums.EnumExtensions.TaxRegime.New && x.TenantId == tenantId && !x.IsDeleted)
                .OrderBy(x => x.MinIncome).ToListAsync();
            if (slabs.Count == 0) return null;
            var rules = await TaxRulesLoader.LoadAsync(_context, fy.Id, Domain.Enums.EnumExtensions.TaxRegime.New, tenantId);
            return IncomeTaxCalculator.EstimateFromCtc(r.Gross, r.Get("BONUS"), r.Get("EPF_ER") + r.Get("EPS_ER"),
                slabs.Select(x => new SlabBand(x.MinIncome, x.MaxIncome, x.RatePercent)).ToList(), rules);
        }
    }
}
