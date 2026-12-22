using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Claims;
using System.Threading;
using System.Threading.Tasks;
using Application.DTOs.Dropdown;
using Application.DTOs.Training;
using Application.Interfaces;
using Application.Interfaces.Training;
using Domain.Entities;
using Infrastructure;
using Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace Application.Services.Training
{
    /// <summary>
    /// Phase 4 - trainee stipend. Reuses the approved Stipend Salary Structure master; trainees get their own assignment and
    /// monthly run tables because the existing employee stipend tables require an EmployeeId. Attendance-driven amounts come from
    /// the Phase 3 training attendance. Tenant + branch scoped; no rate, rule or id is hard-coded.
    /// </summary>
    public class TrainingStipendService : ITrainingStipendService
    {
        private static readonly string[] PaymentMethods = { "BankTransfer", "Cash", "Cheque", "UPI" };
        private static readonly string[] ClosedTrainee = { TraineeStatus.Completed, TraineeStatus.Failed, TraineeStatus.Discontinued };
        private const int ExportCap = 20000;

        private readonly ApplicationDbContext _db;
        private readonly IBranchEmployeeService _branchScope;
        public TrainingStipendService(ApplicationDbContext db, IBranchEmployeeService branchScope) { _db = db; _branchScope = branchScope; }

        // ------------------------------------------------------------------ helpers
        private static InvalidOperationException Err(string m) => new(m);
        private static string UserId(ClaimsPrincipal u) => u.FindFirst("UserId")?.Value ?? "System";
        private static string? Clean(string? v, int max) { v = v?.Trim(); if (string.IsNullOrEmpty(v)) return null; return v.Length > max ? v[..max] : v; }
        private static decimal R2(decimal v) => Math.Round(v, 2, MidpointRounding.AwayFromZero);

        private async Task<(string Tenant, BranchAccessScope Scope)> ScopeAsync(ClaimsPrincipal u, CancellationToken ct)
        {
            var scope = await _branchScope.GetScopeAsync(u, ct);
            var tenant = !string.IsNullOrEmpty(scope.TenantId) ? scope.TenantId : (u.FindFirst("TenantId")?.Value ?? "");
            if (string.IsNullOrEmpty(tenant)) throw new UnauthorizedAccessException("Session expired.");
            return (tenant, scope);
        }

        private IQueryable<Trainee> ScopedTrainees(string tenant, BranchAccessScope scope)
        {
            var q = _db.Trainees.Where(x => x.TenantId == tenant);
            if (!scope.AllBranches) { var ids = scope.BranchIds.ToList(); q = q.Where(x => x.BranchId != null && ids.Contains(x.BranchId)); }
            return q;
        }

        private void Audit(string tenant, string by, string type, string id, string action, string summary) =>
            _db.TrainingAuditLogs.Add(new TrainingAuditLog
            { Id = new TrainingAuditLog().GetNewId(),
                TenantId = tenant, EntityType = type, EntityId = id, Action = action, Summary = summary,
                ActionBy = by, ActionOn = DateTime.UtcNow, CreatedBy = by, CreatedOn = DateTime.UtcNow
            });

        private static string NextCode(IEnumerable<string> existing, string prefix)
        {
            int max = 0;
            foreach (var c in existing)
            {
                var tail = c.Length > prefix.Length + 1 ? c[(prefix.Length + 1)..] : "";
                if (int.TryParse(tail, out var n) && n > max) max = n;
            }
            return $"{prefix}-{max + 1:000}";
        }

        private async Task<Dictionary<string, string>> UserNamesAsync(IEnumerable<string?> ids, CancellationToken ct)
        {
            var list = ids.Where(x => !string.IsNullOrEmpty(x)).Distinct().ToList();
            return await _db.Users.AsNoTracking().Where(u => list.Contains(u.Id)).ToDictionaryAsync(u => u.Id, u => u.Username, ct);
        }

        private static string RateText(int method, decimal rate)
        {
            var v = rate.ToString("N2");
            return method switch { StipendCalcMethod.DailyRate => $"₹ {v} / day", StipendCalcMethod.HourlyRate => $"₹ {v} / hour", StipendCalcMethod.Custom => $"₹ {v} (custom)", _ => $"₹ {v} / month" };
        }

        private static decimal RoundBy(decimal v, string? rule, int precision)
        {
            if (precision < 1) precision = 1;
            return (rule ?? "Nearest") switch
            {
                "None" => R2(v),
                "Up" => Math.Ceiling(v / precision) * precision,
                "Down" => Math.Floor(v / precision) * precision,
                _ => Math.Round(v / precision, 0, MidpointRounding.AwayFromZero) * precision
            };
        }

        private static string AssignmentStatus(TraineeStipendAssignment a)
        {
            var today = DateTime.Today;
            if (a.IsCancelled) return "Cancelled";
            if (a.EffectiveFrom.Date > today) return "Upcoming";
            if (a.EffectiveTo.HasValue && a.EffectiveTo.Value.Date < today) return "Ended";
            return "Active";
        }

        private static bool AnyDeductionAllowed(StipendSalaryStructure? s) =>
            s != null && (s.PtApplicable || s.TdsApplicable || s.OtherDeductionsApplicable || s.RecoveryApplicable || s.AdvanceAdjustmentApplicable);

        // ------------------------------------------------------------------ lookups
        public async Task<StipendLookups> GetLookupsAsync(ClaimsPrincipal user, CancellationToken ct = default)
        {
            var (tenant, scope) = await ScopeAsync(user, ct);
            var today = DateTime.Today;
            var structures = await _db.StipendSalaryStructures.AsNoTracking()
                .Where(s => s.TenantId == tenant && s.Status == StipendStructureStatus.Approved && (s.EffectiveTo == null || s.EffectiveTo >= today))
                .OrderBy(s => s.StructureCode).ThenBy(s => s.Version).ToListAsync(ct);
            var trainees = await ScopedTrainees(tenant, scope).AsNoTracking().Include(t => t.TrainingCategory)
                .Where(t => !ClosedTrainee.Contains(t.Status)).OrderBy(t => t.FullName).Take(1000).ToListAsync(ct);
            return new StipendLookups
            {
                Structures = structures.Select(s => new TrainingLookupItem { Id = s.Id, Code = s.StructureCode, Name = $"{s.StructureCode} v{s.Version} - {s.Name}" }).ToList(),
                Trainees = trainees.Select(t => new EligibleTraineeItem { Id = t.Id, TraineeCode = t.TraineeCode, FullName = t.FullName, Mobile = t.Mobile, CategoryName = t.TrainingCategory?.Name, Status = t.Status }).ToList()
            };
        }

        // ------------------------------------------------------------------ assignments
        private IQueryable<TraineeStipendAssignment> AssignmentQuery(string tenant, BranchAccessScope scope, StipendAssignmentQuery q, bool applyStatus)
        {
            var today = DateTime.Today;
            var trainees = ScopedTrainees(tenant, scope).Select(t => t.Id);
            var query = _db.TraineeStipendAssignments.AsNoTracking().Include(x => x.Trainee).Include(x => x.Structure)
                .Where(x => x.TenantId == tenant && trainees.Contains(x.TraineeId));
            if (!string.IsNullOrWhiteSpace(q.Search)) { var s = q.Search.Trim(); query = query.Where(x => x.Trainee!.FullName.Contains(s) || x.Trainee.TraineeCode.Contains(s) || x.StructureCode.Contains(s)); }
            if (!string.IsNullOrEmpty(q.TraineeId)) query = query.Where(x => x.TraineeId == q.TraineeId);
            if (applyStatus && !string.IsNullOrEmpty(q.Status))
                query = q.Status switch
                {
                    "Cancelled" => query.Where(x => x.IsCancelled),
                    "Upcoming" => query.Where(x => !x.IsCancelled && x.EffectiveFrom > today),
                    "Ended" => query.Where(x => !x.IsCancelled && x.EffectiveTo != null && x.EffectiveTo < today),
                    "Active" => query.Where(x => !x.IsCancelled && x.EffectiveFrom <= today && (x.EffectiveTo == null || x.EffectiveTo >= today)),
                    _ => query
                };
            return query;
        }

        private async Task<List<StipendAssignmentDto>> MapAssignmentsAsync(List<TraineeStipendAssignment> rows, CancellationToken ct)
        {
            var ids = rows.Select(r => r.Id).ToList();
            var used = (await _db.TraineeStipendRunLines.AsNoTracking().Where(l => l.AssignmentId != null && ids.Contains(l.AssignmentId)).Select(l => l.AssignmentId!).Distinct().ToListAsync(ct)).ToHashSet();
            return rows.Select(a => new StipendAssignmentDto
            {
                Id = a.Id, TraineeId = a.TraineeId, TraineeCode = a.Trainee?.TraineeCode, TraineeName = a.Trainee?.FullName,
                StructureId = a.StructureId, StructureCode = a.StructureCode, StructureVersion = a.StructureVersion, StructureName = a.Structure?.Name,
                CalculationMethod = a.CalculationMethod, RateText = RateText(a.CalculationMethod, a.Amount), Amount = a.Amount, PaymentFrequency = a.PaymentFrequency,
                EffectiveFrom = a.EffectiveFrom, EffectiveTo = a.EffectiveTo, PaymentMethod = a.PaymentMethod, Remarks = a.Remarks,
                Status = AssignmentStatus(a), CancelReason = a.CancelReason, Unused = !used.Contains(a.Id)
            }).ToList();
        }

        public async Task<StipendAssignmentListResult> AssignmentsAsync(ClaimsPrincipal user, StipendAssignmentQuery q, CancellationToken ct = default)
        {
            var (tenant, scope) = await ScopeAsync(user, ct);
            var today = DateTime.Today;
            var all = AssignmentQuery(tenant, scope, q, false);
            var res = new StipendAssignmentListResult
            {
                Page = Math.Max(1, q.Page), PageSize = q.PageSize is < 5 or > 100 ? 25 : q.PageSize,
                Summary = new StipendAssignmentSummary
                {
                    Total = await all.CountAsync(ct), Cancelled = await all.CountAsync(x => x.IsCancelled, ct),
                    Upcoming = await all.CountAsync(x => !x.IsCancelled && x.EffectiveFrom > today, ct),
                    Ended = await all.CountAsync(x => !x.IsCancelled && x.EffectiveTo != null && x.EffectiveTo < today, ct),
                    Active = await all.CountAsync(x => !x.IsCancelled && x.EffectiveFrom <= today && (x.EffectiveTo == null || x.EffectiveTo >= today), ct)
                }
            };
            var f = AssignmentQuery(tenant, scope, q, true);
            res.TotalCount = await f.CountAsync(ct);
            var rows = await f.OrderByDescending(x => x.EffectiveFrom).ThenBy(x => x.Trainee!.FullName).Skip((res.Page - 1) * res.PageSize).Take(res.PageSize).ToListAsync(ct);
            res.Items = await MapAssignmentsAsync(rows, ct);
            return res;
        }

        public async Task<List<StipendAssignmentDto>> AssignmentsExportAsync(ClaimsPrincipal user, StipendAssignmentQuery q, CancellationToken ct = default)
        {
            var (tenant, scope) = await ScopeAsync(user, ct);
            var rows = await AssignmentQuery(tenant, scope, q, true).OrderByDescending(x => x.EffectiveFrom).Take(ExportCap).ToListAsync(ct);
            return await MapAssignmentsAsync(rows, ct);
        }

        public async Task<StipendAssignmentDto?> GetAssignmentAsync(ClaimsPrincipal user, string id, CancellationToken ct = default)
        {
            var (tenant, scope) = await ScopeAsync(user, ct);
            var row = await AssignmentQuery(tenant, scope, new StipendAssignmentQuery(), false).FirstOrDefaultAsync(x => x.Id == id, ct);
            return row == null ? null : (await MapAssignmentsAsync(new List<TraineeStipendAssignment> { row }, ct))[0];
        }

        public async Task<TrainingActionResult> SaveAssignmentAsync(ClaimsPrincipal user, StipendAssignmentDto dto, CancellationToken ct = default)
        {
            var (tenant, scope) = await ScopeAsync(user, ct); var by = UserId(user);
            if (string.IsNullOrEmpty(dto.TraineeId)) throw Err("Trainee is required.");
            if (string.IsNullOrEmpty(dto.StructureId)) throw Err("Stipend structure is required.");
            if (!dto.EffectiveFrom.HasValue) throw Err("Effective from date is required.");
            var from = dto.EffectiveFrom.Value.Date; var to = dto.EffectiveTo?.Date;
            if (to.HasValue && to < from) throw Err("Effective to cannot be before effective from.");
            var method = Clean(dto.PaymentMethod, 30) ?? "BankTransfer";
            if (!PaymentMethods.Contains(method)) throw Err("Unknown payment method.");

            var trainee = await ScopedTrainees(tenant, scope).FirstOrDefaultAsync(x => x.Id == dto.TraineeId, ct) ?? throw Err("Trainee not found.");
            if (ClosedTrainee.Contains(trainee.Status)) throw Err($"A {trainee.Status} trainee cannot be given a new stipend.");
            var st = await _db.StipendSalaryStructures.AsNoTracking().FirstOrDefaultAsync(x => x.Id == dto.StructureId && x.TenantId == tenant, ct) ?? throw Err("Stipend structure not found.");
            if (st.Status != StipendStructureStatus.Approved) throw Err("Only an approved stipend structure can be assigned.");
            if (from < st.EffectiveFrom.Date) throw Err($"The structure is effective from {st.EffectiveFrom:dd-MMM-yyyy}; the assignment cannot start earlier.");
            if (st.EffectiveTo.HasValue)
            {
                if (from > st.EffectiveTo.Value.Date) throw Err("The structure has already expired for that start date.");
                if (!to.HasValue || to > st.EffectiveTo.Value.Date) throw Err($"The structure is valid only until {st.EffectiveTo:dd-MMM-yyyy}; set an end date on or before it.");
            }
            decimal amount = st.CalculationMethod switch { StipendCalcMethod.DailyRate => st.DailyRate, StipendCalcMethod.HourlyRate => st.HourlyRate, _ => st.MonthlyAmount };
            if (amount <= 0) throw Err("The selected structure has no rate configured for its calculation method.");

            var overlap = await _db.TraineeStipendAssignments.AnyAsync(x => x.TenantId == tenant && x.TraineeId == trainee.Id && !x.IsCancelled && x.Id != dto.Id
                && x.EffectiveFrom <= (to ?? DateTime.MaxValue) && (x.EffectiveTo == null || x.EffectiveTo >= from), ct);
            if (overlap) throw Err("This trainee already has a stipend assignment overlapping these dates. End the existing one first.");

            TraineeStipendAssignment e;
            bool isNew = string.IsNullOrEmpty(dto.Id);
            if (isNew) { e = new TraineeStipendAssignment { Id = new TraineeStipendAssignment().GetNewId(), TenantId = tenant, CreatedBy = by, CreatedOn = DateTime.UtcNow }; _db.TraineeStipendAssignments.Add(e); }
            else
            {
                e = await _db.TraineeStipendAssignments.FirstOrDefaultAsync(x => x.Id == dto.Id && x.TenantId == tenant, ct) ?? throw Err("Assignment not found.");
                if (e.IsCancelled) throw Err("A cancelled assignment cannot be edited.");
                if (await _db.TraineeStipendRunLines.AnyAsync(l => l.AssignmentId == e.Id, ct)) throw Err("This assignment is already used in a stipend run. End it and create a new one instead.");
                e.ModifiedBy = by; e.ModifiedOn = DateTime.UtcNow;
            }
            e.TraineeId = trainee.Id; e.StructureId = st.Id; e.StructureCode = st.StructureCode; e.StructureVersion = st.Version;
            e.CalculationMethod = st.CalculationMethod; e.Amount = amount; e.PaymentFrequency = st.PaymentFrequency;
            e.EffectiveFrom = from; e.EffectiveTo = to; e.PaymentMethod = method; e.Remarks = Clean(dto.Remarks, 500);
            await _db.SaveChangesAsync(ct);   // id is generated on save
            Audit(tenant, by, "StipendAssignment", e.Id, isNew ? "Created" : "Updated", $"{st.StructureCode} v{st.Version} ({RateText(e.CalculationMethod, amount)}) for {trainee.TraineeCode} from {from:dd-MMM-yyyy}");
            await _db.SaveChangesAsync(ct);
            return new TrainingActionResult { Id = e.Id, Message = isNew ? "Stipend assigned." : "Stipend assignment updated." };
        }

        public async Task<TrainingActionResult> EndAssignmentAsync(ClaimsPrincipal user, string id, StipendAssignmentEndRequest req, CancellationToken ct = default)
        {
            var (tenant, scope) = await ScopeAsync(user, ct); var by = UserId(user);
            var e = await AssignmentQuery(tenant, scope, new StipendAssignmentQuery(), false).AsTracking().FirstOrDefaultAsync(x => x.Id == id, ct) ?? throw Err("Assignment not found.");
            if (e.IsCancelled) throw Err("A cancelled assignment cannot be ended.");
            if (!req.EffectiveTo.HasValue) throw Err("End date is required.");
            var to = req.EffectiveTo.Value.Date;
            if (to < e.EffectiveFrom.Date) throw Err("End date cannot be before the start date.");
            if (e.EffectiveTo.HasValue && to > e.EffectiveTo.Value.Date) throw Err("Use this action only to shorten an assignment.");
            var last = await _db.TraineeStipendRunLines.Where(l => l.AssignmentId == id && l.Counted).OrderByDescending(l => l.PeriodYear).ThenByDescending(l => l.PeriodMonth).FirstOrDefaultAsync(ct);
            if (last != null)
            {
                var monthEnd = new DateTime(last.PeriodYear, last.PeriodMonth, 1).AddMonths(1).AddDays(-1);
                if (to < monthEnd) throw Err($"A stipend run for {last.PeriodMonth:00}/{last.PeriodYear} already includes this assignment; the end date cannot be before {monthEnd:dd-MMM-yyyy}.");
            }
            e.EffectiveTo = to; if (!string.IsNullOrWhiteSpace(req.Remarks)) e.Remarks = Clean(req.Remarks, 500);
            e.ModifiedBy = by; e.ModifiedOn = DateTime.UtcNow;
            Audit(tenant, by, "StipendAssignment", id, "Ended", $"Assignment ended on {to:dd-MMM-yyyy}");
            await _db.SaveChangesAsync(ct);
            return new TrainingActionResult { Id = id, Message = "Stipend assignment ended." };
        }

        public async Task<TrainingActionResult> CancelAssignmentAsync(ClaimsPrincipal user, string id, StipendReasonRequest req, CancellationToken ct = default)
        {
            var (tenant, scope) = await ScopeAsync(user, ct); var by = UserId(user);
            var e = await AssignmentQuery(tenant, scope, new StipendAssignmentQuery(), false).AsTracking().FirstOrDefaultAsync(x => x.Id == id, ct) ?? throw Err("Assignment not found.");
            if (e.IsCancelled) throw Err("Already cancelled.");
            var reason = Clean(req.Remarks, 500) ?? throw Err("A reason is required to cancel an assignment.");
            if (await _db.TraineeStipendRunLines.AnyAsync(l => l.AssignmentId == id, ct)) throw Err("This assignment is already used in a stipend run and cannot be cancelled. End it instead.");
            e.IsCancelled = true; e.CancelReason = reason; e.ModifiedBy = by; e.ModifiedOn = DateTime.UtcNow;
            Audit(tenant, by, "StipendAssignment", id, "Cancelled", reason);
            await _db.SaveChangesAsync(ct);
            return new TrainingActionResult { Id = id, Message = "Stipend assignment cancelled." };
        }

        // ------------------------------------------------------------------ runs
        private static StipendRunDto MapRun(TraineeStipendRun r, Dictionary<string, string> users) => new()
        {
            Id = r.Id, RunNumber = r.RunNumber, PeriodYear = r.PeriodYear, PeriodMonth = r.PeriodMonth, PeriodFrom = r.PeriodFrom, PeriodTo = r.PeriodTo, Status = r.Status,
            TotalTrainees = r.TotalTrainees, TotalGross = r.TotalGross, TotalDeductions = r.TotalDeductions, TotalNet = r.TotalNet, Remarks = r.Remarks,
            ApprovedBy = r.ApprovedBy != null && users.TryGetValue(r.ApprovedBy, out var n) ? n : r.ApprovedBy, ApprovedOn = r.ApprovedOn, ApprovalRemarks = r.ApprovalRemarks,
            PaidOn = r.PaidOn, PaymentReference = r.PaymentReference, CancelReason = r.CancelReason
        };

        public async Task<StipendRunListResult> RunsAsync(ClaimsPrincipal user, StipendRunQuery q, CancellationToken ct = default)
        {
            var (tenant, _) = await ScopeAsync(user, ct);
            var all = _db.TraineeStipendRuns.AsNoTracking().Where(x => x.TenantId == tenant);
            var res = new StipendRunListResult
            {
                Page = Math.Max(1, q.Page), PageSize = q.PageSize is < 5 or > 100 ? 25 : q.PageSize,
                Summary = new StipendRunSummary
                {
                    Total = await all.CountAsync(ct), Draft = await all.CountAsync(x => x.Status == TraineeStipendRunStatus.Draft, ct),
                    Approved = await all.CountAsync(x => x.Status == TraineeStipendRunStatus.Approved, ct), Paid = await all.CountAsync(x => x.Status == TraineeStipendRunStatus.Paid, ct),
                    PaidNet = await all.Where(x => x.Status == TraineeStipendRunStatus.Paid).SumAsync(x => (decimal?)x.TotalNet, ct) ?? 0
                }
            };
            var f = all;
            if (q.Year.HasValue) f = f.Where(x => x.PeriodYear == q.Year); if (q.Month.HasValue) f = f.Where(x => x.PeriodMonth == q.Month);
            if (!string.IsNullOrEmpty(q.Status)) f = f.Where(x => x.Status == q.Status);
            res.TotalCount = await f.CountAsync(ct);
            var rows = await f.OrderByDescending(x => x.PeriodYear).ThenByDescending(x => x.PeriodMonth).ThenByDescending(x => x.RunNumber).Skip((res.Page - 1) * res.PageSize).Take(res.PageSize).ToListAsync(ct);
            var users = await UserNamesAsync(rows.Select(r => r.ApprovedBy), ct);
            res.Items = rows.Select(r => MapRun(r, users)).ToList();
            return res;
        }

        public async Task<StipendRunDto?> GetRunAsync(ClaimsPrincipal user, string id, CancellationToken ct = default)
        {
            var (tenant, scope) = await ScopeAsync(user, ct);
            var r = await _db.TraineeStipendRuns.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id && x.TenantId == tenant, ct);
            if (r == null) return null;
            var users = await UserNamesAsync(new[] { r.ApprovedBy }, ct);
            var dto = MapRun(r, users);
            var trainees = ScopedTrainees(tenant, scope).Select(t => t.Id);
            var lines = await _db.TraineeStipendRunLines.AsNoTracking().Include(l => l.Trainee).Where(l => l.RunId == id && trainees.Contains(l.TraineeId)).OrderBy(l => l.Trainee!.FullName).ToListAsync(ct);
            var asgIds = lines.Where(l => l.AssignmentId != null).Select(l => l.AssignmentId!).Distinct().ToList();
            var flags = await _db.TraineeStipendAssignments.AsNoTracking().Include(a => a.Structure).Where(a => asgIds.Contains(a.Id)).ToDictionaryAsync(a => a.Id, a => AnyDeductionAllowed(a.Structure), ct);
            dto.Lines = lines.Select(l => new StipendRunLineDto
            {
                Id = l.Id, TraineeId = l.TraineeId, TraineeCode = l.Trainee?.TraineeCode ?? "", TraineeName = l.Trainee?.FullName ?? "", StructureCode = l.StructureCode,
                RateText = RateText(l.CalculationMethod, l.Rate), PeriodDays = l.PeriodDays, PayableDays = l.PayableDays, AbsentDays = l.AbsentDays, Hours = l.Hours,
                GrossAmount = l.GrossAmount, DeductionAmount = l.DeductionAmount, NetAmount = l.NetAmount, DeductionRemarks = l.DeductionRemarks, Breakdown = l.Breakdown,
                Remarks = l.Remarks, Excluded = l.Excluded, ExcludeReason = l.ExcludeReason, PaymentStatus = l.PaymentStatus,
                CanDeduct = l.AssignmentId != null && flags.TryGetValue(l.AssignmentId, out var f) && f
            }).ToList();
            return dto;
        }

        private sealed class AttRow { public string TraineeId = ""; public DateTime Date; public string Status = ""; public decimal Hours; }

        /// <summary>Calculates one run line from the trainee's assignment(s) and training attendance, using only the approved structure's own rules.</summary>
        private static (decimal Gross, decimal PeriodDays, decimal Payable, decimal Absent, decimal Hours, string Note)? Segment(TraineeStipendAssignment a, StipendSalaryStructure s, TraineeStipendRun run, List<AttRow> att)
        {
            DateTime from = run.PeriodFrom.Date, to = run.PeriodTo.Date;
            var start = a.EffectiveFrom.Date > from ? a.EffectiveFrom.Date : from;
            var end = a.EffectiveTo.HasValue && a.EffectiveTo.Value.Date < to ? a.EffectiveTo.Value.Date : to;
            if (start > end) return null;
            int monthDays = DateTime.DaysInMonth(run.PeriodYear, run.PeriodMonth), windowDays = (end - start).Days + 1;
            var inWin = att.Where(x => x.Date >= start && x.Date <= end).ToList();
            var presentDates = inWin.Where(x => x.Status is TrainingAttendanceStatus.Present or TrainingAttendanceStatus.Late).Select(x => x.Date).ToHashSet();
            var absentDates = inWin.Where(x => x.Status == TrainingAttendanceStatus.Absent).Select(x => x.Date).Where(d => !presentDates.Contains(d)).ToHashSet();
            decimal absent = absentDates.Count, hours = inWin.Where(x => x.Status is TrainingAttendanceStatus.Present or TrainingAttendanceStatus.Late).Sum(x => x.Hours);
            decimal rate = a.Amount;
            switch (a.CalculationMethod)
            {
                case StipendCalcMethod.DailyRate:
                    {
                        decimal days = s.AttendanceBased ? presentDates.Count : windowDays;
                        return (R2(rate * days), windowDays, days, absent, hours, $"{days:0.##} day(s) x {rate:N2}");
                    }
                case StipendCalcMethod.HourlyRate:
                    return (R2(rate * hours), windowDays, presentDates.Count, absent, hours, $"{hours:0.##} hour(s) x {rate:N2}");
                default:
                    {
                        string basis = s.ProrationBasis;
                        int workingMonth = 0, windowWorking = 0;
                        for (var d = from; d <= to; d = d.AddDays(1)) if (d.DayOfWeek != DayOfWeek.Sunday) workingMonth++;   // trainees have no holiday calendar: Sundays off
                        for (var d = start; d <= end; d = d.AddDays(1)) if (d.DayOfWeek != DayOfWeek.Sunday) windowWorking++;
                        decimal den = basis == "Fixed30" ? 30 : basis == "WorkingDays" ? Math.Max(1, workingMonth) : monthDays;
                        decimal num = basis == "Fixed30" ? Math.Min(30, windowDays) : basis == "WorkingDays" ? windowWorking : windowDays;
                        if (basis == "Fixed30" && windowDays == monthDays) num = 30;
                        if (!s.ProrationApplicable || a.CalculationMethod == StipendCalcMethod.Custom) num = den;
                        decimal pay = num;
                        if (s.UnpaidAbsenceDeduction) pay = Math.Max(0, pay - absent);
                        return (R2(rate * pay / den), windowDays, pay, absent, hours, $"{pay:0.##}/{den:0.##} day(s) of {rate:N2}" + (s.UnpaidAbsenceDeduction && absent > 0 ? $" (absent {absent:0.##})" : ""));
                    }
            }
        }

        private async Task<List<TraineeStipendRunLine>> BuildLinesAsync(string tenant, BranchAccessScope scope, TraineeStipendRun run, List<string> warnings, CancellationToken ct)
        {
            var traineeIds = ScopedTrainees(tenant, scope).Select(t => t.Id);
            var assignments = await _db.TraineeStipendAssignments.AsNoTracking().Include(a => a.Structure).Include(a => a.Trainee)
                .Where(a => a.TenantId == tenant && !a.IsCancelled && traineeIds.Contains(a.TraineeId) && a.EffectiveFrom <= run.PeriodTo && (a.EffectiveTo == null || a.EffectiveTo >= run.PeriodFrom))
                .OrderBy(a => a.EffectiveFrom).ToListAsync(ct);
            var ids = assignments.Select(a => a.TraineeId).Distinct().ToList();
            var taken = (await _db.TraineeStipendRunLines.AsNoTracking().Where(l => l.TenantId == tenant && l.Counted && l.PeriodYear == run.PeriodYear && l.PeriodMonth == run.PeriodMonth && l.RunId != run.Id && ids.Contains(l.TraineeId)).Select(l => l.TraineeId).ToListAsync(ct)).ToHashSet();

            var raw = await (from at in _db.TrainingAttendances.AsNoTracking()
                             join se in _db.TrainingSessions.AsNoTracking() on at.TrainingSessionId equals se.Id
                             where at.TenantId == tenant && ids.Contains(at.TraineeId) && se.SessionDate >= run.PeriodFrom && se.SessionDate <= run.PeriodTo && se.Status != TrainingSessionStatus.Cancelled
                             select new { at.TraineeId, se.SessionDate, at.Status, se.StartTime, se.EndTime }).ToListAsync(ct);
            var att = raw.Select(x => new AttRow { TraineeId = x.TraineeId, Date = x.SessionDate.Date, Status = x.Status, Hours = (decimal)Math.Max(0, (x.EndTime - x.StartTime).TotalHours) }).ToList();

            var lines = new List<TraineeStipendRunLine>();
            foreach (var g in assignments.GroupBy(a => a.TraineeId))
            {
                var first = g.First().Trainee;
                string label = $"{first?.TraineeCode} {first?.FullName}";
                if (taken.Contains(g.Key)) { warnings.Add($"{label}: already in another stipend run for this month - skipped."); continue; }
                var mine = att.Where(x => x.TraineeId == g.Key).ToList();
                decimal gross = 0, periodDays = 0, payDays = 0, absent = 0, hours = 0; var notes = new List<string>();
                foreach (var a in g)
                {
                    var seg = Segment(a, a.Structure!, run, mine); if (seg == null) continue;
                    gross += seg.Value.Gross; periodDays += seg.Value.PeriodDays; payDays += seg.Value.Payable; absent += seg.Value.Absent; hours += seg.Value.Hours; notes.Add(seg.Value.Note);
                    if (a.CalculationMethod == StipendCalcMethod.Custom) warnings.Add($"{label}: custom calculation method - amount taken as the fixed rate; review manually.");
                    if (a.Structure!.ProrationBasis == "WorkingDays") warnings.Add($"{label}: working-days basis assumes Sundays off (trainees have no holiday calendar).");
                    if ((a.CalculationMethod == StipendCalcMethod.HourlyRate || (a.CalculationMethod == StipendCalcMethod.DailyRate && a.Structure.AttendanceBased)) && mine.Count == 0)
                        warnings.Add($"{label}: attendance-based stipend but no training attendance found for the month.");
                }
                var last = g.Last(); var ls = last.Structure!;
                gross = RoundBy(gross, ls.RoundingRule, ls.RoundingPrecision);
                lines.Add(new TraineeStipendRunLine
                { Id = new TraineeStipendRunLine().GetNewId(),
                    TenantId = tenant, RunId = run.Id, TraineeId = g.Key, AssignmentId = last.Id, StructureCode = last.StructureCode, StructureVersion = last.StructureVersion,
                    CalculationMethod = last.CalculationMethod, Rate = last.Amount, PeriodYear = run.PeriodYear, PeriodMonth = run.PeriodMonth, Counted = true,
                    PeriodDays = periodDays, PayableDays = payDays, AbsentDays = absent, Hours = hours, GrossAmount = gross, DeductionAmount = 0, NetAmount = gross,
                    Breakdown = string.Join(" + ", notes), PaymentMethod = last.PaymentMethod, PaymentStatus = "Unpaid", CreatedBy = run.CreatedBy, CreatedOn = DateTime.UtcNow
                });
            }
            return lines;
        }

        private static void Totals(TraineeStipendRun run, IEnumerable<TraineeStipendRunLine> lines)
        {
            var live = lines.Where(l => !l.Excluded).ToList();
            run.TotalTrainees = live.Count; run.TotalGross = live.Sum(l => l.GrossAmount); run.TotalDeductions = live.Sum(l => l.DeductionAmount); run.TotalNet = live.Sum(l => l.NetAmount);
        }

        public async Task<StipendRunResult> CreateRunAsync(ClaimsPrincipal user, StipendRunCreateRequest req, CancellationToken ct = default)
        {
            var (tenant, scope) = await ScopeAsync(user, ct); var by = UserId(user);
            if (req.Year < 2000 || req.Year > 2100 || req.Month < 1 || req.Month > 12) throw Err("Choose a valid month and year.");
            var from = new DateTime(req.Year, req.Month, 1); var to = from.AddMonths(1).AddDays(-1);
            if (from > DateTime.Today) throw Err("A stipend run cannot be created for a month that has not started.");
            var prefix = $"TSR-{req.Year}{req.Month:00}";
            var codes = await _db.TraineeStipendRuns.IgnoreQueryFilters().Where(x => x.TenantId == tenant && x.RunNumber.StartsWith(prefix)).Select(x => x.RunNumber).ToListAsync(ct);
            var run = new TraineeStipendRun
            { Id = new TraineeStipendRun().GetNewId(),
                TenantId = tenant, RunNumber = NextCode(codes, prefix), PeriodYear = req.Year, PeriodMonth = req.Month, PeriodFrom = from, PeriodTo = to,
                Status = TraineeStipendRunStatus.Draft, Remarks = Clean(req.Remarks, 500), CreatedBy = by, CreatedOn = DateTime.UtcNow
            };
            _db.TraineeStipendRuns.Add(run);
            await _db.SaveChangesAsync(ct);   // generates run.Id
            var warnings = new List<string>();
            var lines = await BuildLinesAsync(tenant, scope, run, warnings, ct);
            if (lines.Count == 0) { _db.TraineeStipendRuns.Remove(run); await _db.SaveChangesAsync(ct); throw Err("No trainee has an active stipend assignment (or all are already in another run) for this month." + (warnings.Count > 0 ? " " + string.Join(" ", warnings.Take(3)) : "")); }
            _db.TraineeStipendRunLines.AddRange(lines);
            Totals(run, lines);
            Audit(tenant, by, "StipendRun", run.Id, "Created", $"Run {run.RunNumber} for {req.Month:00}/{req.Year} with {lines.Count} trainee(s)");
            await _db.SaveChangesAsync(ct);
            return new StipendRunResult { Id = run.Id, Message = $"Stipend run {run.RunNumber} created with {lines.Count} trainee(s).", Warnings = warnings };
        }

        private async Task<TraineeStipendRun> LoadRunAsync(string tenant, string id, CancellationToken ct) =>
            await _db.TraineeStipendRuns.Include(x => x.Lines).FirstOrDefaultAsync(x => x.Id == id && x.TenantId == tenant, ct) ?? throw Err("Stipend run not found.");

        public async Task<StipendRunResult> RecalculateRunAsync(ClaimsPrincipal user, string id, CancellationToken ct = default)
        {
            var (tenant, scope) = await ScopeAsync(user, ct); var by = UserId(user);
            var run = await LoadRunAsync(tenant, id, ct);
            if (run.Status != TraineeStipendRunStatus.Draft) throw Err("Only a Draft run can be recalculated.");
            var warnings = new List<string>();
            var fresh = await BuildLinesAsync(tenant, scope, run, warnings, ct);
            var inScope = await ScopedTrainees(tenant, scope).Select(t => t.Id).ToListAsync(ct);
            var existing = run.Lines.Where(l => inScope.Contains(l.TraineeId)).ToDictionary(l => l.TraineeId);
            var fids = fresh.Where(f => f.AssignmentId != null).Select(f => f.AssignmentId!).Distinct().ToList();
            var asg = await _db.TraineeStipendAssignments.Include(a => a.Structure).Where(a => fids.Contains(a.Id)).ToDictionaryAsync(a => a.Id, ct);
            foreach (var f in fresh)
            {
                if (existing.TryGetValue(f.TraineeId, out var old))
                {
                    old.AssignmentId = f.AssignmentId; old.StructureCode = f.StructureCode; old.StructureVersion = f.StructureVersion; old.CalculationMethod = f.CalculationMethod; old.Rate = f.Rate;
                    old.PeriodDays = f.PeriodDays; old.PayableDays = f.PayableDays; old.AbsentDays = f.AbsentDays; old.Hours = f.Hours; old.GrossAmount = f.GrossAmount; old.Breakdown = f.Breakdown; old.PaymentMethod = f.PaymentMethod;
                    bool canDeduct = f.AssignmentId != null && asg.TryGetValue(f.AssignmentId, out var a) && AnyDeductionAllowed(a.Structure);
                    if (!canDeduct) { old.DeductionAmount = 0; old.DeductionRemarks = null; }
                    old.DeductionAmount = Math.Min(old.DeductionAmount, old.GrossAmount); old.NetAmount = old.GrossAmount - old.DeductionAmount;
                    old.ModifiedBy = by; old.ModifiedOn = DateTime.UtcNow; existing.Remove(f.TraineeId);
                }
                else { f.CreatedBy = by; run.Lines.Add(f); }
            }
            foreach (var gone in existing.Values) { gone.IsDeleted = true; gone.Counted = false; gone.ModifiedBy = by; gone.ModifiedOn = DateTime.UtcNow; }
            run.Lines = run.Lines.Where(l => !l.IsDeleted).ToList();
            Totals(run, run.Lines); run.ModifiedBy = by; run.ModifiedOn = DateTime.UtcNow;
            Audit(tenant, by, "StipendRun", id, "Recalculated", $"Run {run.RunNumber} recalculated ({run.TotalTrainees} trainee(s))");
            await _db.SaveChangesAsync(ct);
            return new StipendRunResult { Id = id, Message = "Stipend run recalculated.", Warnings = warnings };
        }

        public async Task<TrainingActionResult> UpdateLineAsync(ClaimsPrincipal user, string lineId, StipendLineUpdateRequest req, CancellationToken ct = default)
        {
            var (tenant, scope) = await ScopeAsync(user, ct); var by = UserId(user);
            var line = await _db.TraineeStipendRunLines.Include(l => l.Run).ThenInclude(r => r!.Lines).FirstOrDefaultAsync(l => l.Id == lineId && l.TenantId == tenant, ct) ?? throw Err("Line not found.");
            if (!await ScopedTrainees(tenant, scope).AnyAsync(t => t.Id == line.TraineeId, ct)) throw Err("Line not found.");
            var run = line.Run!;
            if (run.Status != TraineeStipendRunStatus.Draft) throw Err("Lines can be changed only while the run is a Draft.");
            if (req.Excluded) { line.Excluded = true; line.ExcludeReason = Clean(req.ExcludeReason, 300) ?? throw Err("A reason is required to exclude a trainee."); }
            else { line.Excluded = false; line.ExcludeReason = null; }
            if (req.DeductionAmount < 0) throw Err("Deduction cannot be negative.");
            if (req.DeductionAmount > 0)
            {
                var st = line.AssignmentId == null ? null : (await _db.TraineeStipendAssignments.AsNoTracking().Include(a => a.Structure).FirstOrDefaultAsync(a => a.Id == line.AssignmentId, ct))?.Structure;
                if (!AnyDeductionAllowed(st)) throw Err("The stipend structure of this trainee does not allow deductions.");
                if (req.DeductionAmount > line.GrossAmount) throw Err("Deduction cannot exceed the gross stipend.");
                if (string.IsNullOrWhiteSpace(req.DeductionRemarks)) throw Err("Enter a remark describing the deduction.");
            }
            line.DeductionAmount = R2(req.DeductionAmount); line.DeductionRemarks = req.DeductionAmount > 0 ? Clean(req.DeductionRemarks, 300) : null;
            line.NetAmount = line.GrossAmount - line.DeductionAmount; line.Remarks = Clean(req.Remarks, 500);
            line.ModifiedBy = by; line.ModifiedOn = DateTime.UtcNow;
            Totals(run, run.Lines);
            Audit(tenant, by, "StipendRun", run.Id, "Line updated", $"Line {line.TraineeId}: deduction {line.DeductionAmount:N2}{(line.Excluded ? ", excluded" : "")}");
            await _db.SaveChangesAsync(ct);
            return new TrainingActionResult { Id = run.Id, Message = "Line updated." };
        }

        public async Task<TrainingActionResult> ApproveRunAsync(ClaimsPrincipal user, string id, StipendRunActionRequest req, CancellationToken ct = default)
        {
            var (tenant, _) = await ScopeAsync(user, ct); var by = UserId(user);
            var run = await LoadRunAsync(tenant, id, ct);
            if (run.Status != TraineeStipendRunStatus.Draft) throw Err("Only a Draft run can be approved.");
            if (!run.Lines.Any(l => !l.Excluded)) throw Err("The run has no payable trainee.");
            run.Status = TraineeStipendRunStatus.Approved; run.ApprovedBy = by; run.ApprovedOn = DateTime.UtcNow; run.ApprovalRemarks = Clean(req.Remarks, 500);
            run.ModifiedBy = by; run.ModifiedOn = DateTime.UtcNow;
            Audit(tenant, by, "StipendRun", id, "Status", $"Run {run.RunNumber} approved (net {run.TotalNet:N2})");
            await _db.SaveChangesAsync(ct);
            return new TrainingActionResult { Id = id, Message = "Stipend run approved." };
        }

        public async Task<TrainingActionResult> PayRunAsync(ClaimsPrincipal user, string id, StipendRunActionRequest req, CancellationToken ct = default)
        {
            var (tenant, _) = await ScopeAsync(user, ct); var by = UserId(user);
            var run = await LoadRunAsync(tenant, id, ct);
            if (run.Status != TraineeStipendRunStatus.Approved) throw Err("Only an Approved run can be marked as paid.");
            if (!req.PaidOn.HasValue) throw Err("Payment date is required.");
            if (req.PaidOn.Value.Date > DateTime.Today) throw Err("Payment date cannot be in the future.");
            run.Status = TraineeStipendRunStatus.Paid; run.PaidOn = req.PaidOn.Value.Date; run.PaymentReference = Clean(req.PaymentReference, 100); run.PaidBy = by;
            foreach (var l in run.Lines.Where(l => !l.Excluded)) l.PaymentStatus = "Paid";
            run.ModifiedBy = by; run.ModifiedOn = DateTime.UtcNow;
            Audit(tenant, by, "StipendRun", id, "Status", $"Run {run.RunNumber} marked paid on {run.PaidOn:dd-MMM-yyyy}");
            await _db.SaveChangesAsync(ct);
            return new TrainingActionResult { Id = id, Message = "Stipend run marked as paid." };
        }

        public async Task<TrainingActionResult> CancelRunAsync(ClaimsPrincipal user, string id, StipendRunActionRequest req, CancellationToken ct = default)
        {
            var (tenant, _) = await ScopeAsync(user, ct); var by = UserId(user);
            var run = await LoadRunAsync(tenant, id, ct);
            if (run.Status is not (TraineeStipendRunStatus.Draft or TraineeStipendRunStatus.Approved)) throw Err($"A {run.Status} run cannot be cancelled.");
            var reason = Clean(req.Remarks, 500) ?? throw Err("A reason is required to cancel a run.");
            run.Status = TraineeStipendRunStatus.Cancelled; run.CancelReason = reason; run.ModifiedBy = by; run.ModifiedOn = DateTime.UtcNow;
            foreach (var l in run.Lines) l.Counted = false;   // frees the month for these trainees
            Audit(tenant, by, "StipendRun", id, "Status", $"Run {run.RunNumber} cancelled: {reason}");
            await _db.SaveChangesAsync(ct);
            return new TrainingActionResult { Id = id, Message = "Stipend run cancelled." };
        }

        public async Task<List<TraineeHistoryItem>> HistoryAsync(ClaimsPrincipal user, string entityType, string entityId, CancellationToken ct = default)
        {
            var (tenant, scope) = await ScopeAsync(user, ct);
            var allowed = entityType switch
            {
                "StipendRun" => await _db.TraineeStipendRuns.AnyAsync(x => x.Id == entityId && x.TenantId == tenant, ct),
                "StipendAssignment" => await AssignmentQuery(tenant, scope, new StipendAssignmentQuery(), false).AnyAsync(x => x.Id == entityId, ct),
                _ => false
            };
            if (!allowed) throw Err("Record not found.");
            var audit = await _db.TrainingAuditLogs.AsNoTracking().Where(a => a.TenantId == tenant && a.EntityType == entityType && a.EntityId == entityId).OrderByDescending(a => a.ActionOn).Take(300).ToListAsync(ct);
            var users = await UserNamesAsync(audit.Select(a => a.ActionBy), ct);
            return audit.Select(a => new TraineeHistoryItem
            {
                Kind = a.Action == "Status" ? "Status" : "Profile", Title = a.Action, Detail = a.Summary,
                By = a.ActionBy != null && users.TryGetValue(a.ActionBy, out var n) ? n : a.ActionBy, On = a.ActionOn
            }).ToList();
        }
    }
}
