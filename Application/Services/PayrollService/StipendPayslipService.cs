using Application.DTOs.Payroll;
using Application.Interfaces;
using Application.Interfaces.Payroll;
using Domain.Entities;
using Domain.Helper;
using Infrastructure;
using Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using System.Net;

namespace Application.Services.PayrollService
{
    /// <summary>
    /// Stipend payslip: rendered from a locked (Processed / Paid) stipend processing line. Completely separate from the regular payslip.
    /// Nothing is recalculated here - amounts, deductions and the period come from the processing line snapshot.
    /// A payslip is unavailable for Draft / Pending / Approved / Rejected / Cancelled / Reversed runs.
    /// </summary>
    public class StipendPayslipService : IStipendPayslipService
    {
        private readonly ApplicationDbContext _db;
        private readonly IEmailSender _email;
        public StipendPayslipService(ApplicationDbContext db, IEmailSender email) { _db = db; _email = email; }

        private IQueryable<StipendProcessingDetail> Lines(string tenantId)
            => _db.StipendProcessingDetails.Where(d => d.TenantId == tenantId && d.Counted && !d.Excluded
                && (d.Processing!.Status == StipendProcessingStatus.Processed || d.Processing.Status == StipendProcessingStatus.Paid));

        public async Task<StipendPayslipDto?> GetByDetailAsync(string tenantId, string? userId, string detailId)
        {
            var d = await Lines(tenantId).Include(x => x.Processing).Include(x => x.Deductions)
                .Include(x => x.Employee).ThenInclude(e => e!.Department)
                .Include(x => x.Employee).ThenInclude(e => e!.Designation)
                .Include(x => x.Employee).ThenInclude(e => e!.Branch)
                .Include(x => x.Employee).ThenInclude(e => e!.Company)
                .AsSplitQuery().FirstOrDefaultAsync(x => x.Id == detailId);
            return d == null ? null : await BuildAsync(tenantId, userId, d);
        }

        public async Task<StipendPayslipDto?> FindAsync(string tenantId, string? userId, string employeeId, int year, int month)
        {
            var id = await Lines(tenantId).Where(d => d.EmployeeId == employeeId && d.PeriodYear == year && d.PeriodMonth == month).Select(d => d.Id).FirstOrDefaultAsync();
            return id == null ? null : await GetByDetailAsync(tenantId, userId, id);
        }

        private async Task<StipendPayslipDto> BuildAsync(string tenantId, string? userId, StipendProcessingDetail d)
        {
            var run = d.Processing!; var emp = d.Employee!; var co = emp.Company;
            var asg = string.IsNullOrEmpty(d.AssignmentId) ? null : await _db.StipendSalaryAssignments.AsNoTracking().FirstOrDefaultAsync(a => a.Id == d.AssignmentId && a.TenantId == tenantId);
            var st = await _db.StipendSalaryStructures.AsNoTracking().FirstOrDefaultAsync(s => s.TenantId == tenantId && s.StructureCode == d.StructureCode && s.Version == d.StructureVersion);

            // Issue record (created on first view, unique per line).
            var rec = await _db.StipendPayslips.FirstOrDefaultAsync(p => p.TenantId == tenantId && p.DetailId == d.Id);
            if (rec == null)
            {
                _db.StipendPayslips.Add(new StipendPayslip
                {
                    Id = IDManager.GetNewId(new StipendPayslip()), TenantId = tenantId, DetailId = d.Id, ProcessingId = run.Id, EmployeeId = d.EmployeeId,
                    PayslipNumber = $"SPS-{run.PeriodYear}{run.PeriodMonth:00}-{emp.EmployeeCode}", PeriodYear = run.PeriodYear, PeriodMonth = run.PeriodMonth,
                    NetAmount = d.NetAmount, GeneratedBy = userId, CreatedBy = userId ?? "System", CreatedOn = DateTime.UtcNow
                });
                try { await _db.SaveChangesAsync(); } catch (DbUpdateException) { _db.ChangeTracker.Clear(); }
                rec = await _db.StipendPayslips.AsNoTracking().FirstOrDefaultAsync(p => p.TenantId == tenantId && p.DetailId == d.Id);
            }

            string method = d.CalculationMethod switch { StipendCalcMethod.DailyRate => "Daily rate", StipendCalcMethod.HourlyRate => "Hourly rate", StipendCalcMethod.Custom => "Custom", _ => "Fixed" };
            var allowed = new List<string>();
            if (st != null) { if (st.PtApplicable) allowed.Add("PT"); if (st.TdsApplicable) allowed.Add("TDS"); if (st.OtherDeductionsApplicable) allowed.Add("Other"); if (st.RecoveryApplicable) allowed.Add("Recovery"); if (st.AdvanceAdjustmentApplicable) allowed.Add("Advance"); }
            var ded = d.Deductions.Where(x => !x.IsDeleted).ToList();
            string Label(string t) => t switch { "PT" => "Professional Tax", "TDS" => "TDS", "Other" => "Other Deductions", "Recovery" => "Recovery", "Advance" => "Advance Adjustment", _ => t };
            var dedLines = allowed.Union(ded.Select(x => x.DeductionType)).Select(t => new StipendPayslipLine { Component = Label(t), Amount = ded.Where(x => x.DeductionType == t).Sum(x => x.Amount) }).ToList();

            DateTime today = DateTime.Today;
            string status = asg == null ? "-" : asg.Status == StipendAssignmentStatus.Cancelled ? "Cancelled"
                : asg.EffectiveFrom > today ? "Upcoming" : (asg.EffectiveTo.HasValue && asg.EffectiveTo.Value < today ? "Ended" : "Active");
            string type = st?.StipendType ?? "Stipend";
            var notes = new List<string> { $"This is a stipend payslip for {type}.", "No PF / ESI contributions are applicable to this stipend." };
            if (st?.TdsApplicable == true) notes.Add("TDS is applicable as per Income Tax rules, if any.");
            notes.Add("This is a system generated payslip and does not require a signature.");

            // Letterhead follows the employee's branch when it has an address of its own, otherwise the company address.
            var addrSrc = emp.Branch != null && !string.IsNullOrWhiteSpace(emp.Branch.Address)
                ? new[] { emp.Branch.Address, emp.Branch.Pincode } : new[] { co?.Address, co?.Pincode };
            string address = string.Join(", ", addrSrc.Where(x => !string.IsNullOrWhiteSpace(x)));
            return new StipendPayslipDto
            {
                DetailId = d.Id, PayslipNumber = rec?.PayslipNumber ?? "", RunNumber = run.RunNumber, RunStatus = StipendProcessingStatus.Text(run.Status),
                CompanyName = co?.Name, CompanyLogoUrl = co?.Logo, CompanyAddress = address, CompanyPhone = co?.Phone, CompanyEmail = co?.Email, CompanyWebsite = co?.WebsiteUrl,
                EmployeeId = emp.Id, EmployeeCode = emp.EmployeeCode, EmployeeName = $"{emp.FirstName} {emp.LastName}".Trim(), PhotoUrl = emp.FilePath,
                Department = emp.Department?.Name, Designation = emp.Designation?.Name, Location = emp.Branch?.Name, Program = type,
                PeriodText = new DateTime(run.PeriodYear, run.PeriodMonth, 1).ToString("MMM-yyyy"), PeriodYear = run.PeriodYear, PeriodMonth = run.PeriodMonth,
                PayDate = run.PaidOn ?? run.PeriodTo, StartDate = asg?.EffectiveFrom, EndDate = asg?.EffectiveTo, StructureName = st?.Name, StructureCode = d.StructureCode,
                AssignmentStatus = status, CalculationText = d.Breakdown ?? "", PeriodDays = d.PeriodDays, PayableDays = d.PayableDays,
                Earnings = new() { new StipendPayslipLine { Component = $"Stipend ({method})", Amount = d.GrossAmount } },
                Deductions = dedLines, TotalEarnings = d.GrossAmount, TotalDeductions = d.TotalDeductions, NetAmount = d.NetAmount,
                NetInWords = NumberToWordsHelper.ToRupeesInWords(d.NetAmount), Notes = notes, PaymentMethod = d.PaymentMethod, PaymentStatus = d.PaymentStatus
            };
        }

        public async Task<StipendPayslipEmailResult> EmailAsync(string tenantId, string? userId, string detailId)
        {
            var d = await Lines(tenantId).Include(x => x.Processing).Include(x => x.Employee).ThenInclude(e => e!.Company).FirstOrDefaultAsync(x => x.Id == detailId);
            if (d == null) return new() { Sent = false, Message = "Payslip not available for this line." };
            var emp = d.Employee!;
            if (string.IsNullOrWhiteSpace(emp.Email)) return new() { Sent = false, Message = "This employee has no email address on file." };
            var run = d.Processing!;
            string period = new DateTime(run.PeriodYear, run.PeriodMonth, 1).ToString("MMMM yyyy");
            string E(string? s) => WebUtility.HtmlEncode(s ?? "");
            string body = $@"<p>Dear {E(emp.FirstName)},</p>
<p>Your stipend payslip for <strong>{period}</strong> is ready.</p>
<table style=""border-collapse:collapse;margin:12px 0;"">
<tr><td style=""padding:4px 12px 4px 0;color:#5b6b83;"">Net Stipend</td><td style=""padding:4px 0;font-weight:bold;"">&#8377; {d.NetAmount:N2}</td></tr>
<tr><td style=""padding:4px 12px 4px 0;color:#5b6b83;"">In Words</td><td style=""padding:4px 0;"">{E(NumberToWordsHelper.ToRupeesInWords(d.NetAmount))}</td></tr></table>
<p style=""color:#8b93a6;font-size:12px;"">This is a computer generated email from {E(emp.Company?.Name)} HRMS and does not require a signature.</p>";
            bool ok = await _email.SendAsync(emp.Email, $"Your Stipend Payslip - {period}", body, isBodyHtml: true);
            if (ok)
            {
                var rec = await _db.StipendPayslips.FirstOrDefaultAsync(p => p.TenantId == tenantId && p.DetailId == d.Id);
                if (rec != null) { rec.LastEmailedOn = DateTime.UtcNow; rec.EmailCount++; rec.ModifiedBy = userId; rec.ModifiedOn = DateTime.UtcNow; await _db.SaveChangesAsync(); }
            }
            return new() { Sent = ok, Message = ok ? "Stipend payslip emailed to " + emp.Email + "." : "Could not send the email. Check the email settings." };
        }
    }
}
