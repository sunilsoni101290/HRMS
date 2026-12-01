using Application.DTOs.Payroll;
using Application.Interfaces.Payroll;
using Domain.Entities;
using Infrastructure;
using Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using static Domain.Enums.EnumExtensions;

namespace Application.Services.PayrollService
{
    /// <summary>
    /// Monthly stipend processing for interns / trainees / apprentices. Completely separate from regular payroll.
    /// Rules: amounts come from the assignment SNAPSHOT plus the structure's own proration / attendance rules; PF / ESI / gratuity are
    /// never computed; deductions (PT / TDS / other / recovery / advance) are entered manually and only when the structure enables them;
    /// one live line per employee per month (service guard + filtered unique index); Draft is the only editable state;
    /// Approved runs are locked; Processed / Paid runs can only be reversed (never edited), which frees the period for a fresh run.
    /// </summary>
    public class StipendProcessingService : IStipendProcessingService
    {
        private readonly ApplicationDbContext _db;
        public StipendProcessingService(ApplicationDbContext db) { _db = db; }

        private static readonly string[] DedTypes = { "PT", "TDS", "Other", "Recovery", "Advance" };
        private static string Clean(string? s) => (s ?? "").Trim();
        private static string? CleanN(string? s) { var t = Clean(s); return t.Length == 0 ? null : t; }
        private static decimal R2(decimal v) => Math.Round(v, 2, MidpointRounding.AwayFromZero);

        // ================================================================== list / get
        public async Task<StipendProcessingListResult> ListAsync(string tenantId, StipendProcessingQuery q)
        {
            var query = _db.StipendProcessings.AsNoTracking().Where(x => x.TenantId == tenantId);
            if (q.Year.HasValue) query = query.Where(x => x.PeriodYear == q.Year.Value);
            if (q.Month.HasValue) query = query.Where(x => x.PeriodMonth == q.Month.Value);
            if (!string.IsNullOrWhiteSpace(q.Status))
            {
                int s = Enumerable.Range(1, 8).FirstOrDefault(i => StipendProcessingStatus.Text(i) == q.Status);
                if (s > 0) query = query.Where(x => x.Status == s);
            }
            if (!string.IsNullOrWhiteSpace(q.Employee))
            {
                var t = q.Employee.Trim();
                query = query.Where(x => x.Details.Any(d => d.Employee!.EmployeeCode.Contains(t) || d.Employee.FirstName.Contains(t)
                    || (d.Employee.LastName != null && d.Employee.LastName.Contains(t))));
            }
            var all = _db.StipendProcessings.AsNoTracking().Where(x => x.TenantId == tenantId && (!q.Year.HasValue || x.PeriodYear == q.Year.Value));
            var summary = new StipendProcessingSummary
            {
                Total = await all.CountAsync(),
                Draft = await all.CountAsync(x => x.Status == StipendProcessingStatus.Draft),
                Pending = await all.CountAsync(x => x.Status == StipendProcessingStatus.Pending),
                Approved = await all.CountAsync(x => x.Status == StipendProcessingStatus.Approved),
                Processed = await all.CountAsync(x => x.Status == StipendProcessingStatus.Processed),
                Paid = await all.CountAsync(x => x.Status == StipendProcessingStatus.Paid),
                PaidAmount = await all.Where(x => x.Status == StipendProcessingStatus.Paid).SumAsync(x => (decimal?)x.TotalNet) ?? 0
            };
            int size = q.PageSize is < 5 or > 100 ? 20 : q.PageSize;
            int page = q.Page < 1 ? 1 : q.Page;
            int total = await query.CountAsync();
            var rows = await query.OrderByDescending(x => x.PeriodYear).ThenByDescending(x => x.PeriodMonth).ThenByDescending(x => x.CreatedOn)
                .Skip((page - 1) * size).Take(size).ToListAsync();
            var names = await NamesAsync(rows.Select(r => r.CreatedBy));
            return new StipendProcessingListResult { Items = rows.Select(r => ToDto(r, names)).ToList(), TotalCount = total, Page = page, PageSize = size, Summary = summary };
        }

        public async Task<StipendProcessingDetailDto?> GetAsync(string tenantId, string id)
        {
            var run = await _db.StipendProcessings.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id && x.TenantId == tenantId);
            if (run == null) return null;
            var details = await _db.StipendProcessingDetails.AsNoTracking().Where(d => d.ProcessingId == id && d.TenantId == tenantId)
                .Include(d => d.Employee).ThenInclude(e => e!.Department).Include(d => d.Deductions)
                .OrderBy(d => d.Employee!.EmployeeCode).ToListAsync();
            var events = await _db.StipendApprovalHistories.AsNoTracking()
                .Where(h => h.TenantId == tenantId && h.EntityType == "Processing" && h.EntityId == id).OrderByDescending(h => h.ActionOn).ToListAsync();
            var codes = details.Select(d => d.StructureCode).Distinct().ToList();
            var structs = await _db.StipendSalaryStructures.AsNoTracking().Where(s => s.TenantId == tenantId && codes.Contains(s.StructureCode)).ToListAsync();
            var names = await NamesAsync(events.Select(h => h.ActionBy).Concat(new[] { run.CreatedBy, run.SubmittedBy, run.ApprovedBy, run.ProcessedBy }));

            var dto = new StipendProcessingDetailDto { Run = ToDto(run, names) };
            foreach (var d in details)
            {
                var st = structs.FirstOrDefault(s => s.StructureCode == d.StructureCode && s.Version == d.StructureVersion);
                var allowed = new List<string>();
                if (st != null) { if (st.PtApplicable) allowed.Add("PT"); if (st.TdsApplicable) allowed.Add("TDS"); if (st.OtherDeductionsApplicable) allowed.Add("Other"); if (st.RecoveryApplicable) allowed.Add("Recovery"); if (st.AdvanceAdjustmentApplicable) allowed.Add("Advance"); }
                dto.Lines.Add(new StipendProcessingLineDto
                {
                    Id = d.Id, EmployeeId = d.EmployeeId, EmployeeCode = d.Employee?.EmployeeCode, EmployeeName = $"{d.Employee?.FirstName} {d.Employee?.LastName}".Trim(),
                    Department = d.Employee?.Department?.Name, StructureCode = d.StructureCode, StructureVersion = d.StructureVersion, CalculationMethod = d.CalculationMethod,
                    Rate = d.Rate, RateText = RateText(d.CalculationMethod, d.Rate), ProrationBasis = d.ProrationBasis, PeriodDays = d.PeriodDays, PayableDays = d.PayableDays,
                    AbsentDays = d.AbsentDays, Hours = d.Hours, GrossAmount = d.GrossAmount, TotalDeductions = d.TotalDeductions, NetAmount = d.NetAmount, Breakdown = d.Breakdown,
                    Remarks = d.Remarks, Excluded = d.Excluded, ExcludeReason = d.ExcludeReason, PaymentMethod = d.PaymentMethod, BankAccountReference = d.BankAccountReference,
                    PaymentStatus = d.PaymentStatus, AllowedDeductions = allowed,
                    Deductions = d.Deductions.Where(x => !x.IsDeleted).Select(x => new StipendDeductionDto { Id = x.Id, DeductionType = x.DeductionType, Amount = x.Amount, Remarks = x.Remarks }).ToList()
                });
                if (!d.Excluded && d.PaymentMethod == "BankTransfer" && string.IsNullOrEmpty(d.BankAccountReference))
                    dto.Warnings.Add($"{d.Employee?.EmployeeCode}: no bank account on record for bank transfer.");
            }
            dto.Events = events.Select(h => new StipendHistoryDto
            {
                Action = h.Action, PreviousStatus = h.PreviousStatus.HasValue ? StipendProcessingStatus.Text(h.PreviousStatus.Value) : null,
                NewStatus = StipendProcessingStatus.Text(h.NewStatus), Remarks = h.Remarks, ActionBy = Nm(names, h.ActionBy), ActionOn = h.ActionOn, Version = h.Version
            }).ToList();
            return dto;
        }

        // ================================================================== create / recalculate
        public async Task<StipendProcessingSaveResult> CreateAsync(string tenantId, string? userId, StipendProcessingCreateRequest r)
        {
            if (r.Year < 2000 || r.Year > 2100 || r.Month < 1 || r.Month > 12) throw new InvalidOperationException("Select a valid month and year.");
            var from = new DateTime(r.Year, r.Month, 1);
            var run = new StipendProcessing
            {
                Id = IDManager.GetNewId(new StipendProcessing()), TenantId = tenantId, PeriodYear = r.Year, PeriodMonth = r.Month,
                PeriodFrom = from, PeriodTo = from.AddMonths(1).AddDays(-1), Status = StipendProcessingStatus.Draft, Remarks = CleanN(r.Remarks),
                CreatedBy = userId ?? "System", CreatedOn = DateTime.UtcNow
            };
            int n = await _db.StipendProcessings.IgnoreQueryFilters().CountAsync(x => x.TenantId == tenantId && x.PeriodYear == r.Year && x.PeriodMonth == r.Month) + 1;
            run.RunNumber = $"STP-{r.Year}{r.Month:00}-{n:00}";

            var warnings = new List<string>();
            var lines = await BuildLinesAsync(tenantId, run, r.EmployeeIds, warnings);
            if (lines.Count == 0)
                throw new InvalidOperationException("No eligible stipend assignments are left to process for this month." + (warnings.Count > 0 ? " " + warnings[0] : ""));
            _db.StipendProcessings.Add(run);
            foreach (var l in lines) { l.ProcessingId = run.Id; _db.StipendProcessingDetails.Add(l); }
            Totals(run, lines);
            AddEvent(run, "Created", null, userId, run.Remarks);
            await _db.SaveChangesAsync();
            return new StipendProcessingSaveResult { Id = run.Id, Message = $"Stipend run {run.RunNumber} created with {run.TotalEmployees} employee(s).", Warnings = warnings };
        }

        public async Task<StipendProcessingSaveResult> RecalculateAsync(string tenantId, string? userId, string id)
        {
            var run = await LoadRunAsync(tenantId, id);
            if (run.Status != StipendProcessingStatus.Draft) throw new InvalidOperationException("Only a draft run can be recalculated.");
            var existing = await _db.StipendProcessingDetails.Include(d => d.Deductions).Where(d => d.ProcessingId == id && d.TenantId == tenantId).ToListAsync();
            var warnings = new List<string>();
            var fresh = await BuildLinesAsync(tenantId, run, null, warnings);
            if (fresh.Count == 0) throw new InvalidOperationException("No eligible stipend assignments found for this month.");

            foreach (var f in fresh)
            {
                var old = existing.FirstOrDefault(x => x.EmployeeId == f.EmployeeId);
                if (old == null) { f.ProcessingId = id; _db.StipendProcessingDetails.Add(f); continue; }
                // Update in place: keeps manual exclusions / remarks / deductions and avoids unique-index clashes.
                old.AssignmentId = f.AssignmentId; old.StructureCode = f.StructureCode; old.StructureVersion = f.StructureVersion; old.CalculationMethod = f.CalculationMethod;
                old.Rate = f.Rate; old.ProrationBasis = f.ProrationBasis; old.PeriodDays = f.PeriodDays; old.PayableDays = f.PayableDays; old.AbsentDays = f.AbsentDays;
                old.Hours = f.Hours; old.GrossAmount = f.GrossAmount; old.Breakdown = f.Breakdown; old.PaymentMethod = f.PaymentMethod; old.BankAccountReference = f.BankAccountReference;
                if (!old.Excluded || old.ExcludeReason == "Zero payable amount") { old.Excluded = f.Excluded; old.ExcludeReason = f.ExcludeReason; }
                var ded = old.Deductions.Where(x => !x.IsDeleted).Sum(x => x.Amount);
                old.TotalDeductions = ded;
                if (ded > old.GrossAmount) { warnings.Add($"Deductions exceed the recalculated stipend for line {old.EmployeeId}; net set to 0."); }
                old.NetAmount = Math.Max(0, old.GrossAmount - ded);
                old.ModifiedBy = userId; old.ModifiedOn = DateTime.UtcNow;
                existing.Remove(old);
            }
            foreach (var gone in existing) _db.StipendProcessingDetails.Remove(gone); // no longer eligible (soft delete)
            await _db.SaveChangesAsync();
            var current = await _db.StipendProcessingDetails.Where(d => d.ProcessingId == id && d.TenantId == tenantId).ToListAsync();
            Totals(run, current);
            run.ModifiedBy = userId; run.ModifiedOn = DateTime.UtcNow;
            AddEvent(run, "Recalculated", run.Status, userId, null);
            await _db.SaveChangesAsync();
            return new StipendProcessingSaveResult { Id = id, Message = "Run recalculated.", Warnings = warnings };
        }

        public async Task UpdateLineAsync(string tenantId, string? userId, string lineId, StipendLineUpdate u)
        {
            var d = await _db.StipendProcessingDetails.Include(x => x.Deductions).Include(x => x.Processing)
                .FirstOrDefaultAsync(x => x.Id == lineId && x.TenantId == tenantId) ?? throw new InvalidOperationException("Line not found.");
            var run = d.Processing!;
            if (run.Status != StipendProcessingStatus.Draft) throw new InvalidOperationException("Only a draft run can be edited.");
            if (u.Excluded && string.IsNullOrWhiteSpace(u.ExcludeReason)) throw new InvalidOperationException("A reason is required to exclude an employee.");

            var st = await _db.StipendSalaryStructures.AsNoTracking().FirstOrDefaultAsync(s => s.TenantId == tenantId && s.StructureCode == d.StructureCode && s.Version == d.StructureVersion);
            var allowed = new HashSet<string>();
            if (st != null) { if (st.PtApplicable) allowed.Add("PT"); if (st.TdsApplicable) allowed.Add("TDS"); if (st.OtherDeductionsApplicable) allowed.Add("Other"); if (st.RecoveryApplicable) allowed.Add("Recovery"); if (st.AdvanceAdjustmentApplicable) allowed.Add("Advance"); }
            var items = (u.Deductions ?? new()).Where(x => x.Amount != 0 || !string.IsNullOrWhiteSpace(x.Remarks)).ToList();
            foreach (var x in items)
            {
                if (!DedTypes.Contains(x.DeductionType)) throw new InvalidOperationException($"Unknown deduction type '{x.DeductionType}'.");
                if (!allowed.Contains(x.DeductionType)) throw new InvalidOperationException($"{x.DeductionType} deduction is not enabled on structure {d.StructureCode}.");
                if (x.Amount < 0) throw new InvalidOperationException("Deduction amounts cannot be negative.");
            }
            var total = R2(items.Sum(x => x.Amount));
            if (total > d.GrossAmount) throw new InvalidOperationException("Total deductions cannot exceed the stipend amount.");

            foreach (var old in d.Deductions.Where(x => !x.IsDeleted).ToList()) _db.StipendDeductions.Remove(old);
            foreach (var x in items)
                _db.StipendDeductions.Add(new StipendDeduction
                {
                    Id = IDManager.GetNewId(new StipendDeduction()), TenantId = tenantId, DetailId = d.Id, DeductionType = x.DeductionType, Amount = R2(x.Amount),
                    Remarks = CleanN(x.Remarks), CreatedBy = userId ?? "System", CreatedOn = DateTime.UtcNow
                });
            d.Excluded = u.Excluded; d.ExcludeReason = u.Excluded ? CleanN(u.ExcludeReason) : null; d.Remarks = CleanN(u.Remarks);
            d.TotalDeductions = total; d.NetAmount = d.GrossAmount - total;
            d.ModifiedBy = userId; d.ModifiedOn = DateTime.UtcNow;
            await _db.SaveChangesAsync();
            var all = await _db.StipendProcessingDetails.Where(x => x.ProcessingId == run.Id && x.TenantId == tenantId).ToListAsync();
            Totals(run, all);
            run.ModifiedBy = userId; run.ModifiedOn = DateTime.UtcNow;
            await _db.SaveChangesAsync();
        }

        // ================================================================== workflow
        public async Task SubmitAsync(string tenantId, string? userId, string id, string? remarks)
        {
            var run = await LoadRunAsync(tenantId, id);
            if (run.Status != StipendProcessingStatus.Draft) throw new InvalidOperationException("Only a draft run can be submitted.");
            if (run.TotalEmployees == 0) throw new InvalidOperationException("The run has no payable employees.");
            int prev = run.Status; run.Status = StipendProcessingStatus.Pending; run.SubmittedBy = userId; run.SubmittedOn = DateTime.UtcNow;
            Touch(run, userId); AddEvent(run, "Submitted", prev, userId, remarks);
            await _db.SaveChangesAsync();
        }

        public async Task ApproveAsync(string tenantId, string? userId, string id, string? remarks)
        {
            var run = await LoadRunAsync(tenantId, id);
            if (run.Status != StipendProcessingStatus.Pending) throw new InvalidOperationException("Only a pending run can be approved.");
            int prev = run.Status; run.Status = StipendProcessingStatus.Approved; run.ApprovedBy = userId; run.ApprovedOn = DateTime.UtcNow; run.ApprovalRemarks = CleanN(remarks);
            Touch(run, userId); AddEvent(run, "Approved", prev, userId, remarks);
            await _db.SaveChangesAsync();
        }

        public async Task RejectAsync(string tenantId, string? userId, string id, string? remarks)
        {
            var run = await LoadRunAsync(tenantId, id);
            if (run.Status != StipendProcessingStatus.Pending) throw new InvalidOperationException("Only a pending run can be rejected.");
            if (string.IsNullOrWhiteSpace(remarks)) throw new InvalidOperationException("Remarks are required to reject a run.");
            await Release(run, StipendProcessingStatus.Rejected, "Rejected", userId, remarks, null);
        }

        public async Task ProcessAsync(string tenantId, string? userId, string id, string? remarks)
        {
            var run = await LoadRunAsync(tenantId, id);
            if (run.Status != StipendProcessingStatus.Approved) throw new InvalidOperationException("Only an approved run can be processed.");
            int prev = run.Status; run.Status = StipendProcessingStatus.Processed; run.ProcessedBy = userId; run.ProcessedOn = DateTime.UtcNow;
            Touch(run, userId); AddEvent(run, "Processed", prev, userId, remarks);
            await _db.SaveChangesAsync();
        }

        public async Task PayAsync(string tenantId, string? userId, string id, StipendPayRequest r)
        {
            var run = await LoadRunAsync(tenantId, id);
            if (run.Status != StipendProcessingStatus.Processed) throw new InvalidOperationException("Only a processed run can be marked as paid.");
            if (r.PaidOn.Date > DateTime.Today) throw new InvalidOperationException("Payment date cannot be in the future.");
            var lines = await _db.StipendProcessingDetails.Where(d => d.ProcessingId == id && d.TenantId == tenantId && !d.Excluded).ToListAsync();
            foreach (var d in lines)
            {
                d.PaymentStatus = "Paid"; d.ModifiedBy = userId; d.ModifiedOn = DateTime.UtcNow;
                _db.StipendPaymentHistories.Add(new StipendPaymentHistory
                {
                    Id = IDManager.GetNewId(new StipendPaymentHistory()), TenantId = tenantId, ProcessingId = id, DetailId = d.Id, EmployeeId = d.EmployeeId, Amount = d.NetAmount,
                    PaymentMethod = d.PaymentMethod, Reference = CleanN(r.Reference), PaidOn = r.PaidOn.Date, Status = "Paid", RecordedBy = userId, Remarks = CleanN(r.Remarks),
                    CreatedBy = userId ?? "System", CreatedOn = DateTime.UtcNow
                });
            }
            int prev = run.Status; run.Status = StipendProcessingStatus.Paid; run.PaidOn = r.PaidOn.Date; run.PaymentReference = CleanN(r.Reference);
            Touch(run, userId); AddEvent(run, "Paid", prev, userId, r.Remarks);
            await _db.SaveChangesAsync();
        }

        public async Task CancelAsync(string tenantId, string? userId, string id, string? remarks)
        {
            var run = await LoadRunAsync(tenantId, id);
            if (run.Status is not (StipendProcessingStatus.Draft or StipendProcessingStatus.Pending or StipendProcessingStatus.Approved or StipendProcessingStatus.Rejected))
                throw new InvalidOperationException("A processed or paid run cannot be cancelled; reverse it instead.");
            if (string.IsNullOrWhiteSpace(remarks)) throw new InvalidOperationException("Remarks are required to cancel a run.");
            await Release(run, StipendProcessingStatus.Cancelled, "Cancelled", userId, remarks, null);
        }

        public async Task ReverseAsync(string tenantId, string? userId, string id, string? remarks)
        {
            var run = await LoadRunAsync(tenantId, id);
            if (run.Status is not (StipendProcessingStatus.Processed or StipendProcessingStatus.Paid))
                throw new InvalidOperationException("Only a processed or paid run can be reversed.");
            if (string.IsNullOrWhiteSpace(remarks)) throw new InvalidOperationException("Remarks are required to reverse a run.");
            await Release(run, StipendProcessingStatus.Reversed, "Reversed", userId, remarks, run.Status == StipendProcessingStatus.Paid);
        }

        /// <summary>Moves a run to a terminal state and frees its employee-months (Counted = false) so the period can be run again.</summary>
        private async Task Release(StipendProcessing run, int newStatus, string action, string? userId, string? remarks, bool? wasPaid)
        {
            var lines = await _db.StipendProcessingDetails.Where(d => d.ProcessingId == run.Id && d.TenantId == run.TenantId).ToListAsync();
            foreach (var d in lines)
            {
                d.Counted = false; d.ModifiedBy = userId; d.ModifiedOn = DateTime.UtcNow;
                if (wasPaid == true && !d.Excluded && d.PaymentStatus == "Paid")
                {
                    d.PaymentStatus = "Reversed";
                    _db.StipendPaymentHistories.Add(new StipendPaymentHistory
                    {
                        Id = IDManager.GetNewId(new StipendPaymentHistory()), TenantId = run.TenantId, ProcessingId = run.Id, DetailId = d.Id, EmployeeId = d.EmployeeId, Amount = -d.NetAmount,
                        PaymentMethod = d.PaymentMethod, Reference = run.PaymentReference, PaidOn = DateTime.Today, Status = "Reversed", RecordedBy = userId, Remarks = CleanN(remarks),
                        CreatedBy = userId ?? "System", CreatedOn = DateTime.UtcNow
                    });
                }
                else if (d.PaymentStatus == "Unpaid") d.PaymentStatus = action == "Reversed" ? "Reversed" : "Cancelled";
            }
            int prev = run.Status; run.Status = newStatus; run.ApprovalRemarks = CleanN(remarks);
            Touch(run, userId); AddEvent(run, action, prev, userId, remarks);
            await _db.SaveChangesAsync();
        }

        // ================================================================== calculation
        private async Task<List<StipendProcessingDetail>> BuildLinesAsync(string tenantId, StipendProcessing run, List<string>? employeeIds, List<string> warnings)
        {
            DateTime from = run.PeriodFrom.Date, to = run.PeriodTo.Date;
            var aq = _db.StipendSalaryAssignments.AsNoTracking().Include(a => a.Employee)
                .Where(a => a.TenantId == tenantId && a.Status == StipendAssignmentStatus.Active && a.EffectiveFrom <= to && (a.EffectiveTo == null || a.EffectiveTo >= from));
            if (employeeIds is { Count: > 0 }) aq = aq.Where(a => employeeIds.Contains(a.EmployeeId));
            var assignments = await aq.OrderBy(a => a.EffectiveFrom).ToListAsync();
            if (assignments.Count == 0) { warnings.Add("No active stipend assignment overlaps this month."); return new(); }

            // Employees already carrying a live line for this month in another run are skipped (no duplicate processing).
            var already = (await _db.StipendProcessingDetails.AsNoTracking()
                .Where(d => d.TenantId == tenantId && d.Counted && d.PeriodYear == run.PeriodYear && d.PeriodMonth == run.PeriodMonth && d.ProcessingId != run.Id)
                .Select(d => d.EmployeeId).ToListAsync()).ToHashSet();

            var sIds = assignments.Select(a => a.StructureId).Distinct().ToList();
            var structs = await _db.StipendSalaryStructures.AsNoTracking().Where(s => sIds.Contains(s.Id)).ToDictionaryAsync(s => s.Id);
            var empIds = assignments.Select(a => a.EmployeeId).Distinct().ToList();
            var att = (await _db.Attendances.AsNoTracking().Where(a => a.TenantId == tenantId && a.Date >= from && a.Date <= to && empIds.Contains(a.EmployeeId))
                .Select(a => new AttRow { EmployeeId = a.EmployeeId, Date = a.Date.Date, Status = a.Status, Hours = a.TotalWorkingHours }).ToListAsync())
                .GroupBy(a => a.EmployeeId).ToDictionary(g => g.Key, g => g.ToList());

            var result = new List<StipendProcessingDetail>();
            foreach (var grp in assignments.GroupBy(a => a.EmployeeId))
            {
                var emp = grp.First().Employee!;
                string label = $"{emp.EmployeeCode}";
                if (already.Contains(grp.Key)) { warnings.Add($"{label}: already included in another stipend run for this month - skipped."); continue; }
                att.TryGetValue(grp.Key, out var rows); rows ??= new();

                decimal gross = 0, periodDays = 0, payDays = 0, absent = 0, hours = 0;
                var parts = new List<string>();
                StipendSalaryAssignment last = grp.Last(); StipendSalaryStructure? lastS = null;
                foreach (var a in grp)
                {
                    if (!structs.TryGetValue(a.StructureId, out var s)) { warnings.Add($"{label}: structure missing for assignment - skipped."); continue; }
                    lastS = s; last = a;
                    var seg = Segment(a, s, emp, run, rows);
                    if (seg == null) continue;
                    gross += seg.Amount; periodDays += seg.WindowDays; payDays += seg.PayableDays; absent += seg.Absent; hours += seg.Hours;
                    parts.Add($"{a.StructureCode} v{a.StructureVersion}: {seg.Note} = {seg.Amount:N2}");
                    if (a.CalculationMethod == StipendCalcMethod.Custom) warnings.Add($"{label}: custom calculation method - amount taken as the fixed rate; review manually.");
                    if (a.CalculationMethod == StipendCalcMethod.HourlyRate && rows.Count == 0) warnings.Add($"{label}: hourly stipend but no attendance hours found for the month.");
                }
                if (lastS == null || parts.Count == 0) continue;
                if (lastS.MaxAmount.HasValue && gross > lastS.MaxAmount.Value) { gross = lastS.MaxAmount.Value; parts.Add($"capped at max {lastS.MaxAmount.Value:N2}"); }
                if (lastS.MinAmount.HasValue && gross > 0 && gross < lastS.MinAmount.Value) { gross = lastS.MinAmount.Value; parts.Add($"raised to min {lastS.MinAmount.Value:N2}"); }
                gross = StipendStructureService.Round(gross, lastS.RoundingRule, lastS.RoundingPrecision);
                gross = Math.Max(0, R2(gross));

                var line = new StipendProcessingDetail
                {
                    Id = IDManager.GetNewId(new StipendProcessingDetail()), TenantId = tenantId, ProcessingId = run.Id, EmployeeId = grp.Key, AssignmentId = last.Id,
                    StructureCode = last.StructureCode, StructureVersion = last.StructureVersion, CalculationMethod = last.CalculationMethod, Rate = last.Amount,
                    ProrationBasis = lastS.ProrationBasis, PeriodYear = run.PeriodYear, PeriodMonth = run.PeriodMonth, Counted = true,
                    PeriodDays = periodDays, PayableDays = payDays, AbsentDays = absent, Hours = hours, GrossAmount = gross, TotalDeductions = 0, NetAmount = gross,
                    Breakdown = string.Join("; ", parts) is { Length: > 1000 } b ? b[..1000] : string.Join("; ", parts),
                    PaymentMethod = last.PaymentMethod, BankAccountReference = last.BankAccountReference, PaymentStatus = "Unpaid",
                    CreatedBy = run.CreatedBy, CreatedOn = DateTime.UtcNow
                };
                if (gross <= 0) { line.Excluded = true; line.ExcludeReason = "Zero payable amount"; }
                result.Add(line);
            }
            return result;
        }

        private sealed class AttRow { public string EmployeeId = ""; public DateTime Date; public AttendanceStatus Status; public decimal Hours; }
        private sealed class Seg { public decimal Amount, WindowDays, PayableDays, Absent, Hours; public string Note = ""; }

        private static Seg? Segment(StipendSalaryAssignment a, StipendSalaryStructure s, Employee emp, StipendProcessing run, List<AttRow> att)
        {
            DateTime from = run.PeriodFrom.Date, to = run.PeriodTo.Date;
            var start = a.EffectiveFrom.Date > from ? a.EffectiveFrom.Date : from;
            var end = a.EffectiveTo.HasValue && a.EffectiveTo.Value.Date < to ? a.EffectiveTo.Value.Date : to;
            if (s.JoiningDateProration && emp.JoiningDate.Date > start) start = emp.JoiningDate.Date;
            if (s.ExitDateProration && emp.RelievingDate.HasValue && emp.RelievingDate.Value.Date < end) end = emp.RelievingDate.Value.Date;
            if (start > end) return null;

            int monthDays = DateTime.DaysInMonth(run.PeriodYear, run.PeriodMonth);
            // Weekly offs / holidays come from the employee's attendance records; if none exist yet Sundays are assumed off.
            var off = att.Where(x => x.Status == AttendanceStatus.WeekOff || x.Status == AttendanceStatus.Holiday).Select(x => x.Date).ToHashSet();
            bool fallback = off.Count == 0;
            bool IsOff(DateTime d) => fallback ? d.DayOfWeek == DayOfWeek.Sunday : off.Contains(d);
            int workingMonth = 0, windowDays = (end - start).Days + 1, windowWorking = 0;
            for (var d = from; d <= to; d = d.AddDays(1)) { if (!IsOff(d)) workingMonth++; }
            for (var d = start; d <= end; d = d.AddDays(1)) { if (!IsOff(d)) windowWorking++; }
            var inWin = att.Where(x => x.Date >= start && x.Date <= end).ToList();
            decimal absent = inWin.Count(x => x.Status == AttendanceStatus.Absent) + 0.5m * inWin.Count(x => x.Status == AttendanceStatus.HalfDay);

            var seg = new Seg { WindowDays = windowDays, Absent = absent };
            decimal rate = a.Amount;
            switch (a.CalculationMethod)
            {
                case StipendCalcMethod.DailyRate:
                    {
                        decimal days;
                        if (s.AttendanceBased)
                        {
                            days = inWin.Count(x => x.Status is AttendanceStatus.Present or AttendanceStatus.WorkFromHome or AttendanceStatus.Late or AttendanceStatus.EarlyExit or AttendanceStatus.Leave)
                                 + 0.5m * inWin.Count(x => x.Status == AttendanceStatus.HalfDay);
                            if (s.HolidayTreatment == "PaidHolidaysAndWeeklyOff") days += inWin.Count(x => x.Status is AttendanceStatus.Holiday or AttendanceStatus.WeekOff);
                        }
                        else days = s.HolidayTreatment == "ExcludeHolidaysAndWeeklyOff" ? windowWorking : windowDays;
                        seg.PayableDays = days; seg.Amount = R2(rate * days); seg.Note = $"{days:0.##} day(s) x {rate:N2}";
                        break;
                    }
                case StipendCalcMethod.HourlyRate:
                    {
                        decimal h = inWin.Sum(x => x.Hours);
                        seg.Hours = h; seg.PayableDays = inWin.Select(x => x.Date).Distinct().Count(d => inWin.Where(y => y.Date == d).Sum(y => y.Hours) > 0);
                        seg.Amount = R2(rate * h); seg.Note = $"{h:0.##} hour(s) x {rate:N2}";
                        break;
                    }
                default: // fixed monthly, custom
                    {
                        string basis = s.ProrationBasis;
                        decimal den = basis == "Fixed30" ? 30 : basis == "WorkingDays" ? Math.Max(1, workingMonth) : monthDays;
                        decimal num = basis == "Fixed30" ? Math.Min(30, windowDays) : basis == "WorkingDays" ? windowWorking : windowDays;
                        if (basis == "Fixed30" && windowDays == monthDays) num = 30;
                        if (!s.ProrationApplicable || a.CalculationMethod == StipendCalcMethod.Custom) num = den;
                        decimal pay = num;
                        if (s.UnpaidAbsenceDeduction) pay = Math.Max(0, pay - absent);
                        seg.PayableDays = pay; seg.Amount = R2(rate * pay / den);
                        seg.Note = $"{pay:0.##}/{den:0.##} day(s) of {rate:N2}" + (s.UnpaidAbsenceDeduction && absent > 0 ? $" (absent {absent:0.##})" : "");
                        break;
                    }
            }
            return seg;
        }

        // ================================================================== helpers
        private async Task<StipendProcessing> LoadRunAsync(string tenantId, string id)
            => await _db.StipendProcessings.FirstOrDefaultAsync(x => x.Id == id && x.TenantId == tenantId) ?? throw new InvalidOperationException("Stipend run not found.");

        private static void Totals(StipendProcessing run, IEnumerable<StipendProcessingDetail> lines)
        {
            var live = lines.Where(l => !l.Excluded && !l.IsDeleted).ToList();
            run.TotalEmployees = live.Count; run.TotalGross = live.Sum(l => l.GrossAmount); run.TotalDeductions = live.Sum(l => l.TotalDeductions); run.TotalNet = live.Sum(l => l.NetAmount);
        }

        private static void Touch(StipendProcessing run, string? userId) { run.ModifiedBy = userId; run.ModifiedOn = DateTime.UtcNow; }

        private void AddEvent(StipendProcessing e, string action, int? prev, string? userId, string? remarks)
            => _db.StipendApprovalHistories.Add(new StipendApprovalHistory
            {
                Id = IDManager.GetNewId(new StipendApprovalHistory()), TenantId = e.TenantId, EntityType = "Processing", EntityId = e.Id, Version = 1,
                Action = action, PreviousStatus = prev, NewStatus = e.Status, Remarks = CleanN(remarks), ActionBy = userId, ActionOn = DateTime.UtcNow,
                CreatedBy = userId ?? "System", CreatedOn = DateTime.UtcNow
            });

        private static string RateText(int method, decimal rate)
        {
            var inr = new System.Globalization.CultureInfo("en-IN");
            string v = rate.ToString("#,##0.00", inr);
            return method switch { StipendCalcMethod.DailyRate => $"₹ {v} / day", StipendCalcMethod.HourlyRate => $"₹ {v} / hour", _ => $"₹ {v} / month" };
        }

        private static string? Nm(Dictionary<string, string> names, string? id) => id != null && names.TryGetValue(id, out var n) ? n : id;

        private static StipendProcessingDto ToDto(StipendProcessing e, Dictionary<string, string> names) => new()
        {
            Id = e.Id, RunNumber = e.RunNumber, PeriodYear = e.PeriodYear, PeriodMonth = e.PeriodMonth,
            PeriodText = new DateTime(e.PeriodYear, e.PeriodMonth, 1).ToString("MMMM yyyy"), PeriodFrom = e.PeriodFrom, PeriodTo = e.PeriodTo,
            Status = e.Status, StatusText = StipendProcessingStatus.Text(e.Status), TotalEmployees = e.TotalEmployees, TotalGross = e.TotalGross,
            TotalDeductions = e.TotalDeductions, TotalNet = e.TotalNet, Remarks = e.Remarks, CreatedByName = Nm(names, e.CreatedBy), CreatedOn = e.CreatedOn,
            SubmittedBy = Nm(names, e.SubmittedBy), SubmittedOn = e.SubmittedOn, ApprovedBy = Nm(names, e.ApprovedBy), ApprovedOn = e.ApprovedOn,
            ProcessedBy = Nm(names, e.ProcessedBy), ProcessedOn = e.ProcessedOn, PaidOn = e.PaidOn, PaymentReference = e.PaymentReference,
            ApprovalRemarks = e.ApprovalRemarks, IsEditable = e.Status == StipendProcessingStatus.Draft
        };

        private async Task<Dictionary<string, string>> NamesAsync(IEnumerable<string?> ids)
        {
            var set = ids.Where(x => !string.IsNullOrWhiteSpace(x)).Select(x => x!).Distinct().ToList();
            var map = new Dictionary<string, string>();
            if (set.Count == 0) return map;
            var users = await _db.Users.Where(u => set.Contains(u.Id))
                .Select(u => new { u.Id, u.Username, First = u.Employee != null ? u.Employee.FirstName : null, Last = u.Employee != null ? u.Employee.LastName : null }).ToListAsync();
            foreach (var u in users)
            {
                var full = $"{u.First} {u.Last}".Trim();
                map[u.Id] = string.IsNullOrEmpty(full) ? (u.Username ?? u.Id) : full;
            }
            return map;
        }
    }
}
