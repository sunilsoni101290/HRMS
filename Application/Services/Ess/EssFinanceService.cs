using Application.DTOs.Ess;
using Application.Interfaces.EmployeeInterface;
using Application.Interfaces.Ess;
using Infrastructure;
using Microsoft.EntityFrameworkCore;
using static Domain.Enums.EnumExtensions;

namespace Application.Services.Ess
{
    /// <summary>
    /// Read-only finance view for the signed-in employee. Nothing is recalculated here: salary comes from the existing profile payroll
    /// summary, payslip amounts from stored Payroll rows (shown only once the existing PayslipRequest workflow completed), tax from the stored
    /// declaration / computation, loans from the stored loan + EMI rows. Writes (payslip request, tax declaration, loan application) stay in
    /// their existing, already permission-checked modules.
    /// </summary>
    public class EssFinanceService : IEssFinanceService
    {
        private readonly ApplicationDbContext _db;
        private readonly IProfileChangeService _profile;
        private readonly IEmployeeProfileService _emp;
        public EssFinanceService(ApplicationDbContext db, IProfileChangeService profile, IEmployeeProfileService emp) { _db = db; _profile = profile; _emp = emp; }

        private static readonly LoanStatus[] OpenLoan = { LoanStatus.Submitted, LoanStatus.PendingApproval, LoanStatus.Approved, LoanStatus.Disbursed, LoanStatus.Active, LoanStatus.PreClosureRequested, LoanStatus.SettlementPending };
        private static readonly LoanStatus[] RunningLoan = { LoanStatus.Disbursed, LoanStatus.Active, LoanStatus.PreClosureRequested, LoanStatus.SettlementPending };

        public async Task<EssFinanceOverviewDto> OverviewAsync(string userId, string tenantId, CancellationToken ct = default)
        {
            var res = new EssFinanceOverviewDto();
            var empId = await _profile.ResolveEmployeeIdAsync(userId, ct);
            if (string.IsNullOrEmpty(empId)) return res;
            res.HasEmployee = true;

            var pay = await _emp.GetPayrollAsync(empId, tenantId, ct);
            res.HasSalaryStructure = pay.HasStructure; res.MonthlyGross = pay.MonthlyEarnings; res.AnnualCtc = pay.AnnualGross;

            var today = DateTime.Today;
            var p = await PayslipsAsync(userId, tenantId, today.Year, ct);
            res.LatestPayslip = p.Rows.OrderByDescending(r => r.Year).ThenByDescending(r => r.Month).FirstOrDefault();

            var tax = await TaxAsync(userId, tenantId, ct);
            res.TaxStatus = tax.DeclarationStatus ?? "Not started"; res.FinancialYear = tax.FinancialYear;

            var loans = await LoansAsync(userId, tenantId, ct);
            res.OpenLoans = loans.Rows.Count(r => r.Kind == "Loan" && r.IsOpen);
            res.OpenAdvances = loans.Rows.Count(r => r.Kind == "Advance" && r.IsOpen);
            res.OutstandingTotal = loans.OutstandingTotal;
            return res;
        }

        public async Task<EssPayslipsDto> PayslipsAsync(string userId, string tenantId, int year, CancellationToken ct = default)
        {
            var res = new EssPayslipsDto();
            var empId = await _profile.ResolveEmployeeIdAsync(userId, ct);
            if (string.IsNullOrEmpty(empId)) return res;
            res.HasEmployee = true;
            if (year < 2000 || year > 2100) year = DateTime.Today.Year;
            res.Year = year;

            res.Years = await _db.Payrolls.AsNoTracking().Where(x => x.EmployeeId == empId && !x.IsDeleted)
                .Select(x => x.SalaryYear).Distinct().OrderByDescending(y => y).ToListAsync(ct);
            if (!res.Years.Contains(year)) res.Years.Insert(0, year);

            var payrolls = await _db.Payrolls.AsNoTracking()
                .Where(x => x.EmployeeId == empId && !x.IsDeleted && x.SalaryYear == year)
                .OrderByDescending(x => x.SalaryMonth)
                .Select(x => new { x.Id, x.SalaryYear, x.SalaryMonth, x.Status, x.GrossSalary, x.NetSalary })
                .ToListAsync(ct);
            var ids = payrolls.Select(x => x.Id).ToList();
            var reqs = await _db.PayslipRequests.AsNoTracking()
                .Where(r => r.EmployeeId == empId && !r.IsDeleted && ids.Contains(r.PayrollId))
                .OrderByDescending(r => r.CreatedOn)
                .Select(r => new { r.Id, r.PayrollId, r.Status })
                .ToListAsync(ct);

            foreach (var p in payrolls)
            {
                var mine = reqs.Where(r => r.PayrollId == p.Id).ToList();
                var done = mine.FirstOrDefault(r => r.Status == PayslipRequestStatus.Completed);
                var last = done ?? mine.FirstOrDefault();
                var inFlight = mine.Any(r => r.Status == PayslipRequestStatus.PendingManagerApproval || r.Status == PayslipRequestStatus.ApprovedByManager
                                          || r.Status == PayslipRequestStatus.PendingFinanceAction || r.Status == PayslipRequestStatus.PayslipGenerated);
                res.Rows.Add(new EssPayslipRowDto
                {
                    PayrollId = p.Id, Year = p.SalaryYear, Month = p.SalaryMonth, PayrollStatus = p.Status ?? "",
                    RequestId = last?.Id, RequestStatus = last?.Status.ToString(),
                    Unlocked = done != null, CanRequest = done == null && !inFlight,
                    Gross = done != null ? p.GrossSalary : null, Net = done != null ? p.NetSalary : null
                });
            }
            return res;
        }

        public async Task<EssSalaryDto> SalaryAsync(string userId, string tenantId, CancellationToken ct = default)
        {
            var res = new EssSalaryDto();
            var empId = await _profile.ResolveEmployeeIdAsync(userId, ct);
            if (string.IsNullOrEmpty(empId)) return res;
            res.HasEmployee = true;
            res.Payroll = await _emp.GetPayrollAsync(empId, tenantId, ct);
            return res;
        }

        public async Task<EssTaxDto> TaxAsync(string userId, string tenantId, CancellationToken ct = default)
        {
            var res = new EssTaxDto();
            var empId = await _profile.ResolveEmployeeIdAsync(userId, ct);
            if (string.IsNullOrEmpty(empId)) return res;
            res.HasEmployee = true;

            var fy = await _db.FinancialYears.AsNoTracking().Where(f => f.TenantId == tenantId && !f.IsDeleted && f.IsCurrent)
                .Select(f => new { f.Id, f.Name }).FirstOrDefaultAsync(ct);
            if (fy == null) return res;
            res.FinancialYearId = fy.Id; res.FinancialYear = fy.Name;

            var d = await _db.TaxDeclarations.AsNoTracking()
                .Where(x => x.EmployeeId == empId && x.FinancialYearId == fy.Id && x.TenantId == tenantId && !x.IsDeleted)
                .Select(x => new { x.Id, x.Status, x.Regime, x.SubmittedOn, x.VerifiedOn, x.VerifierRemarks }).FirstOrDefaultAsync(ct);
            if (d != null)
            {
                res.DeclarationId = d.Id; res.DeclarationStatus = d.Status.ToString(); res.Regime = d.Regime.ToString();
                res.SubmittedOn = d.SubmittedOn; res.VerifiedOn = d.VerifiedOn; res.VerifierRemarks = d.VerifierRemarks;
            }

            var c = await _db.EmployeeTaxComputations.AsNoTracking()
                .Where(x => x.EmployeeId == empId && x.FinancialYearId == fy.Id && !x.IsDeleted)
                .OrderByDescending(x => x.ComputedOn).FirstOrDefaultAsync(ct);
            if (c != null)
                res.Computation = new EssTaxComputationDto
                {
                    Regime = c.Regime.ToString(), AnnualGross = c.AnnualGrossSalary, TaxableIncome = c.TaxableIncome,
                    AnnualTax = c.AnnualTaxLiability, TdsTillDate = c.TdsDeductedTillDate, MonthlyTds = c.MonthlyTdsForRemainingMonths, ComputedOn = c.ComputedOn
                };
            return res;
        }

        public async Task<EssLoansDto> LoansAsync(string userId, string tenantId, CancellationToken ct = default)
        {
            var res = new EssLoansDto();
            var empId = await _profile.ResolveEmployeeIdAsync(userId, ct);
            if (string.IsNullOrEmpty(empId)) return res;
            res.HasEmployee = true;

            var loans = await _db.EmployeeLoans.AsNoTracking()
                .Where(l => l.EmployeeId == empId && l.TenantId == tenantId && !l.IsDeleted && l.Status != LoanStatus.Draft)
                .OrderByDescending(l => l.CreatedOn).Take(100)
                .Select(l => new { l.Id, Type = l.LoanType != null ? l.LoanType.Name : "Loan", Amt = l.ApprovedAmount ?? l.RequestedAmount, l.TenureMonths, l.Status, l.CreatedOn })
                .ToListAsync(ct);
            var loanIds = loans.Select(l => l.Id).ToList();
            var emis = await _db.LoanEmiSchedules.AsNoTracking()
                .Where(e => loanIds.Contains(e.EmployeeLoanId) && !e.IsDeleted && e.Status == InstallmentStatus.Pending)
                .Select(e => new { e.EmployeeLoanId, e.InstallmentNumber, e.DueDate, e.OpeningBalance, e.EmiAmount }).ToListAsync(ct);

            foreach (var l in loans)
            {
                var next = emis.Where(e => e.EmployeeLoanId == l.Id).OrderBy(e => e.InstallmentNumber).FirstOrDefault();
                var running = RunningLoan.Contains(l.Status);
                var row = new EssLoanRowDto
                {
                    Id = l.Id, Kind = "Loan", Type = l.Type, Amount = l.Amt, Installments = l.TenureMonths, Status = l.Status.ToString(),
                    IsOpen = OpenLoan.Contains(l.Status), AppliedOn = l.CreatedOn,
                    Outstanding = running ? next?.OpeningBalance : null, NextDueDate = running ? next?.DueDate : null, NextDueAmount = running ? next?.EmiAmount : null
                };
                if (running && row.Outstanding.HasValue) res.OutstandingTotal += row.Outstanding.Value;
                res.Rows.Add(row);
            }

            var advs = await _db.EmployeeAdvances.AsNoTracking()
                .Where(a => a.EmployeeId == empId && a.TenantId == tenantId && !a.IsDeleted && a.Status != AdvanceStatus.Draft)
                .OrderByDescending(a => a.CreatedOn).Take(100)
                .Select(a => new { a.Id, Type = a.AdvanceType != null ? a.AdvanceType.Name : "Advance", Amt = a.ApprovedAmount ?? a.RequestedAmount, a.InstallmentCount, a.Status, a.OutstandingAmount, a.ClosedOn, a.CreatedOn })
                .ToListAsync(ct);
            var advIds = advs.Select(a => a.Id).ToList();
            var ainst = await _db.AdvanceInstallments.AsNoTracking()
                .Where(i => advIds.Contains(i.EmployeeAdvanceId) && !i.IsDeleted && i.Status == InstallmentStatus.Pending)
                .Select(i => new { i.EmployeeAdvanceId, i.InstallmentNumber, i.DueDate, i.InstallmentAmount }).ToListAsync(ct);
            foreach (var a in advs)
            {
                var next = ainst.Where(i => i.EmployeeAdvanceId == a.Id).OrderBy(i => i.InstallmentNumber).FirstOrDefault();
                var open = a.ClosedOn == null && a.Status != AdvanceStatus.Rejected && a.Status != AdvanceStatus.Cancelled && a.Status != AdvanceStatus.Settled && a.Status != AdvanceStatus.Recovered;
                var disbursed = a.OutstandingAmount > 0;
                res.Rows.Add(new EssLoanRowDto
                {
                    Id = a.Id, Kind = "Advance", Type = a.Type, Amount = a.Amt, Installments = a.InstallmentCount, Status = a.Status.ToString(), IsOpen = open, AppliedOn = a.CreatedOn,
                    Outstanding = disbursed ? a.OutstandingAmount : null, NextDueDate = disbursed ? next?.DueDate : null, NextDueAmount = disbursed ? next?.InstallmentAmount : null
                });
                if (open && disbursed) res.OutstandingTotal += a.OutstandingAmount;
            }
            res.Rows = res.Rows.OrderByDescending(r => r.AppliedOn).ToList();
            return res;
        }
    }
}
