using Application.DTOs.StatutoryReports;
using Domain.Entities;
using Microsoft.EntityFrameworkCore;
using System.Globalization;
using static Domain.Enums.EnumExtensions;

namespace Application.Services.StatutoryReports
{
    public partial class StatutoryReportService
    {
        private sealed class GratRow
        {
            public string Id { get; set; } = "";
            public string Code { get; set; } = "";
            public string Name { get; set; } = "";
            public string? Dept { get; set; }
            public DateTime Doj { get; set; }
            public DateTime? Dol { get; set; }
            public DateTime? Dob { get; set; }
            public EmploymentType Type { get; set; }
            public decimal Wage { get; set; }
            public string WageSource { get; set; } = "";
            public DateTime CalcDate { get; set; }
            public string Reason { get; set; } = "Resignation";
            public GratuityResult Calc { get; set; } = new();
            public string? Warning { get; set; }
        }

        private sealed class WageLine { public string EmployeeId { get; set; } = ""; public int Key { get; set; } public decimal Grat { get; set; } public decimal Basic { get; set; } public decimal Pf { get; set; } }

        private static DateTime AsOn(StatutoryReportFilter f) => (f.AsOnDate ?? DateTime.Today).Date;

        /// <summary>statusMode: active | left | all | filter (use filter.EmploymentStatus).</summary>
        private async Task<List<GratRow>> LoadBaseGratuityAsync(StatutoryReportFilter f, string tenantId, string statusMode)
        {
            var q = _ctx.Employees.AsNoTracking().Where(e => e.TenantId == tenantId && !e.IsDeleted);
            if (!string.IsNullOrWhiteSpace(f.CompanyId)) q = q.Where(e => e.CompanyId == f.CompanyId);
            if (!string.IsNullOrWhiteSpace(f.BranchId)) q = q.Where(e => e.BranchId == f.BranchId);
            if (!string.IsNullOrWhiteSpace(f.DepartmentId)) q = q.Where(e => e.DepartmentId == f.DepartmentId);
            if (!string.IsNullOrWhiteSpace(f.DesignationId)) q = q.Where(e => e.DesignationId == f.DesignationId);
            if (!string.IsNullOrWhiteSpace(f.EmployeeId)) q = q.Where(e => e.Id == f.EmployeeId);
            if (f.EmploymentType is > 0) { var et = (EmploymentType)f.EmploymentType.Value; q = q.Where(e => e.EmploymentType == et); }

            var mode = statusMode == "filter" ? (f.EmploymentStatus ?? "All") : statusMode;
            if (mode.Equals("active", StringComparison.OrdinalIgnoreCase)) q = q.Where(e => e.RelievingDate == null);
            else if (mode.Equals("left", StringComparison.OrdinalIgnoreCase)) q = q.Where(e => e.RelievingDate != null);

            var emps = await q.OrderBy(e => e.Department.Name).ThenBy(e => e.EmployeeCode)
                .Select(e => new GratRow
                {
                    Id = e.Id, Code = e.EmployeeCode, Name = e.FirstName + " " + (e.LastName ?? ""), Dept = e.Department.Name,
                    Doj = e.JoiningDate, Dol = e.RelievingDate, Dob = e.DateOfBirth, Type = e.EmploymentType
                }).ToListAsync();

            // "Last drawn" wages = the employee's most recent processed payroll (read-only).
            var valid = ProcessedPayrolls(tenantId);
            var latestKeys = (await valid.GroupBy(p => p.EmployeeId).Select(g => new { EmployeeId = g.Key, Key = g.Max(p => p.SalaryYear * 100 + p.SalaryMonth) }).ToListAsync())
                .ToDictionary(x => x.EmployeeId, x => x.Key);
            var distinctKeys = latestKeys.Values.Distinct().ToList();
            var basicCodes = StatutoryComponentCodes.Basic;
            var lines = distinctKeys.Count == 0 ? new List<WageLine>() : await valid.Where(p => distinctKeys.Contains(p.SalaryYear * 100 + p.SalaryMonth))
                .Select(p => new WageLine
                {
                    EmployeeId = p.EmployeeId,
                    Key = p.SalaryYear * 100 + p.SalaryMonth,
                    Grat = p.PayrollDetails.Where(d => !d.IsDeleted && d.IsEarning && d.SalaryComponent.IsGratuityWage).Sum(d => (decimal?)d.Amount) ?? 0m,
                    Basic = p.PayrollDetails.Where(d => !d.IsDeleted && d.IsEarning && basicCodes.Contains(d.SalaryComponent.Code.ToUpper())).Sum(d => (decimal?)d.Amount) ?? 0m,
                    Pf = p.PayrollDetails.Where(d => !d.IsDeleted && d.IsEarning && (d.SalaryComponent.IsPfWage || d.SalaryComponent.IsPFApplicable)).Sum(d => (decimal?)d.Amount) ?? 0m,
                }).ToListAsync();
            var wageByEmp = lines.Where(l => latestKeys.TryGetValue(l.EmployeeId, out var k) && k == l.Key)
                                 .GroupBy(l => l.EmployeeId).ToDictionary(g => g.Key, g => (Grat: g.Sum(x => x.Grat), Basic: g.Sum(x => x.Basic), Pf: g.Sum(x => x.Pf)));

            foreach (var r in emps)
            {
                if (wageByEmp.TryGetValue(r.Id, out var w))
                {
                    if (w.Grat > 0) { r.Wage = w.Grat; r.WageSource = "Gratuity wage components"; }
                    else if (w.Basic > 0) { r.Wage = w.Basic; r.WageSource = "Basic / DA (no component flagged as gratuity wage)"; }
                    else if (w.Pf > 0) { r.Wage = w.Pf; r.WageSource = "PF wages (fallback)"; }
                }
                if (r.Wage <= 0) { r.WageSource = "No processed payroll"; r.Warning = "Some employees have no processed payroll, so their gratuity wage is 0."; }
            }
            return emps;
        }

        private async Task<List<GratRow>> LoadGratuityRowsAsync(StatutoryReportFilter f, string tenantId, bool activeOnly,
            Func<GratRow, DateTime?>? calcDate = null, string? reason = null, string statusMode = "")
        {
            var rows = await LoadBaseGratuityAsync(f, tenantId, string.IsNullOrEmpty(statusMode) ? (activeOnly ? "active" : "filter") : statusMode);
            var configs = await LoadConfigsAsync(tenantId);
            var asOn = AsOn(f);
            var keep = new List<GratRow>();
            foreach (var r in rows)
            {
                var date = calcDate?.Invoke(r) ?? (r.Dol.HasValue && r.Dol.Value.Date <= asOn ? r.Dol.Value.Date : asOn);
                if (calcDate != null && date == DateTime.MinValue) continue;   // delegate says "skip this employee"
                r.CalcDate = date;
                r.Reason = string.IsNullOrWhiteSpace(reason) ? (string.IsNullOrWhiteSpace(f.SeparationReason) ? "Resignation" : f.SeparationReason!) : reason!;
                var cfg = StatutoryContributionCalculator.Resolve(configs, date.Year, date.Month);
                if (cfg == null && string.IsNullOrEmpty(r.Warning)) r.Warning = "No approved Statutory Configuration for the calculation date: the standard 15 days / 26 divisor was used.";
                r.Calc = GratuityCalculator.Calculate(r.Doj, date, r.Wage, r.Type, r.Reason, cfg?.GratuityDays ?? 15m, cfg?.GratuityDivisor ?? 26m);
                keep.Add(r);
            }
            return keep;
        }

        private async Task<ReportTable> RunGratuityAsync(string key, StatutoryReportFilter f, string tenantId, bool export)
        {
            var title = Catalog.FirstOrDefault(c => c.Key == key)?.Title ?? throw new InvalidOperationException("Unknown report.");
            var asOn = AsOn(f);
            var period = "As on " + asOn.ToString("dd-MMM-yyyy", CultureInfo.InvariantCulture);
            const string M = ReportColumnType.Money, D = ReportColumnType.Date, N = ReportColumnType.Number;
            var b = new TB(key, title, CatGr, period);

            void Common(bool withBasis = false)
            {
                b.Col("Employee Code").Col("Employee Name").Col("Department").Dept().Col("Date of Joining", D).Col("Date of Leaving", D).Col("Total Service (Years)", N)
                 .Col("Applicable Gratuity Wage", M, true).Col("Estimated Gratuity Amount", M, true).Col("Eligibility Status").Col("Gratuity Paid", M, true).Col("Outstanding Gratuity Liability", M, true);
                if (withBasis) b.Col("Basis");
            }
            // Gratuity paid is not recorded anywhere in the system yet -> always 0, which is stated in the notes.
            void Add(GratRow r, decimal outstanding, bool basis = false)
            {
                if (basis) b.Add(r.Code, r.Name, r.Dept, r.Doj, r.Dol, r.Calc.ServiceYears, r.Wage, r.Calc.Amount, r.Calc.Status, 0m, outstanding, r.Calc.Basis);
                else b.Add(r.Code, r.Name, r.Dept, r.Doj, r.Dol, r.Calc.ServiceYears, r.Wage, r.Calc.Amount, r.Calc.Status, 0m, outstanding);
            }
            const string PaidNote = "Gratuity payments are not recorded in the system yet, so 'Gratuity Paid' is 0 and the whole amount is shown as outstanding.";
            const string RuleNote = "Rules applied: 5 years of service (1 year for fixed-term employees from the Code on Social Security effective date), no minimum on death/disablement, a part-year of more than 6 months counts as a full year, cap per the Act in force on the calculation date. Wage = last drawn processed payroll.";

            switch (key)
            {
                case "grat-eligibility":
                {
                    var rows = await LoadGratuityRowsAsync(f, tenantId, false);
                    Common(true);
                    foreach (var r in rows) Add(r, r.Calc.Eligible ? r.Calc.Amount : 0m, true);
                    b.Note("Estimated amount is what the formula gives on the calculation date; 'Outstanding' is counted only for employees already eligible.").Note(RuleNote).Note(PaidNote);
                    Warn(b, rows);
                    break;
                }
                case "grat-employee-calculation":
                {
                    var rows = await LoadGratuityRowsAsync(f, tenantId, false);
                    b.Col("Employee Code").Col("Employee Name").Col("Department").Dept().Col("Employment Type").Col("Date of Joining", D).Col("Calculation Date", D).Col("Reason")
                     .Col("Service (Years)", N).Col("Completed Years", N).Col("Extra Months", N).Col("Years Counted", N).Col("Last Drawn Wage", M, true).Col("Wage Source")
                     .Col("Divisor", N).Col("Days per Year", N).Col("Formula Amount", M, true).Col("Maximum Limit", M).Col("Capped").Col("Payable Amount", M, true).Col("Status").Col("Basis");
                    foreach (var r in rows)
                    {
                        var c = r.Calc;
                        var formula = c.Capped ? c.MaxAmount : c.Amount;
                        b.Add(r.Code, r.Name, r.Dept, r.Type.ToString(), r.Doj, r.CalcDate, r.Reason, c.ServiceYears, c.CompletedYears, c.ExtraMonths, c.CountedYears, r.Wage, r.WageSource,
                              c.Divisor, c.Days, Math.Round(r.Wage / (c.Divisor <= 0 ? 26m : c.Divisor) * c.Days * c.CountedYears, 2), c.MaxAmount, c.Capped ? "Yes" : "No",
                              c.Eligible ? formula : 0m, c.Status, c.Basis);
                    }
                    b.Note("Gratuity = (Last drawn applicable monthly wage / 26) x 15 x counted service years (divisor and days come from the Statutory Configuration).")
                     .Note("'Payable Amount' is 0 until the employee is eligible. Pick a Separation Reason to see the death / disablement treatment.").Note(RuleNote);
                    Warn(b, rows);
                    break;
                }
                case "grat-provision":
                {
                    var rows = await LoadGratuityRowsAsync(f, tenantId, true);
                    Common();
                    foreach (var r in rows.Where(x => GratuityCalculator.Covered(x.Type))) Add(r, r.Calc.Amount);
                    b.Note("ESTIMATED PROVISION on an accrual basis (wage / 26 x 15 x years), counted for every covered employee whether or not the 5-year condition is met yet. It is not an actuarial valuation and not an actual payable settlement.").Note(PaidNote);
                    Warn(b, rows);
                    break;
                }
                case "grat-department-liability":
                {
                    var rows = (await LoadGratuityRowsAsync(f, tenantId, true)).Where(x => GratuityCalculator.Covered(x.Type)).ToList();
                    b.Col("Department").Dept().Col("Employees", N, true).Col("Eligible Now", N, true).Col("Total Gratuity Wage", M, true).Col("Accrued Liability (Estimate)", M, true).Col("Liability of Eligible Employees", M, true);
                    foreach (var g in rows.GroupBy(r => r.Dept ?? "(No department)").OrderBy(g => g.Key))
                        b.Add(g.Key, g.Count(), g.Count(x => x.Calc.Eligible), g.Sum(x => x.Wage), g.Sum(x => x.Calc.Amount), g.Where(x => x.Calc.Eligible).Sum(x => x.Calc.Amount));
                    b.Note("Estimated liability - not an actual settlement.");
                    Warn(b, rows);
                    break;
                }
                case "grat-resignation":
                {
                    var rows = await LoadGratuityRowsAsync(f, tenantId, true, null, "Resignation");
                    Common(true);
                    foreach (var r in rows) Add(r, r.Calc.Eligible ? r.Calc.Amount : 0m, true);
                    b.Note("What-if: if the employee resigned on the as-on date. Only employees already eligible have an amount payable.").Note(RuleNote).Note(PaidNote);
                    Warn(b, rows);
                    break;
                }
                case "grat-retirement":
                {
                    int age = f.RetirementAge is > 40 and < 80 ? f.RetirementAge!.Value : 60;
                    var rows = await LoadGratuityRowsAsync(f, tenantId, true, r => r.Dob.HasValue ? r.Dob.Value.Date.AddYears(age) : DateTime.MinValue, "Retirement");
                    b.Col("Employee Code").Col("Employee Name").Col("Department").Dept().Col("Date of Joining", D).Col("Retirement Date", D).Col("Service at Retirement (Years)", N)
                     .Col("Applicable Gratuity Wage", M, true).Col("Estimated Gratuity at Retirement", M, true).Col("Eligibility Status").Col("Gratuity Paid", M, true).Col("Outstanding Gratuity Liability", M, true);
                    foreach (var r in rows) b.Add(r.Code, r.Name, r.Dept, r.Doj, r.CalcDate, r.Calc.ServiceYears, r.Wage, r.Calc.Amount, r.Calc.Status, 0m, r.Calc.Eligible ? r.Calc.Amount : 0m);
                    b.Note($"Projected at age {age} (set under Retirement Age). Uses TODAY's last drawn wage, so it is an estimate. Employees without a date of birth are left out.").Note(PaidNote);
                    Warn(b, rows);
                    break;
                }
                case "grat-settlement-register":
                {
                    var (from, to) = await ResolveDatesAsync(f);
                    var rows = (await LoadGratuityRowsAsync(f, tenantId, false, null, null, "left"))
                        .Where(r => r.Dol.HasValue && (from == null || r.Dol.Value.Date >= from) && (to == null || r.Dol.Value.Date <= to)).ToList();
                    b.T.PeriodText = from.HasValue || to.HasValue ? $"{(from?.ToString("dd-MMM-yyyy", CultureInfo.InvariantCulture) ?? "start")} to {(to?.ToString("dd-MMM-yyyy", CultureInfo.InvariantCulture) ?? "today")}" : "All separations";
                    Common(true);
                    foreach (var r in rows) Add(r, r.Calc.Eligible ? r.Calc.Amount : 0m, true);
                    b.Note($"Computed settlement as at each employee's date of leaving, assuming reason '{(string.IsNullOrWhiteSpace(f.SeparationReason) ? "Resignation" : f.SeparationReason)}' (the reason of separation is not stored on the employee record - choose it in the filter).")
                     .Note(RuleNote).Note(PaidNote);
                    Warn(b, rows);
                    break;
                }
                case "grat-annual-summary":
                {
                    var fy = await ResolveFyAsync(f, tenantId);
                    if (fy == null) throw new InvalidOperationException("Select a Financial Year (no current financial year is configured).");
                    var all = await LoadBaseGratuityAsync(f, tenantId, "all");
                    var configs = await LoadConfigsAsync(tenantId);
                    (decimal days, decimal div) Cfg(DateTime d) { var c = StatutoryContributionCalculator.Resolve(configs, d.Year, d.Month); return (c?.GratuityDays ?? 15m, c?.GratuityDivisor ?? 26m); }
                    decimal Liab(GratRow r, DateTime at)
                    {
                        if (!GratuityCalculator.Covered(r.Type) || r.Doj.Date > at || (r.Dol.HasValue && r.Dol.Value.Date <= at)) return 0m;
                        var (dd, dv) = Cfg(at);
                        return GratuityCalculator.Calculate(r.Doj, at, r.Wage, r.Type, "Resignation", dd, dv).Amount;
                    }
                    var open = fy.Value.start.AddDays(-1); var close = fy.Value.end;
                    b.T.PeriodText = $"{fy.Value.start:dd-MMM-yyyy} to {fy.Value.end:dd-MMM-yyyy}";
                    b.Col("Department").Dept().Col("Employees at Close", N, true).Col("Opening Liability", M, true).Col("Closing Liability", M, true).Col("Movement (Provision for the Year)", M, true);
                    foreach (var g in all.GroupBy(r => r.Dept ?? "(No department)").OrderBy(g => g.Key))
                    {
                        var o = g.Sum(r => Liab(r, open)); var c = g.Sum(r => Liab(r, close));
                        b.Add(g.Key, g.Count(r => r.Doj.Date <= close && (!r.Dol.HasValue || r.Dol.Value.Date > close)), o, c, c - o);
                    }
                    b.Note("Estimate: both dates use each employee's CURRENT last drawn wage (salary history is not re-created), so the movement reflects service and joiners/leavers, not past pay rises.");
                    Warn(b, all);
                    break;
                }
            }
            return Finish(b, f, export);
        }

        private static void Warn(TB b, IEnumerable<GratRow> rows)
        {
            foreach (var w in rows.Select(r => r.Warning).Where(w => !string.IsNullOrEmpty(w)).Distinct().Take(3)) b.Note(w!);
        }

        private async Task<(DateTime? from, DateTime? to)> ResolveDatesAsync(StatutoryReportFilter f)
        {
            if (f.FromDate.HasValue || f.ToDate.HasValue) return (f.FromDate?.Date, f.ToDate?.Date);
            if (!string.IsNullOrWhiteSpace(f.FinancialYearId))
            {
                var fy = await _ctx.FinancialYears.AsNoTracking().Where(x => x.Id == f.FinancialYearId).Select(x => new { x.StartDate, x.EndDate }).FirstOrDefaultAsync();
                if (fy != null) return (fy.StartDate.Date, fy.EndDate.Date);
            }
            return (null, null);
        }

        private async Task<(DateTime start, DateTime end)?> ResolveFyAsync(StatutoryReportFilter f, string tenantId)
        {
            var q = _ctx.FinancialYears.AsNoTracking().Where(x => x.TenantId == tenantId && !x.IsDeleted);
            q = !string.IsNullOrWhiteSpace(f.FinancialYearId) ? q.Where(x => x.Id == f.FinancialYearId) : q.Where(x => x.IsCurrent);
            var fy = await q.Select(x => new { x.StartDate, x.EndDate }).FirstOrDefaultAsync();
            return fy == null ? null : (fy.StartDate.Date, fy.EndDate.Date);
        }
    }
}
