using Application.DTOs.Ess;
using Application.DTOs.Performance;
using Domain.Entities;
using Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace Application.Services.Performance
{
    public partial class PerformanceService
    {
        // ------------------------------------------------------------------ appraisal cycles

        public async Task<List<CycleDto>> CyclesAsync(string userId, string tenantId, CancellationToken ct = default)
        {
            await RequireHr(userId);
            var cycles = await _db.AppraisalCycles.AsNoTracking().Where(c => c.TenantId == tenantId && !c.IsDeleted).OrderByDescending(c => c.PeriodStart).ToListAsync(ct);
            var ids = cycles.Select(c => c.Id).ToList();
            var counts = await _db.PerfAppraisals.AsNoTracking().Where(a => ids.Contains(a.CycleId) && !a.IsDeleted)
                .GroupBy(a => a.CycleId).Select(g => new { g.Key, Total = g.Count(), Done = g.Count(a => a.Status == AppraisalStatus.Completed) }).ToListAsync(ct);
            return cycles.Select(c =>
            {
                var k = counts.FirstOrDefault(x => x.Key == c.Id);
                return new CycleDto { Id = c.Id, Name = c.Name, PeriodStart = c.PeriodStart, PeriodEnd = c.PeriodEnd, SelfReviewDue = c.SelfReviewDue, ManagerReviewDue = c.ManagerReviewDue, Status = c.Status, Total = k?.Total ?? 0, Completed = k?.Done ?? 0 };
            }).ToList();
        }

        public async Task<EssResult> SaveCycleAsync(string userId, string tenantId, CycleSaveDto dto, CancellationToken ct = default)
        {
            await RequireHr(userId);
            var name = Clean(dto.Name, 120, "Cycle name", true);
            if (dto.PeriodEnd.Date < dto.PeriodStart.Date) throw Err("Period end cannot be before the start.");
            if (dto.ManagerReviewDue.Date < dto.SelfReviewDue.Date) throw Err("Manager review due date cannot be before the self review due date.");
            AppraisalCycle c;
            if (string.IsNullOrEmpty(dto.Id))
            {
                c = new AppraisalCycle { Id = IDManager.GetNewId(new AppraisalCycle()), TenantId = tenantId, Status = CycleStatus.Draft, CreatedOn = DateTime.UtcNow, CreatedBy = userId };
                _db.AppraisalCycles.Add(c);
            }
            else
            {
                c = await _db.AppraisalCycles.FirstOrDefaultAsync(x => x.Id == dto.Id && x.TenantId == tenantId && !x.IsDeleted, ct) ?? throw Err("Cycle not found.");
                if (c.Status != CycleStatus.Draft) throw Err("Only a draft cycle can be edited.");
                c.ModifiedOn = DateTime.UtcNow; c.ModifiedBy = userId;
            }
            if (await _db.AppraisalCycles.AnyAsync(x => x.TenantId == tenantId && x.Id != c.Id && x.Name == name && !x.IsDeleted, ct)) throw Err("A cycle with this name already exists.");
            c.Name = name; c.PeriodStart = dto.PeriodStart.Date; c.PeriodEnd = dto.PeriodEnd.Date; c.SelfReviewDue = dto.SelfReviewDue.Date; c.ManagerReviewDue = dto.ManagerReviewDue.Date;
            await _db.SaveChangesAsync(ct);
            return Ok("Cycle saved.", c.Id);
        }

        /// <summary>Opening a cycle creates one appraisal per active employee (idempotent) with the manager as of today.</summary>
        public async Task<EssResult> OpenCycleAsync(string userId, string tenantId, string id, CancellationToken ct = default)
        {
            await RequireHr(userId);
            var c = await _db.AppraisalCycles.FirstOrDefaultAsync(x => x.Id == id && x.TenantId == tenantId && !x.IsDeleted, ct) ?? throw Err("Cycle not found.");
            if (c.Status == CycleStatus.Closed) throw Err("A closed cycle cannot be reopened.");
            var existing = (await _db.PerfAppraisals.Where(a => a.CycleId == c.Id && !a.IsDeleted).Select(a => a.EmployeeId).ToListAsync(ct)).ToHashSet();
            var emps = await _db.Employees.AsNoTracking().Where(e => e.TenantId == tenantId && !e.IsDeleted && e.IsActive).Select(e => new { e.Id, e.ReportingManagerId }).ToListAsync(ct);
            var added = 0;
            foreach (var e in emps.Where(e => !existing.Contains(e.Id)))
            {
                _db.PerfAppraisals.Add(new PerfAppraisal
                {
                    Id = IDManager.GetNewId(new PerfAppraisal()), TenantId = tenantId, CycleId = c.Id, EmployeeId = e.Id, ManagerEmployeeId = e.ReportingManagerId,
                    Status = AppraisalStatus.PendingSelf, CreatedOn = DateTime.UtcNow, CreatedBy = userId
                });
                added++;
            }
            c.Status = CycleStatus.Open; c.ModifiedOn = DateTime.UtcNow; c.ModifiedBy = userId;
            await _db.SaveChangesAsync(ct);
            return Ok($"Cycle opened. {added} appraisal(s) created.", c.Id);
        }

        public async Task<EssResult> CloseCycleAsync(string userId, string tenantId, string id, CancellationToken ct = default)
        {
            await RequireHr(userId);
            var c = await _db.AppraisalCycles.FirstOrDefaultAsync(x => x.Id == id && x.TenantId == tenantId && !x.IsDeleted, ct) ?? throw Err("Cycle not found.");
            if (c.Status != CycleStatus.Open) throw Err("Only an open cycle can be closed.");
            var pending = await _db.PerfAppraisals.CountAsync(a => a.CycleId == c.Id && !a.IsDeleted && a.Status != AppraisalStatus.Completed, ct);
            if (pending > 0) throw Err($"{pending} appraisal(s) are not finalised yet. Finalise them before closing the cycle.");
            c.Status = CycleStatus.Closed; c.ModifiedOn = DateTime.UtcNow; c.ModifiedBy = userId;
            await _db.SaveChangesAsync(ct);
            return Ok("Cycle closed.", c.Id);
        }

        // ------------------------------------------------------------------ appraisals

        private async Task<List<AppraisalDto>> Build(List<PerfAppraisal> items, string? me, bool hr, CancellationToken ct)
        {
            var cycleIds = items.Select(a => a.CycleId).Distinct().ToList();
            var cycles = await _db.AppraisalCycles.AsNoTracking().Where(c => cycleIds.Contains(c.Id)).ToDictionaryAsync(c => c.Id, ct);
            var names = await Names(items.Select(a => a.EmployeeId), ct);
            var empIds = items.Select(a => a.EmployeeId).Distinct().ToList();
            var goals = await _db.PerfGoals.AsNoTracking().Where(g => empIds.Contains(g.EmployeeId) && !g.IsDeleted
                    && (g.Status == GoalStatus.Approved || g.Status == GoalStatus.Completed))
                .Select(g => new { g.EmployeeId, g.Type, g.Weightage, g.Progress, g.StartDate, g.DueDate }).ToListAsync(ct);
            var res = new List<AppraisalDto>();
            foreach (var a in items)
            {
                var cy = cycles.GetValueOrDefault(a.CycleId);
                var open = cy?.Status == CycleStatus.Open;
                var mine = goals.Where(g => g.EmployeeId == a.EmployeeId && cy != null && g.DueDate >= cy.PeriodStart && g.StartDate <= cy.PeriodEnd).ToList();
                var kras = mine.Where(g => g.Type == GoalType.Kra && g.Weightage > 0).ToList();
                decimal prog = kras.Count > 0 ? kras.Sum(g => g.Progress * g.Weightage) / kras.Sum(g => g.Weightage) : (mine.Count > 0 ? (decimal)mine.Average(g => g.Progress) : 0);
                var isSelf = !string.IsNullOrEmpty(me) && a.EmployeeId == me;
                var isMgr = !string.IsNullOrEmpty(me) && a.ManagerEmployeeId == me && !isSelf;
                var done = a.Status == AppraisalStatus.Completed;
                res.Add(new AppraisalDto
                {
                    Id = a.Id, CycleId = a.CycleId, CycleName = cy?.Name ?? "", EmployeeId = a.EmployeeId, EmployeeName = names.GetValueOrDefault(a.EmployeeId, ""), Status = a.Status,
                    SelfReviewDue = cy?.SelfReviewDue ?? default, ManagerReviewDue = cy?.ManagerReviewDue ?? default,
                    SelfRating = a.SelfRating, SelfComments = a.SelfComments,
                    // The employee sees the manager's and final result only after HR has finalised.
                    ManagerRating = (isSelf && !done) ? null : a.ManagerRating, ManagerComments = (isSelf && !done) ? null : a.ManagerComments,
                    FinalRating = (isSelf && !done) ? null : a.FinalRating, HrRemarks = (isSelf && !done) ? null : a.HrRemarks,
                    GoalProgress = Math.Round(prog, 0), GoalCount = mine.Count,
                    CanSelf = open && isSelf && a.Status == AppraisalStatus.PendingSelf,
                    CanManager = open && isMgr && a.Status == AppraisalStatus.PendingManager,
                    CanHr = open && hr && !isSelf && a.Status == AppraisalStatus.PendingHr
                });
            }
            return res;
        }

        public async Task<MyAppraisalsDto> MyAppraisalsAsync(string userId, string tenantId, CancellationToken ct = default)
        {
            var res = new MyAppraisalsDto();
            var me = await _profile.ResolveEmployeeIdAsync(userId, ct);
            if (string.IsNullOrEmpty(me)) return res;
            res.HasEmployee = true;
            var items = await _db.PerfAppraisals.AsNoTracking().Where(a => a.EmployeeId == me && !a.IsDeleted).OrderByDescending(a => a.CreatedOn).Take(20).ToListAsync(ct);
            res.Items = await Build(items, me, false, ct);
            return res;
        }

        public async Task<AppraisalDto?> GetAppraisalAsync(string userId, string tenantId, string id, CancellationToken ct = default)
        {
            var me = await _profile.ResolveEmployeeIdAsync(userId, ct);
            var hr = await IsHr(userId);
            var a = await _db.PerfAppraisals.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id && !x.IsDeleted, ct);
            if (a == null) return null;
            var allowed = hr || (!string.IsNullOrEmpty(me) && (a.EmployeeId == me || a.ManagerEmployeeId == me));
            if (!allowed) return null;
            return (await Build(new List<PerfAppraisal> { a }, me, hr, ct)).FirstOrDefault();
        }

        public async Task<EssResult> SubmitSelfAsync(string userId, string tenantId, string id, int rating, string? comments, CancellationToken ct = default)
        {
            var me = await RequireMe(userId, ct);
            Rating(rating, "Self rating");
            var a = await _db.PerfAppraisals.Include(x => x.Cycle).FirstOrDefaultAsync(x => x.Id == id && x.EmployeeId == me && !x.IsDeleted, ct) ?? throw Err("Appraisal not found.");
            if (a.Cycle?.Status != CycleStatus.Open) throw Err("This appraisal cycle is not open.");
            if (a.Status != AppraisalStatus.PendingSelf) throw Err("Your self review has already been submitted.");
            a.SelfRating = rating; a.SelfComments = Clean(comments, 2000, "Comments", true); a.SelfSubmittedOn = DateTime.UtcNow;
            // No manager on record: the manager step is skipped and HR reviews directly.
            a.Status = string.IsNullOrEmpty(a.ManagerEmployeeId) ? AppraisalStatus.PendingHr : AppraisalStatus.PendingManager;
            a.ModifiedOn = DateTime.UtcNow; a.ModifiedBy = userId;
            await _db.SaveChangesAsync(ct);
            return Ok("Self review submitted.", a.Id);
        }

        public async Task<List<AppraisalDto>> TeamAppraisalsAsync(string userId, string tenantId, CancellationToken ct = default)
        {
            var me = await _profile.ResolveEmployeeIdAsync(userId, ct);
            if (string.IsNullOrEmpty(me)) return new List<AppraisalDto>();
            var items = await _db.PerfAppraisals.AsNoTracking()
                .Where(a => a.ManagerEmployeeId == me && a.EmployeeId != me && !a.IsDeleted && a.Cycle!.Status == CycleStatus.Open)
                .OrderBy(a => a.Status).ThenBy(a => a.CreatedOn).Take(300).ToListAsync(ct);
            return await Build(items, me, false, ct);
        }

        public async Task<EssResult> SubmitManagerAsync(string userId, string tenantId, string id, int rating, string? comments, CancellationToken ct = default)
        {
            var me = await RequireMe(userId, ct);
            Rating(rating, "Manager rating");
            var a = await _db.PerfAppraisals.Include(x => x.Cycle).FirstOrDefaultAsync(x => x.Id == id && !x.IsDeleted, ct) ?? throw Err("Appraisal not found.");
            if (a.EmployeeId == me) throw Err("You cannot review your own appraisal.");
            if (a.ManagerEmployeeId != me) throw Err("You are not the reviewing manager for this appraisal.");
            if (a.Cycle?.Status != CycleStatus.Open) throw Err("This appraisal cycle is not open.");
            if (a.Status != AppraisalStatus.PendingManager) throw Err("This appraisal is not waiting for a manager review.");
            a.ManagerRating = rating; a.ManagerComments = Clean(comments, 2000, "Comments", true); a.ManagerSubmittedOn = DateTime.UtcNow;
            a.Status = AppraisalStatus.PendingHr; a.ModifiedOn = DateTime.UtcNow; a.ModifiedBy = userId;
            await _db.SaveChangesAsync(ct);
            return Ok("Manager review submitted to HR.", a.Id);
        }

        public async Task<List<AppraisalDto>> CycleAppraisalsAsync(string userId, string tenantId, string cycleId, CancellationToken ct = default)
        {
            await RequireHr(userId);
            var me = await _profile.ResolveEmployeeIdAsync(userId, ct);
            var items = await _db.PerfAppraisals.AsNoTracking().Where(a => a.CycleId == cycleId && a.TenantId == tenantId && !a.IsDeleted)
                .OrderBy(a => a.Status).Take(2000).ToListAsync(ct);
            return await Build(items, me, true, ct);
        }

        public async Task<EssResult> FinalizeAsync(string userId, string tenantId, string id, int rating, string? remarks, CancellationToken ct = default)
        {
            await RequireHr(userId);
            var me = await _profile.ResolveEmployeeIdAsync(userId, ct);
            Rating(rating, "Final rating");
            var a = await _db.PerfAppraisals.Include(x => x.Cycle).FirstOrDefaultAsync(x => x.Id == id && x.TenantId == tenantId && !x.IsDeleted, ct) ?? throw Err("Appraisal not found.");
            if (!string.IsNullOrEmpty(me) && a.EmployeeId == me) throw Err("You cannot finalise your own appraisal.");
            if (a.Cycle?.Status != CycleStatus.Open) throw Err("This appraisal cycle is not open.");
            if (a.Status != AppraisalStatus.PendingHr) throw Err("This appraisal is not waiting for HR review.");
            a.FinalRating = rating; a.HrRemarks = Clean(remarks, 2000, "Remarks"); a.FinalizedOn = DateTime.UtcNow; a.FinalizedByUserId = userId;
            a.Status = AppraisalStatus.Completed; a.ModifiedOn = DateTime.UtcNow; a.ModifiedBy = userId;
            await _db.SaveChangesAsync(ct);
            return Ok("Appraisal finalised.", a.Id);
        }
    }
}
