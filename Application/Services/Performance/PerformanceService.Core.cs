using Application.DTOs.Ess;
using Application.DTOs.Performance;
using Application.Interfaces.Ess;
using Application.Interfaces.Performance;
using Application.Interfaces.Permissions;
using Domain.Entities;
using Domain.Helper;
using Infrastructure;
using Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace Application.Services.Performance
{
    /// <summary>Goals/KRA, appraisal, skills, 360 and training nominations. Split into partial files by area; this one holds the shared helpers.</summary>
    public partial class PerformanceService : IPerformanceService
    {
        private readonly ApplicationDbContext _db;
        private readonly IProfileChangeService _profile;
        private readonly IPermissionService _perm;

        public PerformanceService(ApplicationDbContext db, IProfileChangeService profile, IPermissionService perm)
        {
            _db = db; _profile = profile; _perm = perm;
        }

        private static InvalidOperationException Err(string m) => new(m);
        private static EssResult Ok(string msg, string? id = null) => new() { Success = true, Message = msg, Id = id };

        private async Task<string> RequireMe(string userId, CancellationToken ct)
        {
            var me = await _profile.ResolveEmployeeIdAsync(userId, ct);
            if (string.IsNullOrEmpty(me)) throw Err("Your login is not linked to an employee record.");
            return me;
        }

        private Task<bool> IsHr(string userId) => _perm.HasPermissionAsync(userId, AppFeatureConstants.PERFORMANCE_ADMIN, Actions.Approve);

        private async Task RequireHr(string userId)
        {
            if (!await IsHr(userId)) throw Err("You do not have permission to perform this action.");
        }

        private Task<bool> IsManagerOf(string managerEmployeeId, string employeeId, CancellationToken ct)
            => _db.Employees.AsNoTracking().AnyAsync(e => e.Id == employeeId && e.ReportingManagerId == managerEmployeeId && !e.IsDeleted, ct);

        private async Task<Dictionary<string, string>> Names(IEnumerable<string> ids, CancellationToken ct)
        {
            var list = ids.Where(x => !string.IsNullOrEmpty(x)).Distinct().ToList();
            var rows = await _db.Employees.AsNoTracking().Where(e => list.Contains(e.Id))
                .Select(e => new { e.Id, e.FirstName, e.LastName, e.EmployeeCode }).ToListAsync(ct);
            return rows.ToDictionary(r => r.Id, r => $"{r.FirstName} {r.LastName}".Trim() + (string.IsNullOrEmpty(r.EmployeeCode) ? "" : $" ({r.EmployeeCode})"));
        }

        private static string Clean(string? s, int max, string label, bool required = false)
        {
            s = (s ?? "").Trim();
            if (required && s.Length == 0) throw Err($"{label} is required.");
            if (s.Length > max) throw Err($"{label} must be {max} characters or fewer.");
            return s;
        }

        private static void Rating(int r, string label = "Rating")
        {
            if (r < 1 || r > 5) throw Err($"{label} must be between 1 and 5.");
        }

        public async Task<PerformanceAccessDto> AccessAsync(string userId, string tenantId, CancellationToken ct = default)
        {
            var res = new PerformanceAccessDto { IsHr = await IsHr(userId) };
            var me = await _profile.ResolveEmployeeIdAsync(userId, ct);
            if (string.IsNullOrEmpty(me)) return res;
            res.HasEmployee = true;
            res.IsManager = await _db.Employees.AsNoTracking().AnyAsync(e => e.ReportingManagerId == me && !e.IsDeleted && e.IsActive, ct);
            return res;
        }

        public async Task<List<EmployeeOptionDto>> EmployeeOptionsAsync(string userId, string tenantId, CancellationToken ct = default)
        {
            await RequireHr(userId);
            return await _db.Employees.AsNoTracking().Where(e => e.TenantId == tenantId && !e.IsDeleted && e.IsActive)
                .OrderBy(e => e.FirstName)
                .Select(e => new EmployeeOptionDto { Id = e.Id, Name = (e.FirstName + " " + (e.LastName ?? "")).Trim() + " (" + e.EmployeeCode + ")" })
                .ToListAsync(ct);
        }

        // ------------------------------------------------------------------ goals / KRA

        private static GoalDto ToDto(PerfGoal g, string name, bool isOwner) => new()
        {
            Id = g.Id, EmployeeId = g.EmployeeId, EmployeeName = name, Type = g.Type, Title = g.Title, Description = g.Description,
            Weightage = g.Weightage, Target = g.Target, StartDate = g.StartDate, DueDate = g.DueDate, Progress = g.Progress, Status = g.Status, DecisionRemarks = g.DecisionRemarks,
            CanEdit = isOwner && (g.Status == GoalStatus.Draft || g.Status == GoalStatus.Rejected),
            CanSubmit = isOwner && (g.Status == GoalStatus.Draft || g.Status == GoalStatus.Rejected),
            CanUpdateProgress = isOwner && g.Status == GoalStatus.Approved
        };

        public async Task<MyGoalsDto> MyGoalsAsync(string userId, string tenantId, CancellationToken ct = default)
        {
            var res = new MyGoalsDto();
            var me = await _profile.ResolveEmployeeIdAsync(userId, ct);
            if (string.IsNullOrEmpty(me)) return res;
            res.HasEmployee = true;
            var goals = await _db.PerfGoals.AsNoTracking().Where(g => g.EmployeeId == me && !g.IsDeleted && g.Status != GoalStatus.Cancelled)
                .OrderByDescending(g => g.DueDate).Take(200).ToListAsync(ct);
            res.Goals = goals.Select(g => ToDto(g, "", true)).ToList();
            res.KraWeightageUsed = goals.Where(g => g.Type == GoalType.Kra && g.Status != GoalStatus.Rejected).Sum(g => g.Weightage);
            return res;
        }

        public async Task<GoalSaveDto?> GetMyGoalAsync(string userId, string tenantId, string id, CancellationToken ct = default)
        {
            var me = await _profile.ResolveEmployeeIdAsync(userId, ct);
            if (string.IsNullOrEmpty(me)) return null;
            var g = await _db.PerfGoals.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id && x.EmployeeId == me && !x.IsDeleted, ct);
            if (g == null || (g.Status != GoalStatus.Draft && g.Status != GoalStatus.Rejected)) return null;
            return new GoalSaveDto { Id = g.Id, Type = g.Type, Title = g.Title, Description = g.Description, Weightage = g.Weightage, Target = g.Target, StartDate = g.StartDate, DueDate = g.DueDate };
        }

        public async Task<EssResult> SaveGoalAsync(string userId, string tenantId, GoalSaveDto dto, CancellationToken ct = default)
        {
            var me = await RequireMe(userId, ct);
            if (dto.Type != GoalType.Goal && dto.Type != GoalType.Kra) throw Err("Choose Goal or KRA.");
            var title = Clean(dto.Title, 200, "Title", true);
            var desc = Clean(dto.Description, 1000, "Description");
            var target = Clean(dto.Target, 100, "Target");
            if (dto.DueDate.Date < dto.StartDate.Date) throw Err("Due date cannot be before the start date.");
            if (dto.Type == GoalType.Kra && (dto.Weightage <= 0 || dto.Weightage > 100)) throw Err("A KRA needs a weightage between 1 and 100.");
            var weight = dto.Type == GoalType.Kra ? Math.Round(dto.Weightage, 2) : 0;

            PerfGoal g;
            if (string.IsNullOrEmpty(dto.Id))
            {
                g = new PerfGoal { Id = IDManager.GetNewId(new PerfGoal()), TenantId = tenantId, EmployeeId = me, Status = GoalStatus.Draft, CreatedOn = DateTime.UtcNow, CreatedBy = userId };
                _db.PerfGoals.Add(g);
            }
            else
            {
                g = await _db.PerfGoals.FirstOrDefaultAsync(x => x.Id == dto.Id && x.EmployeeId == me && !x.IsDeleted, ct) ?? throw Err("Goal not found.");
                if (g.Status != GoalStatus.Draft && g.Status != GoalStatus.Rejected) throw Err("Only a draft or rejected goal can be edited.");
                g.ModifiedOn = DateTime.UtcNow; g.ModifiedBy = userId;
            }
            g.Type = dto.Type; g.Title = title; g.Description = desc.Length == 0 ? null : desc; g.Weightage = weight;
            g.Target = target.Length == 0 ? null : target; g.StartDate = dto.StartDate.Date; g.DueDate = dto.DueDate.Date;
            await _db.SaveChangesAsync(ct);
            return Ok("Goal saved as draft. Submit it for approval when ready.", g.Id);
        }

        public async Task<EssResult> SubmitGoalAsync(string userId, string tenantId, string id, CancellationToken ct = default)
        {
            var me = await RequireMe(userId, ct);
            var g = await _db.PerfGoals.FirstOrDefaultAsync(x => x.Id == id && x.EmployeeId == me && !x.IsDeleted, ct) ?? throw Err("Goal not found.");
            if (g.Status != GoalStatus.Draft && g.Status != GoalStatus.Rejected) throw Err("This goal has already been submitted.");
            if (g.Type == GoalType.Kra)
            {
                var others = await _db.PerfGoals.Where(x => x.EmployeeId == me && x.Id != g.Id && x.Type == GoalType.Kra && !x.IsDeleted
                        && (x.Status == GoalStatus.PendingApproval || x.Status == GoalStatus.Approved || x.Status == GoalStatus.Completed)).SumAsync(x => x.Weightage, ct);
                if (others + g.Weightage > 100) throw Err($"KRA weightage would total {others + g.Weightage:0.##}%. It must not exceed 100%.");
            }
            g.Status = GoalStatus.PendingApproval; g.DecisionRemarks = null; g.ModifiedOn = DateTime.UtcNow; g.ModifiedBy = userId;
            await _db.SaveChangesAsync(ct);
            return Ok("Submitted for your manager's approval.", g.Id);
        }

        public async Task<EssResult> UpdateProgressAsync(string userId, string tenantId, string id, int progress, string? note, CancellationToken ct = default)
        {
            var me = await RequireMe(userId, ct);
            if (progress < 0 || progress > 100) throw Err("Progress must be between 0 and 100.");
            var g = await _db.PerfGoals.FirstOrDefaultAsync(x => x.Id == id && x.EmployeeId == me && !x.IsDeleted, ct) ?? throw Err("Goal not found.");
            if (g.Status != GoalStatus.Approved) throw Err("Progress can be updated only on an approved goal.");
            if (progress < g.Progress) throw Err("Progress cannot go down.");
            g.Progress = progress; g.ModifiedOn = DateTime.UtcNow; g.ModifiedBy = userId;
            if (progress == 100) g.Status = GoalStatus.Completed;
            _db.PerfGoalUpdates.Add(new PerfGoalUpdate { Id = IDManager.GetNewId(new PerfGoalUpdate()), TenantId = tenantId, GoalId = g.Id, Progress = progress, Note = Clean(note, 500, "Note"), CreatedOn = DateTime.UtcNow, CreatedBy = userId });
            await _db.SaveChangesAsync(ct);
            return Ok(progress == 100 ? "Goal marked completed." : "Progress updated.", g.Id);
        }

        public async Task<List<GoalDto>> TeamGoalsAsync(string userId, string tenantId, CancellationToken ct = default)
        {
            var me = await _profile.ResolveEmployeeIdAsync(userId, ct);
            var hr = await IsHr(userId);
            // Manager: goals of direct reports. HR: pending goals of anyone (e.g. employees with no manager) except their own.
            var q = _db.PerfGoals.AsNoTracking().Where(g => !g.IsDeleted && g.Status == GoalStatus.PendingApproval);
            if (!string.IsNullOrEmpty(me)) q = q.Where(g => g.EmployeeId != me);
            if (hr) q = q.Where(g => g.TenantId == tenantId);
            else if (!string.IsNullOrEmpty(me)) q = q.Where(g => g.Employee!.ReportingManagerId == me);
            else return new List<GoalDto>();
            var goals = await q.OrderBy(g => g.DueDate).Take(300).ToListAsync(ct);
            var names = await Names(goals.Select(g => g.EmployeeId), ct);
            return goals.Select(g => ToDto(g, names.GetValueOrDefault(g.EmployeeId, ""), false)).ToList();
        }

        public async Task<EssResult> DecideGoalAsync(string userId, string tenantId, string id, bool approve, string? remarks, CancellationToken ct = default)
        {
            var me = await _profile.ResolveEmployeeIdAsync(userId, ct);
            var g = await _db.PerfGoals.FirstOrDefaultAsync(x => x.Id == id && !x.IsDeleted, ct) ?? throw Err("Goal not found.");
            if (g.Status != GoalStatus.PendingApproval) throw Err("This goal is not waiting for approval.");
            if (!string.IsNullOrEmpty(me) && g.EmployeeId == me) throw Err("You cannot approve your own goal.");
            var allowed = (!string.IsNullOrEmpty(me) && await IsManagerOf(me, g.EmployeeId, ct)) || await IsHr(userId);
            if (!allowed) throw Err("You are not authorised to decide on this goal.");
            var rem = Clean(remarks, 500, "Remarks");
            if (!approve && rem.Length == 0) throw Err("Please give a reason for rejecting.");
            g.Status = approve ? GoalStatus.Approved : GoalStatus.Rejected;
            g.DecidedByUserId = userId; g.DecidedOn = DateTime.UtcNow; g.DecisionRemarks = rem.Length == 0 ? null : rem;
            g.ModifiedOn = DateTime.UtcNow; g.ModifiedBy = userId;
            await _db.SaveChangesAsync(ct);
            return Ok(approve ? "Goal approved." : "Goal sent back to the employee.", g.Id);
        }
    }
}
