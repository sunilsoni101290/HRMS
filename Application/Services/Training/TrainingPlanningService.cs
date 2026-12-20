using System;
using System.Collections.Generic;
using System.Globalization;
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
    /// Phase 2 - Training Programs, Batches (with trainee enrolment) and the Session schedule.
    /// Every query is tenant scoped; batches and sessions are additionally limited to the caller's branch scope.
    /// No ids, branches or rules are hard-coded; user-facing rule violations are InvalidOperationException.
    /// </summary>
    public class TrainingPlanningService : ITrainingPlanningService
    {
        private const int ExportCap = 20000;
        private static readonly string[] EnrollableTraineeStatuses =
            { TraineeStatus.Registered, TraineeStatus.InTraining, TraineeStatus.Extended };

        private static readonly Dictionary<string, string[]> BatchTransitions = new()
        {
            [TrainingBatchStatus.Planned] = new[] { TrainingBatchStatus.Ongoing, TrainingBatchStatus.Cancelled },
            [TrainingBatchStatus.Ongoing] = new[] { TrainingBatchStatus.Completed, TrainingBatchStatus.Cancelled },
            [TrainingBatchStatus.Completed] = Array.Empty<string>(),
            [TrainingBatchStatus.Cancelled] = Array.Empty<string>()
        };

        private readonly ApplicationDbContext _db;
        private readonly IBranchEmployeeService _branchScope;

        public TrainingPlanningService(ApplicationDbContext db, IBranchEmployeeService branchScope) { _db = db; _branchScope = branchScope; }

        private static InvalidOperationException Err(string m) => new(m);
        private static string UserId(ClaimsPrincipal u) => u.FindFirst("UserId")?.Value ?? "System";
        private static string? Clean(string? v, int max) { v = v?.Trim(); if (string.IsNullOrEmpty(v)) return null; return v.Length > max ? v[..max] : v; }
        private static string? NullIfEmpty(string? v) => string.IsNullOrWhiteSpace(v) ? null : v.Trim();
        private static string Hm(TimeSpan t) => t.ToString(@"hh\:mm", CultureInfo.InvariantCulture);
        private static TimeSpan ParseTime(string? v, string label)
        {
            if (!TimeSpan.TryParseExact((v ?? "").Trim(), new[] { @"hh\:mm", @"h\:mm", @"hh\:mm\:ss" }, CultureInfo.InvariantCulture, out var t) || t < TimeSpan.Zero || t >= TimeSpan.FromDays(1))
                throw Err($"{label} must be a valid time (HH:mm).");
            return t;
        }

        private async Task<(string Tenant, BranchAccessScope Scope)> ScopeAsync(ClaimsPrincipal u, CancellationToken ct)
        {
            var scope = await _branchScope.GetScopeAsync(u, ct);
            var tenant = !string.IsNullOrEmpty(scope.TenantId) ? scope.TenantId : (u.FindFirst("TenantId")?.Value ?? "");
            if (string.IsNullOrEmpty(tenant)) throw new UnauthorizedAccessException("Session expired.");
            return (tenant, scope);
        }

        private IQueryable<TrainingBatch> ScopedBatches(string tenant, BranchAccessScope scope)
        {
            var q = _db.TrainingBatches.Where(x => x.TenantId == tenant);
            if (!scope.AllBranches) { var ids = scope.BranchIds.ToList(); q = q.Where(x => ids.Contains(x.BranchId)); }
            return q;
        }

        private void Audit(string tenant, string by, string type, string id, string action, string summary) =>
            _db.TrainingAuditLogs.Add(new TrainingAuditLog
            { Id = new TrainingAuditLog().GetNewId(),
                TenantId = tenant, EntityType = type, EntityId = id, Action = action, Summary = summary,
                ActionBy = by, ActionOn = DateTime.UtcNow, CreatedBy = by, CreatedOn = DateTime.UtcNow
            });

        /// <summary>Next "PFX-001" code for the tenant: max existing numeric suffix + 1 (soft-deleted rows excluded by the query filter).</summary>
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

        // ================================================================== lookups

        public async Task<PlanningLookups> GetLookupsAsync(ClaimsPrincipal user, CancellationToken ct = default)
        {
            var (tenant, scope) = await ScopeAsync(user, ct);
            return new PlanningLookups
            {
                Programs = await _db.TrainingPrograms.AsNoTracking().Where(x => x.TenantId == tenant && x.IsActive && x.Status == TrainingProgramStatus.Active)
                    .OrderBy(x => x.Name).Select(x => new TrainingLookupItem { Id = x.Id, Code = x.Code, Name = x.Name }).ToListAsync(ct),
                Skills = await _db.TrainingSkills.AsNoTracking().Where(x => x.TenantId == tenant && x.IsActive)
                    .OrderBy(x => x.SortOrder).ThenBy(x => x.Name).Select(x => new TrainingLookupItem { Id = x.Id, Code = x.Code, Name = x.Name }).ToListAsync(ct),
                Batches = await ScopedBatches(tenant, scope).AsNoTracking().Where(x => x.Status != TrainingBatchStatus.Cancelled)
                    .OrderByDescending(x => x.StartDate).Take(500).Select(x => new TrainingLookupItem { Id = x.Id, Code = x.Code, Name = x.Name }).ToListAsync(ct)
            };
        }

        // ================================================================== programs

        private IQueryable<TrainingProgram> FilterPrograms(IQueryable<TrainingProgram> q, ProgramQuery f, bool withStatus)
        {
            var s = f.Search?.Trim();
            if (!string.IsNullOrEmpty(s)) q = q.Where(x => x.Name.Contains(s) || x.Code.Contains(s));
            if (!string.IsNullOrEmpty(f.CategoryId)) q = q.Where(x => x.TrainingCategoryId == f.CategoryId);
            if (withStatus && !string.IsNullOrEmpty(f.Status)) q = q.Where(x => x.Status == f.Status);
            return q;
        }

        private static ProgramListItem MapProgram(TrainingProgram x, int batches) => new()
        {
            Id = x.Id, Code = x.Code, Name = x.Name, CategoryName = x.TrainingCategory?.Name, TypeName = x.TrainingType?.Name,
            DurationDays = x.DurationDays, TotalHours = x.TotalHours, PassPercentage = x.PassPercentage, BatchCount = batches, Status = x.Status
        };

        public async Task<ProgramListResult> ProgramsAsync(ClaimsPrincipal user, ProgramQuery q, CancellationToken ct = default)
        {
            q ??= new ProgramQuery();
            var (tenant, _) = await ScopeAsync(user, ct);
            int page = Math.Max(1, q.Page), size = Math.Clamp(q.PageSize, 1, 200);
            var baseQ = _db.TrainingPrograms.AsNoTracking().Where(x => x.TenantId == tenant);

            var counts = await FilterPrograms(baseQ, q, false).GroupBy(x => x.Status).Select(g => new { g.Key, C = g.Count() }).ToListAsync(ct);
            int Cnt(string s) => counts.Where(c => c.Key == s).Sum(c => c.C);
            var res = new ProgramListResult
            {
                Page = page, PageSize = size,
                Summary = new ProgramSummary { Total = counts.Sum(c => c.C), Active = Cnt(TrainingProgramStatus.Active), Draft = Cnt(TrainingProgramStatus.Draft), Retired = Cnt(TrainingProgramStatus.Retired) }
            };
            var f = FilterPrograms(baseQ, q, true);
            res.TotalCount = await f.CountAsync(ct);
            var rows = await f.Include(x => x.TrainingCategory).Include(x => x.TrainingType).OrderBy(x => x.Name).Skip((page - 1) * size).Take(size).ToListAsync(ct);
            var ids = rows.Select(r => r.Id).ToList();
            var bc = await _db.TrainingBatches.Where(b => b.TenantId == tenant && ids.Contains(b.TrainingProgramId)).GroupBy(b => b.TrainingProgramId).Select(g => new { g.Key, C = g.Count() }).ToDictionaryAsync(x => x.Key, x => x.C, ct);
            res.Items = rows.Select(r => MapProgram(r, bc.TryGetValue(r.Id, out var n) ? n : 0)).ToList();
            return res;
        }

        public async Task<List<ProgramListItem>> ProgramsExportAsync(ClaimsPrincipal user, ProgramQuery q, CancellationToken ct = default)
        {
            q ??= new ProgramQuery();
            var (tenant, _) = await ScopeAsync(user, ct);
            var rows = await FilterPrograms(_db.TrainingPrograms.AsNoTracking().Where(x => x.TenantId == tenant), q, true)
                .Include(x => x.TrainingCategory).Include(x => x.TrainingType).OrderBy(x => x.Name).Take(ExportCap).ToListAsync(ct);
            return rows.Select(r => MapProgram(r, 0)).ToList();
        }

        public async Task<ProgramDto?> GetProgramAsync(ClaimsPrincipal user, string id, CancellationToken ct = default)
        {
            var (tenant, _) = await ScopeAsync(user, ct);
            var p = await _db.TrainingPrograms.AsNoTracking().Include(x => x.TrainingCategory).Include(x => x.TrainingType)
                .Include(x => x.Skills).ThenInclude(s => s.TrainingSkill).FirstOrDefaultAsync(x => x.Id == id && x.TenantId == tenant, ct);
            if (p == null) return null;
            return new ProgramDto
            {
                Id = p.Id, Code = p.Code, Name = p.Name, TrainingCategoryId = p.TrainingCategoryId, TrainingCategoryName = p.TrainingCategory?.Name,
                TrainingTypeId = p.TrainingTypeId, TrainingTypeName = p.TrainingType?.Name, Description = p.Description, Objectives = p.Objectives,
                DurationDays = p.DurationDays, TotalHours = p.TotalHours, PassPercentage = p.PassPercentage, MinAttendancePercentage = p.MinAttendancePercentage, RequirePractical = p.RequirePractical, Status = p.Status,
                SkillIds = p.Skills.Select(s => s.TrainingSkillId).ToList(),
                Skills = p.Skills.Where(s => s.TrainingSkill != null).Select(s => new TrainingLookupItem { Id = s.TrainingSkillId, Code = s.TrainingSkill!.Code, Name = s.TrainingSkill.Name }).ToList(),
                BatchCount = await _db.TrainingBatches.CountAsync(b => b.TenantId == tenant && b.TrainingProgramId == p.Id, ct)
            };
        }

        public async Task<TrainingActionResult> SaveProgramAsync(ClaimsPrincipal user, ProgramDto dto, CancellationToken ct = default)
        {
            var (tenant, _) = await ScopeAsync(user, ct);
            var by = UserId(user);
            var name = Clean(dto.Name, 200) ?? throw Err("Program name is required.");
            if (string.IsNullOrEmpty(dto.TrainingCategoryId)) throw Err("Training category is required.");
            if (dto.DurationDays < 0) throw Err("Duration cannot be negative.");
            if (dto.TotalHours < 0 || dto.TotalHours > 100000) throw Err("Total hours is not valid.");
            if (dto.PassPercentage is < 0 or > 100) throw Err("Pass percentage must be between 0 and 100.");
            if (dto.MinAttendancePercentage is < 0 or > 100) throw Err("Minimum attendance must be between 0 and 100.");
            var status = string.IsNullOrEmpty(dto.Status) ? TrainingProgramStatus.Active : dto.Status!;
            if (!TrainingProgramStatus.All.Contains(status)) throw Err("Invalid program status.");

            if (!await _db.TrainingCategories.AnyAsync(c => c.Id == dto.TrainingCategoryId && c.TenantId == tenant, ct)) throw Err("Selected category was not found.");
            var typeId = NullIfEmpty(dto.TrainingTypeId);
            if (typeId != null && !await _db.TrainingTypes.AnyAsync(c => c.Id == typeId && c.TenantId == tenant, ct)) throw Err("Selected training type was not found.");
            var skillIds = (dto.SkillIds ?? new()).Where(x => !string.IsNullOrEmpty(x)).Distinct().ToList();
            if (skillIds.Count > 0 && await _db.TrainingSkills.CountAsync(s => s.TenantId == tenant && skillIds.Contains(s.Id), ct) != skillIds.Count) throw Err("One or more selected skills were not found.");

            TrainingProgram? e = null; bool isNew = string.IsNullOrEmpty(dto.Id);
            if (!isNew)
            {
                e = await _db.TrainingPrograms.Include(x => x.Skills).FirstOrDefaultAsync(x => x.Id == dto.Id && x.TenantId == tenant, ct) ?? throw Err("Program not found.");
            }
            var id = e?.Id;
            if (await _db.TrainingPrograms.AnyAsync(x => x.TenantId == tenant && x.Id != id && x.Name == name, ct)) throw Err($"Program '{name}' already exists.");
            var code = Clean(dto.Code, 30);
            if (code == null) code = isNew ? NextCode(await _db.TrainingPrograms.Where(x => x.TenantId == tenant).Select(x => x.Code).ToListAsync(ct), "PRG") : e!.Code;
            if (await _db.TrainingPrograms.AnyAsync(x => x.TenantId == tenant && x.Id != id && x.Code == code, ct)) throw Err($"Program code '{code}' already exists.");

            if (isNew)
            {
                e = new TrainingProgram { Id = new TrainingProgram().GetNewId(), TenantId = tenant, CreatedBy = by, CreatedOn = DateTime.UtcNow };
                e.Id = e.GetNewId(); _db.TrainingPrograms.Add(e);
            }
            else { e!.ModifiedBy = by; e.ModifiedOn = DateTime.UtcNow; }
            e.Code = code; e.Name = name; e.TrainingCategoryId = dto.TrainingCategoryId!; e.TrainingTypeId = typeId;
            e.Description = Clean(dto.Description, 1000); e.Objectives = Clean(dto.Objectives, 1000);
            e.DurationDays = dto.DurationDays; e.TotalHours = dto.TotalHours; e.PassPercentage = dto.PassPercentage; e.MinAttendancePercentage = dto.MinAttendancePercentage; e.RequirePractical = dto.RequirePractical; e.Status = status;
            e.IsActive = status != TrainingProgramStatus.Retired;

            // skills: add missing, soft-delete removed
            foreach (var s in e.Skills.Where(s => !s.IsDeleted && !skillIds.Contains(s.TrainingSkillId)).ToList()) { s.IsDeleted = true; s.DeletedOn = DateTime.UtcNow; s.DeletedBy = by; }
            foreach (var sid in skillIds.Where(sid => !e.Skills.Any(s => !s.IsDeleted && s.TrainingSkillId == sid)))
            {
                var ps = new TrainingProgramSkill { Id = new TrainingProgramSkill().GetNewId(), TenantId = tenant, TrainingProgramId = e.Id, TrainingSkillId = sid, CreatedBy = by, CreatedOn = DateTime.UtcNow };
                ps.Id = ps.GetNewId(); _db.TrainingProgramSkills.Add(ps);
            }
            Audit(tenant, by, "Program", e.Id, isNew ? "Created" : "Updated", $"Program {e.Code} - {e.Name} ({e.Status})");
            await _db.SaveChangesAsync(ct);
            return new TrainingActionResult { Id = e.Id, Message = isNew ? $"Program {e.Code} created." : "Program updated." };
        }

        public async Task DeleteProgramAsync(ClaimsPrincipal user, string id, CancellationToken ct = default)
        {
            var (tenant, _) = await ScopeAsync(user, ct); var by = UserId(user);
            var e = await _db.TrainingPrograms.FirstOrDefaultAsync(x => x.Id == id && x.TenantId == tenant, ct) ?? throw Err("Program not found.");
            int n = await _db.TrainingBatches.CountAsync(b => b.TenantId == tenant && b.TrainingProgramId == id, ct);
            if (n > 0) throw Err($"This program has {n} batch(es) and cannot be deleted. Retire it instead.");
            e.IsDeleted = true;
            Audit(tenant, by, "Program", id, "Deleted", $"Program {e.Code} - {e.Name} deleted");
            await _db.SaveChangesAsync(ct);
        }

        // ================================================================== batches

        private static IQueryable<TrainingBatch> FilterBatches(IQueryable<TrainingBatch> q, BatchQuery f, bool withStatus)
        {
            var s = f.Search?.Trim();
            if (!string.IsNullOrEmpty(s)) q = q.Where(x => x.Name.Contains(s) || x.Code.Contains(s));
            if (!string.IsNullOrEmpty(f.ProgramId)) q = q.Where(x => x.TrainingProgramId == f.ProgramId);
            if (!string.IsNullOrEmpty(f.BranchId)) q = q.Where(x => x.BranchId == f.BranchId);
            if (!string.IsNullOrEmpty(f.TrainerId)) q = q.Where(x => x.TrainerId == f.TrainerId);
            if (f.From.HasValue) { var d = f.From.Value.Date; q = q.Where(x => x.EndDate >= d); }
            if (f.To.HasValue) { var d = f.To.Value.Date; q = q.Where(x => x.StartDate <= d); }
            if (withStatus && !string.IsNullOrEmpty(f.Status)) q = q.Where(x => x.Status == f.Status);
            return q;
        }

        private async Task<Dictionary<string, int>> EnrolledCounts(string tenant, List<string> batchIds, CancellationToken ct) =>
            await _db.TrainingBatchTrainees.Where(x => x.TenantId == tenant && batchIds.Contains(x.TrainingBatchId) && x.Status == "Enrolled")
                .GroupBy(x => x.TrainingBatchId).Select(g => new { g.Key, C = g.Count() }).ToDictionaryAsync(x => x.Key, x => x.C, ct);

        private static BatchListItem MapBatch(TrainingBatch x, int enrolled) => new()
        {
            Id = x.Id, Code = x.Code, Name = x.Name, ProgramName = x.TrainingProgram?.Name, BranchName = x.Branch?.Name, TrainerName = x.Trainer?.Name,
            LocationName = x.TrainingLocation?.Name, StartDate = x.StartDate, EndDate = x.EndDate, Capacity = x.Capacity, EnrolledCount = enrolled, Status = x.Status
        };

        public async Task<BatchListResult> BatchesAsync(ClaimsPrincipal user, BatchQuery q, CancellationToken ct = default)
        {
            q ??= new BatchQuery();
            var (tenant, scope) = await ScopeAsync(user, ct);
            int page = Math.Max(1, q.Page), size = Math.Clamp(q.PageSize, 1, 200);
            var baseQ = ScopedBatches(tenant, scope).AsNoTracking();
            var counts = await FilterBatches(baseQ, q, false).GroupBy(x => x.Status).Select(g => new { g.Key, C = g.Count() }).ToListAsync(ct);
            int Cnt(string s) => counts.Where(c => c.Key == s).Sum(c => c.C);
            var res = new BatchListResult
            {
                Page = page, PageSize = size,
                Summary = new BatchSummary { Total = counts.Sum(c => c.C), Planned = Cnt(TrainingBatchStatus.Planned), Ongoing = Cnt(TrainingBatchStatus.Ongoing), Completed = Cnt(TrainingBatchStatus.Completed), Cancelled = Cnt(TrainingBatchStatus.Cancelled) }
            };
            var f = FilterBatches(baseQ, q, true);
            res.TotalCount = await f.CountAsync(ct);
            var rows = await f.Include(x => x.TrainingProgram).Include(x => x.Branch).Include(x => x.Trainer).Include(x => x.TrainingLocation)
                .OrderByDescending(x => x.StartDate).ThenBy(x => x.Code).Skip((page - 1) * size).Take(size).ToListAsync(ct);
            var cnt = await EnrolledCounts(tenant, rows.Select(r => r.Id).ToList(), ct);
            res.Items = rows.Select(r => MapBatch(r, cnt.TryGetValue(r.Id, out var n) ? n : 0)).ToList();
            return res;
        }

        public async Task<List<BatchListItem>> BatchesExportAsync(ClaimsPrincipal user, BatchQuery q, CancellationToken ct = default)
        {
            q ??= new BatchQuery();
            var (tenant, scope) = await ScopeAsync(user, ct);
            var rows = await FilterBatches(ScopedBatches(tenant, scope).AsNoTracking(), q, true).Include(x => x.TrainingProgram).Include(x => x.Branch)
                .Include(x => x.Trainer).Include(x => x.TrainingLocation).OrderByDescending(x => x.StartDate).Take(ExportCap).ToListAsync(ct);
            var cnt = await EnrolledCounts(tenant, rows.Select(r => r.Id).ToList(), ct);
            return rows.Select(r => MapBatch(r, cnt.TryGetValue(r.Id, out var n) ? n : 0)).ToList();
        }

        public async Task<BatchDto?> GetBatchAsync(ClaimsPrincipal user, string id, CancellationToken ct = default)
        {
            var (tenant, scope) = await ScopeAsync(user, ct);
            var b = await ScopedBatches(tenant, scope).AsNoTracking().Include(x => x.TrainingProgram).Include(x => x.Branch).Include(x => x.Trainer)
                .Include(x => x.TrainingLocation).FirstOrDefaultAsync(x => x.Id == id, ct);
            if (b == null) return null;
            var trainees = await _db.TrainingBatchTrainees.AsNoTracking().Where(x => x.TenantId == tenant && x.TrainingBatchId == id).Include(x => x.Trainee)
                .OrderBy(x => x.Status).ThenBy(x => x.Trainee!.FullName).ToListAsync(ct);
            var sessions = await _db.TrainingSessions.AsNoTracking().Where(x => x.TenantId == tenant && x.TrainingBatchId == id)
                .Include(x => x.Trainer).Include(x => x.TrainingLocation).OrderBy(x => x.SessionDate).ThenBy(x => x.StartTime).ToListAsync(ct);
            return new BatchDto
            {
                Id = b.Id, Code = b.Code, Name = b.Name, TrainingProgramId = b.TrainingProgramId, ProgramName = b.TrainingProgram?.Name,
                BranchId = b.BranchId, BranchName = b.Branch?.Name, TrainingLocationId = b.TrainingLocationId, LocationName = b.TrainingLocation?.Name,
                TrainerId = b.TrainerId, TrainerName = b.Trainer?.Name, StartDate = b.StartDate, EndDate = b.EndDate, Capacity = b.Capacity,
                EnrolledCount = trainees.Count(t => t.Status == "Enrolled"), Status = b.Status, Remarks = b.Remarks,
                Trainees = trainees.Select(t => new BatchTraineeDto
                {
                    TraineeId = t.TraineeId, TraineeCode = t.Trainee?.TraineeCode ?? "", FullName = t.Trainee?.FullName ?? "", Mobile = t.Trainee?.Mobile,
                    TraineeStatus = t.Trainee?.Status, EnrolledOn = t.EnrolledOn, Status = t.Status, RemovedOn = t.RemovedOn, Remarks = t.Remarks
                }).ToList(),
                Sessions = sessions.Select(s => MapSession(s, b.Code, b.Name)).ToList()
            };
        }

        public async Task<TrainingActionResult> SaveBatchAsync(ClaimsPrincipal user, BatchDto dto, CancellationToken ct = default)
        {
            var (tenant, scope) = await ScopeAsync(user, ct); var by = UserId(user);
            var name = Clean(dto.Name, 200) ?? throw Err("Batch name is required.");
            if (string.IsNullOrEmpty(dto.TrainingProgramId)) throw Err("Training program is required.");
            if (string.IsNullOrEmpty(dto.BranchId)) throw Err("Branch is required.");
            if (!dto.StartDate.HasValue || !dto.EndDate.HasValue) throw Err("Start date and end date are required.");
            var start = dto.StartDate.Value.Date; var end = dto.EndDate.Value.Date;
            if (end < start) throw Err("End date cannot be before the start date.");
            if (dto.Capacity <= 0 || dto.Capacity > 10000) throw Err("Capacity must be between 1 and 10000.");
            if (!scope.AllBranches && !scope.CanSeeBranch(dto.BranchId!)) throw Err("You do not have access to the selected branch.");

            var program = await _db.TrainingPrograms.FirstOrDefaultAsync(p => p.Id == dto.TrainingProgramId && p.TenantId == tenant, ct) ?? throw Err("Selected program was not found.");
            if (!await _db.Branches.AnyAsync(b => b.Id == dto.BranchId && b.TenantId == tenant, ct)) throw Err("Selected branch was not found.");
            var locId = NullIfEmpty(dto.TrainingLocationId); var trId = NullIfEmpty(dto.TrainerId);
            if (locId != null && !await _db.TrainingLocations.AnyAsync(x => x.Id == locId && x.TenantId == tenant && x.IsActive, ct)) throw Err("Selected location was not found or is inactive.");
            if (trId != null && !await _db.TrainingTrainers.AnyAsync(x => x.Id == trId && x.TenantId == tenant && x.IsActive, ct)) throw Err("Selected trainer was not found or is inactive.");

            TrainingBatch? e = null; bool isNew = string.IsNullOrEmpty(dto.Id);
            if (isNew)
            {
                if (program.Status != TrainingProgramStatus.Active) throw Err("Batches can only be created for an Active program.");
            }
            else
            {
                e = await ScopedBatches(tenant, scope).FirstOrDefaultAsync(x => x.Id == dto.Id, ct) ?? throw Err("Batch not found.");
                if (e.Status is TrainingBatchStatus.Completed or TrainingBatchStatus.Cancelled) throw Err($"A {e.Status} batch cannot be edited.");
                int enrolled = await _db.TrainingBatchTrainees.CountAsync(x => x.TenantId == tenant && x.TrainingBatchId == e.Id && x.Status == "Enrolled", ct);
                if (dto.Capacity < enrolled) throw Err($"Capacity cannot be below the {enrolled} trainee(s) already enrolled.");
                if (e.TrainingProgramId != dto.TrainingProgramId && (enrolled > 0 || await _db.TrainingSessions.AnyAsync(s => s.TrainingBatchId == e.Id, ct)))
                    throw Err("The program cannot be changed once trainees are enrolled or sessions exist.");
                // sessions must stay inside the batch dates
                if (await _db.TrainingSessions.AnyAsync(s => s.TenantId == tenant && s.TrainingBatchId == e.Id && s.Status != TrainingSessionStatus.Cancelled && (s.SessionDate < start || s.SessionDate > end), ct))
                    throw Err("Some scheduled sessions fall outside the new batch dates. Reschedule them first.");
            }
            var id = e?.Id;
            if (await _db.TrainingBatches.AnyAsync(x => x.TenantId == tenant && x.Id != id && x.Name == name, ct)) throw Err($"Batch '{name}' already exists.");
            var code = Clean(dto.Code, 30);
            if (code == null) code = isNew ? NextCode(await _db.TrainingBatches.Where(x => x.TenantId == tenant).Select(x => x.Code).ToListAsync(ct), "BAT") : e!.Code;
            if (await _db.TrainingBatches.AnyAsync(x => x.TenantId == tenant && x.Id != id && x.Code == code, ct)) throw Err($"Batch code '{code}' already exists.");

            if (isNew)
            {
                e = new TrainingBatch { Id = new TrainingBatch().GetNewId(), TenantId = tenant, CreatedBy = by, CreatedOn = DateTime.UtcNow, Status = TrainingBatchStatus.Planned };
                e.Id = e.GetNewId(); _db.TrainingBatches.Add(e);
            }
            else { e!.ModifiedBy = by; e.ModifiedOn = DateTime.UtcNow; }
            e.Code = code; e.Name = name; e.TrainingProgramId = dto.TrainingProgramId!; e.BranchId = dto.BranchId!;
            e.TrainingLocationId = locId; e.TrainerId = trId; e.StartDate = start; e.EndDate = end; e.Capacity = dto.Capacity; e.Remarks = Clean(dto.Remarks, 500);
            Audit(tenant, by, "Batch", e.Id, isNew ? "Created" : "Updated", $"Batch {e.Code} - {e.Name} ({start:dd-MMM-yyyy} to {end:dd-MMM-yyyy}, capacity {e.Capacity})");
            await _db.SaveChangesAsync(ct);
            return new TrainingActionResult { Id = e.Id, Message = isNew ? $"Batch {e.Code} created." : "Batch updated." };
        }

        public async Task DeleteBatchAsync(ClaimsPrincipal user, string id, CancellationToken ct = default)
        {
            var (tenant, scope) = await ScopeAsync(user, ct); var by = UserId(user);
            var e = await ScopedBatches(tenant, scope).FirstOrDefaultAsync(x => x.Id == id, ct) ?? throw Err("Batch not found.");
            if (e.Status != TrainingBatchStatus.Planned) throw Err("Only a Planned batch can be deleted. Cancel it instead.");
            if (await _db.TrainingBatchTrainees.AnyAsync(x => x.TenantId == tenant && x.TrainingBatchId == id && x.Status == "Enrolled", ct)) throw Err("Remove the enrolled trainees before deleting the batch.");
            if (await _db.TrainingSessions.AnyAsync(x => x.TenantId == tenant && x.TrainingBatchId == id, ct)) throw Err("Delete the batch's sessions first.");
            e.IsDeleted = true;
            Audit(tenant, by, "Batch", id, "Deleted", $"Batch {e.Code} - {e.Name} deleted");
            await _db.SaveChangesAsync(ct);
        }

        public async Task ChangeBatchStatusAsync(ClaimsPrincipal user, string id, BatchStatusRequest req, CancellationToken ct = default)
        {
            var (tenant, scope) = await ScopeAsync(user, ct); var by = UserId(user);
            var e = await ScopedBatches(tenant, scope).FirstOrDefaultAsync(x => x.Id == id, ct) ?? throw Err("Batch not found.");
            var to = req.Status ?? "";
            if (!BatchTransitions.TryGetValue(e.Status, out var allowed) || !allowed.Contains(to)) throw Err($"A {e.Status} batch cannot be moved to '{to}'.");
            var remarks = Clean(req.Remarks, 500);
            if (to == TrainingBatchStatus.Cancelled && remarks == null) throw Err("A reason is required to cancel a batch.");
            if (to == TrainingBatchStatus.Ongoing && await _db.TrainingBatchTrainees.CountAsync(x => x.TenantId == tenant && x.TrainingBatchId == id && x.Status == "Enrolled", ct) == 0)
                throw Err("Enrol at least one trainee before starting the batch.");

            var from = e.Status; e.Status = to; e.ModifiedBy = by; e.ModifiedOn = DateTime.UtcNow;
            if (to == TrainingBatchStatus.Cancelled)
                foreach (var s in await _db.TrainingSessions.Where(s => s.TenantId == tenant && s.TrainingBatchId == id && s.Status == TrainingSessionStatus.Scheduled).ToListAsync(ct))
                { s.Status = TrainingSessionStatus.Cancelled; s.Remarks = "Batch cancelled"; s.ModifiedBy = by; s.ModifiedOn = DateTime.UtcNow; }
            Audit(tenant, by, "Batch", id, "Status", $"{from} -> {to}" + (remarks == null ? "" : " - " + remarks));
            await _db.SaveChangesAsync(ct);
        }

        public async Task<TrainingActionResult> EnrollAsync(ClaimsPrincipal user, string batchId, BatchEnrollRequest req, CancellationToken ct = default)
        {
            var (tenant, scope) = await ScopeAsync(user, ct); var by = UserId(user);
            var b = await ScopedBatches(tenant, scope).FirstOrDefaultAsync(x => x.Id == batchId, ct) ?? throw Err("Batch not found.");
            if (b.Status is not (TrainingBatchStatus.Planned or TrainingBatchStatus.Ongoing)) throw Err($"Trainees cannot be enrolled into a {b.Status} batch.");
            var ids = (req.TraineeIds ?? new()).Where(x => !string.IsNullOrEmpty(x)).Distinct().ToList();
            if (ids.Count == 0) throw Err("Select at least one trainee.");

            int enrolled = await _db.TrainingBatchTrainees.CountAsync(x => x.TenantId == tenant && x.TrainingBatchId == batchId && x.Status == "Enrolled", ct);
            if (enrolled + ids.Count > b.Capacity) throw Err($"Capacity exceeded: {b.Capacity - enrolled} seat(s) left, {ids.Count} selected.");

            // trainee must be visible to the caller (tenant + branch scope)
            var tq = _db.Trainees.Where(t => t.TenantId == tenant && ids.Contains(t.Id));
            if (!scope.AllBranches) { var bids = scope.BranchIds.ToList(); tq = tq.Where(t => bids.Contains(t.BranchId)); }
            var trainees = await tq.ToListAsync(ct);
            if (trainees.Count != ids.Count) throw Err("One or more selected trainees were not found or are outside your branch access.");

            var existingRows = await _db.TrainingBatchTrainees.Where(x => x.TenantId == tenant && x.TrainingBatchId == batchId && ids.Contains(x.TraineeId)).ToListAsync(ct);
            // clash with other active batches (date overlap)
            var clashes = await _db.TrainingBatchTrainees.Where(x => x.TenantId == tenant && ids.Contains(x.TraineeId) && x.Status == "Enrolled" && x.TrainingBatchId != batchId
                    && (x.TrainingBatch!.Status == TrainingBatchStatus.Planned || x.TrainingBatch.Status == TrainingBatchStatus.Ongoing)
                    && x.TrainingBatch.StartDate <= b.EndDate && x.TrainingBatch.EndDate >= b.StartDate)
                .Select(x => new { x.TraineeId, Batch = x.TrainingBatch!.Code }).ToListAsync(ct);

            foreach (var t in trainees)
            {
                if (!EnrollableTraineeStatuses.Contains(t.Status)) throw Err($"{t.FullName} is '{t.Status}' and cannot be enrolled.");
                var cl = clashes.FirstOrDefault(c => c.TraineeId == t.Id);
                if (cl != null) throw Err($"{t.FullName} is already enrolled in batch {cl.Batch} during these dates.");
                var row = existingRows.FirstOrDefault(r => r.TraineeId == t.Id);
                if (row != null && row.Status == "Enrolled") throw Err($"{t.FullName} is already enrolled in this batch.");
                if (row != null) { row.Status = "Enrolled"; row.EnrolledOn = DateTime.UtcNow; row.RemovedOn = null; row.Remarks = null; row.ModifiedBy = by; row.ModifiedOn = DateTime.UtcNow; }
                else
                {
                    var n = new TrainingBatchTrainee { Id = new TrainingBatchTrainee().GetNewId(), TenantId = tenant, TrainingBatchId = batchId, TraineeId = t.Id, EnrolledOn = DateTime.UtcNow, Status = "Enrolled", CreatedBy = by, CreatedOn = DateTime.UtcNow };
                    n.Id = n.GetNewId(); _db.TrainingBatchTrainees.Add(n);
                }
            }
            Audit(tenant, by, "Batch", batchId, "Enrolled", $"{trainees.Count} trainee(s) enrolled: " + string.Join(", ", trainees.Select(t => t.TraineeCode)));
            await _db.SaveChangesAsync(ct);
            return new TrainingActionResult { Id = batchId, Message = $"{trainees.Count} trainee(s) enrolled." };
        }

        public async Task RemoveTraineeAsync(ClaimsPrincipal user, string batchId, string traineeId, BatchRemoveTraineeRequest req, CancellationToken ct = default)
        {
            var (tenant, scope) = await ScopeAsync(user, ct); var by = UserId(user);
            var b = await ScopedBatches(tenant, scope).FirstOrDefaultAsync(x => x.Id == batchId, ct) ?? throw Err("Batch not found.");
            if (b.Status is TrainingBatchStatus.Completed or TrainingBatchStatus.Cancelled) throw Err($"Trainees cannot be removed from a {b.Status} batch.");
            var row = await _db.TrainingBatchTrainees.Include(x => x.Trainee).FirstOrDefaultAsync(x => x.TenantId == tenant && x.TrainingBatchId == batchId && x.TraineeId == traineeId && x.Status == "Enrolled", ct)
                      ?? throw Err("The trainee is not enrolled in this batch.");
            var remarks = Clean(req?.Remarks, 500);
            if (b.Status == TrainingBatchStatus.Ongoing && remarks == null) throw Err("A reason is required to remove a trainee from an ongoing batch.");
            row.Status = "Removed"; row.RemovedOn = DateTime.UtcNow; row.Remarks = remarks; row.ModifiedBy = by; row.ModifiedOn = DateTime.UtcNow;
            Audit(tenant, by, "Batch", batchId, "Trainee removed", $"{row.Trainee?.TraineeCode} - {row.Trainee?.FullName}" + (remarks == null ? "" : " - " + remarks));
            await _db.SaveChangesAsync(ct);
        }

        public async Task<List<EligibleTraineeItem>> EligibleTraineesAsync(ClaimsPrincipal user, string batchId, string? search, int page, CancellationToken ct = default)
        {
            var (tenant, scope) = await ScopeAsync(user, ct);
            var b = await ScopedBatches(tenant, scope).AsNoTracking().FirstOrDefaultAsync(x => x.Id == batchId, ct) ?? throw Err("Batch not found.");
            var q = _db.Trainees.AsNoTracking().Where(t => t.TenantId == tenant && EnrollableTraineeStatuses.Contains(t.Status));
            if (!scope.AllBranches) { var bids = scope.BranchIds.ToList(); q = q.Where(t => bids.Contains(t.BranchId)); }
            // same branch as the batch by default; not already enrolled here; not in an overlapping active batch
            q = q.Where(t => t.BranchId == b.BranchId);
            q = q.Where(t => !_db.TrainingBatchTrainees.Any(x => x.TenantId == tenant && x.TraineeId == t.Id && x.Status == "Enrolled"
                && (x.TrainingBatchId == batchId || ((x.TrainingBatch!.Status == TrainingBatchStatus.Planned || x.TrainingBatch.Status == TrainingBatchStatus.Ongoing)
                    && x.TrainingBatch.StartDate <= b.EndDate && x.TrainingBatch.EndDate >= b.StartDate))));
            var s = search?.Trim();
            if (!string.IsNullOrEmpty(s)) q = q.Where(t => t.FullName.Contains(s) || t.TraineeCode.Contains(s) || (t.Mobile != null && t.Mobile.Contains(s)));
            return await q.OrderBy(t => t.FullName).Skip((Math.Max(1, page) - 1) * 30).Take(30)
                .Select(t => new EligibleTraineeItem { Id = t.Id, TraineeCode = t.TraineeCode, FullName = t.FullName, Mobile = t.Mobile, CategoryName = t.TrainingCategory!.Name, Status = t.Status }).ToListAsync(ct);
        }

        // ================================================================== sessions

        private IQueryable<TrainingSession> ScopedSessions(string tenant, BranchAccessScope scope)
        {
            var q = _db.TrainingSessions.Where(x => x.TenantId == tenant);
            if (!scope.AllBranches) { var ids = scope.BranchIds.ToList(); q = q.Where(x => ids.Contains(x.TrainingBatch!.BranchId)); }
            return q;
        }

        private static IQueryable<TrainingSession> FilterSessions(IQueryable<TrainingSession> q, SessionQuery f, bool withStatus)
        {
            var s = f.Search?.Trim();
            if (!string.IsNullOrEmpty(s)) q = q.Where(x => x.Title.Contains(s) || x.Code.Contains(s) || (x.Topic != null && x.Topic.Contains(s)) || x.TrainingBatch!.Name.Contains(s));
            if (!string.IsNullOrEmpty(f.BatchId)) q = q.Where(x => x.TrainingBatchId == f.BatchId);
            if (!string.IsNullOrEmpty(f.TrainerId)) q = q.Where(x => x.TrainerId == f.TrainerId);
            if (!string.IsNullOrEmpty(f.LocationId)) q = q.Where(x => x.TrainingLocationId == f.LocationId);
            if (!string.IsNullOrEmpty(f.BranchId)) q = q.Where(x => x.TrainingBatch!.BranchId == f.BranchId);
            if (f.From.HasValue) { var d = f.From.Value.Date; q = q.Where(x => x.SessionDate >= d); }
            if (f.To.HasValue) { var d = f.To.Value.Date; q = q.Where(x => x.SessionDate <= d); }
            if (withStatus && !string.IsNullOrEmpty(f.Status)) q = q.Where(x => x.Status == f.Status);
            return q;
        }

        private static SessionListItem MapSession(TrainingSession x, string? batchCode, string? batchName) => new()
        {
            Id = x.Id, Code = x.Code, BatchId = x.TrainingBatchId, BatchCode = batchCode, BatchName = batchName, Title = x.Title, SessionDate = x.SessionDate,
            StartTime = Hm(x.StartTime), EndTime = Hm(x.EndTime), TrainerName = x.Trainer?.Name, LocationName = x.TrainingLocation?.Name, Status = x.Status
        };

        public async Task<SessionListResult> SessionsAsync(ClaimsPrincipal user, SessionQuery q, CancellationToken ct = default)
        {
            q ??= new SessionQuery();
            var (tenant, scope) = await ScopeAsync(user, ct);
            int page = Math.Max(1, q.Page), size = Math.Clamp(q.PageSize, 1, 200);
            var baseQ = ScopedSessions(tenant, scope).AsNoTracking();
            var counts = await FilterSessions(baseQ, q, false).GroupBy(x => x.Status).Select(g => new { g.Key, C = g.Count() }).ToListAsync(ct);
            int Cnt(string s) => counts.Where(c => c.Key == s).Sum(c => c.C);
            var today = DateTime.Today;
            var res = new SessionListResult
            {
                Page = page, PageSize = size,
                Summary = new SessionSummary { Total = counts.Sum(c => c.C), Scheduled = Cnt(TrainingSessionStatus.Scheduled), Completed = Cnt(TrainingSessionStatus.Completed), Cancelled = Cnt(TrainingSessionStatus.Cancelled),
                    Today = await FilterSessions(baseQ, q, false).CountAsync(x => x.SessionDate == today && x.Status != TrainingSessionStatus.Cancelled, ct) }
            };
            var f = FilterSessions(baseQ, q, true);
            res.TotalCount = await f.CountAsync(ct);
            var rows = await f.Include(x => x.TrainingBatch).Include(x => x.Trainer).Include(x => x.TrainingLocation)
                .OrderByDescending(x => x.SessionDate).ThenBy(x => x.StartTime).Skip((page - 1) * size).Take(size).ToListAsync(ct);
            res.Items = rows.Select(r => MapSession(r, r.TrainingBatch?.Code, r.TrainingBatch?.Name)).ToList();
            return res;
        }

        public async Task<List<SessionListItem>> SessionsExportAsync(ClaimsPrincipal user, SessionQuery q, CancellationToken ct = default)
        {
            q ??= new SessionQuery();
            var (tenant, scope) = await ScopeAsync(user, ct);
            var rows = await FilterSessions(ScopedSessions(tenant, scope).AsNoTracking(), q, true).Include(x => x.TrainingBatch).Include(x => x.Trainer).Include(x => x.TrainingLocation)
                .OrderByDescending(x => x.SessionDate).ThenBy(x => x.StartTime).Take(ExportCap).ToListAsync(ct);
            return rows.Select(r => MapSession(r, r.TrainingBatch?.Code, r.TrainingBatch?.Name)).ToList();
        }

        public async Task<SessionDto?> GetSessionAsync(ClaimsPrincipal user, string id, CancellationToken ct = default)
        {
            var (tenant, scope) = await ScopeAsync(user, ct);
            var s = await ScopedSessions(tenant, scope).AsNoTracking().Include(x => x.TrainingBatch).Include(x => x.Trainer).Include(x => x.TrainingLocation).FirstOrDefaultAsync(x => x.Id == id, ct);
            if (s == null) return null;
            return new SessionDto
            {
                Id = s.Id, Code = s.Code, TrainingBatchId = s.TrainingBatchId, BatchCode = s.TrainingBatch?.Code, BatchName = s.TrainingBatch?.Name, Title = s.Title, Topic = s.Topic,
                SessionDate = s.SessionDate, StartTime = Hm(s.StartTime), EndTime = Hm(s.EndTime), TrainerId = s.TrainerId, TrainerName = s.Trainer?.Name,
                TrainingLocationId = s.TrainingLocationId, LocationName = s.TrainingLocation?.Name, Status = s.Status, Remarks = s.Remarks,
                EnrolledCount = await _db.TrainingBatchTrainees.CountAsync(x => x.TenantId == tenant && x.TrainingBatchId == s.TrainingBatchId && x.Status == "Enrolled", ct)
            };
        }

        public async Task<TrainingActionResult> SaveSessionAsync(ClaimsPrincipal user, SessionDto dto, CancellationToken ct = default)
        {
            var (tenant, scope) = await ScopeAsync(user, ct); var by = UserId(user);
            if (string.IsNullOrEmpty(dto.TrainingBatchId)) throw Err("Batch is required.");
            var title = Clean(dto.Title, 200) ?? throw Err("Session title is required.");
            if (!dto.SessionDate.HasValue) throw Err("Session date is required.");
            var date = dto.SessionDate.Value.Date;
            var start = ParseTime(dto.StartTime, "Start time"); var end = ParseTime(dto.EndTime, "End time");
            if (end <= start) throw Err("End time must be after the start time.");

            var batch = await ScopedBatches(tenant, scope).FirstOrDefaultAsync(b => b.Id == dto.TrainingBatchId, ct) ?? throw Err("Selected batch was not found.");
            if (batch.Status is TrainingBatchStatus.Completed or TrainingBatchStatus.Cancelled) throw Err($"Sessions cannot be scheduled for a {batch.Status} batch.");
            if (date < batch.StartDate || date > batch.EndDate) throw Err($"Session date must be within the batch dates ({batch.StartDate:dd-MMM-yyyy} to {batch.EndDate:dd-MMM-yyyy}).");

            var trainerId = NullIfEmpty(dto.TrainerId) ?? batch.TrainerId; var locId = NullIfEmpty(dto.TrainingLocationId) ?? batch.TrainingLocationId;
            if (trainerId != null && !await _db.TrainingTrainers.AnyAsync(x => x.Id == trainerId && x.TenantId == tenant && x.IsActive, ct)) throw Err("Selected trainer was not found or is inactive.");
            if (locId != null && !await _db.TrainingLocations.AnyAsync(x => x.Id == locId && x.TenantId == tenant && x.IsActive, ct)) throw Err("Selected location was not found or is inactive.");

            TrainingSession? e = null; bool isNew = string.IsNullOrEmpty(dto.Id);
            if (!isNew)
            {
                e = await ScopedSessions(tenant, scope).FirstOrDefaultAsync(x => x.Id == dto.Id, ct) ?? throw Err("Session not found.");
                if (e.Status != TrainingSessionStatus.Scheduled) throw Err($"A {e.Status} session cannot be edited.");
                if (e.TrainingBatchId != dto.TrainingBatchId) throw Err("A session cannot be moved to another batch.");
            }
            var id = e?.Id;

            // double booking: same trainer or same location on an overlapping slot (cancelled sessions do not block)
            var clash = await _db.TrainingSessions.Where(x => x.TenantId == tenant && x.Id != id && x.SessionDate == date && x.Status != TrainingSessionStatus.Cancelled
                    && x.StartTime < end && x.EndTime > start && ((trainerId != null && x.TrainerId == trainerId) || (locId != null && x.TrainingLocationId == locId)))
                .Select(x => new { x.Code, x.TrainerId, x.TrainingLocationId, x.StartTime, x.EndTime }).FirstOrDefaultAsync(ct);
            if (clash != null)
                throw Err((trainerId != null && clash.TrainerId == trainerId ? "The trainer" : "The location") + $" is already booked in session {clash.Code} ({Hm(clash.StartTime)}-{Hm(clash.EndTime)}) on {date:dd-MMM-yyyy}.");

            if (isNew)
            {
                var code = NextCode(await _db.TrainingSessions.Where(x => x.TenantId == tenant).Select(x => x.Code).ToListAsync(ct), "SES");
                e = new TrainingSession { Id = new TrainingSession().GetNewId(), TenantId = tenant, CreatedBy = by, CreatedOn = DateTime.UtcNow, Code = code, Status = TrainingSessionStatus.Scheduled };
                e.Id = e.GetNewId(); _db.TrainingSessions.Add(e);
            }
            else { e!.ModifiedBy = by; e.ModifiedOn = DateTime.UtcNow; }
            e.TrainingBatchId = batch.Id; e.Title = title; e.Topic = Clean(dto.Topic, 500); e.SessionDate = date; e.StartTime = start; e.EndTime = end;
            e.TrainerId = trainerId; e.TrainingLocationId = locId; e.Remarks = Clean(dto.Remarks, 500);
            Audit(tenant, by, "Session", e.Id, isNew ? "Created" : "Updated", $"Session {e.Code} '{e.Title}' {date:dd-MMM-yyyy} {Hm(start)}-{Hm(end)} (batch {batch.Code})");
            await _db.SaveChangesAsync(ct);
            return new TrainingActionResult { Id = e.Id, Message = isNew ? $"Session {e.Code} scheduled." : "Session updated." };
        }

        public async Task DeleteSessionAsync(ClaimsPrincipal user, string id, CancellationToken ct = default)
        {
            var (tenant, scope) = await ScopeAsync(user, ct); var by = UserId(user);
            var e = await ScopedSessions(tenant, scope).FirstOrDefaultAsync(x => x.Id == id, ct) ?? throw Err("Session not found.");
            if (e.Status != TrainingSessionStatus.Scheduled) throw Err($"A {e.Status} session cannot be deleted.");
            if (await _db.TrainingAttendances.AnyAsync(x => x.TrainingSessionId == id, ct)) throw Err("Attendance is already marked for this session, so it cannot be deleted.");
            e.IsDeleted = true;
            Audit(tenant, by, "Session", id, "Deleted", $"Session {e.Code} '{e.Title}' deleted");
            await _db.SaveChangesAsync(ct);
        }

        public async Task ChangeSessionStatusAsync(ClaimsPrincipal user, string id, SessionStatusRequest req, CancellationToken ct = default)
        {
            var (tenant, scope) = await ScopeAsync(user, ct); var by = UserId(user);
            var e = await ScopedSessions(tenant, scope).FirstOrDefaultAsync(x => x.Id == id, ct) ?? throw Err("Session not found.");
            var to = req.Status ?? "";
            if (e.Status != TrainingSessionStatus.Scheduled || (to != TrainingSessionStatus.Completed && to != TrainingSessionStatus.Cancelled))
                throw Err($"A {e.Status} session cannot be moved to '{to}'.");
            var remarks = Clean(req.Remarks, 500);
            if (to == TrainingSessionStatus.Cancelled && remarks == null) throw Err("A reason is required to cancel a session.");
            if (to == TrainingSessionStatus.Completed && e.SessionDate.Date > DateTime.Today) throw Err("A future session cannot be marked completed.");
            e.Status = to; if (remarks != null) e.Remarks = remarks; e.ModifiedBy = by; e.ModifiedOn = DateTime.UtcNow;
            Audit(tenant, by, "Session", id, "Status", $"Scheduled -> {to}" + (remarks == null ? "" : " - " + remarks));
            await _db.SaveChangesAsync(ct);
        }

        // ================================================================== history

        public async Task<List<TraineeHistoryItem>> HistoryAsync(ClaimsPrincipal user, string entityType, string entityId, CancellationToken ct = default)
        {
            var (tenant, scope) = await ScopeAsync(user, ct);
            var allowed = entityType switch
            {
                "Program" => await _db.TrainingPrograms.AnyAsync(x => x.Id == entityId && x.TenantId == tenant, ct),
                "Batch" => await ScopedBatches(tenant, scope).AnyAsync(x => x.Id == entityId, ct),
                "Session" => await ScopedSessions(tenant, scope).AnyAsync(x => x.Id == entityId, ct),
                _ => false
            };
            if (!allowed) throw Err("Record not found.");
            var audit = await _db.TrainingAuditLogs.AsNoTracking().Where(a => a.TenantId == tenant && a.EntityType == entityType && a.EntityId == entityId).OrderByDescending(a => a.ActionOn).Take(300).ToListAsync(ct);
            var uids = audit.Select(a => a.ActionBy).Where(x => x != null).Distinct().ToList();
            var users = await _db.Users.AsNoTracking().Where(u => uids.Contains(u.Id)).ToDictionaryAsync(u => u.Id, u => u.Username, ct);
            return audit.Select(a => new TraineeHistoryItem
            {
                Kind = a.Action == "Status" ? "Status" : "Profile", Title = a.Action, Detail = a.Summary,
                By = a.ActionBy != null && users.TryGetValue(a.ActionBy, out var n) ? n : a.ActionBy, On = a.ActionOn
            }).ToList();
        }
    }
}
