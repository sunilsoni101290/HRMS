using Application.DTOs.Payroll;
using Application.Interfaces.Payroll;
using Domain.Entities;
using Infrastructure;
using Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using static Domain.Enums.EnumExtensions;

namespace Application.Services.PayrollService
{
    public class CtcBuilderService : ICtcBuilderService
    {
        // engine line code -> (name, category, method, default value, flags)
        private record Std(string Code, string Name, int Cat, int Method, decimal? Value, bool Pf, bool Esi, bool Grat, bool Bonus, bool Prorata, int Sort);
        private static readonly Std[] Standard =
        {
            new("BASIC","Basic Pay",1,CalcMethods.PctOfCtc,50,true,true,true,true,true,10),
            new("HRA","House Rent Allowance",1,CalcMethods.PctOfBasic,40,false,false,false,false,true,20),
            new("CONV","Conveyance Allowance",1,CalcMethods.PctOfBasic,10,false,false,false,false,true,30),
            new("MEDICAL","Medical Allowance",1,CalcMethods.Fixed,2000,true,true,true,true,true,40),
            new("SPECIAL","Special / Other Allowance",1,CalcMethods.Balance,null,true,true,true,true,true,50),
            new("EPF_EE","Employee PF",2,CalcMethods.Percentage,12,false,false,false,false,true,100),
            new("ESI_EE","Employee ESI",2,CalcMethods.Percentage,0.75m,false,false,false,false,true,110),
            new("LWF_EE","Employee LWF",2,CalcMethods.Fixed,null,false,false,false,false,false,120),
            new("PT","Professional Tax",2,CalcMethods.Fixed,null,false,false,false,false,false,130),
            new("EPF_ER","Employer EPF share",3,CalcMethods.Percentage,12,false,false,false,false,true,200),
            new("EPS_ER","Employer EPS",3,CalcMethods.Percentage,8.33m,false,false,false,false,true,210),
            new("EDLI_ER","EDLI",3,CalcMethods.Percentage,0.5m,false,false,false,false,true,220),
            new("PFADM_ER","EPF admin charges",3,CalcMethods.Percentage,0.5m,false,false,false,false,true,230),
            new("ESI_ER","Employer ESI",3,CalcMethods.Percentage,3.25m,false,false,false,false,true,240),
            new("LWF_ER","Employer LWF",3,CalcMethods.Fixed,null,false,false,false,false,false,250),
            new("GRATUITY","Gratuity accrual",4,CalcMethods.Formula,null,false,false,false,false,true,300),
            new("BONUS","Statutory bonus accrual",4,CalcMethods.Percentage,8.33m,false,false,false,false,true,310),
        };

        private readonly ApplicationDbContext _context;
        private readonly ICtcStatutoryConfigService _config;
        private readonly ISalaryTemplateService _templates;

        public CtcBuilderService(ApplicationDbContext context, ICtcStatutoryConfigService config, ISalaryTemplateService templates)
        { _context = context; _config = config; _templates = templates; }

        public Task<CtcStatutoryResult> CalculateAsync(string? tenantId, CtcBuilderRequest r)
        {
            if (r.AnnualCtc > 0) r.Input.MonthlyCtc = Math.Round(r.AnnualCtc / 12m, 2, MidpointRounding.AwayFromZero);
            return _config.CalculateAsync(tenantId, r.StateName, r.EffectiveFrom, r.Input);
        }

        public async Task<CtcEnsureResult> EnsureStandardComponentsAsync(string? tenantId, string? userId)
        {
            var res = new CtcEnsureResult();
            var codes = (await _context.SalaryComponents.Where(x => !x.IsDeleted && x.TenantId == tenantId).Select(x => x.Code).ToListAsync())
                .Select(c => c.ToUpperInvariant()).ToHashSet();
            foreach (var s in Standard)
            {
                if (codes.Contains(s.Code)) { res.Existing.Add(s.Code); continue; }
                await _context.SalaryComponents.AddAsync(new SalaryComponent
                {
                    Id = IDManager.GetNewId(new SalaryComponent()), TenantId = tenantId, CreatedBy = userId ?? "",
                    Name = s.Name, Code = s.Code, ComponentCategory = s.Cat,
                    ComponentType = s.Cat == 1 ? SalaryComponentType.Earning : SalaryComponentType.Deduction,
                    CalculationMethod = s.Method, DefaultValue = s.Value,
                    Formula = s.Method == CalcMethods.Formula ? "WAGES * 15 / 26 / 12" : null,
                    IncludeInGross = s.Cat == 1, IncludeInCtc = s.Cat != 2,
                    IsPfWage = s.Pf, IsEsiWage = s.Esi, IsGratuityWage = s.Grat, IsBonusWage = s.Bonus,
                    IsPFApplicable = s.Pf, IsESICApplicable = s.Esi,
                    IsProratable = s.Prorata, ShowOnPayslip = s.Cat <= 2, SortOrder = s.Sort
                });
                res.Created.Add(s.Code);
            }
            if (res.Created.Count > 0) await _context.SaveChangesAsync();
            return res;
        }

        /// <summary>Payroll lines only: Earnings and Employee deductions with an amount. Employer cost / provisions stay inside CTC and are never payroll lines.</summary>
        public static List<(string Code, string Name, int Type, decimal Amount)> PayrollLines(CtcStatutoryResult r)
            => r.Lines.Where(l => (l.Group == "Earning" || l.Group == "EmployeeDeduction") && l.Monthly > 0)
                .Select(l => (l.Code, l.Name, l.Group == "Earning" ? 1 : 2, l.Monthly)).ToList();

        private async Task<(SalaryTemplateDto? Dto, CtcStatutoryResult Calc, CtcBuilderSaveResult Fail)> BuildAsync(string? tenantId, string? userId, bool canApprove, CtcBuilderRequest r)
        {
            var fail = new CtcBuilderSaveResult();
            var calc = await CalculateAsync(tenantId, r);
            if (!calc.Valid) { fail.Errors.AddRange(calc.Errors); fail.Message = string.Join(" ", calc.Errors); return (null, calc, fail); }

            var lines = PayrollLines(calc);
            var comps = await _context.SalaryComponents.AsNoTracking().Where(x => !x.IsDeleted && x.TenantId == tenantId).ToListAsync();
            var map = comps.GroupBy(c => c.Code.ToUpperInvariant()).ToDictionary(g => g.Key, g => g.First());
            var tl = new List<SalaryTemplateLineDto>();
            foreach (var l in lines)
            {
                if (!map.TryGetValue(l.Code, out var comp)) { fail.MissingComponents.Add(l.Code); continue; }
                tl.Add(new SalaryTemplateLineDto { SalaryComponentId = comp.Id, SalaryComponentName = comp.Name, ComponentType = l.Type, Amount = l.Amount, CalculationType = 1 });
            }
            if (fail.MissingComponents.Count > 0)
            {
                fail.Message = "Create these components in the Component Master first (or use 'Create standard components'): " + string.Join(", ", fail.MissingComponents);
                return (null, calc, fail);
            }

            string name = string.IsNullOrWhiteSpace(r.TemplateName)
                ? $"CTC {calc.CtcUsed * 12m:N0} p.a." + (string.IsNullOrEmpty(r.StateName) ? "" : $" - {r.StateName}") : r.TemplateName.Trim();
            var dto = new SalaryTemplateDto
            {
                Name = name.Length > 150 ? name[..150] : name,
                Code = $"CTC-{(long)Math.Round(calc.CtcUsed)}-{r.EffectiveFrom:yyMMdd}-{Guid.NewGuid().ToString("N")[..4].ToUpperInvariant()}",
                Description = $"Generated by Structure Builder from '{calc.ConfigName}' (effective {calc.ConfigEffectiveFrom:dd-MMM-yyyy}). Monthly CTC {calc.CtcUsed:N2}.",
                SalaryType = "Custom", EffectiveFrom = r.EffectiveFrom.Date, Status = canApprove ? "Active" : "Draft", IsActive = canApprove,
                AllowEmployeeOverride = false, ChangeRemarks = r.Remarks, TenantId = tenantId, CreatedBy = userId ?? "", Details = tl
            };
            return (dto, calc, fail);
        }

        public async Task<CtcBuilderSaveResult> SaveAsTemplateAsync(string? tenantId, string? userId, bool canApprove, CtcBuilderRequest r)
        {
            var (dto, _, fail) = await BuildAsync(tenantId, userId, canApprove, r);
            if (dto == null) return fail;
            var id = await _templates.CreateAsync(dto, canApprove);
            if (id != null && id.StartsWith("ERROR:")) { fail.Message = id.Substring(6); fail.Errors.Add(fail.Message); return fail; }
            return new CtcBuilderSaveResult { Success = true, TemplateId = id, TemplateActive = canApprove,
                Message = canApprove ? "Salary structure saved as Active template." : "Saved as Draft template. It needs approval before it can be assigned." };
        }

        public async Task<List<CtcHistoryRow>> GetHistoryAsync(string? tenantId, string employeeId)
        {
            var today = DateTime.Today;
            var rows = await _context.SalaryStructures.AsNoTracking()
                .Include(x => x.SourceTemplate)
                .Include(x => x.SalaryDetails.Where(d => !d.IsDeleted)).ThenInclude(d => d.SalaryComponent)
                .Where(x => !x.IsDeleted && x.EmployeeId == employeeId && x.TenantId == tenantId)
                .OrderBy(x => x.EffectiveFrom).ToListAsync();
            var payrolls = await _context.Payrolls.AsNoTracking()
                .Where(p => !p.IsDeleted && p.EmployeeId == employeeId)
                .Select(p => new { p.SalaryYear, p.SalaryMonth }).ToListAsync();

            return rows.Select(x =>
            {
                var lines = x.SalaryDetails.Select(d => new CtcHistoryLine
                {
                    Component = d.SalaryComponent?.Name ?? d.SalaryComponentId,
                    IsEarning = d.SalaryComponent?.ComponentType == SalaryComponentType.Earning,
                    Amount = d.Amount
                }).ToList();
                var from = x.EffectiveFrom.Date;
                return new CtcHistoryRow
                {
                    StructureId = x.Id, EffectiveFrom = from, EffectiveTo = x.EffectiveTo?.Date,
                    Status = from > today ? "Future" : (x.EffectiveTo == null || x.EffectiveTo.Value.Date >= today ? "Current" : "Past"),
                    SourceTemplate = x.SourceTemplate?.Name, SourceTemplateVersion = x.SourceTemplateVersion, Remarks = x.AssignmentRemarks,
                    Gross = lines.Where(l => l.IsEarning).Sum(l => l.Amount), Deductions = lines.Where(l => !l.IsEarning).Sum(l => l.Amount),
                    PayrollGenerated = payrolls.Any(p => new DateTime(p.SalaryYear, p.SalaryMonth, 1) >= new DateTime(from.Year, from.Month, 1)),
                    Lines = lines
                };
            }).ToList();
        }

        public async Task<CtcImportResult> ImportAsync(string? tenantId, string? userId, bool canApprove, CtcImportRequest req)
        {
            var result = new CtcImportResult { DryRun = req.DryRun };
            var rows = req.Rows ?? new List<CtcImportRow>();
            var codes = rows.Select(r => (r.EmployeeCode ?? "").Trim()).Where(c => c.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            var emps = (await _context.Employees.AsNoTracking()
                    .Where(e => !e.IsDeleted && e.TenantId == tenantId && codes.Contains(e.EmployeeCode))
                    .Select(e => new { e.Id, e.EmployeeCode, e.FirstName, e.LastName }).ToListAsync())
                .GroupBy(e => e.EmployeeCode.Trim(), StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);

            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var valid = new List<(CtcImportRowResult Res, string EmpId, CtcBuilderRequest Req)>();
            foreach (var row in rows)
            {
                var code = (row.EmployeeCode ?? "").Trim();
                var rr = new CtcImportRowResult { RowNumber = row.RowNumber, EmployeeCode = code, MonthlyCtc = row.MonthlyCtc };
                result.Rows.Add(rr);
                if (code.Length == 0) { rr.Message = "Employee Code is required."; continue; }
                if (!emps.TryGetValue(code, out var emp)) { rr.Message = $"Employee '{code}' was not found."; continue; }
                rr.EmployeeName = $"{emp.FirstName} {emp.LastName}".Trim();
                if (!seen.Add(code)) { rr.Message = "This employee appears more than once in the file; only the first row is processed."; continue; }
                if (row.MonthlyCtc <= 0) { rr.Message = "Monthly CTC must be greater than zero."; continue; }
                if (row.EffectiveFrom == null) { rr.Message = "Effective From date is required."; continue; }

                var breq = new CtcBuilderRequest
                {
                    EmployeeId = emp.Id, StateName = string.IsNullOrWhiteSpace(row.StateName) ? null : row.StateName.Trim(),
                    EffectiveFrom = row.EffectiveFrom.Value.Date, Remarks = row.Remarks,
                    Input = new CtcStatutoryInput { MonthlyCtc = row.MonthlyCtc, Skill = row.Skill, PfPolicy = row.PfPolicy, EpsMember = row.EpsMember, AlreadyEsiCovered = row.AlreadyEsiCovered, Disabled = row.Disabled }
                };
                var calc = await CalculateAsync(tenantId, breq);
                if (!calc.Valid) { rr.Message = string.Join(" ", calc.Errors); continue; }
                rr.AnnualCtc = calc.AnnualCtc; rr.Gross = calc.Gross; rr.EmployerCost = calc.EmployerCost; rr.EmployeeDeductions = calc.EmployeeDeductions;
                rr.NetMonthly = calc.NetMonthly; rr.ConfigName = calc.ConfigName;
                rr.Amounts = calc.Lines.GroupBy(l => l.Code).ToDictionary(g => g.Key, g => g.Sum(l => l.Monthly));
                if (req.DryRun) { rr.Success = true; rr.Message = "Valid - calculated only, nothing saved."; continue; }
                valid.Add((rr, emp.Id, breq));
            }

            // one template per distinct structure; every employee in the group is assigned from it
            foreach (var g in valid.GroupBy(v => string.Join("|", v.Req.Input.MonthlyCtc, v.Req.StateName ?? "", (int)v.Req.Input.Skill, (int)v.Req.Input.PfPolicy,
                         v.Req.Input.EpsMember, v.Req.Input.AlreadyEsiCovered, v.Req.Input.Disabled, v.Req.EffectiveFrom.ToString("yyyyMMdd"))))
            {
                var first = g.First().Req;
                var greq = new CtcBuilderRequest
                {
                    EmployeeIds = g.Select(x => x.EmpId).ToList(), StateName = first.StateName, EffectiveFrom = first.EffectiveFrom, Input = first.Input,
                    Remarks = first.Remarks ?? "Excel import", TemplateName = $"Import CTC {first.Input.MonthlyCtc * 12m:N0} p.a." + (first.StateName == null ? "" : $" - {first.StateName}")
                };
                var saved = await SaveAndApplyAsync(tenantId, userId, canApprove, greq);
                foreach (var item in g)
                {
                    var line = saved.EmployeeLines.FirstOrDefault(l => l.EmployeeId == item.EmpId);
                    if (line != null) { item.Res.Success = line.Success; item.Res.Message = line.Message; }
                    else { item.Res.Success = false; item.Res.Message = saved.Message; }
                    if (!saved.Applied && line == null) item.Res.Success = false;
                }
            }
            return result;
        }

        public async Task<List<CtcStructureExportRow>> GetStructuresAsync(string? tenantId, DateTime? asOf)
        {
            var d = (asOf ?? DateTime.Today).Date;
            var rows = await _context.SalaryStructures.AsNoTracking()
                .Include(x => x.Employee).Include(x => x.SourceTemplate)
                .Include(x => x.SalaryDetails.Where(z => !z.IsDeleted)).ThenInclude(z => z.SalaryComponent)
                .Where(x => !x.IsDeleted && x.TenantId == tenantId && x.EffectiveFrom <= d && (x.EffectiveTo == null || x.EffectiveTo >= d))
                .ToListAsync();
            return rows.GroupBy(x => x.EmployeeId).Select(g => g.OrderByDescending(x => x.EffectiveFrom).First())
                .OrderBy(x => x.Employee.EmployeeCode)
                .Select(x =>
                {
                    var det = x.SalaryDetails.Where(z => z.SalaryComponent != null).ToList();
                    bool earn(SalaryDetail z) => z.SalaryComponent.ComponentType == SalaryComponentType.Earning;
                    var gross = det.Where(earn).Sum(z => z.Amount); var ded = det.Where(z => !earn(z)).Sum(z => z.Amount);
                    return new CtcStructureExportRow
                    {
                        EmployeeCode = x.Employee.EmployeeCode, EmployeeName = $"{x.Employee.FirstName} {x.Employee.LastName}".Trim(),
                        EffectiveFrom = x.EffectiveFrom.Date, EffectiveTo = x.EffectiveTo?.Date, SourceTemplate = x.SourceTemplate?.Name,
                        MonthlyGross = gross, MonthlyDeductions = ded, MonthlyNet = gross - ded, AnnualGross = gross * 12m,
                        Components = det.GroupBy(z => z.SalaryComponent.Name).ToDictionary(c => c.Key, c => c.Sum(z => z.Amount))
                    };
                }).ToList();
        }

        public async Task<CtcBuilderSaveResult> SaveAndApplyAsync(string? tenantId, string? userId, bool canApprove, CtcBuilderRequest r)
        {
            var ids = (r.EmployeeIds ?? new List<string>()).Append(r.EmployeeId ?? "").Where(x => !string.IsNullOrWhiteSpace(x)).Distinct().ToList();
            if (ids.Count == 0)
                return new CtcBuilderSaveResult { Message = "Select at least one employee to apply the structure to.", Errors = { "Select at least one employee to apply the structure to." } };
            var saved = await SaveAsTemplateAsync(tenantId, userId, canApprove, r);
            if (!saved.Success) return saved;
            if (!saved.TemplateActive)
            {
                saved.Message = "Saved as Draft template. It cannot be applied until it is approved (you do not hold the Approve permission).";
                return saved;
            }
            var res = await _templates.AssignAsync(new SalaryTemplateAssignDto
            {
                SalaryTemplateId = saved.TemplateId!, EmployeeIds = ids, EffectiveFrom = r.EffectiveFrom.Date,
                Remarks = r.Remarks, TenantId = tenantId, CreatedBy = userId ?? ""
            });
            saved.EmployeeLines = res.Results.Select(x => new CtcEmployeeLine { EmployeeId = x.EmployeeId, EmployeeName = x.EmployeeName, Success = x.Success, Message = x.Message }).ToList();
            saved.AppliedCount = res.AppliedCount;
            saved.SkippedCount = res.SkippedCount + res.Results.Count(x => !x.Success && string.IsNullOrEmpty(x.EmployeeId));
            saved.EmployeeResults = res.Results.Select(x => (string.IsNullOrEmpty(x.EmployeeName) ? "" : x.EmployeeName + ": ") + x.Message).ToList();
            saved.Applied = res.AppliedCount > 0;
            saved.Success = saved.Applied;
            saved.Message = saved.Applied
                ? $"Applied to {res.AppliedCount} employee(s)" + (saved.SkippedCount > 0 ? $", {saved.SkippedCount} skipped." : ".")
                : "Template saved but not applied: " + (res.Results.FirstOrDefault()?.Message ?? "unknown reason");
            if (!saved.Applied) saved.Errors.Add(saved.Message);
            return saved;
        }
    }
}
