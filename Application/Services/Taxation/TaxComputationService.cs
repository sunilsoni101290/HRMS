using Application.DTOs.Taxation;
using Application.Interfaces.Taxation;
using Domain.Entities;
using Domain.Helper;
using Infrastructure;
using Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using static Domain.Enums.EnumExtensions;

namespace Application.Services.Taxation
{
    // Income Tax / TDS orchestration for Indian salaried employees. The FORMULA lives in IncomeTaxCalculator (pure, tested);
    // every rate/limit is DB-driven: slabs from TaxSlab, standard deduction / 87A / cess / surcharge tiers / Chapter VI-A caps
    // from TaxSetting (per FinancialYear + Regime). TaxRules.Default is only a fallback when no TaxSetting row exists yet.
    public class TaxComputationService : ITaxComputationService
    {
        private readonly ApplicationDbContext _context;

        public TaxComputationService(ApplicationDbContext context)
        {
            _context = context;
        }

        #region Compute

        public async Task<EmployeeTaxComputationDto> ComputeAsync(string employeeId, string financialYearId, string tenantId, string actingUserId)
        {
            if (!await HasPermissionAsync(actingUserId))
                throw new UnauthorizedAccessException("You are not authorized to compute Tax records.");

            return await ComputeCoreAsync(employeeId, financialYearId, tenantId, actingUserId);
        }

        public async Task<int> DeleteAsync(string employeeId, string financialYearId, string tenantId, string actingUserId)
        {
            if (!await HasPermissionAsync(actingUserId))
                throw new UnauthorizedAccessException("You are not authorized to delete Tax records.");

            var rows = await _context.EmployeeTaxComputations
                .Where(x => x.TenantId == tenantId && !x.IsDeleted && x.EmployeeId == employeeId && x.FinancialYearId == financialYearId)
                .ToListAsync();
            if (rows.Count == 0) throw new InvalidOperationException("Tax computation not found.");
            _context.EmployeeTaxComputations.RemoveRange(rows);   // becomes a soft delete + audit row
            await _context.SaveChangesAsync();
            return rows.Count;
        }

        public async Task<int> DeleteAllAsync(string financialYearId, string? departmentId, string tenantId, string actingUserId)
        {
            if (!await HasPermissionAsync(actingUserId))
                throw new UnauthorizedAccessException("You are not authorized to delete Tax records.");

            var query = _context.EmployeeTaxComputations
                .Where(x => x.TenantId == tenantId && !x.IsDeleted && x.FinancialYearId == financialYearId);
            if (!string.IsNullOrWhiteSpace(departmentId))
                query = query.Where(x => x.Employee.DepartmentId == departmentId);
            var rows = await query.ToListAsync();
            _context.EmployeeTaxComputations.RemoveRange(rows);
            await _context.SaveChangesAsync();
            return rows.Count;
        }

        public async Task<TaxComputeAllResultDto> ComputeAllAsync(string tenantId, string financialYearId, string? departmentId, string actingUserId)
        {
            if (!await HasPermissionAsync(actingUserId))
                throw new UnauthorizedAccessException("You are not authorized to compute Tax records.");

            var withStructure = _context.SalaryStructures.Where(s => !s.IsDeleted).Select(s => s.EmployeeId);
            var query = _context.Employees.AsNoTracking().Where(e => e.TenantId == tenantId && !e.IsDeleted && e.IsActive && withStructure.Contains(e.Id));
            if (!string.IsNullOrWhiteSpace(departmentId))
                query = query.Where(e => e.DepartmentId == departmentId);
            var ids = await query.Select(e => e.Id).ToListAsync();

            var result = new TaxComputeAllResultDto();
            foreach (var id in ids)
            {
                try
                {
                    await ComputeCoreAsync(id, financialYearId, tenantId, actingUserId);
                    result.Computed++;
                }
                catch (Exception ex)
                {
                    result.Failed++;
                    result.FirstError ??= ex.Message;
                    _context.ChangeTracker.Clear();
                }
            }
            return result;
        }

        // The computation itself, without the HR permission gate, so Payroll can trigger it for an employee that has no
        // computation yet (see GetMonthlyTdsAsync). Public callers must go through ComputeAsync.
        private async Task<EmployeeTaxComputationDto> ComputeCoreAsync(string employeeId, string financialYearId, string tenantId, string actingUserId)
        {
            var employee = await _context.Employees
                .FirstOrDefaultAsync(x => x.Id == employeeId && x.TenantId == tenantId && !x.IsDeleted);

            if (employee == null)
                throw new Exception("Employee not found.");

            var financialYear = await _context.FinancialYears
                .FirstOrDefaultAsync(x => x.Id == financialYearId && x.TenantId == tenantId && !x.IsDeleted);

            if (financialYear == null)
                throw new Exception("Financial Year not found.");

            // Verified declaration only - a Draft/Submitted/Rejected
            // declaration must never influence an actual TDS figure. No
            // declaration on file defaults to New Regime with zero
            // deductions, matching the Income Tax Act's own "New Regime is
            // the default unless the employee opts out" rule.
            var declaration = await _context.TaxDeclarations
                .FirstOrDefaultAsync(x =>
                    x.EmployeeId == employeeId &&
                    x.FinancialYearId == financialYearId &&
                    x.TenantId == tenantId &&
                    !x.IsDeleted &&
                    x.Status == TaxDeclarationStatus.Verified);

            var regime = declaration?.Regime ?? TaxRegime.New;

            var (annualGross, annualBasic, annualHra) = await ProjectAnnualSalaryAsync(employeeId, financialYear);

            // Never save a silent zero: an employee without earnings would show "tax 0.00" and look computed.
            if (annualGross <= 0)
            {
                var ss = await _context.SalaryStructures.AsNoTracking()
                    .Where(s => s.EmployeeId == employeeId && !s.IsDeleted && s.EffectiveFrom <= financialYear.EndDate)
                    .OrderByDescending(s => s.EffectiveFrom)
                    .Select(s => new { s.EffectiveFrom, Lines = s.SalaryDetails.Count(d => !d.IsDeleted) })
                    .FirstOrDefaultAsync();
                var code = employee.EmployeeCode;
                throw new Exception(ss == null
                    ? $"Employee {code}: no Salary Structure effective on or before {financialYear.EndDate:dd-MMM-yyyy}. Assign a salary structure first."
                    : ss.Lines == 0
                        ? $"Employee {code}: salary structure (from {ss.EffectiveFrom:dd-MMM-yyyy}) has no component lines."
                        : $"Employee {code}: salary structure (from {ss.EffectiveFrom:dd-MMM-yyyy}) has no Earning components with an amount.");
            }

            var rules = await LoadRulesAsync(financialYearId, regime, tenantId);

            decimal standardDeduction = rules.StandardDeduction;

            decimal hraExemption = 0;
            decimal chapterVia = 0;

            if (regime == TaxRegime.Old && declaration != null)
            {
                hraExemption = ComputeHraExemption(declaration, annualBasic, annualHra);

                var capped80C = Math.Min(declaration.Section80C, rules.Section80CCap);
                var capped80CCD1B = Math.Min(declaration.Section80CCD1B, rules.Section80CCD1BCap);
                var capped80D = Math.Min(declaration.Section80D, rules.Section80DCap);
                var capped24B = Math.Min(declaration.Section24B, rules.Section24BCap);

                chapterVia = capped80C + capped80CCD1B + capped80D + capped24B + Math.Max(0, declaration.OtherDeductions);
            }

            var taxableIncome = Math.Max(0, annualGross - standardDeduction - hraExemption - chapterVia);

            var slabs = await _context.TaxSlabs
                .Where(x => x.FinancialYearId == financialYearId && x.Regime == regime && x.TenantId == tenantId && !x.IsDeleted)
                .OrderBy(x => x.MinIncome)
                .ToListAsync();

            if (!slabs.Any())
                throw new Exception($"No Tax Slabs are configured for {financialYear.Name} ({regime} Regime). Please configure Tax Slabs first.");

            var result = IncomeTaxCalculator.Calculate(taxableIncome, slabs.Select(s => new SlabBand(s.MinIncome, s.MaxIncome, s.RatePercent)).ToList(), rules);

            var taxBeforeCess = result.TaxOnSlabs;
            var rebate = result.Rebate;
            var surcharge = result.Surcharge;
            var cess = result.Cess;
            var annualTax = result.AnnualTax;

            var tdsDeducted = await GetTdsDeductedTillDateAsync(employeeId, financialYear, tenantId);

            var remainingMonths = CountRemainingPayrollMonths(financialYear);

            var monthlyTds = remainingMonths > 0
                ? IncomeTaxCalculator.RoundTo(Math.Max(0, annualTax - tdsDeducted) / remainingMonths, rules.MonthlyTdsRoundTo)
                : 0;

            var entity = await _context.EmployeeTaxComputations
                .FirstOrDefaultAsync(x =>
                    x.EmployeeId == employeeId &&
                    x.FinancialYearId == financialYearId &&
                    x.TenantId == tenantId &&
                    !x.IsDeleted);

            if (entity == null)
            {
                entity = new EmployeeTaxComputation
                {
                    Id = IDManager.GetNewId(new EmployeeTaxComputation()),
                    EmployeeId = employeeId,
                    FinancialYearId = financialYearId,
                    TenantId = tenantId,
                    CreatedOn = DateTime.UtcNow,
                    CreatedBy = actingUserId
                };

                _context.EmployeeTaxComputations.Add(entity);
            }
            else
            {
                entity.ModifiedOn = DateTime.UtcNow;
                entity.ModifiedBy = actingUserId;
            }

            entity.TaxDeclarationId = declaration?.Id;
            entity.Regime = regime;
            entity.AnnualGrossSalary = annualGross;
            entity.StandardDeduction = standardDeduction;
            entity.HraExemption = hraExemption;
            entity.TotalChapterVIADeductions = chapterVia;
            entity.TaxableIncome = result.TaxableIncome;
            entity.TaxBeforeCess = taxBeforeCess;
            entity.Rebate87A = rebate;
            entity.Surcharge = surcharge;
            entity.HealthEducationCess = cess;
            entity.AnnualTaxLiability = annualTax;
            entity.TdsDeductedTillDate = tdsDeducted;
            entity.MonthlyTdsForRemainingMonths = monthlyTds;
            entity.ComputedOn = DateTime.UtcNow;
            entity.ComputedBy = actingUserId;

            await _context.SaveChangesAsync();

            await _context.Entry(entity).Reference(x => x.Employee).LoadAsync();
            await _context.Entry(entity).Reference(x => x.FinancialYear).LoadAsync();
            return await AssembleDtoAsync(entity);
        }

        public async Task<EmployeeTaxComputationDto?> GetAsync(string employeeId, string financialYearId, string tenantId, string actingUserId)
        {
            var actingEmployeeId = await GetActingEmployeeIdAsync(actingUserId);
            bool isOwn = !string.IsNullOrEmpty(actingEmployeeId) && actingEmployeeId == employeeId;

            if (!isOwn && !await HasPermissionAsync(actingUserId))
                throw new UnauthorizedAccessException("You are not authorized to view this Tax computation.");

            var entity = await _context.EmployeeTaxComputations
                .Include(x => x.Employee)
                .Include(x => x.FinancialYear)
                .FirstOrDefaultAsync(x =>
                    x.EmployeeId == employeeId &&
                    x.FinancialYearId == financialYearId &&
                    x.TenantId == tenantId &&
                    !x.IsDeleted);

            return entity == null ? null : await AssembleDtoAsync(entity);
        }

        public async Task<List<EmployeeTaxComputationDto>> GetAllAsync(string tenantId, string financialYearId, string? departmentId, string? search, string actingUserId)
        {
            if (!await HasPermissionAsync(actingUserId))
                throw new UnauthorizedAccessException("You are not authorized to view Tax computations.");

            var query = _context.EmployeeTaxComputations
                .Include(x => x.Employee).ThenInclude(e => e.Department)
                .Include(x => x.FinancialYear)
                .Where(x => x.TenantId == tenantId && x.FinancialYearId == financialYearId && !x.IsDeleted)
                .AsQueryable();

            if (!string.IsNullOrWhiteSpace(departmentId))
                query = query.Where(x => x.Employee.DepartmentId == departmentId);

            if (!string.IsNullOrWhiteSpace(search))
            {
                var term = search.Trim();
                query = query.Where(x =>
                    (x.Employee.FirstName + " " + x.Employee.LastName).Contains(term) ||
                    x.Employee.EmployeeCode.Contains(term));
            }

            var entities = await query.OrderBy(x => x.Employee.FirstName).ToListAsync();

            var list = new List<EmployeeTaxComputationDto>();
            foreach (var x in entities)
                list.Add(await AssembleDtoAsync(x));

            return list;
        }

        // Payroll integration point - see ITaxComputationService for the
        // contract (returns 0, never throws, if nothing has been computed
        // yet, so Payroll never blocks on Taxation not being set up).
        public async Task<decimal> GetMonthlyTdsAsync(string employeeId, DateTime payPeriod, string tenantId)
        {
            var financialYear = await _context.FinancialYears
                .Where(x => x.TenantId == tenantId && !x.IsDeleted &&
                            x.StartDate.Date <= payPeriod.Date && x.EndDate.Date >= payPeriod.Date)
                .FirstOrDefaultAsync();

            if (financialYear == null)
                return 0;

            var computation = await _context.EmployeeTaxComputations
                .AsNoTracking()
                .FirstOrDefaultAsync(x =>
                    x.EmployeeId == employeeId &&
                    x.FinancialYearId == financialYear.Id &&
                    x.TenantId == tenantId &&
                    !x.IsDeleted);

            // A row with zero gross is an empty/stale result (e.g. computed before the salary structure existed): recompute it.
            if (computation != null && computation.AnnualGrossSalary > 0)
                return computation.MonthlyTdsForRemainingMonths;

            // Nothing computed yet: compute it now (system run) so payroll/CTC pick up TDS without a manual "Compute" click.
            // Never throws - if slabs/salary structure are missing the answer is simply 0.
            try
            {
                var created = await ComputeCoreAsync(employeeId, financialYear.Id, tenantId, "system");
                return created.MonthlyTdsForRemainingMonths;
            }
            catch (Exception)
            {
                return 0;
            }
        }

        #endregion

        #region Calculation Helpers

        // Rules for (FY, regime): TaxSetting row if present, otherwise the built-in default. A missing TaxSettings
        // table (script not yet run) also falls back, so Taxation keeps working until the migration is applied.
        private Task<TaxRules> LoadRulesAsync(string financialYearId, TaxRegime regime, string tenantId)
            => TaxRulesLoader.LoadAsync(_context, financialYearId, regime, tenantId);

        // Projects full-year gross salary from the latest SalaryStructure
        // effective on/before the Financial Year's end date - a simple x12
        // of the current monthly structure. LIMITATION: does not prorate
        // for employees who joined mid-year or whose structure changes
        // mid-year (a future enhancement could sum actual/projected
        // monthly Payroll rows instead once enough months have run).
        private async Task<(decimal AnnualGross, decimal AnnualBasic, decimal AnnualHra)> ProjectAnnualSalaryAsync(string employeeId, FinancialYear financialYear)
        {
            var structure = await _context.SalaryStructures
                .AsNoTracking()
                .Include(s => s.SalaryDetails).ThenInclude(d => d.SalaryComponent)
                .Where(s => s.EmployeeId == employeeId && !s.IsDeleted && s.EffectiveFrom <= financialYear.EndDate)
                .OrderByDescending(s => s.EffectiveFrom)
                .FirstOrDefaultAsync();

            if (structure?.SalaryDetails == null || !structure.SalaryDetails.Any())
                return (0, 0, 0);

            decimal monthlyGross = 0, monthlyBasic = 0, monthlyHra = 0;

            foreach (var line in structure.SalaryDetails)
            {
                if (line.SalaryComponent == null || line.SalaryComponent.ComponentType != SalaryComponentType.Earning)
                    continue;

                monthlyGross += line.Amount;

                var code = line.SalaryComponent.Code?.Trim().ToUpperInvariant();
                if (code == "BASIC") monthlyBasic += line.Amount;
                else if (code == "HRA") monthlyHra += line.Amount;
            }

            return (monthlyGross * 12, monthlyBasic * 12, monthlyHra * 12);
        }

        // Standard 3-way minimum HRA exemption formula (Old Regime only):
        // least of (a) HRA actually received, (b) rent paid minus 10% of
        // Basic, (c) 50%/40% of Basic (metro/non-metro) - floored at 0.
        private static decimal ComputeHraExemption(TaxDeclaration declaration, decimal annualBasic, decimal annualHraReceived)
        {
            if (annualHraReceived <= 0 || declaration.AnnualRentPaid <= 0)
                return 0;

            var rentMinusTenPercentBasic = Math.Max(0, declaration.AnnualRentPaid - 0.10m * annualBasic);
            var percentOfBasic = (declaration.IsMetroCity ? 0.50m : 0.40m) * annualBasic;

            return Math.Max(0, Math.Min(annualHraReceived, Math.Min(rentMinusTenPercentBasic, percentOfBasic)));
        }

        // Sums PayrollDetail amounts already withheld this Financial Year
        // against a SalaryComponent coded "TDS" - returns 0 (not an error)
        // if no such component/rows exist yet, since most tenants won't
        // have TDS wired into Payroll on day one of adopting this module.
        private async Task<decimal> GetTdsDeductedTillDateAsync(string employeeId, FinancialYear financialYear, string tenantId)
        {
            return await (
                from pd in _context.PayrollDetails
                join p in _context.Payrolls on pd.PayrollId equals p.Id
                join sc in _context.SalaryComponents on pd.SalaryComponentId equals sc.Id
                where p.EmployeeId == employeeId
                      && p.TenantId == tenantId
                      && !p.IsDeleted
                      && !pd.IsDeleted
                      && sc.Code == "TDS"
                      && p.SalaryDate >= financialYear.StartDate
                      && p.SalaryDate <= financialYear.EndDate
                select pd.Amount
            ).SumAsync();
        }

        // Number of calendar months, from the current month through the
        // Financial Year's last month (inclusive), remaining for Payroll
        // to spread the balance TDS over - at least 1, so
        // MonthlyTdsForRemainingMonths never divides by zero even when
        // computed after the FY has technically ended.
        private static int CountRemainingPayrollMonths(FinancialYear financialYear)
        {
            var today = DateTime.UtcNow.Date;
            var fyEndMonth = new DateTime(financialYear.EndDate.Year, financialYear.EndDate.Month, 1);

            var cursor = today > financialYear.StartDate
                ? new DateTime(today.Year, today.Month, 1)
                : new DateTime(financialYear.StartDate.Year, financialYear.StartDate.Month, 1);

            if (cursor > fyEndMonth)
                return 1;

            return ((fyEndMonth.Year - cursor.Year) * 12) + (fyEndMonth.Month - cursor.Month) + 1;
        }

        #endregion

        #region Authorization / Assembly Helpers

        private async Task<string?> GetActingEmployeeIdAsync(string? userId)
        {
            if (string.IsNullOrEmpty(userId))
                return null;

            var user = await _context.Users.AsNoTracking().FirstOrDefaultAsync(x => x.Id == userId);
            return user?.EmployeeId;
        }

        // Reuses TAX_DECLARATION's Approve permission as the "may
        // compute/view all Tax Computations" gate - see
        // ITaxComputationService's header comment for why there is no
        // separate TAX_COMPUTATION service-level permission check.
        private async Task<bool> HasPermissionAsync(string? actingUserId)
        {
            if (string.IsNullOrEmpty(actingUserId))
                return false;

            return await (
                from ur in _context.UserRoles
                join rp in _context.RolePermissions.Where(x => x.IsAllowed) on ur.RoleId equals rp.RoleId
                join p in _context.Permissions.Where(x =>
                        x.FeatureId == AppFeatureConstants.TAX_DECLARATION && x.Action == Actions.Approve)
                    on rp.PermissionId equals p.Id
                where ur.UserId == actingUserId
                select p.Id
            ).AnyAsync();
        }

        private async Task<EmployeeTaxComputationDto> AssembleDtoAsync(EmployeeTaxComputation x)
        {
            string? computedByName = null;

            if (!string.IsNullOrEmpty(x.ComputedBy))
            {
                var user = await _context.Users.Include(u => u.Employee)
                    .AsNoTracking()
                    .FirstOrDefaultAsync(u => u.Id == x.ComputedBy);

                computedByName = user?.Employee != null
                    ? $"{user.Employee.FirstName} {user.Employee.LastName}".Trim()
                    : user?.Username;
            }

            return new EmployeeTaxComputationDto
            {
                Id = x.Id,

                EmployeeId = x.EmployeeId,
                EmployeeName = x.Employee != null ? $"{x.Employee.FirstName} {x.Employee.LastName}".Trim() : null,
                EmployeeCode = x.Employee?.EmployeeCode,
                PAN = x.Employee?.PANNumber,

                FinancialYearId = x.FinancialYearId,
                FinancialYearName = x.FinancialYear?.Name,

                TaxDeclarationId = x.TaxDeclarationId,

                Regime = (int)x.Regime,
                RegimeName = x.Regime.ToString(),

                AnnualGrossSalary = x.AnnualGrossSalary,
                StandardDeduction = x.StandardDeduction,
                HraExemption = x.HraExemption,
                TotalChapterVIADeductions = x.TotalChapterVIADeductions,
                TaxableIncome = x.TaxableIncome,

                TaxBeforeCess = x.TaxBeforeCess,
                Rebate87A = x.Rebate87A,
                Surcharge = x.Surcharge,
                HealthEducationCess = x.HealthEducationCess,
                AnnualTaxLiability = x.AnnualTaxLiability,

                TdsDeductedTillDate = x.TdsDeductedTillDate,
                MonthlyTdsForRemainingMonths = x.MonthlyTdsForRemainingMonths,

                ComputedOn = x.ComputedOn,
                ComputedBy = x.ComputedBy,
                ComputedByName = computedByName
            };
        }

        #endregion
    }
}
