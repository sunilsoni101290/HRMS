using System.Text.RegularExpressions;
using Application.DTOs.Payroll;
using Application.Interfaces.Payroll;
using Domain.Entities;
using Infrastructure;
using Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using static Domain.Enums.EnumExtensions;

namespace Application.Services.PayrollService
{
    /// <summary>Component master on the EXISTING SalaryComponents table (no new table). Employer/provision components are not payroll lines.</summary>
    public class ComponentMasterService : IComponentMasterService
    {
        static readonly string[] BuiltIns = { "CTC", "GROSS", "BASIC", "WAGES" };
        private readonly ApplicationDbContext _context;
        public ComponentMasterService(ApplicationDbContext context) => _context = context;

        static int EffectiveCategory(SalaryComponent e)
            => e.ComponentCategory != 0 ? e.ComponentCategory : (e.ComponentType == SalaryComponentType.Deduction ? ComponentCategories.EmployeeDeduction : ComponentCategories.Earning);

        static ComponentMasterDto ToDto(SalaryComponent e)
        {
            int cat = EffectiveCategory(e);
            return new ComponentMasterDto
            {
                Id = e.Id, TenantId = e.TenantId, Name = e.Name, Code = e.Code, ComponentCategory = cat, CategoryText = ComponentCategories.Text(cat),
                CalculationMethod = e.CalculationMethod, MethodText = CalcMethods.Text(e.CalculationMethod),
                DefaultValue = e.DefaultValue, MinAmount = e.MinAmount, MaxAmount = e.MaxAmount, Formula = e.Formula,
                IsTaxable = e.IsTaxable, IncludeInGross = e.IncludeInGross, IncludeInCtc = e.IncludeInCtc,
                IsPfWage = e.IsPfWage, IsEsiWage = e.IsEsiWage, IsGratuityWage = e.IsGratuityWage, IsBonusWage = e.IsBonusWage,
                ShowOnPayslip = e.ShowOnPayslip, IsProratable = e.IsProratable, RoundingMode = e.RoundingMode, SortOrder = e.SortOrder,
                EffectiveFrom = e.EffectiveFrom, EffectiveTo = e.EffectiveTo, IsActive = e.IsActive
            };
        }

        public async Task<List<ComponentMasterDto>> GetAllAsync()
            => (await _context.SalaryComponents.AsNoTracking().Where(x => !x.IsDeleted).ToListAsync())
                .Select(ToDto).OrderBy(x => x.ComponentCategory).ThenBy(x => x.SortOrder).ThenBy(x => x.Name).ToList();

        public async Task<ComponentMasterDto?> GetAsync(string id)
        {
            var e = await _context.SalaryComponents.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id && !x.IsDeleted);
            return e == null ? null : ToDto(e);
        }

        public async Task<List<string>> FormulaNamesAsync(string? tenantId)
        {
            var codes = await _context.SalaryComponents.AsNoTracking().Where(x => !x.IsDeleted && x.TenantId == tenantId).Select(x => x.Code).ToListAsync();
            return codes.Select(c => c.ToUpperInvariant()).Concat(BuiltIns).Distinct().ToList();
        }

        public async Task<List<string>> ValidateAsync(ComponentMasterDto d)
        {
            var e = new List<string>();
            if (string.IsNullOrWhiteSpace(d.Name)) e.Add("Name is required.");
            if (string.IsNullOrWhiteSpace(d.Code) || !Regex.IsMatch(d.Code.Trim(), "^[A-Za-z][A-Za-z0-9_]{0,49}$"))
                e.Add("Code must start with a letter and contain only letters, digits and underscore.");
            else if (BuiltIns.Contains(d.Code.Trim().ToUpperInvariant()) && d.Code.Trim().ToUpperInvariant() != "BASIC")
                e.Add($"'{d.Code}' is a reserved formula name.");
            if (d.ComponentCategory < 1 || d.ComponentCategory > 4) e.Add("Component type is invalid.");
            if (d.CalculationMethod < 1 || d.CalculationMethod > 7) e.Add("Calculation method is invalid.");
            if (d.CalculationMethod == CalcMethods.Balance && d.ComponentCategory != ComponentCategories.Earning)
                e.Add("Only an Earning component can be the balancing component.");
            if (d.CalculationMethod >= CalcMethods.Percentage && d.CalculationMethod <= CalcMethods.PctOfGross
                && (d.DefaultValue == null || d.DefaultValue < 0 || d.DefaultValue > 100)) e.Add("Percentage must be between 0 and 100.");
            if (d.CalculationMethod == CalcMethods.Fixed && d.DefaultValue is < 0) e.Add("Fixed amount cannot be negative.");
            if (d.MinAmount is < 0 || d.MaxAmount is < 0) e.Add("Minimum and maximum cannot be negative.");
            if (d.MinAmount != null && d.MaxAmount != null && d.MinAmount > d.MaxAmount) e.Add("Minimum cannot exceed maximum.");
            if (d.EffectiveFrom != null && d.EffectiveTo != null && d.EffectiveTo < d.EffectiveFrom) e.Add("Effective To cannot be before Effective From.");
            if (d.RoundingMode < 0 || d.RoundingMode > 3) e.Add("Rounding mode is invalid.");
            if (d.CalculationMethod == CalcMethods.Formula)
            {
                var names = (await FormulaNamesAsync(d.TenantId)).ToList();
                if (!string.IsNullOrWhiteSpace(d.Code)) names.Add(d.Code.Trim().ToUpperInvariant());
                var fe = SafeFormula.Validate(d.Formula, names);
                e.AddRange(fe);
                if (fe.Count == 0 && d.Code != null && Regex.IsMatch(d.Formula!, @"\b" + Regex.Escape(d.Code.Trim()) + @"\b", RegexOptions.IgnoreCase))
                    e.Add("A formula cannot refer to its own component (circular).");
            }
            if (d.ComponentCategory >= ComponentCategories.EmployerContribution && d.IncludeInGross) e.Add("Employer contributions and CTC provisions cannot be part of Gross.");
            if (d.ComponentCategory == ComponentCategories.EmployeeDeduction && d.IncludeInCtc) e.Add("Employee deductions are not part of CTC (they come out of Gross).");
            if (d.ComponentCategory != ComponentCategories.Earning && (d.IsPfWage || d.IsEsiWage || d.IsGratuityWage || d.IsBonusWage))
                e.Add("Wage flags (PF / ESI / gratuity / bonus) apply to Earnings only.");
            return e;
        }

        public async Task<string> SaveAsync(ComponentMasterDto d)
        {
            var errs = await ValidateAsync(d);
            if (d.CalculationMethod == CalcMethods.Balance)
            {
                bool other = await _context.SalaryComponents.AnyAsync(x => !x.IsDeleted && x.IsActive && x.TenantId == d.TenantId
                                && x.CalculationMethod == CalcMethods.Balance && x.ComponentCategory == ComponentCategories.Earning && x.Id != d.Id);
                if (other) errs.Add("Another active component is already the balancing component. Only one is allowed.");
            }
            string code = (d.Code ?? "").Trim().ToUpperInvariant();
            if (code.Length > 0 && await _context.SalaryComponents.AnyAsync(x => !x.IsDeleted && x.TenantId == d.TenantId && x.Code.ToUpper() == code && x.Id != d.Id))
                errs.Add("Component code already exists.");
            if (errs.Count > 0) throw new InvalidOperationException(string.Join(" ", errs));

            SalaryComponent e;
            if (string.IsNullOrEmpty(d.Id))
            {
                e = new SalaryComponent { Id = IDManager.GetNewId(new SalaryComponent()), TenantId = d.TenantId, CreatedBy = d.CreatedBy ?? "" };
                await _context.SalaryComponents.AddAsync(e);
            }
            else
            {
                e = await _context.SalaryComponents.FirstOrDefaultAsync(x => x.Id == d.Id && !x.IsDeleted) ?? throw new InvalidOperationException("Component not found.");
                e.ModifiedBy = d.ModifiedBy; e.ModifiedOn = DateTime.UtcNow;
            }
            e.Name = d.Name.Trim(); e.Code = code;
            e.ComponentCategory = d.ComponentCategory;
            // payroll compatibility: only categories 1/2 are payroll lines; 3/4 are stored as Deduction type but excluded from pickers by category
            e.ComponentType = d.ComponentCategory == ComponentCategories.Earning ? SalaryComponentType.Earning : SalaryComponentType.Deduction;
            e.CalculationMethod = d.CalculationMethod; e.DefaultValue = d.DefaultValue; e.MinAmount = d.MinAmount; e.MaxAmount = d.MaxAmount;
            e.Formula = d.CalculationMethod == CalcMethods.Formula ? d.Formula?.Trim() : null;
            e.IsTaxable = d.IsTaxable; e.IncludeInGross = d.IncludeInGross; e.IncludeInCtc = d.IncludeInCtc;
            e.IsPfWage = d.IsPfWage; e.IsEsiWage = d.IsEsiWage; e.IsGratuityWage = d.IsGratuityWage; e.IsBonusWage = d.IsBonusWage;
            e.IsPFApplicable = d.IsPfWage; e.IsESICApplicable = d.IsEsiWage;   // keep the legacy flags in step
            e.ShowOnPayslip = d.ShowOnPayslip; e.IsProratable = d.IsProratable; e.RoundingMode = d.RoundingMode; e.SortOrder = d.SortOrder;
            e.EffectiveFrom = d.EffectiveFrom?.Date; e.EffectiveTo = d.EffectiveTo?.Date; e.IsActive = d.IsActive;
            await _context.SaveChangesAsync();
            return e.Id;
        }

        public async Task DeleteAsync(string id, string? userId)
        {
            var e = await _context.SalaryComponents.FirstOrDefaultAsync(x => x.Id == id && !x.IsDeleted) ?? throw new InvalidOperationException("Component not found.");
            bool used = await _context.SalaryDetails.AnyAsync(x => x.SalaryComponentId == id && !x.IsDeleted)
                        || await _context.SalaryTemplateDetails.AnyAsync(x => x.SalaryComponentId == id && !x.IsDeleted);
            if (!used && await _context.PayrollDetails.AnyAsync(x => x.SalaryComponentId == id))
                throw new InvalidOperationException("This component appears on processed payroll / payslips. Deactivate it instead of deleting so history stays intact.");
            if (used) throw new InvalidOperationException("This component is used by salary structures or templates. Deactivate it instead of deleting.");
            e.IsDeleted = true; e.ModifiedBy = userId; e.ModifiedOn = DateTime.UtcNow;
            await _context.SaveChangesAsync();
        }

        public async Task SetActiveAsync(string id, bool active, string? userId)
        {
            var e = await _context.SalaryComponents.FirstOrDefaultAsync(x => x.Id == id && !x.IsDeleted) ?? throw new InvalidOperationException("Component not found.");
            e.IsActive = active; e.ModifiedBy = userId; e.ModifiedOn = DateTime.UtcNow;
            await _context.SaveChangesAsync();
        }

        public Task<decimal> TestFormulaAsync(string formula, Dictionary<string, decimal> values)
            => Task.FromResult(SafeFormula.Evaluate(formula, values));
    }
}
