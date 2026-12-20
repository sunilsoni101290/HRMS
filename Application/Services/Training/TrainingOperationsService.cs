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
    /// Phase 3 - attendance, learning materials, assessments with results, and trainee feedback.
    /// Tenant scoped everywhere; anything attached to a batch is also limited to the caller's branch scope.
    /// Rule violations are InvalidOperationException (shown to the user); nothing is hard-coded.
    /// </summary>
    public class TrainingOperationsService : ITrainingOperationsService
    {
        private const int ExportCap = 20000;
        private readonly ApplicationDbContext _db;
        private readonly IBranchEmployeeService _branchScope;
        public TrainingOperationsService(ApplicationDbContext db, IBranchEmployeeService branchScope) { _db = db; _branchScope = branchScope; }

        // ------------------------------------------------------------------ helpers
        private static InvalidOperationException Err(string m) => new(m);
        private static string UserId(ClaimsPrincipal u) => u.FindFirst("UserId")?.Value ?? "System";
        private static string? Clean(string? v, int max) { v = v?.Trim(); if (string.IsNullOrEmpty(v)) return null; return v.Length > max ? v[..max] : v; }
        private static string? NullIfEmpty(string? v) => string.IsNullOrWhiteSpace(v) ? null : v.Trim();
        private static string Hm(TimeSpan t) => t.ToString(@"hh\:mm");
        private static decimal Round2(decimal v) => Math.Round(v, 2, MidpointRounding.AwayFromZero);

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

        private async Task<TrainingBatch> BatchOrThrowAsync(string tenant, BranchAccessScope scope, string? id, CancellationToken ct)
        {
            if (string.IsNullOrEmpty(id)) throw Err("Batch is required.");
            return await ScopedBatches(tenant, scope).Include(x => x.TrainingProgram).FirstOrDefaultAsync(x => x.Id == id, ct) ?? throw Err("Batch not found.");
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

        private Task<List<TrainingBatchTrainee>> EnrolledAsync(string tenant, string batchId, CancellationToken ct) =>
            _db.TrainingBatchTrainees.AsNoTracking().Where(x => x.TenantId == tenant && x.TrainingBatchId == batchId && x.Status == "Enrolled")
                .Include(x => x.Trainee).OrderBy(x => x.Trainee!.FullName).ToListAsync(ct);

        private IQueryable<TrainingSession> ScopedSessions(string tenant, BranchAccessScope scope)
        {
            var q = _db.TrainingSessions.Where(x => x.TenantId == tenant);
            if (!scope.AllBranches) { var ids = scope.BranchIds.ToList(); q = q.Where(x => ids.Contains(x.TrainingBatch!.BranchId)); }
            return q;
        }

        // ------------------------------------------------------------------ lookups
        public async Task<OpsLookups> GetLookupsAsync(ClaimsPrincipal user, CancellationToken ct = default)
        {
            var (tenant, scope) = await ScopeAsync(user, ct);
            return new OpsLookups
            {
                Batches = await ScopedBatches(tenant, scope).AsNoTracking().Where(x => x.Status != TrainingBatchStatus.Cancelled)
                    .OrderByDescending(x => x.StartDate).Take(500).Select(x => new TrainingLookupItem { Id = x.Id, Code = x.Code, Name = x.Name }).ToListAsync(ct),
                Programs = await _db.TrainingPrograms.AsNoTracking().Where(x => x.TenantId == tenant && x.IsActive)
                    .OrderBy(x => x.Name).Select(x => new TrainingLookupItem { Id = x.Id, Code = x.Code, Name = x.Name }).ToListAsync(ct)
            };
        }

        // ================================================================== attendance

        public async Task<AttendanceBatchDto> AttendanceBatchAsync(ClaimsPrincipal user, string batchId, CancellationToken ct = default)
        {
            var (tenant, scope) = await ScopeAsync(user, ct);
            var b = await BatchOrThrowAsync(tenant, scope, batchId, ct);
            var enrolled = await EnrolledAsync(tenant, b.Id, ct);
            var sessions = await _db.TrainingSessions.AsNoTracking().Where(x => x.TenantId == tenant && x.TrainingBatchId == b.Id)
                .OrderBy(x => x.SessionDate).ThenBy(x => x.StartTime).ToListAsync(ct);
            var sIds = sessions.Select(s => s.Id).ToList();
            var marks = await _db.TrainingAttendances.AsNoTracking().Where(x => x.TenantId == tenant && sIds.Contains(x.TrainingSessionId))
                .Select(x => new { x.TrainingSessionId, x.TraineeId, x.Status }).ToListAsync(ct);

            var dto = new AttendanceBatchDto
            {
                BatchId = b.Id, BatchCode = b.Code, BatchName = b.Name, ProgramName = b.TrainingProgram?.Name ?? "", BatchStatus = b.Status, Enrolled = enrolled.Count,
                Sessions = sessions.Select(s =>
                {
                    var m = marks.Where(x => x.TrainingSessionId == s.Id).ToList();
                    return new AttendanceSessionRow
                    {
                        Id = s.Id, Code = s.Code, Title = s.Title, SessionDate = s.SessionDate, StartTime = Hm(s.StartTime), EndTime = Hm(s.EndTime), Status = s.Status,
                        Marked = m.Count, Present = m.Count(x => x.Status is TrainingAttendanceStatus.Present or TrainingAttendanceStatus.Late)
                    };
                }).ToList()
            };

            // "held" = a non-cancelled session that has at least one mark
            var heldIds = sessions.Where(s => s.Status != TrainingSessionStatus.Cancelled && marks.Any(m => m.TrainingSessionId == s.Id)).Select(s => s.Id).ToHashSet();
            foreach (var e in enrolled)
            {
                var mine = marks.Where(m => m.TraineeId == e.TraineeId && heldIds.Contains(m.TrainingSessionId)).ToList();
                int p = mine.Count(x => x.Status == TrainingAttendanceStatus.Present), l = mine.Count(x => x.Status == TrainingAttendanceStatus.Late),
                    a = mine.Count(x => x.Status == TrainingAttendanceStatus.Absent), x2 = mine.Count(x => x.Status == TrainingAttendanceStatus.Excused);
                int denom = heldIds.Count - x2;
                dto.Summary.Add(new AttendanceSummaryRow
                {
                    TraineeId = e.TraineeId, TraineeCode = e.Trainee?.TraineeCode ?? "", FullName = e.Trainee?.FullName ?? "", SessionsHeld = heldIds.Count,
                    Present = p, Late = l, Absent = a, Excused = x2, Percentage = denom > 0 ? Round2((p + l) * 100m / denom) : 0
                });
            }
            return dto;
        }

        private static (bool Can, string? Reason) CanMark(TrainingSession s, TrainingBatch b, int enrolled)
        {
            if (s.Status == TrainingSessionStatus.Cancelled) return (false, "This session is cancelled.");
            if (b.Status != TrainingBatchStatus.Ongoing) return (false, $"Attendance can only be marked while the batch is Ongoing (this batch is {b.Status}).");
            if (s.SessionDate.Date > DateTime.Today) return (false, "Attendance cannot be marked for a future session.");
            if (enrolled == 0) return (false, "No trainees are enrolled in this batch.");
            return (true, null);
        }

        public async Task<AttendanceSheetDto> AttendanceSheetAsync(ClaimsPrincipal user, string sessionId, CancellationToken ct = default)
        {
            var (tenant, scope) = await ScopeAsync(user, ct);
            var s = await ScopedSessions(tenant, scope).AsNoTracking().Include(x => x.TrainingBatch).FirstOrDefaultAsync(x => x.Id == sessionId, ct) ?? throw Err("Session not found.");
            var b = s.TrainingBatch!;
            var enrolled = await EnrolledAsync(tenant, b.Id, ct);
            var marks = await _db.TrainingAttendances.AsNoTracking().Where(x => x.TenantId == tenant && x.TrainingSessionId == s.Id).ToListAsync(ct);
            var (can, reason) = CanMark(s, b, enrolled.Count);
            return new AttendanceSheetDto
            {
                SessionId = s.Id, SessionCode = s.Code, Title = s.Title, SessionDate = s.SessionDate, StartTime = Hm(s.StartTime), EndTime = Hm(s.EndTime), SessionStatus = s.Status,
                BatchId = b.Id, BatchCode = b.Code, BatchName = b.Name, BatchStatus = b.Status, CanMark = can, LockReason = reason,
                Rows = enrolled.Select(e =>
                {
                    var m = marks.FirstOrDefault(x => x.TraineeId == e.TraineeId);
                    return new AttendanceRowDto { TraineeId = e.TraineeId, TraineeCode = e.Trainee?.TraineeCode ?? "", FullName = e.Trainee?.FullName ?? "", Status = m?.Status, Remarks = m?.Remarks };
                }).ToList()
            };
        }

        public async Task<TrainingActionResult> SaveAttendanceAsync(ClaimsPrincipal user, string sessionId, AttendanceSaveRequest req, CancellationToken ct = default)
        {
            var (tenant, scope) = await ScopeAsync(user, ct); var by = UserId(user);
            var s = await ScopedSessions(tenant, scope).Include(x => x.TrainingBatch).FirstOrDefaultAsync(x => x.Id == sessionId, ct) ?? throw Err("Session not found.");
            var enrolled = await EnrolledAsync(tenant, s.TrainingBatchId, ct);
            var (can, reason) = CanMark(s, s.TrainingBatch!, enrolled.Count);
            if (!can) throw Err(reason!);

            var rows = (req?.Rows ?? new()).Where(r => !string.IsNullOrWhiteSpace(r.Status)).ToList();
            if (rows.Count == 0) throw Err("Mark at least one trainee.");
            var enrolledIds = enrolled.Select(e => e.TraineeId).ToHashSet();
            var existing = await _db.TrainingAttendances.Where(x => x.TenantId == tenant && x.TrainingSessionId == s.Id).ToListAsync(ct);

            foreach (var r in rows.GroupBy(x => x.TraineeId).Select(g => g.Last()))
            {
                var st = TrainingAttendanceStatus.All.FirstOrDefault(x => x == r.Status) ?? throw Err($"Invalid attendance status '{r.Status}'.");
                if (!enrolledIds.Contains(r.TraineeId)) throw Err("A selected trainee is not enrolled in this batch.");
                var remarks = Clean(r.Remarks, 300);
                var m = existing.FirstOrDefault(x => x.TraineeId == r.TraineeId);
                if (m == null)
                    _db.TrainingAttendances.Add(new TrainingAttendance { Id = new TrainingAttendance().GetNewId(), TenantId = tenant, TrainingSessionId = s.Id, TraineeId = r.TraineeId, Status = st, Remarks = remarks, CreatedBy = by, CreatedOn = DateTime.UtcNow });
                else if (m.Status != st || m.Remarks != remarks) { m.Status = st; m.Remarks = remarks; m.ModifiedBy = by; m.ModifiedOn = DateTime.UtcNow; }
            }
            var counts = string.Join(", ", rows.GroupBy(r => r.Status).Select(g => $"{g.Count()} {g.Key}"));
            Audit(tenant, by, "Session", s.Id, "Attendance marked", $"{rows.Count} trainee(s): {counts}");
            await _db.SaveChangesAsync(ct);
            return new TrainingActionResult { Id = s.Id, Message = "Attendance saved." };
        }

        // ================================================================== materials

        private IQueryable<TrainingMaterial> ScopedMaterials(string tenant, BranchAccessScope scope)
        {
            var q = _db.TrainingMaterials.Where(x => x.TenantId == tenant);
            if (!scope.AllBranches)
            {
                var allowed = ScopedBatches(tenant, scope).Select(b => b.Id);
                q = q.Where(x => x.TrainingBatchId == null || allowed.Contains(x.TrainingBatchId));
            }
            return q;
        }

        private static MaterialDto MapMaterial(TrainingMaterial x, Dictionary<string, string> users, bool withPath) => new()
        {
            Id = x.Id, TrainingProgramId = x.TrainingProgramId, ProgramName = x.TrainingProgram?.Name, TrainingBatchId = x.TrainingBatchId, BatchName = x.TrainingBatch?.Name,
            Title = x.Title, MaterialType = x.MaterialType, Description = x.Description, ExternalUrl = x.ExternalUrl, FileName = x.FileName, Extension = x.Extension, FileSize = x.FileSize,
            HasFile = !string.IsNullOrEmpty(x.StoredPath), StoredPath = withPath ? x.StoredPath : null, UploadedOn = x.CreatedOn,
            UploadedBy = x.CreatedBy != null && users.TryGetValue(x.CreatedBy, out var n) ? n : x.CreatedBy
        };

        private async Task<Dictionary<string, string>> UserNamesAsync(IEnumerable<string?> ids, CancellationToken ct)
        {
            var list = ids.Where(x => !string.IsNullOrEmpty(x)).Distinct().ToList();
            return await _db.Users.AsNoTracking().Where(u => list.Contains(u.Id)).ToDictionaryAsync(u => u.Id, u => u.Username, ct);
        }

        public async Task<MaterialListResult> MaterialsAsync(ClaimsPrincipal user, MaterialQuery q, CancellationToken ct = default)
        {
            q ??= new MaterialQuery();
            var (tenant, scope) = await ScopeAsync(user, ct);
            int page = Math.Max(1, q.Page), size = Math.Clamp(q.PageSize, 1, 200);
            var f = ScopedMaterials(tenant, scope).AsNoTracking();
            var s = q.Search?.Trim();
            if (!string.IsNullOrEmpty(s)) f = f.Where(x => x.Title.Contains(s) || (x.Description != null && x.Description.Contains(s)));
            if (!string.IsNullOrEmpty(q.ProgramId)) f = f.Where(x => x.TrainingProgramId == q.ProgramId);
            if (!string.IsNullOrEmpty(q.BatchId)) f = f.Where(x => x.TrainingBatchId == q.BatchId);
            if (!string.IsNullOrEmpty(q.Type)) f = f.Where(x => x.MaterialType == q.Type);
            var res = new MaterialListResult { Page = page, PageSize = size, TotalCount = await f.CountAsync(ct) };
            var rows = await f.Include(x => x.TrainingProgram).Include(x => x.TrainingBatch).OrderByDescending(x => x.CreatedOn).Skip((page - 1) * size).Take(size).ToListAsync(ct);
            var users = await UserNamesAsync(rows.Select(r => r.CreatedBy), ct);
            res.Items = rows.Select(r => MapMaterial(r, users, false)).ToList();
            return res;
        }

        public async Task<MaterialDto?> GetMaterialAsync(ClaimsPrincipal user, string id, CancellationToken ct = default)
        {
            var (tenant, scope) = await ScopeAsync(user, ct);
            var x = await ScopedMaterials(tenant, scope).AsNoTracking().Include(m => m.TrainingProgram).Include(m => m.TrainingBatch).FirstOrDefaultAsync(m => m.Id == id, ct);
            if (x == null) return null;
            return MapMaterial(x, await UserNamesAsync(new[] { x.CreatedBy }, ct), true);
        }

        public async Task<TrainingActionResult> SaveMaterialAsync(ClaimsPrincipal user, MaterialDto dto, CancellationToken ct = default)
        {
            var (tenant, scope) = await ScopeAsync(user, ct); var by = UserId(user);
            var title = Clean(dto.Title, 200) ?? throw Err("Title is required.");
            var type = TrainingOpsOptions.MaterialTypes.FirstOrDefault(t => t == dto.MaterialType) ?? throw Err("Select a valid material type.");
            if (string.IsNullOrEmpty(dto.TrainingProgramId)) throw Err("Training program is required.");
            if (!await _db.TrainingPrograms.AnyAsync(p => p.Id == dto.TrainingProgramId && p.TenantId == tenant, ct)) throw Err("Selected program was not found.");
            var batchId = NullIfEmpty(dto.TrainingBatchId);
            if (batchId != null)
            {
                var b = await BatchOrThrowAsync(tenant, scope, batchId, ct);
                if (b.TrainingProgramId != dto.TrainingProgramId) throw Err("The selected batch does not belong to the selected program.");
            }
            var url = Clean(dto.ExternalUrl, 500);
            if (url != null && !(Uri.TryCreate(url, UriKind.Absolute, out var u) && (u.Scheme == Uri.UriSchemeHttp || u.Scheme == Uri.UriSchemeHttps))) throw Err("The link must be a valid http(s) address.");

            TrainingMaterial e; bool isNew = string.IsNullOrEmpty(dto.Id);
            if (isNew) { e = new TrainingMaterial { Id = new TrainingMaterial().GetNewId(), TenantId = tenant, CreatedBy = by, CreatedOn = DateTime.UtcNow }; e.Id = e.GetNewId(); _db.TrainingMaterials.Add(e); }
            else e = await ScopedMaterials(tenant, scope).FirstOrDefaultAsync(x => x.Id == dto.Id, ct) ?? throw Err("Material not found.");

            e.TrainingProgramId = dto.TrainingProgramId!; e.TrainingBatchId = batchId; e.Title = title; e.MaterialType = type;
            e.Description = Clean(dto.Description, 500); e.ExternalUrl = url;
            if (!string.IsNullOrWhiteSpace(dto.StoredPath) && !string.IsNullOrWhiteSpace(dto.FileName))
            {
                e.StoredPath = dto.StoredPath; e.FileName = dto.FileName.Length > 250 ? dto.FileName[..250] : dto.FileName;
                e.Extension = Clean(dto.Extension, 10); e.FileSize = dto.FileSize;
            }
            if (string.IsNullOrEmpty(e.StoredPath) && e.ExternalUrl == null) throw Err("Upload a file or provide a link.");
            if (!isNew) { e.ModifiedBy = by; e.ModifiedOn = DateTime.UtcNow; }
            Audit(tenant, by, "Material", e.Id, isNew ? "Created" : "Updated", $"{type}: {title}");
            await _db.SaveChangesAsync(ct);
            return new TrainingActionResult { Id = e.Id, Message = isNew ? "Material added." : "Material updated." };
        }

        public async Task<TrainingActionResult> DeleteMaterialAsync(ClaimsPrincipal user, string id, CancellationToken ct = default)
        {
            var (tenant, scope) = await ScopeAsync(user, ct); var by = UserId(user);
            var e = await ScopedMaterials(tenant, scope).FirstOrDefaultAsync(x => x.Id == id, ct) ?? throw Err("Material not found.");
            e.IsDeleted = true; e.DeletedOn = DateTime.UtcNow; e.DeletedBy = by;
            Audit(tenant, by, "Material", e.Id, "Deleted", e.Title);
            await _db.SaveChangesAsync(ct);
            return new TrainingActionResult { Id = id, Message = "Material deleted." };
        }

        // ================================================================== assessments

        private IQueryable<TrainingAssessment> ScopedAssessments(string tenant, BranchAccessScope scope)
        {
            var q = _db.TrainingAssessments.Where(x => x.TenantId == tenant);
            if (!scope.AllBranches) { var ids = scope.BranchIds.ToList(); q = q.Where(x => ids.Contains(x.TrainingBatch!.BranchId)); }
            return q;
        }

        private static string ResultOf(TrainingAssessment a, decimal? marks, bool absent) =>
            absent ? TrainingAssessmentResultStatus.Absent
            : marks == null ? TrainingAssessmentResultStatus.Pending
            : marks >= a.PassMarks ? TrainingAssessmentResultStatus.Pass : TrainingAssessmentResultStatus.Fail;

        private static decimal? Pct(TrainingAssessment a, decimal? marks) => marks == null || a.MaxMarks <= 0 ? null : Round2(marks.Value * 100m / a.MaxMarks);

        private static IQueryable<TrainingAssessment> FilterAssessments(IQueryable<TrainingAssessment> q, AssessmentQuery f, bool withStatus)
        {
            var s = f.Search?.Trim();
            if (!string.IsNullOrEmpty(s)) q = q.Where(x => x.Title.Contains(s) || x.Code.Contains(s) || x.TrainingBatch!.Name.Contains(s));
            if (!string.IsNullOrEmpty(f.BatchId)) q = q.Where(x => x.TrainingBatchId == f.BatchId);
            if (!string.IsNullOrEmpty(f.Type)) q = q.Where(x => x.AssessmentType == f.Type);
            if (f.From.HasValue) { var d = f.From.Value.Date; q = q.Where(x => x.AssessmentDate >= d); }
            if (f.To.HasValue) { var d = f.To.Value.Date; q = q.Where(x => x.AssessmentDate <= d); }
            if (withStatus && !string.IsNullOrEmpty(f.Status)) q = q.Where(x => x.Status == f.Status);
            return q;
        }

        private async Task<List<AssessmentDto>> MapAssessmentListAsync(string tenant, List<TrainingAssessment> rows, CancellationToken ct)
        {
            var ids = rows.Select(r => r.Id).ToList(); var batchIds = rows.Select(r => r.TrainingBatchId).Distinct().ToList();
            var results = await _db.TrainingAssessmentResults.AsNoTracking().Where(x => x.TenantId == tenant && ids.Contains(x.TrainingAssessmentId))
                .Select(x => new { x.TrainingAssessmentId, x.MarksObtained, x.IsAbsent }).ToListAsync(ct);
            var enr = await _db.TrainingBatchTrainees.AsNoTracking().Where(x => x.TenantId == tenant && x.Status == "Enrolled" && batchIds.Contains(x.TrainingBatchId))
                .GroupBy(x => x.TrainingBatchId).Select(g => new { g.Key, C = g.Count() }).ToDictionaryAsync(x => x.Key, x => x.C, ct);
            return rows.Select(a =>
            {
                var r = results.Where(x => x.TrainingAssessmentId == a.Id).ToList();
                var scored = r.Where(x => !x.IsAbsent && x.MarksObtained != null).ToList();
                return new AssessmentDto
                {
                    Id = a.Id, Code = a.Code, TrainingBatchId = a.TrainingBatchId, BatchCode = a.TrainingBatch?.Code, BatchName = a.TrainingBatch?.Name, BatchStatus = a.TrainingBatch?.Status,
                    Title = a.Title, AssessmentType = a.AssessmentType, AssessmentDate = a.AssessmentDate, MaxMarks = a.MaxMarks, PassMarks = a.PassMarks, Status = a.Status, Remarks = a.Remarks,
                    EnrolledCount = enr.TryGetValue(a.TrainingBatchId, out var n) ? n : 0, EvaluatedCount = r.Count(x => x.IsAbsent || x.MarksObtained != null),
                    PassCount = scored.Count(x => x.MarksObtained >= a.PassMarks), FailCount = scored.Count(x => x.MarksObtained < a.PassMarks), AbsentCount = r.Count(x => x.IsAbsent),
                    AveragePercentage = scored.Count > 0 && a.MaxMarks > 0 ? Round2(scored.Average(x => x.MarksObtained!.Value) * 100m / a.MaxMarks) : null
                };
            }).ToList();
        }

        public async Task<AssessmentListResult> AssessmentsAsync(ClaimsPrincipal user, AssessmentQuery q, CancellationToken ct = default)
        {
            q ??= new AssessmentQuery();
            var (tenant, scope) = await ScopeAsync(user, ct);
            int page = Math.Max(1, q.Page), size = Math.Clamp(q.PageSize, 1, 200);
            var baseQ = ScopedAssessments(tenant, scope).AsNoTracking();
            var counts = await FilterAssessments(baseQ, q, false).GroupBy(x => x.Status).Select(g => new { g.Key, C = g.Count() }).ToListAsync(ct);
            int Cnt(string s) => counts.Where(c => c.Key == s).Sum(c => c.C);
            var f = FilterAssessments(baseQ, q, true);
            var res = new AssessmentListResult
            {
                Page = page, PageSize = size, TotalCount = await f.CountAsync(ct),
                Summary = new AssessmentSummary { Total = counts.Sum(c => c.C), Scheduled = Cnt(TrainingAssessmentStatus.Scheduled), Completed = Cnt(TrainingAssessmentStatus.Completed), Cancelled = Cnt(TrainingAssessmentStatus.Cancelled) }
            };
            var rows = await f.Include(x => x.TrainingBatch).OrderByDescending(x => x.AssessmentDate).ThenBy(x => x.Code).Skip((page - 1) * size).Take(size).ToListAsync(ct);
            res.Items = await MapAssessmentListAsync(tenant, rows, ct);
            return res;
        }

        public async Task<List<AssessmentDto>> AssessmentsExportAsync(ClaimsPrincipal user, AssessmentQuery q, CancellationToken ct = default)
        {
            q ??= new AssessmentQuery();
            var (tenant, scope) = await ScopeAsync(user, ct);
            var rows = await FilterAssessments(ScopedAssessments(tenant, scope).AsNoTracking(), q, true).Include(x => x.TrainingBatch)
                .OrderByDescending(x => x.AssessmentDate).Take(ExportCap).ToListAsync(ct);
            return await MapAssessmentListAsync(tenant, rows, ct);
        }

        public async Task<AssessmentDto?> GetAssessmentAsync(ClaimsPrincipal user, string id, CancellationToken ct = default)
        {
            var (tenant, scope) = await ScopeAsync(user, ct);
            var a = await ScopedAssessments(tenant, scope).AsNoTracking().Include(x => x.TrainingBatch).FirstOrDefaultAsync(x => x.Id == id, ct);
            if (a == null) return null;
            var dto = (await MapAssessmentListAsync(tenant, new List<TrainingAssessment> { a }, ct))[0];
            var enrolled = await EnrolledAsync(tenant, a.TrainingBatchId, ct);
            var results = await _db.TrainingAssessmentResults.AsNoTracking().Where(x => x.TenantId == tenant && x.TrainingAssessmentId == a.Id).Include(x => x.Trainee).ToListAsync(ct);
            var people = enrolled.Select(e => (e.TraineeId, Code: e.Trainee?.TraineeCode ?? "", Name: e.Trainee?.FullName ?? "")).ToList();
            foreach (var r in results.Where(r => people.All(p => p.TraineeId != r.TraineeId))) people.Add((r.TraineeId, r.Trainee?.TraineeCode ?? "", r.Trainee?.FullName ?? ""));
            dto.Results = people.OrderBy(p => p.Name).Select(p =>
            {
                var r = results.FirstOrDefault(x => x.TraineeId == p.TraineeId);
                return new AssessmentResultDto
                {
                    TraineeId = p.TraineeId, TraineeCode = p.Code, FullName = p.Name, MarksObtained = r?.MarksObtained, IsAbsent = r?.IsAbsent ?? false,
                    Result = ResultOf(a, r?.MarksObtained, r?.IsAbsent ?? false), Percentage = Pct(a, r?.MarksObtained), Remarks = r?.Remarks
                };
            }).ToList();
            return dto;
        }

        public async Task<TrainingActionResult> SaveAssessmentAsync(ClaimsPrincipal user, AssessmentDto dto, CancellationToken ct = default)
        {
            var (tenant, scope) = await ScopeAsync(user, ct); var by = UserId(user);
            var title = Clean(dto.Title, 200) ?? throw Err("Title is required.");
            var type = TrainingOpsOptions.AssessmentTypes.FirstOrDefault(t => t == dto.AssessmentType) ?? throw Err("Select a valid assessment type.");
            if (!dto.AssessmentDate.HasValue) throw Err("Assessment date is required.");
            var date = dto.AssessmentDate.Value.Date;
            if (dto.MaxMarks <= 0 || dto.MaxMarks > 100000) throw Err("Maximum marks must be greater than zero.");
            if (dto.PassMarks < 0 || dto.PassMarks > dto.MaxMarks) throw Err("Pass marks must be between 0 and the maximum marks.");
            var batch = await BatchOrThrowAsync(tenant, scope, dto.TrainingBatchId, ct);
            if (batch.Status == TrainingBatchStatus.Cancelled) throw Err("Assessments cannot be created for a cancelled batch.");
            if (date < batch.StartDate.Date || date > batch.EndDate.Date) throw Err($"Assessment date must fall within the batch dates ({batch.StartDate:dd-MMM-yyyy} to {batch.EndDate:dd-MMM-yyyy}).");

            TrainingAssessment e; bool isNew = string.IsNullOrEmpty(dto.Id);
            if (isNew)
            {
                var codes = await _db.TrainingAssessments.IgnoreQueryFilters().Where(x => x.TenantId == tenant).Select(x => x.Code).ToListAsync(ct);
                e = new TrainingAssessment { Id = new TrainingAssessment().GetNewId(), TenantId = tenant, Code = NextCode(codes, "ASM"), CreatedBy = by, CreatedOn = DateTime.UtcNow };
                _db.TrainingAssessments.Add(e); e.Id = e.GetNewId();
            }
            else
            {
                e = await ScopedAssessments(tenant, scope).FirstOrDefaultAsync(x => x.Id == dto.Id, ct) ?? throw Err("Assessment not found.");
                if (e.Status != TrainingAssessmentStatus.Scheduled) throw Err($"A {e.Status} assessment cannot be edited.");
                if (e.TrainingBatchId != dto.TrainingBatchId && await _db.TrainingAssessmentResults.AnyAsync(r => r.TrainingAssessmentId == e.Id, ct)) throw Err("The batch cannot be changed once results are entered.");
                if (await _db.TrainingAssessmentResults.AnyAsync(r => r.TrainingAssessmentId == e.Id && r.MarksObtained > dto.MaxMarks, ct)) throw Err("Maximum marks cannot be below marks already entered.");
                e.ModifiedBy = by; e.ModifiedOn = DateTime.UtcNow;
            }
            e.TrainingBatchId = batch.Id; e.Title = title; e.AssessmentType = type; e.AssessmentDate = date; e.MaxMarks = dto.MaxMarks; e.PassMarks = dto.PassMarks; e.Remarks = Clean(dto.Remarks, 500);
            Audit(tenant, by, "Assessment", e.Id, isNew ? "Created" : "Updated", $"{e.Code} {title} ({type}, max {dto.MaxMarks:0.##}, pass {dto.PassMarks:0.##})");
            await _db.SaveChangesAsync(ct);
            return new TrainingActionResult { Id = e.Id, Message = isNew ? $"Assessment {e.Code} created." : "Assessment updated." };
        }

        public async Task<TrainingActionResult> DeleteAssessmentAsync(ClaimsPrincipal user, string id, CancellationToken ct = default)
        {
            var (tenant, scope) = await ScopeAsync(user, ct); var by = UserId(user);
            var e = await ScopedAssessments(tenant, scope).FirstOrDefaultAsync(x => x.Id == id, ct) ?? throw Err("Assessment not found.");
            if (e.Status != TrainingAssessmentStatus.Scheduled) throw Err("Only a Scheduled assessment can be deleted.");
            if (await _db.TrainingAssessmentResults.AnyAsync(r => r.TrainingAssessmentId == id, ct)) throw Err("This assessment already has results; cancel it instead.");
            e.IsDeleted = true; e.DeletedOn = DateTime.UtcNow; e.DeletedBy = by;
            Audit(tenant, by, "Assessment", e.Id, "Deleted", e.Code);
            await _db.SaveChangesAsync(ct);
            return new TrainingActionResult { Id = id, Message = "Assessment deleted." };
        }

        public async Task<TrainingActionResult> SaveResultsAsync(ClaimsPrincipal user, string id, AssessmentResultsRequest req, CancellationToken ct = default)
        {
            var (tenant, scope) = await ScopeAsync(user, ct); var by = UserId(user);
            var a = await ScopedAssessments(tenant, scope).Include(x => x.TrainingBatch).FirstOrDefaultAsync(x => x.Id == id, ct) ?? throw Err("Assessment not found.");
            if (a.Status != TrainingAssessmentStatus.Scheduled) throw Err($"Results of a {a.Status} assessment cannot be changed.");
            if (a.TrainingBatch!.Status is not (TrainingBatchStatus.Ongoing or TrainingBatchStatus.Completed)) throw Err($"Results can only be entered for an Ongoing or Completed batch (this batch is {a.TrainingBatch.Status}).");
            if (a.AssessmentDate.Date > DateTime.Today) throw Err("Results cannot be entered before the assessment date.");

            var enrolledIds = (await EnrolledAsync(tenant, a.TrainingBatchId, ct)).Select(e => e.TraineeId).ToHashSet();
            var existing = await _db.TrainingAssessmentResults.Where(x => x.TenantId == tenant && x.TrainingAssessmentId == a.Id).ToListAsync(ct);
            int saved = 0;
            foreach (var r in (req?.Rows ?? new()).GroupBy(x => x.TraineeId).Select(g => g.Last()))
            {
                if (!enrolledIds.Contains(r.TraineeId)) throw Err("A selected trainee is not enrolled in this batch.");
                decimal? marks = r.IsAbsent ? null : r.MarksObtained;
                if (marks != null && (marks < 0 || marks > a.MaxMarks)) throw Err($"Marks must be between 0 and {a.MaxMarks:0.##}.");
                if (marks != null) marks = Round2(marks.Value);
                var remarks = Clean(r.Remarks, 300);
                var cur = existing.FirstOrDefault(x => x.TraineeId == r.TraineeId);
                if (!r.IsAbsent && marks == null)          // cleared row -> remove the result
                {
                    if (cur != null) { cur.IsDeleted = true; cur.DeletedOn = DateTime.UtcNow; cur.DeletedBy = by; saved++; }
                    continue;
                }
                if (cur == null) _db.TrainingAssessmentResults.Add(new TrainingAssessmentResult { Id = new TrainingAssessmentResult().GetNewId(), TenantId = tenant, TrainingAssessmentId = a.Id, TraineeId = r.TraineeId, MarksObtained = marks, IsAbsent = r.IsAbsent, Remarks = remarks, CreatedBy = by, CreatedOn = DateTime.UtcNow });
                else { cur.MarksObtained = marks; cur.IsAbsent = r.IsAbsent; cur.Remarks = remarks; cur.ModifiedBy = by; cur.ModifiedOn = DateTime.UtcNow; }
                saved++;
            }
            Audit(tenant, by, "Assessment", a.Id, "Results saved", $"{saved} trainee result(s) saved");
            await _db.SaveChangesAsync(ct);
            return new TrainingActionResult { Id = a.Id, Message = "Results saved." };
        }

        public async Task<TrainingActionResult> ChangeAssessmentStatusAsync(ClaimsPrincipal user, string id, AssessmentStatusRequest req, CancellationToken ct = default)
        {
            var (tenant, scope) = await ScopeAsync(user, ct); var by = UserId(user);
            var a = await ScopedAssessments(tenant, scope).FirstOrDefaultAsync(x => x.Id == id, ct) ?? throw Err("Assessment not found.");
            var to = TrainingAssessmentStatus.All.FirstOrDefault(x => x == req?.Status) ?? throw Err("Invalid status.");
            var remarks = Clean(req?.Remarks, 500);
            if (a.Status != TrainingAssessmentStatus.Scheduled) throw Err($"A {a.Status} assessment cannot be changed.");
            if (to == TrainingAssessmentStatus.Scheduled) throw Err("Invalid status change.");
            if (to == TrainingAssessmentStatus.Completed)
            {
                var enrolledIds = (await EnrolledAsync(tenant, a.TrainingBatchId, ct)).Select(e => e.TraineeId).ToList();
                var done = await _db.TrainingAssessmentResults.Where(r => r.TenantId == tenant && r.TrainingAssessmentId == a.Id && (r.IsAbsent || r.MarksObtained != null)).Select(r => r.TraineeId).ToListAsync(ct);
                int pending = enrolledIds.Count(t => !done.Contains(t));
                if (enrolledIds.Count == 0) throw Err("No trainees are enrolled in this batch.");
                if (pending > 0) throw Err($"{pending} trainee(s) still have no marks or absence recorded.");
            }
            if (to == TrainingAssessmentStatus.Cancelled && remarks == null) throw Err("A reason is required to cancel an assessment.");
            var from = a.Status; a.Status = to; a.ModifiedBy = by; a.ModifiedOn = DateTime.UtcNow;
            Audit(tenant, by, "Assessment", a.Id, "Status", $"{from} -> {to}" + (remarks != null ? $": {remarks}" : ""));
            await _db.SaveChangesAsync(ct);
            return new TrainingActionResult { Id = a.Id, Message = $"Assessment marked {to}." };
        }

        // ================================================================== feedback

        private IQueryable<TrainingFeedback> ScopedFeedback(string tenant, BranchAccessScope scope)
        {
            var q = _db.TrainingFeedbacks.Where(x => x.TenantId == tenant);
            if (!scope.AllBranches) { var ids = scope.BranchIds.ToList(); q = q.Where(x => ids.Contains(x.TrainingBatch!.BranchId)); }
            return q;
        }

        private static FeedbackDto MapFeedback(TrainingFeedback x) => new()
        {
            Id = x.Id, TrainingBatchId = x.TrainingBatchId, BatchCode = x.TrainingBatch?.Code, BatchName = x.TrainingBatch?.Name, TraineeId = x.TraineeId,
            TraineeCode = x.Trainee?.TraineeCode, TraineeName = x.Trainee?.FullName, ContentRating = x.ContentRating, TrainerRating = x.TrainerRating,
            FacilityRating = x.FacilityRating, OverallRating = x.OverallRating, WouldRecommend = x.WouldRecommend, Comments = x.Comments, SubmittedOn = x.CreatedOn
        };

        private static IQueryable<TrainingFeedback> FilterFeedback(IQueryable<TrainingFeedback> q, FeedbackQuery f)
        {
            var s = f.Search?.Trim();
            if (!string.IsNullOrEmpty(s)) q = q.Where(x => x.Trainee!.FullName.Contains(s) || x.Trainee.TraineeCode.Contains(s) || x.TrainingBatch!.Name.Contains(s));
            if (!string.IsNullOrEmpty(f.BatchId)) q = q.Where(x => x.TrainingBatchId == f.BatchId);
            return q;
        }

        public async Task<FeedbackListResult> FeedbackAsync(ClaimsPrincipal user, FeedbackQuery q, CancellationToken ct = default)
        {
            q ??= new FeedbackQuery();
            var (tenant, scope) = await ScopeAsync(user, ct);
            int page = Math.Max(1, q.Page), size = Math.Clamp(q.PageSize, 1, 200);
            var f = FilterFeedback(ScopedFeedback(tenant, scope).AsNoTracking(), q);
            var res = new FeedbackListResult { Page = page, PageSize = size, TotalCount = await f.CountAsync(ct) };

            var agg = await f.GroupBy(_ => 1).Select(g => new
            {
                C = g.Count(), Content = g.Average(x => (double)x.ContentRating), Trainer = g.Average(x => (double)x.TrainerRating),
                Facility = g.Average(x => (double)x.FacilityRating), Overall = g.Average(x => (double)x.OverallRating)
            }).FirstOrDefaultAsync(ct);
            // enrolment base for the response rate: the chosen batch, or every batch that has feedback
            var batchIds = string.IsNullOrEmpty(q.BatchId) ? await f.Select(x => x.TrainingBatchId).Distinct().ToListAsync(ct) : new List<string> { q.BatchId };
            int enrolled = await _db.TrainingBatchTrainees.CountAsync(x => x.TenantId == tenant && x.Status == "Enrolled" && batchIds.Contains(x.TrainingBatchId), ct);
            if (agg != null)
                res.Summary = new FeedbackSummary
                {
                    Responses = agg.C, Enrolled = enrolled, ResponseRate = enrolled > 0 ? Round2(agg.C * 100m / enrolled) : 0,
                    AvgContent = Round2((decimal)agg.Content), AvgTrainer = Round2((decimal)agg.Trainer), AvgFacility = Round2((decimal)agg.Facility), AvgOverall = Round2((decimal)agg.Overall)
                };
            else res.Summary = new FeedbackSummary { Enrolled = enrolled };

            var rows = await f.Include(x => x.TrainingBatch).Include(x => x.Trainee).OrderByDescending(x => x.CreatedOn).Skip((page - 1) * size).Take(size).ToListAsync(ct);
            res.Items = rows.Select(MapFeedback).ToList();
            return res;
        }

        public async Task<List<FeedbackDto>> FeedbackExportAsync(ClaimsPrincipal user, FeedbackQuery q, CancellationToken ct = default)
        {
            q ??= new FeedbackQuery();
            var (tenant, scope) = await ScopeAsync(user, ct);
            var rows = await FilterFeedback(ScopedFeedback(tenant, scope).AsNoTracking(), q).Include(x => x.TrainingBatch).Include(x => x.Trainee)
                .OrderByDescending(x => x.CreatedOn).Take(ExportCap).ToListAsync(ct);
            return rows.Select(MapFeedback).ToList();
        }

        public async Task<FeedbackDto?> GetFeedbackAsync(ClaimsPrincipal user, string id, CancellationToken ct = default)
        {
            var (tenant, scope) = await ScopeAsync(user, ct);
            var x = await ScopedFeedback(tenant, scope).AsNoTracking().Include(f => f.TrainingBatch).Include(f => f.Trainee).FirstOrDefaultAsync(f => f.Id == id, ct);
            return x == null ? null : MapFeedback(x);
        }

        private static int Rating(int v, string label) => v is >= 1 and <= 5 ? v : throw Err($"{label} rating must be between 1 and 5.");

        public async Task<TrainingActionResult> SaveFeedbackAsync(ClaimsPrincipal user, FeedbackDto dto, CancellationToken ct = default)
        {
            var (tenant, scope) = await ScopeAsync(user, ct); var by = UserId(user);
            int content = Rating(dto.ContentRating, "Content"), trainer = Rating(dto.TrainerRating, "Trainer"), facility = Rating(dto.FacilityRating, "Facility"), overall = Rating(dto.OverallRating, "Overall");
            TrainingFeedback e; bool isNew = string.IsNullOrEmpty(dto.Id);
            if (isNew)
            {
                var batch = await BatchOrThrowAsync(tenant, scope, dto.TrainingBatchId, ct);
                if (batch.Status is not (TrainingBatchStatus.Ongoing or TrainingBatchStatus.Completed)) throw Err($"Feedback can only be recorded for an Ongoing or Completed batch (this batch is {batch.Status}).");
                if (string.IsNullOrEmpty(dto.TraineeId)) throw Err("Trainee is required.");
                if (!await _db.TrainingBatchTrainees.AnyAsync(x => x.TenantId == tenant && x.TrainingBatchId == batch.Id && x.TraineeId == dto.TraineeId && x.Status == "Enrolled", ct)) throw Err("The trainee is not enrolled in this batch.");
                if (await _db.TrainingFeedbacks.AnyAsync(x => x.TenantId == tenant && x.TrainingBatchId == batch.Id && x.TraineeId == dto.TraineeId, ct)) throw Err("Feedback for this trainee and batch is already recorded; edit it instead.");
                e = new TrainingFeedback { Id = new TrainingFeedback().GetNewId(), TenantId = tenant, TrainingBatchId = batch.Id, TraineeId = dto.TraineeId, CreatedBy = by, CreatedOn = DateTime.UtcNow };
                _db.TrainingFeedbacks.Add(e); e.Id = e.GetNewId();
            }
            else
            {
                e = await ScopedFeedback(tenant, scope).FirstOrDefaultAsync(x => x.Id == dto.Id, ct) ?? throw Err("Feedback not found.");
                e.ModifiedBy = by; e.ModifiedOn = DateTime.UtcNow;
            }
            e.ContentRating = content; e.TrainerRating = trainer; e.FacilityRating = facility; e.OverallRating = overall;
            e.WouldRecommend = dto.WouldRecommend; e.Comments = Clean(dto.Comments, 1000);
            Audit(tenant, by, "Feedback", e.Id, isNew ? "Created" : "Updated", $"Overall {overall}/5");
            await _db.SaveChangesAsync(ct);
            return new TrainingActionResult { Id = e.Id, Message = isNew ? "Feedback recorded." : "Feedback updated." };
        }

        public async Task<TrainingActionResult> DeleteFeedbackAsync(ClaimsPrincipal user, string id, CancellationToken ct = default)
        {
            var (tenant, scope) = await ScopeAsync(user, ct); var by = UserId(user);
            var e = await ScopedFeedback(tenant, scope).FirstOrDefaultAsync(x => x.Id == id, ct) ?? throw Err("Feedback not found.");
            e.IsDeleted = true; e.DeletedOn = DateTime.UtcNow; e.DeletedBy = by;
            Audit(tenant, by, "Feedback", e.Id, "Deleted", "Feedback removed");
            await _db.SaveChangesAsync(ct);
            return new TrainingActionResult { Id = id, Message = "Feedback deleted." };
        }

        public async Task<List<EligibleTraineeItem>> FeedbackTraineesAsync(ClaimsPrincipal user, string batchId, CancellationToken ct = default)
        {
            var (tenant, scope) = await ScopeAsync(user, ct);
            var b = await BatchOrThrowAsync(tenant, scope, batchId, ct);
            var given = await _db.TrainingFeedbacks.AsNoTracking().Where(x => x.TenantId == tenant && x.TrainingBatchId == b.Id).Select(x => x.TraineeId).ToListAsync(ct);
            return (await EnrolledAsync(tenant, b.Id, ct)).Where(e => !given.Contains(e.TraineeId))
                .Select(e => new EligibleTraineeItem { Id = e.TraineeId, TraineeCode = e.Trainee?.TraineeCode ?? "", FullName = e.Trainee?.FullName ?? "", Mobile = e.Trainee?.Mobile, Status = e.Trainee?.Status ?? "" }).ToList();
        }

        // ================================================================== history

        public async Task<List<TraineeHistoryItem>> HistoryAsync(ClaimsPrincipal user, string entityType, string entityId, CancellationToken ct = default)
        {
            var (tenant, scope) = await ScopeAsync(user, ct);
            var allowed = entityType switch
            {
                "Assessment" => await ScopedAssessments(tenant, scope).AnyAsync(x => x.Id == entityId, ct),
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
