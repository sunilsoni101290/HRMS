using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Application.DTOs.Training;
using Application.Interfaces.Training;
using Domain.Entities;
using Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace Application.Services.Training
{
    /// <summary>A trainee sees only their own stipend lines, and only from runs HR has Approved or Paid (never Draft or Cancelled, never excluded lines).</summary>
    public class TraineeStipendService : ITraineeStipendService
    {
        private readonly ApplicationDbContext _db;
        public TraineeStipendService(ApplicationDbContext db) { _db = db; }

        private static InvalidOperationException Err(string m) => new(m);
        private static string Label(int y, int m) => new DateTime(y, Math.Clamp(m, 1, 12), 1).ToString("MMMM yyyy");
        private static bool Visible(string runStatus) => runStatus == TraineeStipendRunStatus.Approved || runStatus == TraineeStipendRunStatus.Paid;

        public async Task<TraineeStipendPage> StipendAsync(string traineeId, string tenantId, CancellationToken ct = default)
        {
            var page = new TraineeStipendPage();
            var today = DateTime.Today;
            var asg = await _db.TraineeStipendAssignments.AsNoTracking().Where(a => a.TenantId == tenantId && a.TraineeId == traineeId).OrderByDescending(a => a.EffectiveFrom).ToListAsync(ct);
            var views = asg.Select(a => new TraineeStipendAssignmentView
            {
                StructureCode = a.StructureCode, StructureVersion = a.StructureVersion, Amount = a.Amount, PaymentFrequency = a.PaymentFrequency, PaymentMethod = a.PaymentMethod, EffectiveFrom = a.EffectiveFrom,
                EffectiveTo = a.EffectiveTo, IsCancelled = a.IsCancelled, Remarks = a.Remarks, IsCurrent = !a.IsCancelled && a.EffectiveFrom <= today && (a.EffectiveTo == null || a.EffectiveTo >= today)
            }).ToList();
            page.Current = views.FirstOrDefault(v => v.IsCurrent);
            page.History = views.Where(v => v != page.Current).ToList();

            var rows = await (from l in _db.TraineeStipendRunLines.AsNoTracking() join r in _db.TraineeStipendRuns.AsNoTracking() on l.RunId equals r.Id
                              where l.TenantId == tenantId && l.TraineeId == traineeId && !l.Excluded && (r.Status == TraineeStipendRunStatus.Approved || r.Status == TraineeStipendRunStatus.Paid)
                              orderby l.PeriodYear descending, l.PeriodMonth descending
                              select new { L = l, r.RunNumber, RunStatus = r.Status, r.PaidOn }).ToListAsync(ct);
            page.Payments = rows.Select(x =>
            {
                bool paid = x.RunStatus == TraineeStipendRunStatus.Paid || x.L.PaymentStatus == "Paid";
                return new TraineeStipendPaymentItem
                {
                    LineId = x.L.Id, RunNumber = x.RunNumber, PeriodYear = x.L.PeriodYear, PeriodMonth = x.L.PeriodMonth, PeriodLabel = Label(x.L.PeriodYear, x.L.PeriodMonth), PayableDays = x.L.PayableDays,
                    PeriodDays = x.L.PeriodDays, Gross = x.L.GrossAmount, Deduction = x.L.DeductionAmount, Net = x.L.NetAmount, IsPaid = paid, Status = paid ? "Paid" : "Approved (payment pending)", PaidOn = paid ? x.PaidOn : null
                };
            }).ToList();
            page.TotalPaid = page.Payments.Where(p => p.IsPaid).Sum(p => p.Net);
            page.PendingNet = page.Payments.Where(p => !p.IsPaid).Sum(p => p.Net);
            page.LastPaidOn = page.Payments.Where(p => p.IsPaid && p.PaidOn.HasValue).Select(p => p.PaidOn).Max();
            return page;
        }

        public async Task<TraineeStipendPayslip> PayslipAsync(string traineeId, string tenantId, string lineId, CancellationToken ct = default)
        {
            var x = await (from l in _db.TraineeStipendRunLines.AsNoTracking() join r in _db.TraineeStipendRuns.AsNoTracking() on l.RunId equals r.Id
                           where l.Id == lineId && l.TenantId == tenantId && l.TraineeId == traineeId && !l.Excluded
                           select new { L = l, r.RunNumber, r.Status, r.PeriodFrom, r.PeriodTo, r.PaidOn, r.PaymentReference }).FirstOrDefaultAsync(ct);
            if (x == null || !Visible(x.Status)) throw Err("Payslip not found.");
            var t = await _db.Trainees.AsNoTracking().Where(z => z.Id == traineeId && z.TenantId == tenantId).Select(z => new
            {
                z.FullName, z.TraineeCode, z.CompanyId, z.Mobile, z.Email, z.JoiningDate, z.TrainingStartDate,
                Designation = z.Designation != null ? z.Designation.Name : null,
                Department = z.Department != null ? z.Department.Name : null,
                Location = z.Branch != null ? z.Branch.Name : null,
                BranchAddress = z.Branch != null ? z.Branch.Address : null,
                BranchPincode = z.Branch != null ? z.Branch.Pincode : null
            }).FirstAsync(ct);
            var co = await _db.Companies.AsNoTracking().Where(c => c.TenantId == tenantId && (t.CompanyId == null || c.Id == t.CompanyId)).FirstOrDefaultAsync(ct);
            var bt = await (from m in _db.TrainingBatchTrainees.AsNoTracking() where m.TenantId == tenantId && m.TraineeId == traineeId && m.Status == "Enrolled"
                            orderby m.EnrolledOn descending
                            select new { Batch = m.TrainingBatch!.Name, Program = m.TrainingBatch!.TrainingProgram != null ? m.TrainingBatch!.TrainingProgram.Name : null }).FirstOrDefaultAsync(ct);
            var addrSrc = !string.IsNullOrWhiteSpace(t.BranchAddress) ? new[] { t.BranchAddress, t.BranchPincode } : new[] { co?.Address, co?.Pincode };
            string address = string.Join(", ", addrSrc.Where(a => !string.IsNullOrWhiteSpace(a)));
            bool paid = x.Status == TraineeStipendRunStatus.Paid || x.L.PaymentStatus == "Paid";
            return new TraineeStipendPayslip
            {
                LineId = x.L.Id, RunNumber = x.RunNumber, TraineeName = t.FullName, TraineeCode = t.TraineeCode, PeriodLabel = Label(x.L.PeriodYear, x.L.PeriodMonth), PeriodFrom = x.PeriodFrom, PeriodTo = x.PeriodTo,
                StructureCode = x.L.StructureCode, Rate = x.L.Rate, PeriodDays = x.L.PeriodDays, PayableDays = x.L.PayableDays, AbsentDays = x.L.AbsentDays, Hours = x.L.Hours, Gross = x.L.GrossAmount,
                Deduction = x.L.DeductionAmount, Net = x.L.NetAmount, DeductionRemarks = x.L.DeductionRemarks, Breakdown = x.L.Breakdown, PaymentMethod = x.L.PaymentMethod, IsPaid = paid,
                PaidOn = paid ? x.PaidOn : null, PaymentReference = paid ? x.PaymentReference : null,
                CompanyName = co?.Name, CompanyLogoUrl = co?.Logo, CompanyAddress = address, CompanyPhone = co?.Phone, CompanyEmail = co?.Email, CompanyWebsite = co?.WebsiteUrl,
                Designation = t.Designation, Department = t.Department, Location = t.Location, ProgramName = bt?.Program, BatchName = bt?.Batch,
                JoiningDate = t.TrainingStartDate ?? t.JoiningDate, Mobile = t.Mobile, Email = t.Email,
                NetInWords = Domain.Helper.NumberToWordsHelper.ToRupeesInWords(x.L.NetAmount)
            };
        }
    }
}
