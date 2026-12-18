using Application.DTOs.Payroll;
using Application.Interfaces.Payroll;
using Domain.Entities;
using Infrastructure;
using Microsoft.EntityFrameworkCore;
using System.Text.Json;
using static Domain.Enums.EnumExtensions;

namespace Application.Services.PayrollService
{
    /// <summary>
    /// Employee-wise CTC &amp; Salary Component Matrix (read-only report).
    ///
    /// Single source of truth, nothing is re-implemented here:
    ///  - Earnings and employee deductions = the employee's effective SalaryStructure/SalaryDetail rows (what payroll reads),
    ///    so employee-specific assignments, revisions and effective dates are respected.
    ///  - Employer cost = (a) the stored CTC-policy calculation (CtcSalaryStructure.CalculationJson) when the structure came from a CTC policy, otherwise
    ///    (b) the existing statutory engine (ICtcStatutoryConfigService) run for the gross that was assigned, i.e. exactly what the CTC Builder shows
    ///    (Builder-generated templates only persist earnings + deductions; employer cost is never a payroll line).
    ///  - Columns are generated from the data and the Salary Component master (sequence = SortOrder); nothing is hard-coded.
    /// All data is loaded in bulk (no per-employee queries); engine results are cached per distinct gross/state/flags.
    /// </summary>
    public class PayrollMatrixReportService : IPayrollMatrixReportService
    {
        private const int ChunkSize = 1000;
        private readonly ApplicationDbContext _context;
        private readonly ICtcStatutoryConfigService _config;

        public PayrollMatrixReportService(ApplicationDbContext context, ICtcStatutoryConfigService config)
        { _context = context; _config = config; }

        private sealed class EmpInfo
        {
            public string Id = ""; public string Code = ""; public string Name = "";
            public string? Dept, Desig, Branch, StateId; public DateTime Joined;
        }

        private sealed class EngineOut { public CtcStatutoryResult? Res; public string? Note; }

        public async Task<PayrollMatrixLookups> GetLookupsAsync(string tenantId)
        {
            var l = new PayrollMatrixLookups();
            l.Designations = await _context.Designations.AsNoTracking()
                .Where(x => !x.IsDeleted && x.IsActive && x.TenantId == tenantId).OrderBy(x => x.Name)
                .Select(x => new PayrollMatrixLookupItem { Id = x.Id, Name = x.Name }).ToListAsync();
            l.SalaryTemplates = await _context.SalaryTemplates.AsNoTracking()
                .Where(x => !x.IsDeleted && x.TenantId == tenantId).OrderBy(x => x.Name)
                .Select(x => new PayrollMatrixLookupItem { Id = x.Id, Name = x.Name }).ToListAsync();
            l.Policies = (await _context.CtcSalaryPolicies.AsNoTracking()
                    .Where(x => !x.IsDeleted && x.TenantId == tenantId).OrderBy(x => x.Name).ThenBy(x => x.Version)
                    .Select(x => new { x.Id, x.Name, x.Version }).ToListAsync())
                .Select(x => new PayrollMatrixLookupItem { Id = x.Id, Name = x.Name + " v" + x.Version }).ToList();
            return l;
        }

        public async Task<PayrollMatrixResult> GetAsync(string tenantId, PayrollMatrixFilter f, ISet<string>? employeeIds)
        {
            var p = f.Period ?? DateTime.Today;
            var period = new DateTime(p.Year, p.Month, 1);
            var asOf = period.AddMonths(1).AddDays(-1);
            var result = new PayrollMatrixResult { Period = period, AsOf = asOf };

            // ---------------- employees (one query) ----------------
            var eq = _context.Employees.AsNoTracking().Where(e => !e.IsDeleted && e.TenantId == tenantId && e.JoiningDate <= asOf);
            if (employeeIds != null)
            {
                var idList = employeeIds.ToList();
                if (idList.Count == 0) return Finish(result, new List<PayrollMatrixRow>(), new List<PayrollMatrixColumn>(), f);
                eq = eq.Where(e => idList.Contains(e.Id));
            }
            if (!string.IsNullOrEmpty(f.DesignationId)) eq = eq.Where(e => e.DesignationId == f.DesignationId);
            if (!string.IsNullOrEmpty(f.EmployeeId)) eq = eq.Where(e => e.Id == f.EmployeeId);

            var emps = (await eq.OrderBy(e => e.EmployeeCode).Select(e => new
                {
                    e.Id, e.EmployeeCode, e.FirstName, e.LastName, e.JoiningDate,
                    Dept = e.Department != null ? e.Department.Name : null,
                    Desig = e.Designation != null ? e.Designation.Name : null,
                    Branch = e.Branch != null ? e.Branch.Name : null,
                    StateId = e.Branch != null ? e.Branch.StateId : null
                }).ToListAsync())
                .Select(e => new EmpInfo
                {
                    Id = e.Id, Code = e.EmployeeCode, Name = $"{e.FirstName} {e.LastName}".Trim(), Dept = e.Dept, Desig = e.Desig,
                    Branch = e.Branch, StateId = e.StateId, Joined = e.JoiningDate
                }).ToList();

            var empIds = emps.Select(e => e.Id).ToList();

            // ---------------- effective structure per employee (bulk) ----------------
            var structs = new List<(string Id, string EmployeeId, DateTime From, string? TemplateId)>();
            foreach (var ch in empIds.Chunk(ChunkSize))
            {
                var part = await _context.SalaryStructures.AsNoTracking()
                    .Where(s => !s.IsDeleted && ch.Contains(s.EmployeeId) && s.EffectiveFrom <= asOf && (s.EffectiveTo == null || s.EffectiveTo >= asOf))
                    .Select(s => new { s.Id, s.EmployeeId, s.EffectiveFrom, s.SourceTemplateId }).ToListAsync();
                structs.AddRange(part.Select(s => (s.Id, s.EmployeeId, s.EffectiveFrom, s.SourceTemplateId)));
            }
            var current = structs.GroupBy(s => s.EmployeeId).ToDictionary(g => g.Key, g => g.OrderByDescending(x => x.From).First());
            var structIds = current.Values.Select(s => s.Id).ToList();

            var details = new List<(string StructId, string CompId, decimal Amount)>();
            var ctcRows = new Dictionary<string, CtcSalaryStructure>();
            foreach (var ch in structIds.Chunk(ChunkSize))
            {
                var d = await _context.SalaryDetails.AsNoTracking().Where(x => !x.IsDeleted && ch.Contains(x.SalaryStructureId))
                    .Select(x => new { x.SalaryStructureId, x.SalaryComponentId, x.Amount }).ToListAsync();
                details.AddRange(d.Select(x => (x.SalaryStructureId, x.SalaryComponentId, x.Amount)));
                foreach (var c in await _context.CtcSalaryStructures.AsNoTracking().Where(x => !x.IsDeleted && ch.Contains(x.SalaryStructureId)).ToListAsync())
                    ctcRows[c.SalaryStructureId] = c;
            }
            var detailsByStruct = details.GroupBy(d => d.StructId).ToDictionary(g => g.Key, g => g.ToList());

            // ---------------- masters ----------------
            var comps = await _context.SalaryComponents.AsNoTracking().Where(c => !c.IsDeleted && c.TenantId == tenantId).ToListAsync();
            var compById = comps.ToDictionary(c => c.Id);
            var compByCode = comps.GroupBy(c => c.Code.ToUpperInvariant()).ToDictionary(g => g.Key, g => g.OrderBy(c => c.SortOrder).First());
            var templateNames = await _context.SalaryTemplates.AsNoTracking().Where(t => !t.IsDeleted && t.TenantId == tenantId)
                .Select(t => new { t.Id, t.Name }).ToDictionaryAsync(t => t.Id, t => t.Name);
            var policyNames = (await _context.CtcSalaryPolicies.AsNoTracking().Where(t => !t.IsDeleted && t.TenantId == tenantId)
                    .Select(t => new { t.Id, t.Name, t.Version }).ToListAsync()).ToDictionary(t => t.Id, t => t.Name + " v" + t.Version);
            var stateNames = await _context.States.AsNoTracking().Select(s => new { s.Id, s.Name }).ToDictionaryAsync(s => s.Id, s => s.Name);

            // employee-level PF / ESIC applicability (existing Employee Statutory master)
            var statDetails = new Dictionary<string, (bool? Pf, bool? Esic)>();
            foreach (var ch in empIds.Chunk(ChunkSize))
                foreach (var s in await _context.EmployeeStatutoryDetails.AsNoTracking().Where(x => !x.IsDeleted && ch.Contains(x.EmployeeId))
                             .Select(x => new { x.EmployeeId, x.IsPFApplicable, x.IsESICApplicable }).ToListAsync())
                    statDetails[s.EmployeeId] = (s.IsPFApplicable, s.IsESICApplicable);

            // ---------------- rows ----------------
            var sortInfo = new Dictionary<string, (int Sort, string Name, string Code, string Group)>();
            var engineCache = new Dictionary<string, EngineOut>();
            var rows = new List<PayrollMatrixRow>();
            int engineOrder = 0;
            bool anyEngine = false;

            foreach (var e in emps)
            {
                current.TryGetValue(e.Id, out var st);
                ctcRows.TryGetValue(st.Id ?? "", out var ctc);

                if (!string.IsNullOrEmpty(f.SalaryTemplateId) && (st.Id == null || st.TemplateId != f.SalaryTemplateId)) continue;
                if (!string.IsNullOrEmpty(f.PolicyId) && (ctc == null || ctc.PolicyId != f.PolicyId)) continue;

                var row = new PayrollMatrixRow
                {
                    EmployeeId = e.Id, EmployeeCode = e.Code, EmployeeName = e.Name, Department = e.Dept, Designation = e.Desig,
                    Branch = e.Branch, DateOfJoining = e.Joined, HasStructure = st.Id != null
                };

                if (st.Id == null) { row.Note = "No salary structure effective for this period."; rows.Add(row); continue; }

                row.SalaryStructure = st.TemplateId != null && templateNames.TryGetValue(st.TemplateId, out var tn) ? tn
                    : (!string.IsNullOrWhiteSpace(ctc?.StructureName) ? ctc!.StructureName : "Direct assignment");

                // earnings + employee deductions straight from the assigned structure
                if (detailsByStruct.TryGetValue(st.Id, out var dl))
                    foreach (var d in dl)
                    {
                        if (!compById.TryGetValue(d.CompId, out var c)) continue;
                        var grp = c.ComponentCategory == 3 || c.ComponentCategory == 4 ? "C" : (c.ComponentType == SalaryComponentType.Earning ? "E" : "D");
                        var key = grp + ":" + c.Code.ToUpperInvariant();
                        Add(row, key, d.Amount, d.Amount * 12m);
                        sortInfo[key] = (c.SortOrder, c.Name, c.Code, grp == "E" ? "Earning" : grp == "D" ? "Deduction" : "Employer");
                    }

                decimal gross = row.Amounts.Where(a => a.Key.StartsWith("E:")).Sum(a => a.Value.Monthly);

                // employer cost
                if (ctc != null)
                {
                    row.Policy = ctc.PolicyId != null && policyNames.TryGetValue(ctc.PolicyId, out var pn) ? pn : (ctc.PolicyId == null ? null : "Policy v" + ctc.PolicyVersion);
                    try
                    {
                        var calc = string.IsNullOrEmpty(ctc.CalculationJson) ? null : JsonSerializer.Deserialize<CtcCalculationResult>(ctc.CalculationJson);
                        foreach (var l in calc?.EmployerBenefits ?? new List<CtcComponentLine>())
                        {
                            var key = "C:" + l.Code.ToUpperInvariant();
                            Add(row, key, l.Monthly, l.Annual != 0m ? l.Annual : l.Monthly * 12m);
                            if (!sortInfo.ContainsKey(key))
                                sortInfo[key] = (compByCode.TryGetValue(l.Code.ToUpperInvariant(), out var mc) ? mc.SortOrder : 5000 + engineOrder++, l.Name, l.Code, "Employer");
                        }
                    }
                    catch (JsonException) { row.Note = "Stored CTC calculation could not be read; employer cost unavailable."; }
                }
                else if (gross > 0m)
                {
                    anyEngine = true;
                    string? state = e.StateId != null && stateNames.TryGetValue(e.StateId, out var sn) ? sn : null;
                    statDetails.TryGetValue(e.Id, out var sd);
                    bool pfOn = sd.Pf != false, esiCovered = sd.Esic == false;
                    var ck = $"{state}|{gross:0.00}|{pfOn}|{esiCovered}|{period:yyyyMM}";
                    if (!engineCache.TryGetValue(ck, out var eo))
                        engineCache[ck] = eo = await SolveEmployerAsync(tenantId, state, asOf, period, gross, pfOn, esiCovered);
                    if (eo.Res != null)
                    {
                        row.Policy = string.IsNullOrEmpty(eo.Res.ConfigName) ? null : "Statutory: " + eo.Res.ConfigName;
                        int idx = 0;
                        foreach (var l in eo.Res.Lines.Where(x => x.Group == "EmployerContribution"))
                        {
                            idx++;
                            if (l.Monthly == 0m && NotApplicable(l.Code, eo.Res)) continue;
                            var key = "C:" + l.Code.ToUpperInvariant();
                            Add(row, key, l.Monthly, l.Monthly * 12m);
                            if (!sortInfo.ContainsKey(key))
                            {
                                compByCode.TryGetValue(l.Code.ToUpperInvariant(), out var mc);
                                sortInfo[key] = (mc?.SortOrder ?? 5000 + idx, mc?.Name ?? l.Name, l.Code, "Employer");
                            }
                        }
                    }
                    if (eo.Note != null) row.Note = eo.Note;
                }

                Summarise(row);
                rows.Add(row);
            }

            // ---------------- dynamic columns (only components that apply to at least one listed employee) ----------------
            var keys = rows.SelectMany(r => r.Amounts.Keys).Distinct().ToList();
            var cols = keys.Select(k =>
            {
                sortInfo.TryGetValue(k, out var si);
                return new { Col = new PayrollMatrixColumn { Key = k, Code = si.Code ?? k[2..], Name = si.Name ?? k[2..], Group = si.Group ?? (k[0] == 'E' ? "Earning" : k[0] == 'D' ? "Deduction" : "Employer") }, si.Sort };
            }).OrderBy(x => x.Col.Group == "Earning" ? 0 : x.Col.Group == "Deduction" ? 1 : 2).ThenBy(x => x.Sort).ThenBy(x => x.Col.Name)
              .Select(x => x.Col).ToList();

            if (anyEngine)
                result.Warnings.Add("Employer cost for Builder-assigned structures is calculated with the CTC statutory engine for the assigned gross (PF wage policy 'Ceiling', unskilled category, employee PF/ESIC applicability from the Employee Statutory master). It is not stored per employee.");

            return Finish(result, rows, cols, f);
        }

        // ------------------------------------------------------------------ helpers ------------------------------------------------------------------

        private static void Add(PayrollMatrixRow r, string key, decimal monthly, decimal annual)
        {
            if (r.Amounts.TryGetValue(key, out var a)) { a.Monthly += monthly; a.Annual += annual; }
            else r.Amounts[key] = new PayrollMatrixAmount { Monthly = monthly, Annual = annual };
        }

        private static void Summarise(PayrollMatrixRow r)
        {
            decimal Sum(char g, bool annual) => r.Amounts.Where(a => a.Key[0] == g).Sum(a => annual ? a.Value.Annual : a.Value.Monthly);
            r.TotalEarnings = Sum('E', false); r.EmployeeDeductions = Sum('D', false); r.EmployerContributions = Sum('C', false);
            r.AnnualEarnings = Sum('E', true); r.AnnualDeductions = Sum('D', true); r.AnnualEmployer = Sum('C', true);
            r.NetSalary = r.TotalEarnings - r.EmployeeDeductions; r.AnnualNet = r.AnnualEarnings - r.AnnualDeductions;
            // employer contributions are inside CTC and are added once; employee deductions are part of earnings and never added to CTC
            r.TotalCtc = r.TotalEarnings + r.EmployerContributions;
            r.AnnualCtc = r.AnnualEarnings + r.AnnualEmployer;
        }

        /// <summary>Engine flags that say a statutory line does not apply (so it is a dash, not a misleading 0).</summary>
        private static bool NotApplicable(string code, CtcStatutoryResult r) => code.ToUpperInvariant() switch
        {
            "EPF_ER" or "EPS_ER" or "EDLI_ER" or "PFADM_ER" => !r.PfApplied,
            "ESI_ER" => !r.EsiApplied,
            "BONUS" => !r.BonusApplied,
            _ => false
        };

        /// <summary>
        /// Runs the existing statutory engine for the CTC that yields the assigned gross: engine gross is ~linear in CTC, so a few
        /// proportional corrections converge to the cent. Result is the same calculation the CTC Builder displays.
        /// </summary>
        private async Task<EngineOut> SolveEmployerAsync(string tenantId, string? state, DateTime asOf, DateTime period, decimal gross, bool pfOn, bool esiCovered)
        {
            decimal ctc = Math.Round(gross * 1.12m, 2);
            CtcStatutoryResult? res = null;
            for (int i = 0; i < 8; i++)
            {
                res = await _config.CalculateAsync(tenantId, state, asOf, new CtcStatutoryInput
                {
                    MonthlyCtc = ctc, PfPolicy = pfOn ? PfWagePolicy.Ceiling : PfWagePolicy.NotApplicable, AlreadyEsiCovered = esiCovered,
                    AutoTds = false, PayrollYear = period.Year, PayrollMonth = period.Month
                });
                if (!res.Valid)
                    return new EngineOut { Note = "Employer cost unavailable: " + string.Join(" ", res.Errors) };
                if (Math.Abs(res.Gross - gross) <= 0.5m) return new EngineOut { Res = res };
                if (res.Gross <= 0m) break;
                ctc = Math.Round(ctc * gross / res.Gross, 2);
            }
            return new EngineOut { Res = res, Note = res == null ? null : $"Employer cost approximated (engine gross {res.Gross:N2} vs assigned {gross:N2})." };
        }

        private static PayrollMatrixResult Finish(PayrollMatrixResult res, List<PayrollMatrixRow> all, List<PayrollMatrixColumn> cols, PayrollMatrixFilter f)
        {
            var withStruct = all.Where(r => r.HasStructure).ToList();
            var tot = new PayrollMatrixRow { EmployeeName = "Grand Total", HasStructure = true };
            foreach (var r in withStruct)
            {
                foreach (var a in r.Amounts) Add(tot, a.Key, a.Value.Monthly, a.Value.Annual);
                tot.TotalEarnings += r.TotalEarnings; tot.EmployeeDeductions += r.EmployeeDeductions; tot.NetSalary += r.NetSalary;
                tot.EmployerContributions += r.EmployerContributions; tot.TotalCtc += r.TotalCtc; tot.AnnualCtc += r.AnnualCtc;
                tot.AnnualEarnings += r.AnnualEarnings; tot.AnnualDeductions += r.AnnualDeductions; tot.AnnualNet += r.AnnualNet; tot.AnnualEmployer += r.AnnualEmployer;
            }
            res.Columns = cols;
            res.Totals = tot;
            res.TotalEmployees = all.Count;
            res.EmployeesWithStructure = withStruct.Count;
            res.Page = Math.Max(1, f.Page);
            res.PageSize = f.PageSize < 0 ? 100 : f.PageSize;
            res.Rows = res.PageSize == 0 ? all : all.Skip((res.Page - 1) * res.PageSize).Take(res.PageSize).ToList();
            return res;
        }
    }
}
