using Application.DTOs.StatutoryReports;
using Domain.Entities;
using Microsoft.EntityFrameworkCore;
using System.Globalization;
using static Domain.Enums.EnumExtensions;

namespace Application.Services.StatutoryReports
{
    /// <summary>Phase 2: Income Tax / TDS reports (read from EmployeeTaxComputation, TaxDeclaration and the processed payroll TDS lines) and the Other Statutory reports.</summary>
    public partial class StatutoryReportService
    {
        private sealed class TaxRow
        {
            public string EmployeeId { get; set; } = "";
            public string Code { get; set; } = "";
            public string Name { get; set; } = "";
            public string? Pan { get; set; }
            public string? Dept { get; set; }
            public TaxRegime Regime { get; set; }
            public decimal Gross { get; set; }
            public decimal StdDed { get; set; }
            public decimal Hra { get; set; }
            public decimal ViA { get; set; }
            public decimal Taxable { get; set; }
            public decimal TaxBefore { get; set; }
            public decimal Rebate { get; set; }
            public decimal Surcharge { get; set; }
            public decimal Cess { get; set; }
            public decimal Liability { get; set; }
            public decimal TdsTillDate { get; set; }
            public decimal MonthlyTds { get; set; }
            public DateTime ComputedOn { get; set; }
            public string? DeclarationId { get; set; }
            public decimal ActualTds { get; set; }   // from processed payroll lines in the tax year
        }

        private sealed class DeclRow
        {
            public string EmployeeId { get; set; } = "";
            public string Code { get; set; } = "";
            public string Name { get; set; } = "";
            public string? Pan { get; set; }
            public string? Dept { get; set; }
            public TaxRegime Regime { get; set; }
            public decimal C80 { get; set; }
            public decimal Nps { get; set; }
            public decimal D80 { get; set; }
            public decimal Home { get; set; }
            public decimal Other { get; set; }
            public decimal Rent { get; set; }
            public bool Metro { get; set; }
            public TaxDeclarationStatus Status { get; set; }
            public DateTime? SubmittedOn { get; set; }
            public DateTime? VerifiedOn { get; set; }
            public string? Remarks { get; set; }
            public decimal Total => C80 + Nps + D80 + Home + Other;
        }

        private async Task<(string id, string name, DateTime start, DateTime end)?> TaxYearAsync(StatutoryReportFilter f, string tenantId)
        {
            var q = _ctx.FinancialYears.AsNoTracking().Where(x => x.TenantId == tenantId && !x.IsDeleted);
            q = !string.IsNullOrWhiteSpace(f.FinancialYearId) ? q.Where(x => x.Id == f.FinancialYearId) : q.Where(x => x.IsCurrent);
            var fy = await q.Select(x => new { x.Id, x.Name, x.StartDate, x.EndDate }).FirstOrDefaultAsync();
            return fy == null ? null : (fy.Id, fy.Name, fy.StartDate.Date, fy.EndDate.Date);
        }

        private async Task<List<TaxRow>> LoadTaxRowsAsync(StatutoryReportFilter f, string tenantId, string fyId, bool withActualTds)
        {
            var q = _ctx.EmployeeTaxComputations.AsNoTracking().Where(c => c.TenantId == tenantId && !c.IsDeleted && c.FinancialYearId == fyId);
            if (!string.IsNullOrWhiteSpace(f.CompanyId)) q = q.Where(c => c.Employee.CompanyId == f.CompanyId);
            if (!string.IsNullOrWhiteSpace(f.BranchId)) q = q.Where(c => c.Employee.BranchId == f.BranchId);
            if (!string.IsNullOrWhiteSpace(f.DepartmentId)) q = q.Where(c => c.Employee.DepartmentId == f.DepartmentId);
            if (!string.IsNullOrWhiteSpace(f.DesignationId)) q = q.Where(c => c.Employee.DesignationId == f.DesignationId);
            if (!string.IsNullOrWhiteSpace(f.EmployeeId)) q = q.Where(c => c.EmployeeId == f.EmployeeId);
            if (f.EmploymentType is > 0) { var et = (EmploymentType)f.EmploymentType.Value; q = q.Where(c => c.Employee.EmploymentType == et); }
            if (string.Equals(f.EmploymentStatus, "Active", StringComparison.OrdinalIgnoreCase)) q = q.Where(c => c.Employee.RelievingDate == null);
            else if (string.Equals(f.EmploymentStatus, "Left", StringComparison.OrdinalIgnoreCase)) q = q.Where(c => c.Employee.RelievingDate != null);

            var rows = await q.OrderBy(c => c.Employee.Department.Name).ThenBy(c => c.Employee.EmployeeCode).Select(c => new TaxRow
            {
                EmployeeId = c.EmployeeId, Code = c.Employee.EmployeeCode, Name = c.Employee.FirstName + " " + (c.Employee.LastName ?? ""),
                Pan = c.Employee.PANNumber, Dept = c.Employee.Department.Name, Regime = c.Regime, Gross = c.AnnualGrossSalary, StdDed = c.StandardDeduction,
                Hra = c.HraExemption, ViA = c.TotalChapterVIADeductions, Taxable = c.TaxableIncome, TaxBefore = c.TaxBeforeCess, Rebate = c.Rebate87A,
                Surcharge = c.Surcharge, Cess = c.HealthEducationCess, Liability = c.AnnualTaxLiability, TdsTillDate = c.TdsDeductedTillDate,
                MonthlyTds = c.MonthlyTdsForRemainingMonths, ComputedOn = c.ComputedOn, DeclarationId = c.TaxDeclarationId
            }).ToListAsync();

            if (withActualTds && rows.Count > 0)
            {
                var pf = new StatutoryReportFilter { FinancialYearId = fyId, CompanyId = f.CompanyId, BranchId = f.BranchId, DepartmentId = f.DepartmentId, EmployeeId = f.EmployeeId };
                var payroll = await LoadRowsAsync(pf, tenantId);
                var tds = payroll.Rows.GroupBy(r => r.EmployeeId).ToDictionary(g => g.Key, g => g.Sum(r => r.Tds));
                foreach (var r in rows) r.ActualTds = tds.TryGetValue(r.EmployeeId, out var v) ? v : 0m;
            }
            return rows;
        }

        private async Task<List<DeclRow>> LoadDeclarationsAsync(StatutoryReportFilter f, string tenantId, string fyId)
        {
            var q = _ctx.TaxDeclarations.AsNoTracking().Where(d => d.TenantId == tenantId && !d.IsDeleted && d.FinancialYearId == fyId);
            if (!string.IsNullOrWhiteSpace(f.CompanyId)) q = q.Where(d => d.Employee.CompanyId == f.CompanyId);
            if (!string.IsNullOrWhiteSpace(f.BranchId)) q = q.Where(d => d.Employee.BranchId == f.BranchId);
            if (!string.IsNullOrWhiteSpace(f.DepartmentId)) q = q.Where(d => d.Employee.DepartmentId == f.DepartmentId);
            if (!string.IsNullOrWhiteSpace(f.DesignationId)) q = q.Where(d => d.Employee.DesignationId == f.DesignationId);
            if (!string.IsNullOrWhiteSpace(f.EmployeeId)) q = q.Where(d => d.EmployeeId == f.EmployeeId);
            if (f.EmploymentType is > 0) { var et = (EmploymentType)f.EmploymentType.Value; q = q.Where(d => d.Employee.EmploymentType == et); }
            if (string.Equals(f.EmploymentStatus, "Active", StringComparison.OrdinalIgnoreCase)) q = q.Where(d => d.Employee.RelievingDate == null);
            else if (string.Equals(f.EmploymentStatus, "Left", StringComparison.OrdinalIgnoreCase)) q = q.Where(d => d.Employee.RelievingDate != null);
            return await q.OrderBy(d => d.Employee.Department.Name).ThenBy(d => d.Employee.EmployeeCode).Select(d => new DeclRow
            {
                EmployeeId = d.EmployeeId, Code = d.Employee.EmployeeCode, Name = d.Employee.FirstName + " " + (d.Employee.LastName ?? ""),
                Pan = d.Employee.PANNumber, Dept = d.Employee.Department.Name, Regime = d.Regime, C80 = d.Section80C, Nps = d.Section80CCD1B, D80 = d.Section80D,
                Home = d.Section24B, Other = d.OtherDeductions, Rent = d.AnnualRentPaid, Metro = d.IsMetroCity, Status = d.Status,
                SubmittedOn = d.SubmittedOn, VerifiedOn = d.VerifiedOn, Remarks = d.VerifierRemarks
            }).ToListAsync();
        }

        private async Task<ReportTable> RunTaxAsync(string key, StatutoryReportFilter f, string tenantId, bool export)
        {
            var title = Catalog.FirstOrDefault(c => c.Key == key)?.Title ?? throw new InvalidOperationException("Unknown report.");
            var fy = await TaxYearAsync(f, tenantId) ?? throw new InvalidOperationException("Select a Financial / Tax Year (no current financial year is configured).");
            var b = new TB(key, title, CatTax, "Tax year " + fy.name);
            const string M = ReportColumnType.Money, D = ReportColumnType.Date, N = ReportColumnType.Number;
            const string NeedCompute = "Only employees with a Tax Computation for this year are listed - run 'Compute for all employees' in Tax Computations first.";
            const string NoPrev = "Previous-employer income and other declared income are not captured in the system yet, so they are not part of these figures.";

            if (key is "tax-monthly-tds" or "tax-taxable-salary-register")
            {
                var pf = new StatutoryReportFilter { FinancialYearId = fy.id, CompanyId = f.CompanyId, BranchId = f.BranchId, DepartmentId = f.DepartmentId, DesignationId = f.DesignationId,
                    EmployeeId = f.EmployeeId, EmploymentType = f.EmploymentType, EmploymentStatus = f.EmploymentStatus, Year = f.Year, Month = f.Month, FromDate = f.FromDate, ToDate = f.ToDate };
                if (f.Year.HasValue || f.FromDate.HasValue || f.ToDate.HasValue) pf.FinancialYearId = null;   // an explicit month / range wins over the year
                var d = await LoadRowsAsync(pf, tenantId);
                b.T.PeriodText = d.PeriodText;
                foreach (var w in d.Warnings) b.Note(w);
                if (key == "tax-monthly-tds")
                {
                    b.Col("Month", D).Col("Employee Code").Col("Employee Name").Col("PAN").Col("Department").Dept().Col("Gross Salary", M, true).Col("Taxable Earnings", M, true).Col("TDS Deducted", M, true);
                    foreach (var r in d.Rows.Where(r => r.Tds > 0 || f.EmployeeId != null).OrderBy(r => r.Code).ThenBy(r => r.Year * 100 + r.Month))
                        b.Add(r.Period, r.Code, r.Name, r.Pan, r.Dept, r.Gross, r.TaxableEarn, r.Tds);
                    b.Note("Only months where TDS was deducted are listed (select an employee to see every month).");
                }
                else
                {
                    b.Col("Month", D).Col("Employee Code").Col("Employee Name").Col("PAN").Col("Department").Dept().Col("Gross Salary", M, true).Col("Taxable Earnings", M, true)
                     .Col("Non-taxable Earnings", M, true).Col("TDS Deducted", M, true);
                    foreach (var r in d.Rows.OrderBy(r => r.Year * 100 + r.Month).ThenBy(r => r.Code))
                        b.Add(r.Period, r.Code, r.Name, r.Pan, r.Dept, r.Gross, r.TaxableEarn, Math.Max(0, r.Gross - r.TaxableEarn), r.Tds);
                    b.Note("Taxable earnings = earning components flagged 'Taxable' in the Salary Component master, as processed in payroll.");
                }
                return Finish(b, f, export);
            }

            if (key is "tax-regime-selection" or "tax-investment-declaration" or "tax-proof-verification" or "tax-exemption-deduction")
            {
                var decl = await LoadDeclarationsAsync(f, tenantId, fy.id);
                var comp = (await LoadTaxRowsAsync(f, tenantId, fy.id, false)).ToDictionary(x => x.EmployeeId);
                switch (key)
                {
                    case "tax-regime-selection":
                    {
                        // every employee with a computation OR a declaration
                        var ids = decl.Select(x => x.EmployeeId).Union(comp.Keys).Distinct().ToList();
                        var dd = decl.ToDictionary(x => x.EmployeeId);
                        b.Col("Employee Code").Col("Employee Name").Col("PAN").Col("Department").Dept().Col("Selected Regime (Declaration)").Col("Declaration Status").Col("Regime Used in Computation").Col("Annual Tax Liability", M, true).Col("Remark");
                        foreach (var id in ids.OrderBy(i => (dd.TryGetValue(i, out var a) ? a.Code : comp[i].Code)))
                        {
                            dd.TryGetValue(id, out var dr); comp.TryGetValue(id, out var cr);
                            var code = dr?.Code ?? cr!.Code; var name = dr?.Name ?? cr!.Name;
                            string remark = dr == null ? "No declaration - default New Regime applied" : dr.Status != TaxDeclarationStatus.Verified ? "Declaration not verified - not used" : cr != null && cr.Regime != dr.Regime ? "Computation regime differs from declaration - recompute" : "";
                            b.Add(code, name, dr?.Pan ?? cr?.Pan, dr?.Dept ?? cr?.Dept, dr?.Regime.ToString() ?? "Not declared", dr?.Status.ToString() ?? "-", cr?.Regime.ToString() ?? "Not computed", cr?.Liability ?? 0m, remark);
                        }
                        break;
                    }
                    case "tax-investment-declaration":
                        b.Col("Employee Code").Col("Employee Name").Col("PAN").Col("Department").Dept().Col("Regime").Col("Sec 80C", M, true).Col("Sec 80CCD(1B)", M, true).Col("Sec 80D", M, true)
                         .Col("Sec 24(b)", M, true).Col("Other Deductions", M, true).Col("Total Declared", M, true).Col("Annual Rent Paid", M, true).Col("Metro City").Col("Status").Col("Submitted On", D);
                        foreach (var r in decl) b.Add(r.Code, r.Name, r.Pan, r.Dept, r.Regime.ToString(), r.C80, r.Nps, r.D80, r.Home, r.Other, r.Total, r.Rent, r.Metro ? "Yes" : "No", r.Status.ToString(), r.SubmittedOn);
                        b.Note("Declared amounts are as entered by the employee; statutory caps are applied only in the tax computation (see Tax Exemption and Deduction Report). Chapter VI-A items apply to the Old Regime.");
                        break;
                    case "tax-proof-verification":
                        b.Col("Employee Code").Col("Employee Name").Col("PAN").Col("Department").Dept().Col("Regime").Col("Total Declared", M, true).Col("Status").Col("Submitted On", D).Col("Verified On", D).Col("Verifier Remarks");
                        foreach (var r in decl.OrderBy(x => x.Status).ThenBy(x => x.Code)) b.Add(r.Code, r.Name, r.Pan, r.Dept, r.Regime.ToString(), r.Total, r.Status.ToString(), r.SubmittedOn, r.VerifiedOn, r.Remarks);
                        b.Note($"Pending (Submitted): {decl.Count(x => x.Status == TaxDeclarationStatus.Submitted)}, Verified: {decl.Count(x => x.Status == TaxDeclarationStatus.Verified)}, Rejected: {decl.Count(x => x.Status == TaxDeclarationStatus.Rejected)}, Draft: {decl.Count(x => x.Status == TaxDeclarationStatus.Draft)}. Only Verified declarations are used by the computation.");
                        break;
                    default: // tax-exemption-deduction
                        b.Col("Employee Code").Col("Employee Name").Col("PAN").Col("Department").Dept().Col("Regime").Col("Standard Deduction", M, true).Col("HRA Exemption", M, true).Col("Declared Chapter VI-A", M, true)
                         .Col("Applied Chapter VI-A (after caps)", M, true).Col("Declared but not allowed", M, true).Col("Total Exemptions + Deductions", M, true);
                        foreach (var c in comp.Values.OrderBy(x => x.Dept).ThenBy(x => x.Code))
                        {
                            var declared = decl.FirstOrDefault(x => x.EmployeeId == c.EmployeeId)?.Total ?? 0m;
                            var notAllowed = c.Regime == TaxRegime.Old ? Math.Max(0, declared - c.ViA) : declared;
                            b.Add(c.Code, c.Name, c.Pan, c.Dept, c.Regime.ToString(), c.StdDed, c.Hra, declared, c.ViA, notAllowed, c.StdDed + c.Hra + c.ViA);
                        }
                        b.Note("Under the New Regime Chapter VI-A and HRA are not allowed, so declared amounts are shown as not allowed. " + NeedCompute);
                        break;
                }
                return Finish(b, f, export);
            }

            // ------- reports built on the stored Tax Computation -------
            bool needActual = key is "tax-remaining-liability" or "tax-projected-liability" or "tax-annual-summary" or "tax-form16-data";
            var rows = await LoadTaxRowsAsync(f, tenantId, fy.id, needActual);
            b.Note(NeedCompute);
            switch (key)
            {
                case "tax-annual-computation":
                    b.Col("Employee Code").Col("Employee Name").Col("PAN").Col("Department").Dept().Col("Tax Year").Col("Regime").Col("Annual Gross Salary", M, true).Col("Exemptions (Std. Deduction + HRA)", M, true)
                     .Col("Eligible Deductions (VI-A)", M, true).Col("Taxable Income", M, true).Col("Income Tax", M, true).Col("Rebate 87A", M, true).Col("Surcharge", M, true)
                     .Col("Health & Education Cess", M, true).Col("Total Tax Liability", M, true).Col("TDS Already Deducted", M, true).Col("Remaining TDS", M, true);
                    foreach (var r in rows) b.Add(r.Code, r.Name, r.Pan, r.Dept, fy.name, r.Regime.ToString(), r.Gross, r.StdDed + r.Hra, r.ViA, r.Taxable, r.TaxBefore, r.Rebate, r.Surcharge, r.Cess, r.Liability, r.ActualTds > 0 ? r.ActualTds : r.TdsTillDate, Math.Max(0, r.Liability - (r.ActualTds > 0 ? r.ActualTds : r.TdsTillDate)));
                    b.Note("Annual CTC is not stored per employee, so it is not shown; Annual Gross Salary is the projected gross used for the computation. TDS already deducted = payroll TDS lines of the tax year (falls back to the figure saved at computation time). " + NoPrev);
                    break;
                case "tax-projected-liability":
                    b.Col("Employee Code").Col("Employee Name").Col("PAN").Col("Department").Dept().Col("Regime").Col("Projected Annual Gross", M, true).Col("Projected Taxable Income", M, true)
                     .Col("Projected Tax Liability", M, true).Col("TDS Deducted So Far", M, true).Col("Monthly TDS (Remaining Months)", M, true).Col("Computed On", D);
                    foreach (var r in rows) b.Add(r.Code, r.Name, r.Pan, r.Dept, r.Regime.ToString(), r.Gross, r.Taxable, r.Liability, r.ActualTds, r.MonthlyTds, r.ComputedOn);
                    b.Note("Projection = salary projected for the whole year by the Tax Computation. Recompute after any change in salary, regime or declaration. " + NoPrev);
                    break;
                case "tax-remaining-liability":
                    b.Col("Employee Code").Col("Employee Name").Col("PAN").Col("Department").Dept().Col("Total Tax Liability", M, true).Col("TDS in Payroll (actual)", M, true)
                     .Col("TDS Saved at Computation", M, true).Col("Remaining Liability", M, true).Col("Monthly TDS Planned", M, true).Col("Status");
                    foreach (var r in rows)
                    {
                        var rem = r.Liability - r.ActualTds;
                        b.Add(r.Code, r.Name, r.Pan, r.Dept, r.Liability, r.ActualTds, r.TdsTillDate, Math.Max(0, rem), r.MonthlyTds, rem > 0.5m ? "TDS pending" : rem < -0.5m ? "Excess TDS deducted" : "Settled");
                    }
                    b.Note("Reconciles the annual liability with the TDS lines of processed payrolls. 'TDS Saved at Computation' is what the computation recorded when it was last run; a difference means payroll has run since.");
                    break;
                case "tax-form16-data":
                    b.Col("Employee Code").Col("Employee Name").Col("PAN").Col("Department").Dept().Col("Assessment Year").Col("Regime").Col("Gross Salary u/s 17(1)", M, true).Col("Standard Deduction 16(ia)", M, true)
                     .Col("HRA Exemption 10(13A)", M, true).Col("Chapter VI-A Deductions", M, true).Col("Total Taxable Income", M, true).Col("Tax on Total Income", M, true).Col("Rebate u/s 87A", M, true)
                     .Col("Surcharge", M, true).Col("Health & Education Cess", M, true).Col("Net Tax Payable", M, true).Col("Tax Deducted at Source", M, true).Col("Balance (Payable) / Refundable", M, true);
                    var ay = $"{fy.end.Year}-{(fy.end.Year + 1) % 100:00}";
                    foreach (var r in rows) b.Add(r.Code, r.Name, r.Pan, r.Dept, ay, r.Regime.ToString(), r.Gross, r.StdDed, r.Hra, r.ViA, r.Taxable, r.TaxBefore, r.Rebate, r.Surcharge, r.Cess, r.Liability, r.ActualTds, r.Liability - r.ActualTds);
                    b.Note("Data to support Form 16 preparation - not the certificate itself (employer TAN, quarterly challan details and previous-employer income are not held here). " + NoPrev);
                    break;
                case "tax-annual-summary":
                    b.Col("Regime").Col("Employees", N, true).Col("Annual Gross", M, true).Col("Taxable Income", M, true).Col("Income Tax", M, true).Col("Rebate 87A", M, true).Col("Surcharge", M, true)
                     .Col("Cess", M, true).Col("Total Tax Liability", M, true).Col("TDS Deducted", M, true).Col("Remaining", M, true);
                    foreach (var g in rows.GroupBy(r => r.Regime).OrderBy(g => g.Key))
                        b.Add(g.Key + " Regime", g.Count(), g.Sum(r => r.Gross), g.Sum(r => r.Taxable), g.Sum(r => r.TaxBefore), g.Sum(r => r.Rebate), g.Sum(r => r.Surcharge), g.Sum(r => r.Cess),
                              g.Sum(r => r.Liability), g.Sum(r => r.ActualTds), g.Sum(r => Math.Max(0, r.Liability - r.ActualTds)));
                    break;
            }
            return Finish(b, f, export);
        }

        // ------------------------------------------------------------------ Other statutory ------------------------------------------------------------------

        private async Task<ReportTable> RunOtherAsync(string key, StatutoryReportFilter f, string tenantId, bool export)
        {
            var title = Catalog.FirstOrDefault(c => c.Key == key)?.Title ?? throw new InvalidOperationException("Unknown report.");
            var d = await LoadRowsAsync(f, tenantId);
            var b = new TB(key, title, CatOther, d.PeriodText);
            foreach (var w in d.Warnings) b.Note(w);
            const string M = ReportColumnType.Money, D = ReportColumnType.Date, N = ReportColumnType.Number;
            var rows = d.Rows;
            DateTime Mth(int k) => new(k / 100, k % 100, 1);

            switch (key)
            {
                case "other-professional-tax":
                    b.Col("Month", D).Col("Employee Code").Col("Employee Name").Col("Department").Dept().Col("Gross Salary", M, true).Col("Professional Tax", M, true);
                    foreach (var r in rows.Where(r => r.Pt > 0).OrderBy(r => r.Year * 100 + r.Month).ThenBy(r => r.Code)) b.Add(r.Period, r.Code, r.Name, r.Dept, r.Gross, r.Pt);
                    b.Note("Professional Tax as deducted in processed payroll (state slabs are applied during payroll, not recomputed here).");
                    break;
                case "other-lwf":
                    b.Col("Month", D).Col("Employee Code").Col("Employee Name").Col("Department").Dept().Col("Gross Salary", M, true).Col("Employee LWF", M, true).Col("Employer LWF", M, true).Col("Total LWF", M, true);
                    foreach (var r in rows.Where(r => r.Lwf > 0).OrderBy(r => r.Year * 100 + r.Month).ThenBy(r => r.Code)) b.Add(r.Period, r.Code, r.Name, r.Dept, r.Gross, r.Lwf, r.C.EmployerLwf, r.Lwf + r.C.EmployerLwf);
                    b.Note("Employer LWF = employee share x the multiple in the Statutory Configuration.");
                    break;
                case "other-monthly-liability":
                    b.Col("Month", D).Col("Employees", N, true).Col("Employee PF", M, true).Col("Employer PF (EPF+EPS+EDLI+Admin)", M, true).Col("Employee ESI", M, true).Col("Employer ESI", M, true)
                     .Col("Professional Tax", M, true).Col("Employee LWF", M, true).Col("Employer LWF", M, true).Col("TDS", M, true).Col("Total Employee Deductions", M, true).Col("Total Employer Liability", M, true);
                    foreach (var g in rows.GroupBy(r => r.Year * 100 + r.Month).OrderBy(g => g.Key))
                        b.Add(Mth(g.Key), g.Select(r => r.EmployeeId).Distinct().Count(), g.Sum(r => r.EePf), g.Sum(r => r.C.TotalEmployerPf), g.Sum(r => r.EeEsi), g.Sum(r => r.C.EmployerEsi), g.Sum(r => r.Pt),
                              g.Sum(r => r.Lwf), g.Sum(r => r.C.EmployerLwf), g.Sum(r => r.Tds), g.Sum(r => r.EePf + r.EeEsi + r.Pt + r.Lwf + r.Tds), g.Sum(r => r.C.TotalEmployerPf + r.C.EmployerEsi + r.C.EmployerLwf));
                    break;
                case "other-annual-liability":
                {
                    var cat = (f.StatutoryCategory ?? "").Trim().ToUpperInvariant();
                    b.Col("Statutory Head").Col("Employee Share", M, true).Col("Employer Share", M, true).Col("Total Liability", M, true);
                    void H(string code, string name, decimal ee, decimal er) { if (cat == "" || cat == code) b.Add(name, ee, er, ee + er); }
                    H("PF", "Provident Fund (EPF + EPS + EDLI + Admin)", rows.Sum(r => r.EePf), rows.Sum(r => r.C.TotalEmployerPf));
                    H("ESI", "Employee State Insurance", rows.Sum(r => r.EeEsi), rows.Sum(r => r.C.EmployerEsi));
                    H("PT", "Professional Tax", rows.Sum(r => r.Pt), 0m);
                    H("LWF", "Labour Welfare Fund", rows.Sum(r => r.Lwf), rows.Sum(r => r.C.EmployerLwf));
                    H("TDS", "Income Tax (TDS)", rows.Sum(r => r.Tds), 0m);
                    b.Note("Choose a Financial Year for the annual view; the Statutory Category filter (PF / ESI / PT / LWF / TDS) shows one head.");
                    break;
                }
                case "other-employer-summary":
                {
                    b.Col("Contribution").Col("Amount", M, true);
                    b.Add("Employer EPF", rows.Sum(r => r.C.EmployerEpf)); b.Add("Employer EPS", rows.Sum(r => r.C.EmployerEps)); b.Add("EDLI", rows.Sum(r => r.C.Edli));
                    b.Add("PF Administration Charges", rows.Sum(r => r.C.Admin)); b.Add("Employer ESI", rows.Sum(r => r.C.EmployerEsi)); b.Add("Employer LWF", rows.Sum(r => r.C.EmployerLwf));
                    b.Note("Computed from the approved Statutory Configuration effective in each payroll month.");
                    break;
                }
                case "other-employee-summary":
                    b.Col("Department").Dept().Col("Employees", N, true).Col("PF", M, true).Col("ESI", M, true).Col("Professional Tax", M, true).Col("LWF", M, true).Col("TDS", M, true).Col("Total Deductions", M, true);
                    foreach (var g in rows.GroupBy(r => r.Dept ?? "(No department)").OrderBy(g => g.Key))
                        b.Add(g.Key, g.Select(r => r.EmployeeId).Distinct().Count(), g.Sum(r => r.EePf), g.Sum(r => r.EeEsi), g.Sum(r => r.Pt), g.Sum(r => r.Lwf), g.Sum(r => r.Tds), g.Sum(r => r.EePf + r.EeEsi + r.Pt + r.Lwf + r.Tds));
                    break;
                case "other-reconciliation":
                {
                    var det = await LoadDetailsAsync(tenantId);
                    b.Col("Month", D).Col("PF Deducted (Payroll)", M, true).Col("PF Expected (Configuration)", M, true).Col("PF Variance", M, true).Col("ESI Deducted (Payroll)", M, true)
                     .Col("ESI Expected (Configuration)", M, true).Col("ESI Variance", M, true).Col("PF Deducted but No UAN", N, true).Col("ESI Deducted but No IP Number", N, true).Col("Result");
                    foreach (var g in rows.GroupBy(r => r.Year * 100 + r.Month).OrderBy(g => g.Key))
                    {
                        var pfv = g.Sum(r => r.EePf - r.C.ExpectedEmployeePf); var esv = g.Sum(r => r.EeEsi - r.C.ExpectedEmployeeEsi);
                        int noUan = g.Count(r => r.EePf > 0 && (!det.TryGetValue(r.EmployeeId, out var s) || string.IsNullOrEmpty(s.Uan)));
                        int noIp = g.Count(r => r.EeEsi > 0 && (!det.TryGetValue(r.EmployeeId, out var s) || string.IsNullOrEmpty(s.EsiIp)));
                        bool ok = Math.Abs(pfv) < 1m && Math.Abs(esv) < 1m && noUan == 0 && noIp == 0;
                        b.Add(Mth(g.Key), g.Sum(r => r.EePf), g.Sum(r => r.C.ExpectedEmployeePf), pfv, g.Sum(r => r.EeEsi), g.Sum(r => r.C.ExpectedEmployeeEsi), esv, noUan, noIp, ok ? "Reconciled" : "Check");
                    }
                    b.Note("Variance = payroll - configuration. 'Check' means a variance of Rs 1 or more, or a deduction made for an employee whose UAN / ESIC IP number is not captured.");
                    break;
                }
            }
            return Finish(b, f, export);
        }
    }
}
