using Application.DTOs.StatutoryReports;
using Application.Interfaces.StatutoryReports;
using Domain.Entities;
using Infrastructure;
using Microsoft.EntityFrameworkCore;
using System.Globalization;
using static Domain.Enums.EnumExtensions;

namespace Application.Services.StatutoryReports
{
    /// <summary>
    /// Employee Statutory &amp; Taxation Reports (phase 1: PF, ESI, Gratuity, Dashboard). READ-ONLY: every query is AsNoTracking and nothing here
    /// writes to Payroll / PayrollDetail. Employee-side amounts come from the processed payroll lines; employer-side amounts and gratuity come from the
    /// effective-dated statutory configuration, through ONE calculator (StatutoryCalculators.cs) shared by every report.
    /// </summary>
    public partial class StatutoryReportService : IStatutoryReportService
    {
        private readonly ApplicationDbContext _ctx;
        public StatutoryReportService(ApplicationDbContext ctx) => _ctx = ctx;

        // ------------------------------------------------------------------ catalog ------------------------------------------------------------------
        private const string CatPf = "Provident Fund", CatGr = "Gratuity", CatEsi = "ESI", CatTax = "Income Tax / TDS", CatOther = "Other Statutory";

        private static readonly List<StatutoryReportInfo> Catalog = new()
        {
            R("pf-employee-wise", CatPf, "Employee-wise PF Report", "PF wages, employee and employer contributions per employee."),
            R("pf-monthly-register", CatPf, "Monthly PF Contribution Register", "Employee x month register with every PF component."),
            R("pf-employer", CatPf, "Employer PF Contribution Report", "Employer EPF, EPS, EDLI and admin charges."),
            R("pf-employee-deduction", CatPf, "Employee PF Deduction Report", "PF deducted in payroll vs the amount expected from the configuration."),
            R("pf-breakup", CatPf, "EPF / EPS / EDLI Breakup", "Particulars / Amount breakup of the total employer liability."),
            R("pf-uan-register", CatPf, "UAN Employee Register", "UAN, PF member and establishment details of every employee.", "employee"),
            R("pf-annual-summary", CatPf, "PF Annual Summary", "Month-wise PF summary for the financial year with grand total."),
            R("pf-wage-ceiling", CatPf, "PF Wage Ceiling Report", "PF wages against the wage ceiling and the contribution basis used."),
            R("pf-challan-reconciliation", CatPf, "PF Challan Reconciliation Report", "Month-wise ECR payable by account vs payroll deduction."),

            R("grat-eligibility", CatGr, "Employee Gratuity Eligibility Report", "Eligibility under the service-period rules, incl. fixed-term employees.", "asOn"),
            R("grat-employee-calculation", CatGr, "Employee-wise Gratuity Calculation", "Detailed calculation for one or all employees.", "asOn,employee,reason"),
            R("grat-provision", CatGr, "Gratuity Provision Report", "Accrued (estimated) liability of current employees - not a settlement.", "asOn"),
            R("grat-department-liability", CatGr, "Department-wise Gratuity Liability", "Estimated liability grouped by department.", "asOn"),
            R("grat-resignation", CatGr, "Gratuity Payable on Resignation", "What would be payable if the employee resigned on the as-on date.", "asOn"),
            R("grat-retirement", CatGr, "Gratuity Payable on Retirement", "Projected gratuity at the retirement date.", "asOn,retirement"),
            R("grat-settlement-register", CatGr, "Gratuity Settlement Register", "Computed settlement for employees who have left.", "period,reason"),
            R("grat-annual-summary", CatGr, "Annual Gratuity Liability Summary", "Department-wise liability movement for the financial year.", "period"),

            R("esi-employee-wise", CatEsi, "Employee-wise ESI Report", "ESI wages with employee and employer contribution per employee."),
            R("esi-monthly-register", CatEsi, "Monthly ESI Contribution Register", "Employee x month ESI register."),
            R("esi-employer", CatEsi, "Employer ESI Contribution", "Employer ESI share per employee."),
            R("esi-employee-deduction", CatEsi, "Employee ESI Deduction", "ESI deducted in payroll vs expected."),
            R("esi-eligibility", CatEsi, "ESI Eligibility Report", "Wage-ceiling eligibility against actual deduction."),
            R("esi-annual-summary", CatEsi, "ESI Annual Summary", "Month-wise ESI summary for the financial year."),

            R("tax-annual-computation", CatTax, "Employee Annual Tax Computation", "Full annual computation per employee from the Tax Computation records."),
            R("tax-monthly-tds", CatTax, "Employee-wise Monthly TDS", "TDS deducted in each processed payroll month."),
            R("tax-taxable-salary-register", CatTax, "Taxable Salary Register", "Gross and taxable earnings per employee per month."),
            R("tax-regime-selection", CatTax, "Tax Regime Selection Report", "Regime chosen in the declaration vs the regime used in computation."),
            R("tax-investment-declaration", CatTax, "Investment Declaration Report", "Declared investments, rent and workflow status per employee."),
            R("tax-proof-verification", CatTax, "Investment Proof Verification Report", "Declaration verification status, verifier remarks and dates."),
            R("tax-exemption-deduction", CatTax, "Tax Exemption and Deduction Report", "Standard deduction, HRA exemption and Chapter VI-A: declared vs applied."),
            R("tax-projected-liability", CatTax, "Projected Tax Liability Report", "Projected annual liability and the monthly TDS going forward."),
            R("tax-remaining-liability", CatTax, "Remaining Tax Liability Report", "Annual liability less the TDS actually deducted in payroll."),
            R("tax-form16-data", CatTax, "Form 16 Data Report", "Part-B style figures per employee for the tax year."),
            R("tax-annual-summary", CatTax, "Annual Tax Summary", "Regime-wise totals with grand total."),

            R("other-professional-tax", CatOther, "Professional Tax Register", "PT deducted per employee per month."),
            R("other-lwf", CatOther, "Labour Welfare Fund Register", "LWF employee and employer share per employee per month."),
            R("other-monthly-liability", CatOther, "Monthly Statutory Liability Summary", "Month-wise PF, ESI, PT, LWF and TDS (employee and employer)."),
            R("other-annual-liability", CatOther, "Annual Statutory Liability Summary", "Head-wise totals for the period, employee vs employer.", "period,category"),
            R("other-employer-summary", CatOther, "Employer Contribution Summary", "Employer EPF, EPS, EDLI, admin, ESI and LWF."),
            R("other-employee-summary", CatOther, "Employee Deduction Summary", "Department-wise PF, ESI, PT, LWF and TDS deducted."),
            R("other-reconciliation", CatOther, "Statutory Compliance Reconciliation", "Payroll vs configuration variances and missing UAN / ESIC numbers."),
        };

        private static StatutoryReportInfo R(string key, string cat, string title, string desc, string filters = "period")
            => new() { Key = key, Category = cat, Title = title, Description = desc, Filters = filters, Available = true };

        public IReadOnlyList<StatutoryReportInfo> GetCatalog() => Catalog;

        // ------------------------------------------------------------------ payroll row loading ------------------------------------------------------------------

        private sealed class StatRow
        {
            public string PayrollId { get; set; } = "";
            public string EmployeeId { get; set; } = "";
            public string Code { get; set; } = "";
            public string Name { get; set; } = "";
            public string? DeptId { get; set; }
            public string? Dept { get; set; }
            public string? Desig { get; set; }
            public int Year { get; set; }
            public int Month { get; set; }
            public decimal Gross { get; set; }
            public decimal PfWages { get; set; }
            public decimal EsiWages { get; set; }
            public decimal EePf { get; set; }
            public decimal EeEsi { get; set; }
            public decimal Pt { get; set; }
            public decimal Lwf { get; set; }
            public decimal Tds { get; set; }
            public string? Pan { get; set; }
            public decimal TaxableEarn { get; set; }
            public ContributionResult C { get; set; } = new();
            public DateTime Period => new(Year, Month, 1);
        }

        private sealed class StatDetail
        {
            public string? Uan { get; set; }
            public string? UanStatus { get; set; }
            public bool? PfApplicable { get; set; }
            public string? PfMember { get; set; }
            public string? PfEstablishment { get; set; }
            public DateTime? PfFrom { get; set; }
            public DateTime? PfTo { get; set; }
            public bool? EsiApplicable { get; set; }
            public string? EsiIp { get; set; }
        }

        private sealed class Loaded
        {
            public List<StatRow> Rows { get; set; } = new();
            public string PeriodText { get; set; } = "";
            public int FromKey { get; set; }
            public int ToKey { get; set; }
            public List<string> Warnings { get; set; } = new();
            public List<CtcStatutoryConfig> Configs { get; set; } = new();
        }

        private static string MonthName(int key) => new DateTime(key / 100, key % 100, 1).ToString("MMM yyyy", CultureInfo.InvariantCulture);

        private async Task<List<CtcStatutoryConfig>> LoadConfigsAsync(string tenantId)
            => await _ctx.CtcStatutoryConfigs.AsNoTracking()
                .Where(c => c.TenantId == tenantId && !c.IsDeleted && c.ConfigStatus == 2).ToListAsync();   // 2 = Approved

        private IQueryable<Payroll> ProcessedPayrolls(string tenantId)
            => _ctx.Payrolls.AsNoTracking().Where(p => p.TenantId == tenantId && !p.IsDeleted && (p.Status == "Processed" || p.Status == "Paid"));

        /// <summary>Resolves the payroll-month window from FinancialYear / From-To / Year+Month; with nothing given it uses the latest processed month.</summary>
        private async Task<(int from, int to)> ResolvePeriodAsync(StatutoryReportFilter f, string tenantId)
        {
            if (!string.IsNullOrWhiteSpace(f.FinancialYearId))
            {
                var fy = await _ctx.FinancialYears.AsNoTracking().Where(x => x.Id == f.FinancialYearId).Select(x => new { x.StartDate, x.EndDate }).FirstOrDefaultAsync();
                if (fy != null) return (fy.StartDate.Year * 100 + fy.StartDate.Month, fy.EndDate.Year * 100 + fy.EndDate.Month);
            }
            if (f.FromDate.HasValue || f.ToDate.HasValue)
            {
                var a = f.FromDate ?? f.ToDate!.Value; var b = f.ToDate ?? f.FromDate!.Value;
                return (a.Year * 100 + a.Month, b.Year * 100 + b.Month);
            }
            if (f.Year is > 0)
                return f.Month is >= 1 and <= 12 ? (f.Year.Value * 100 + f.Month.Value, f.Year.Value * 100 + f.Month.Value) : (f.Year.Value * 100 + 1, f.Year.Value * 100 + 12);

            var latest = await ProcessedPayrolls(tenantId).MaxAsync(p => (int?)(p.SalaryYear * 100 + p.SalaryMonth));
            return latest.HasValue ? (latest.Value, latest.Value) : (0, 0);
        }

        private async Task<Loaded> LoadRowsAsync(StatutoryReportFilter f, string tenantId)
        {
            var res = new Loaded();
            var (from, to) = await ResolvePeriodAsync(f, tenantId);
            res.FromKey = from; res.ToKey = to;
            if (from == 0) { res.Warnings.Add("No processed payroll found. Process payroll first."); return res; }
            res.PeriodText = from == to ? MonthName(from) : $"{MonthName(from)} - {MonthName(to)}";

            var q = ProcessedPayrolls(tenantId).Where(p => p.SalaryYear * 100 + p.SalaryMonth >= from && p.SalaryYear * 100 + p.SalaryMonth <= to);
            if (!string.IsNullOrWhiteSpace(f.CompanyId)) q = q.Where(p => p.CompanyId == f.CompanyId);
            if (!string.IsNullOrWhiteSpace(f.BranchId)) q = q.Where(p => p.BranchId == f.BranchId);
            if (!string.IsNullOrWhiteSpace(f.EmployeeId)) q = q.Where(p => p.EmployeeId == f.EmployeeId);
            if (!string.IsNullOrWhiteSpace(f.DepartmentId)) q = q.Where(p => p.Employee.DepartmentId == f.DepartmentId);
            if (!string.IsNullOrWhiteSpace(f.DesignationId)) q = q.Where(p => p.Employee.DesignationId == f.DesignationId);
            if (f.EmploymentType is > 0) { var et = (EmploymentType)f.EmploymentType.Value; q = q.Where(p => p.Employee.EmploymentType == et); }
            if (string.Equals(f.EmploymentStatus, "Active", StringComparison.OrdinalIgnoreCase)) q = q.Where(p => p.Employee.RelievingDate == null);
            else if (string.Equals(f.EmploymentStatus, "Left", StringComparison.OrdinalIgnoreCase)) q = q.Where(p => p.Employee.RelievingDate != null);

            var pfCodes = StatutoryComponentCodes.EmployeePf; var esiCodes = StatutoryComponentCodes.EmployeeEsi;
            var ptCodes = StatutoryComponentCodes.ProfessionalTax; var lwfCodes = StatutoryComponentCodes.Lwf; var tdsCodes = StatutoryComponentCodes.Tds;

            res.Rows = await q.OrderBy(p => p.Employee.Department.Name).ThenBy(p => p.Employee.EmployeeCode).ThenBy(p => p.SalaryYear).ThenBy(p => p.SalaryMonth)
                .Select(p => new StatRow
                {
                    PayrollId = p.Id,
                    EmployeeId = p.EmployeeId,
                    Code = p.Employee.EmployeeCode,
                    Name = p.Employee.FirstName + " " + (p.Employee.LastName ?? ""),
                    DeptId = p.Employee.DepartmentId,
                    Dept = p.Employee.Department.Name,
                    Desig = p.Employee.Designation.Name,
                    Year = p.SalaryYear,
                    Month = p.SalaryMonth,
                    Gross = p.GrossSalary,
                    PfWages = p.PayrollDetails.Where(d => !d.IsDeleted && d.IsEarning && (d.SalaryComponent.IsPfWage || d.SalaryComponent.IsPFApplicable)).Sum(d => (decimal?)d.Amount) ?? 0m,
                    EsiWages = p.PayrollDetails.Where(d => !d.IsDeleted && d.IsEarning && (d.SalaryComponent.IsEsiWage || d.SalaryComponent.IsESICApplicable)).Sum(d => (decimal?)d.Amount) ?? 0m,
                    EePf = p.PayrollDetails.Where(d => !d.IsDeleted && !d.IsEarning && pfCodes.Contains(d.SalaryComponent.Code.ToUpper())).Sum(d => (decimal?)d.Amount) ?? 0m,
                    EeEsi = p.PayrollDetails.Where(d => !d.IsDeleted && !d.IsEarning && esiCodes.Contains(d.SalaryComponent.Code.ToUpper())).Sum(d => (decimal?)d.Amount) ?? 0m,
                    Pt = p.PayrollDetails.Where(d => !d.IsDeleted && !d.IsEarning && ptCodes.Contains(d.SalaryComponent.Code.ToUpper())).Sum(d => (decimal?)d.Amount) ?? 0m,
                    Lwf = p.PayrollDetails.Where(d => !d.IsDeleted && !d.IsEarning && lwfCodes.Contains(d.SalaryComponent.Code.ToUpper())).Sum(d => (decimal?)d.Amount) ?? 0m,
                    Tds = p.PayrollDetails.Where(d => !d.IsDeleted && !d.IsEarning && tdsCodes.Contains(d.SalaryComponent.Code.ToUpper())).Sum(d => (decimal?)d.Amount) ?? 0m,
                    Pan = p.Employee.PANNumber,
                    TaxableEarn = p.PayrollDetails.Where(d => !d.IsDeleted && d.IsEarning && d.SalaryComponent.IsTaxable).Sum(d => (decimal?)d.Amount) ?? 0m,
                }).ToListAsync();

            res.Configs = await LoadConfigsAsync(tenantId);
            var missing = new HashSet<string>();
            foreach (var r in res.Rows)
            {
                var cfg = StatutoryContributionCalculator.Resolve(res.Configs, r.Year, r.Month);
                if (cfg == null) missing.Add(MonthName(r.Year * 100 + r.Month));
                r.C = StatutoryContributionCalculator.Compute(cfg, r.PfWages, r.EsiWages, r.Gross, r.EePf, r.EeEsi, r.Lwf);
            }
            if (missing.Count > 0)
                res.Warnings.Add("No approved Statutory Configuration for " + string.Join(", ", missing.Take(6)) + ": employer contributions show 0 for those months.");
            if (res.Rows.Count == 0) res.Warnings.Add("No processed payroll matches the selected filters / period.");
            return res;
        }

        private async Task<Dictionary<string, StatDetail>> LoadDetailsAsync(string tenantId)
            => (await _ctx.EmployeeStatutoryDetails.AsNoTracking().Where(d => d.TenantId == tenantId && !d.IsDeleted)
                .Select(d => new { d.EmployeeId, D = new StatDetail
                {
                    Uan = d.UANMasked, UanStatus = d.UANVerificationStatus, PfApplicable = d.IsPFApplicable, PfMember = d.PFMemberIdMasked,
                    PfEstablishment = d.PFEstablishmentName, PfFrom = d.PFEffectiveFrom, PfTo = d.PFEffectiveTo,
                    EsiApplicable = d.IsESICApplicable, EsiIp = d.ESICIPMasked } })
                .ToListAsync()).GroupBy(x => x.EmployeeId).ToDictionary(g => g.Key, g => g.First().D);

        // ------------------------------------------------------------------ table helper ------------------------------------------------------------------

        private sealed class TB
        {
            public ReportTable T { get; } = new();
            public List<List<object?>> Rows { get; } = new();
            public TB(string key, string title, string category, string period)
            { T.ReportKey = key; T.Title = title; T.Category = category; T.PeriodText = period; }
            public TB Col(string header, string type = ReportColumnType.Text, bool total = false) { T.Columns.Add(new ReportColumn { Header = header, Type = type, Total = total }); return this; }
            public TB Dept() { T.DepartmentColumn = T.Columns.Count - 1; return this; }
            public void Add(params object?[] values) => Rows.Add(values.ToList());
            public TB Note(string n) { if (!string.IsNullOrWhiteSpace(n)) T.Notes.Add(n); return this; }
        }

        /// <summary>Applies the Summary (department roll-up) / Department (grouped) views, grand totals and paging.</summary>
        private static ReportTable Finish(TB b, StatutoryReportFilter f, bool export)
        {
            var t = b.T; var rows = b.Rows;
            var view = (f.View ?? "Detail").Trim();

            if (view.Equals("Summary", StringComparison.OrdinalIgnoreCase) && t.DepartmentColumn >= 0)
            {
                var totalCols = t.Columns.Select((c, i) => (c, i)).Where(x => x.c.Total).Select(x => x.i).ToList();
                var sum = new List<List<object?>>();
                foreach (var g in rows.GroupBy(r => Convert.ToString(r[t.DepartmentColumn]) ?? "").OrderBy(g => g.Key))
                {
                    var row = new List<object?> { string.IsNullOrEmpty(g.Key) ? "(No department)" : g.Key, g.Count() };
                    foreach (var i in totalCols) row.Add(g.Sum(r => ReportCell.ToDecimal(r[i])));
                    sum.Add(row);
                }
                var cols = new List<ReportColumn> { new() { Header = "Department" }, new() { Header = "Records", Type = ReportColumnType.Number, Total = true } };
                cols.AddRange(totalCols.Select(i => t.Columns[i]));
                t.Columns = cols; t.DepartmentColumn = 0; rows = sum;
                t.Notes.Add("Summary view: rolled up by department.");
            }
            else if (view.Equals("Department", StringComparison.OrdinalIgnoreCase) && t.DepartmentColumn >= 0)
            {
                var d = t.DepartmentColumn;
                rows = rows.OrderBy(r => Convert.ToString(r[d]) ?? "", StringComparer.OrdinalIgnoreCase).ToList();
            }

            t.TotalRows = rows.Count;
            t.Totals = t.Columns.Select((c, i) => c.Total ? (object?)rows.Sum(r => ReportCell.ToDecimal(r[i])) : null).ToList();

            var pageSize = export ? Math.Max(1, rows.Count) : Math.Clamp(f.PageSize <= 0 ? 100 : f.PageSize, 10, 1000);
            var page = export ? 1 : Math.Max(1, f.Page);
            t.Page = page; t.PageSize = pageSize;
            t.Rows = export ? rows : rows.Skip((page - 1) * pageSize).Take(pageSize).ToList();
            t.GeneratedOn = DateTime.Now;
            return t;
        }

        // ------------------------------------------------------------------ dispatch ------------------------------------------------------------------

        public async Task<ReportTable> RunAsync(string reportKey, StatutoryReportFilter filter, string tenantId, bool export = false)
        {
            filter ??= new StatutoryReportFilter();
            var key = (reportKey ?? "").Trim().ToLowerInvariant();
            if (key.StartsWith("pf-")) return await RunPfAsync(key, filter, tenantId, export);
            if (key.StartsWith("esi-")) return await RunEsiAsync(key, filter, tenantId, export);
            if (key.StartsWith("grat-")) return await RunGratuityAsync(key, filter, tenantId, export);
            if (key.StartsWith("tax-")) return await RunTaxAsync(key, filter, tenantId, export);
            if (key.StartsWith("other-")) return await RunOtherAsync(key, filter, tenantId, export);
            throw new InvalidOperationException("This report is not available yet.");
        }

        // ------------------------------------------------------------------ PF ------------------------------------------------------------------

        private static string Title(string key) => Catalog.First(c => c.Key == key).Title;

        private async Task<ReportTable> RunPfAsync(string key, StatutoryReportFilter f, string tenantId, bool export)
        {
            var title = Catalog.FirstOrDefault(c => c.Key == key)?.Title ?? throw new InvalidOperationException("Unknown report.");

            if (key == "pf-uan-register") return await UanRegisterAsync(f, tenantId, export);

            var d = await LoadRowsAsync(f, tenantId);
            var b = new TB(key, title, CatPf, d.PeriodText);
            foreach (var w in d.Warnings) b.Note(w);
            var uan = (key == "pf-employee-wise" || key == "pf-monthly-register") ? await LoadDetailsAsync(tenantId) : new();
            string Uan(string empId) => uan.TryGetValue(empId, out var s) ? s.Uan ?? "" : "";

            var pfRows = d.Rows.Where(r => r.EePf > 0 || r.PfWages > 0).ToList();
            const string M = ReportColumnType.Money;

            switch (key)
            {
                case "pf-employee-wise":
                    b.Col("Employee Code").Col("Employee Name").Col("Department").Dept().Col("UAN").Col("Months", ReportColumnType.Number, true)
                     .Col("PF Wages", M, true).Col("PF Base", M, true).Col("Employee PF", M, true).Col("Employer EPF", M, true).Col("Employer EPS", M, true)
                     .Col("EDLI", M, true).Col("Admin Charges", M, true).Col("Total Employer", M, true);
                    foreach (var g in d.Rows.GroupBy(r => r.EmployeeId))
                    {
                        var x = g.First();
                        b.Add(x.Code, x.Name, x.Dept, Uan(x.EmployeeId), g.Count(), g.Sum(r => r.PfWages), g.Sum(r => r.C.PfBase), g.Sum(r => r.EePf),
                              g.Sum(r => r.C.EmployerEpf), g.Sum(r => r.C.EmployerEps), g.Sum(r => r.C.Edli), g.Sum(r => r.C.Admin), g.Sum(r => r.C.TotalEmployerPf));
                    }
                    break;

                case "pf-monthly-register":
                    b.Col("Month", ReportColumnType.Date).Col("Employee Code").Col("Employee Name").Col("Department").Dept().Col("UAN")
                     .Col("PF Wages", M, true).Col("PF Base", M, true).Col("Employee PF", M, true).Col("Employer EPF", M, true).Col("Employer EPS", M, true)
                     .Col("EDLI", M, true).Col("Admin Charges", M, true).Col("Total Employer", M, true).Col("Total (EE + ER)", M, true);
                    foreach (var r in d.Rows.OrderBy(r => r.Year * 100 + r.Month).ThenBy(r => r.Code))
                        b.Add(r.Period, r.Code, r.Name, r.Dept, Uan(r.EmployeeId), r.PfWages, r.C.PfBase, r.EePf, r.C.EmployerEpf, r.C.EmployerEps, r.C.Edli, r.C.Admin,
                              r.C.TotalEmployerPf, r.EePf + r.C.TotalEmployerPf);
                    break;

                case "pf-employer":
                    b.Col("Employee Code").Col("Employee Name").Col("Department").Dept().Col("PF Wages", M, true).Col("Employer EPF", M, true).Col("Employer EPS", M, true)
                     .Col("EDLI", M, true).Col("Admin Charges", M, true).Col("Total Employer Liability", M, true);
                    foreach (var g in pfRows.GroupBy(r => r.EmployeeId))
                    {
                        var x = g.First();
                        b.Add(x.Code, x.Name, x.Dept, g.Sum(r => r.PfWages), g.Sum(r => r.C.EmployerEpf), g.Sum(r => r.C.EmployerEps), g.Sum(r => r.C.Edli), g.Sum(r => r.C.Admin), g.Sum(r => r.C.TotalEmployerPf));
                    }
                    b.Note("Employer shares are computed from the approved Statutory Configuration effective in each payroll month (they are not stored in payroll).");
                    break;

                case "pf-employee-deduction":
                    b.Col("Month", ReportColumnType.Date).Col("Employee Code").Col("Employee Name").Col("Department").Dept().Col("PF Wages", M, true)
                     .Col("PF Deducted (Payroll)", M, true).Col("Expected (Configuration)", M, true).Col("Variance", M, true);
                    foreach (var r in pfRows.OrderBy(r => r.Year * 100 + r.Month).ThenBy(r => r.Code))
                        b.Add(r.Period, r.Code, r.Name, r.Dept, r.PfWages, r.EePf, r.C.ExpectedEmployeePf, r.EePf - r.C.ExpectedEmployeePf);
                    b.Note("Variance = deducted in payroll - expected. A non-zero variance means payroll and the statutory configuration disagree.");
                    break;

                case "pf-breakup":
                    b.Col("Particulars").Col("Amount", M, false);
                    b.Add("PF Wages", pfRows.Sum(r => r.PfWages));
                    b.Add("Employee PF", pfRows.Sum(r => r.EePf));
                    b.Add("Employer EPF", pfRows.Sum(r => r.C.EmployerEpf));
                    b.Add("Employer EPS", pfRows.Sum(r => r.C.EmployerEps));
                    b.Add("EDLI", pfRows.Sum(r => r.C.Edli));
                    b.Add("Employer Administration Charges", pfRows.Sum(r => r.C.Admin));
                    b.Add("Total Employer Liability", pfRows.Sum(r => r.C.TotalEmployerPf));
                    b.Note($"Covers {pfRows.Select(r => r.EmployeeId).Distinct().Count()} employee(s), {pfRows.Count} payroll record(s).");
                    break;

                case "pf-annual-summary":
                    b.Col("Month", ReportColumnType.Date).Col("Employees", ReportColumnType.Number, true).Col("PF Wages", M, true).Col("Employee PF", M, true).Col("Employer EPF", M, true)
                     .Col("Employer EPS", M, true).Col("EDLI", M, true).Col("Admin Charges", M, true).Col("Total Employer", M, true).Col("Total (EE + ER)", M, true);
                    foreach (var g in pfRows.GroupBy(r => r.Year * 100 + r.Month).OrderBy(g => g.Key))
                        b.Add(new DateTime(g.Key / 100, g.Key % 100, 1), g.Select(r => r.EmployeeId).Distinct().Count(), g.Sum(r => r.PfWages), g.Sum(r => r.EePf), g.Sum(r => r.C.EmployerEpf),
                              g.Sum(r => r.C.EmployerEps), g.Sum(r => r.C.Edli), g.Sum(r => r.C.Admin), g.Sum(r => r.C.TotalEmployerPf), g.Sum(r => r.EePf + r.C.TotalEmployerPf));
                    b.Note("Choose a Financial Year (or From/To dates) to see the full year.");
                    break;

                case "pf-wage-ceiling":
                    b.Col("Employee Code").Col("Employee Name").Col("Department").Dept().Col("Month", ReportColumnType.Date).Col("PF Wages", M, true).Col("Wage Ceiling", M)
                     .Col("Capped Wages", M, true).Col("Wages Above Ceiling", M, true).Col("Contribution Basis");
                    foreach (var r in pfRows.OrderBy(r => r.Code).ThenBy(r => r.Year * 100 + r.Month))
                        b.Add(r.Code, r.Name, r.Dept, r.Period, r.PfWages, r.C.Ceiling, r.C.CappedWages, Math.Max(0, r.PfWages - r.C.Ceiling),
                              r.EePf <= 0 ? "No PF deducted" : r.C.PfBase > r.C.CappedWages ? "Actual wages" : "Capped at ceiling");
                    break;

                case "pf-challan-reconciliation":
                    b.Col("Month", ReportColumnType.Date).Col("Employees", ReportColumnType.Number, true).Col("A/c 01 (EE + Employer EPF)", M, true).Col("A/c 10 (EPS)", M, true)
                     .Col("A/c 21 (EDLI)", M, true).Col("A/c 02 (Admin)", M, true).Col("Total ECR Payable", M, true).Col("PF Deducted in Payroll", M, true)
                     .Col("Expected Employee PF", M, true).Col("Variance", M, true);
                    foreach (var g in pfRows.GroupBy(r => r.Year * 100 + r.Month).OrderBy(g => g.Key))
                    {
                        var a01 = g.Sum(r => r.EePf + r.C.EmployerEpf);
                        b.Add(new DateTime(g.Key / 100, g.Key % 100, 1), g.Select(r => r.EmployeeId).Distinct().Count(), a01, g.Sum(r => r.C.EmployerEps), g.Sum(r => r.C.Edli), g.Sum(r => r.C.Admin),
                              a01 + g.Sum(r => r.C.EmployerEps + r.C.Edli + r.C.Admin), g.Sum(r => r.EePf), g.Sum(r => r.C.ExpectedEmployeePf), g.Sum(r => r.EePf - r.C.ExpectedEmployeePf));
                    }
                    b.Note("Challan payments (TRRN / date paid) are not recorded in the system yet, so this reconciles payroll to the amount payable, not to the bank challan.");
                    break;
            }
            return Finish(b, f, export);
        }

        private async Task<ReportTable> UanRegisterAsync(StatutoryReportFilter f, string tenantId, bool export)
        {
            var emps = _ctx.Employees.AsNoTracking().Where(e => e.TenantId == tenantId && !e.IsDeleted);
            if (!string.IsNullOrWhiteSpace(f.CompanyId)) emps = emps.Where(e => e.CompanyId == f.CompanyId);
            if (!string.IsNullOrWhiteSpace(f.BranchId)) emps = emps.Where(e => e.BranchId == f.BranchId);
            if (!string.IsNullOrWhiteSpace(f.DepartmentId)) emps = emps.Where(e => e.DepartmentId == f.DepartmentId);
            if (!string.IsNullOrWhiteSpace(f.DesignationId)) emps = emps.Where(e => e.DesignationId == f.DesignationId);
            if (!string.IsNullOrWhiteSpace(f.EmployeeId)) emps = emps.Where(e => e.Id == f.EmployeeId);
            if (f.EmploymentType is > 0) { var et = (EmploymentType)f.EmploymentType.Value; emps = emps.Where(e => e.EmploymentType == et); }
            if (string.Equals(f.EmploymentStatus, "Active", StringComparison.OrdinalIgnoreCase)) emps = emps.Where(e => e.RelievingDate == null);
            else if (string.Equals(f.EmploymentStatus, "Left", StringComparison.OrdinalIgnoreCase)) emps = emps.Where(e => e.RelievingDate != null);

            var list = await emps.OrderBy(e => e.Department.Name).ThenBy(e => e.EmployeeCode)
                .Select(e => new { e.Id, e.EmployeeCode, Name = e.FirstName + " " + (e.LastName ?? ""), Dept = e.Department.Name, e.JoiningDate, e.RelievingDate, e.PANNumber }).ToListAsync();
            var det = await LoadDetailsAsync(tenantId);

            var b = new TB("pf-uan-register", Title("pf-uan-register"), CatPf, "As on " + DateTime.Today.ToString("dd-MMM-yyyy", CultureInfo.InvariantCulture));
            b.Col("Employee Code").Col("Employee Name").Col("Department").Dept().Col("Date of Joining", ReportColumnType.Date).Col("Date of Leaving", ReportColumnType.Date)
             .Col("UAN").Col("UAN Verification").Col("PF Applicable").Col("PF Member ID").Col("Establishment").Col("PF Effective From", ReportColumnType.Date).Col("PF Effective To", ReportColumnType.Date);
            foreach (var e in list)
            {
                det.TryGetValue(e.Id, out var s);
                b.Add(e.EmployeeCode, e.Name, e.Dept, e.JoiningDate, e.RelievingDate, s?.Uan ?? "Not captured", s?.UanStatus ?? "Pending",
                      s?.PfApplicable == null ? "Not determined" : s.PfApplicable == true ? "Yes" : "No", s?.PfMember ?? "", s?.PfEstablishment ?? "", s?.PfFrom, s?.PfTo);
            }
            b.Note("UAN and PF member IDs are shown masked; the full values stay encrypted in the Employee Statutory record.");
            return Finish(b, f, export);
        }

        // ------------------------------------------------------------------ ESI ------------------------------------------------------------------

        private async Task<ReportTable> RunEsiAsync(string key, StatutoryReportFilter f, string tenantId, bool export)
        {
            var title = Catalog.FirstOrDefault(c => c.Key == key)?.Title ?? throw new InvalidOperationException("Unknown report.");
            var d = await LoadRowsAsync(f, tenantId);
            var b = new TB(key, title, CatEsi, d.PeriodText);
            foreach (var w in d.Warnings) b.Note(w);
            const string M = ReportColumnType.Money;
            var esiRows = d.Rows.Where(r => r.EeEsi > 0).ToList();

            switch (key)
            {
                case "esi-employee-wise":
                    var det = await LoadDetailsAsync(tenantId);
                    b.Col("Employee Code").Col("Employee Name").Col("Department").Dept().Col("ESIC IP No.").Col("Months", ReportColumnType.Number, true).Col("ESI Wages", M, true)
                     .Col("Employee ESI", M, true).Col("Employer ESI", M, true).Col("Total ESI", M, true);
                    foreach (var g in esiRows.GroupBy(r => r.EmployeeId))
                    {
                        var x = g.First(); det.TryGetValue(x.EmployeeId, out var s);
                        b.Add(x.Code, x.Name, x.Dept, s?.EsiIp ?? "", g.Count(), g.Sum(r => r.EsiWages > 0 ? r.EsiWages : r.Gross), g.Sum(r => r.EeEsi), g.Sum(r => r.C.EmployerEsi), g.Sum(r => r.EeEsi + r.C.EmployerEsi));
                    }
                    break;

                case "esi-monthly-register":
                    b.Col("Month", ReportColumnType.Date).Col("Employee Code").Col("Employee Name").Col("Department").Dept().Col("ESI Wages", M, true)
                     .Col("Employee ESI", M, true).Col("Employer ESI", M, true).Col("Total ESI", M, true);
                    foreach (var r in esiRows.OrderBy(r => r.Year * 100 + r.Month).ThenBy(r => r.Code))
                        b.Add(r.Period, r.Code, r.Name, r.Dept, r.EsiWages > 0 ? r.EsiWages : r.Gross, r.EeEsi, r.C.EmployerEsi, r.EeEsi + r.C.EmployerEsi);
                    break;

                case "esi-employer":
                    b.Col("Employee Code").Col("Employee Name").Col("Department").Dept().Col("ESI Wages", M, true).Col("Employer ESI", M, true);
                    foreach (var g in esiRows.GroupBy(r => r.EmployeeId))
                    { var x = g.First(); b.Add(x.Code, x.Name, x.Dept, g.Sum(r => r.EsiWages > 0 ? r.EsiWages : r.Gross), g.Sum(r => r.C.EmployerEsi)); }
                    b.Note("Employer ESI is computed from the approved Statutory Configuration effective in each payroll month.");
                    break;

                case "esi-employee-deduction":
                    b.Col("Month", ReportColumnType.Date).Col("Employee Code").Col("Employee Name").Col("Department").Dept().Col("ESI Wages", M, true)
                     .Col("ESI Deducted (Payroll)", M, true).Col("Expected (Configuration)", M, true).Col("Variance", M, true);
                    foreach (var r in esiRows.OrderBy(r => r.Year * 100 + r.Month).ThenBy(r => r.Code))
                        b.Add(r.Period, r.Code, r.Name, r.Dept, r.EsiWages > 0 ? r.EsiWages : r.Gross, r.EeEsi, r.C.ExpectedEmployeeEsi, r.EeEsi - r.C.ExpectedEmployeeEsi);
                    break;

                case "esi-eligibility":
                    var dt = await LoadDetailsAsync(tenantId);
                    b.Col("Employee Code").Col("Employee Name").Col("Department").Dept().Col("Month", ReportColumnType.Date).Col("Gross Salary", M, true).Col("ESI Wages", M, true)
                     .Col("Wage Ceiling", M).Col("ESIC IP No.").Col("ESI Deducted", M, true).Col("Status");
                    foreach (var r in d.Rows.OrderBy(r => r.Code).ThenBy(r => r.Year * 100 + r.Month))
                    {
                        var wages = r.EsiWages > 0 ? r.EsiWages : r.Gross;
                        var ceil = r.C.EsiCeiling > 0 ? r.C.EsiCeiling : StatutoryContributionCalculator.Resolve(d.Configs, r.Year, r.Month)?.EsiWageCeiling ?? 0m;
                        dt.TryGetValue(r.EmployeeId, out var s);
                        bool eligible = ceil > 0 && wages <= ceil;
                        var status = ceil <= 0 ? "No configuration" : eligible ? (r.EeEsi > 0 ? "Eligible - deducting" : "Eligible - NOT deducting")
                                                                               : (r.EeEsi > 0 ? "Above ceiling - still deducting" : "Not eligible (above ceiling)");
                        b.Add(r.Code, r.Name, r.Dept, r.Period, r.Gross, wages, ceil, s?.EsiIp ?? "", r.EeEsi, status);
                    }
                    b.Note("Eligibility is judged on the wage ceiling in the approved Statutory Configuration (disabled-employee ceiling is not applied here).");
                    break;

                case "esi-annual-summary":
                    b.Col("Month", ReportColumnType.Date).Col("Employees", ReportColumnType.Number, true).Col("ESI Wages", M, true).Col("Employee ESI", M, true)
                     .Col("Employer ESI", M, true).Col("Total ESI", M, true);
                    foreach (var g in esiRows.GroupBy(r => r.Year * 100 + r.Month).OrderBy(g => g.Key))
                        b.Add(new DateTime(g.Key / 100, g.Key % 100, 1), g.Select(r => r.EmployeeId).Distinct().Count(), g.Sum(r => r.EsiWages > 0 ? r.EsiWages : r.Gross),
                              g.Sum(r => r.EeEsi), g.Sum(r => r.C.EmployerEsi), g.Sum(r => r.EeEsi + r.C.EmployerEsi));
                    b.Note("Choose a Financial Year (or From/To dates) to see the full year.");
                    break;
            }
            return Finish(b, f, export);
        }

        // ------------------------------------------------------------------ dashboard ------------------------------------------------------------------

        public async Task<StatutoryDashboardDto> GetDashboardAsync(StatutoryReportFilter f, string tenantId)
        {
            f ??= new StatutoryReportFilter();
            var d = await LoadRowsAsync(f, tenantId);
            var dash = new StatutoryDashboardDto { PeriodText = d.PeriodText };
            dash.Warnings.AddRange(d.Warnings);

            var emps = _ctx.Employees.AsNoTracking().Where(e => e.TenantId == tenantId && !e.IsDeleted && e.RelievingDate == null);
            if (!string.IsNullOrWhiteSpace(f.CompanyId)) emps = emps.Where(e => e.CompanyId == f.CompanyId);
            if (!string.IsNullOrWhiteSpace(f.BranchId)) emps = emps.Where(e => e.BranchId == f.BranchId);
            if (!string.IsNullOrWhiteSpace(f.DepartmentId)) emps = emps.Where(e => e.DepartmentId == f.DepartmentId);
            dash.TotalEmployees = await emps.CountAsync();

            dash.PfEligibleEmployees = d.Rows.Where(r => r.EePf > 0).Select(r => r.EmployeeId).Distinct().Count();
            dash.EsiEligibleEmployees = d.Rows.Where(r => r.EeEsi > 0).Select(r => r.EmployeeId).Distinct().Count();
            dash.EmployeePf = d.Rows.Sum(r => r.EePf);
            dash.EmployerPf = d.Rows.Sum(r => r.C.TotalEmployerPf);
            dash.EmployeeEsi = d.Rows.Sum(r => r.EeEsi);
            dash.EmployerEsi = d.Rows.Sum(r => r.C.EmployerEsi);
            dash.MonthlyTds = d.Rows.Sum(r => r.Tds);
            dash.TotalEmployerLiability = dash.EmployerPf + dash.EmployerEsi + d.Rows.Sum(r => r.C.EmployerLwf);

            // Gratuity: accrued liability of current employees as on today (estimate, not a settlement).
            var g = await LoadGratuityRowsAsync(f, tenantId, activeOnly: true);
            dash.EstimatedGratuityLiability = g.Sum(x => x.Calc.Amount);
            dash.Warnings.AddRange(g.Select(x => x.Warning).Where(w => !string.IsNullOrEmpty(w)).Select(w => w!).Distinct().Take(2));

            // Annual tax liability from the (existing) Tax Computation records of the selected / current financial year.
            var fyId = f.FinancialYearId;
            if (string.IsNullOrWhiteSpace(fyId))
                fyId = await _ctx.FinancialYears.AsNoTracking().Where(x => x.TenantId == tenantId && !x.IsDeleted && x.IsCurrent).Select(x => x.Id).FirstOrDefaultAsync();
            if (!string.IsNullOrWhiteSpace(fyId))
                dash.AnnualTaxLiability = await _ctx.EmployeeTaxComputations.AsNoTracking()
                    .Where(x => x.TenantId == tenantId && !x.IsDeleted && x.FinancialYearId == fyId).SumAsync(x => (decimal?)x.AnnualTaxLiability) ?? 0m;
            return dash;
        }
    }
}
