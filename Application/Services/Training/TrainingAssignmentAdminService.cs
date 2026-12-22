using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Claims;
using System.Threading;
using System.Threading.Tasks;
using Application.DTOs.Training;
using Application.Interfaces;
using Application.Interfaces.Training;
using Domain.Entities;
using Infrastructure;
using Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace Application.Services.Training
{
    /// <summary>HR / trainer side of assignments. Every query is tenant scoped and limited to the batches of the caller's branch scope.</summary>
    public class TrainingAssignmentAdminService : ITrainingAssignmentAdminService
    {
        private readonly ApplicationDbContext _db;
        private readonly IBranchEmployeeService _branchScope;
        public TrainingAssignmentAdminService(ApplicationDbContext db, IBranchEmployeeService branchScope) { _db = db; _branchScope = branchScope; }

        private static InvalidOperationException Err(string m) => new(m);

        private async Task<(string Tenant, string By, Application.DTOs.Dropdown.BranchAccessScope Scope)> CtxAsync(ClaimsPrincipal u, CancellationToken ct)
        {
            var scope = await _branchScope.GetScopeAsync(u, ct);
            var tenant = !string.IsNullOrEmpty(scope.TenantId) ? scope.TenantId : (u.FindFirst("TenantId")?.Value ?? "");
            if (string.IsNullOrEmpty(tenant)) throw new UnauthorizedAccessException("Session expired.");
            return (tenant, u.FindFirst("UserId")?.Value ?? "System", scope);
        }

        private IQueryable<TrainingBatch> Batches(string tenant, Application.DTOs.Dropdown.BranchAccessScope scope)
        {
            var q = _db.TrainingBatches.Where(b => b.TenantId == tenant);
            if (!scope.AllBranches) { var ids = scope.BranchIds.ToList(); q = q.Where(b => ids.Contains(b.BranchId)); }
            return q;
        }

        private async Task<TrainingAssignment> AssignmentAsync(string tenant, Application.DTOs.Dropdown.BranchAccessScope scope, string id, CancellationToken ct)
        {
            var batchIds = Batches(tenant, scope).Select(b => b.Id);
            return await _db.TrainingAssignments.FirstOrDefaultAsync(a => a.Id == id && a.TenantId == tenant && batchIds.Contains(a.TrainingBatchId), ct) ?? throw Err("Assignment not found.");
        }

        public async Task<List<AssignmentBatchOption>> BatchOptionsAsync(ClaimsPrincipal user, CancellationToken ct = default)
        {
            var (tenant, _, scope) = await CtxAsync(user, ct);
            var rows = await (from b in Batches(tenant, scope).AsNoTracking() join p in _db.TrainingPrograms.AsNoTracking() on b.TrainingProgramId equals p.Id
                              where b.Status != TrainingBatchStatus.Cancelled orderby b.StartDate descending select new { b.Id, b.Code, b.Name, Program = p.Name }).Take(500).ToListAsync(ct);
            return rows.Select(r => new AssignmentBatchOption { Id = r.Id, Label = $"{r.Program} - {r.Name} ({r.Code})" }).ToList();
        }

        private async Task<List<AssignmentListItem>> ItemsAsync(string tenant, IQueryable<TrainingAssignment> q, CancellationToken ct)
        {
            var rows = await (from a in q.AsNoTracking() join b in _db.TrainingBatches.AsNoTracking() on a.TrainingBatchId equals b.Id join p in _db.TrainingPrograms.AsNoTracking() on b.TrainingProgramId equals p.Id
                              orderby a.DueDate descending select new { A = a, BatchName = b.Name, Program = p.Name }).Take(500).ToListAsync(ct);
            var batchIds = rows.Select(r => r.A.TrainingBatchId).Distinct().ToList(); var ids = rows.Select(r => r.A.Id).ToList();
            var enrolled = (await _db.TrainingBatchTrainees.AsNoTracking().Where(x => x.TenantId == tenant && batchIds.Contains(x.TrainingBatchId) && x.Status == "Enrolled")
                .GroupBy(x => x.TrainingBatchId).Select(g => new { Id = g.Key, N = g.Count() }).ToListAsync(ct)).ToDictionary(x => x.Id, x => x.N);
            var subs = (await _db.TrainingAssignmentSubmissions.AsNoTracking().Where(s => s.TenantId == tenant && ids.Contains(s.TrainingAssignmentId))
                .GroupBy(s => s.TrainingAssignmentId).Select(g => new { Id = g.Key, N = g.Count(), G = g.Count(x => x.Status == AssignmentSubmissionStatus.Graded) }).ToListAsync(ct)).ToDictionary(x => x.Id);
            return rows.Select(r => new AssignmentListItem
            {
                Id = r.A.Id, Code = r.A.Code, Title = r.A.Title, BatchId = r.A.TrainingBatchId, BatchName = r.BatchName, ProgramName = r.Program, DueDate = r.A.DueDate, MaxMarks = r.A.MaxMarks, Status = r.A.Status,
                Enrolled = enrolled.GetValueOrDefault(r.A.TrainingBatchId), Submitted = subs.TryGetValue(r.A.Id, out var s) ? s.N : 0, Graded = subs.TryGetValue(r.A.Id, out var s2) ? s2.G : 0
            }).ToList();
        }

        public async Task<List<AssignmentListItem>> ListAsync(ClaimsPrincipal user, AssignmentQuery q, CancellationToken ct = default)
        {
            var (tenant, _, scope) = await CtxAsync(user, ct);
            var batchIds = Batches(tenant, scope).Select(b => b.Id);
            var aq = _db.TrainingAssignments.Where(a => a.TenantId == tenant && batchIds.Contains(a.TrainingBatchId));
            if (!string.IsNullOrWhiteSpace(q?.BatchId)) { var b = q.BatchId; aq = aq.Where(a => a.TrainingBatchId == b); }
            if (!string.IsNullOrWhiteSpace(q?.Status)) { var s = q.Status.Trim(); aq = aq.Where(a => a.Status == s); }
            if (!string.IsNullOrWhiteSpace(q?.Search)) { var s = q.Search.Trim(); aq = aq.Where(a => a.Title.Contains(s) || a.Code.Contains(s)); }
            return await ItemsAsync(tenant, aq, ct);
        }

        public async Task<AssignmentDto?> GetAsync(ClaimsPrincipal user, string id, CancellationToken ct = default)
        {
            var (tenant, _, scope) = await CtxAsync(user, ct);
            TrainingAssignment a;
            try { a = await AssignmentAsync(tenant, scope, id, ct); } catch (InvalidOperationException) { return null; }
            return new AssignmentDto
            {
                Id = a.Id, Code = a.Code, TrainingBatchId = a.TrainingBatchId, Title = a.Title, Instructions = a.Instructions, DueDate = a.DueDate, MaxMarks = a.MaxMarks, AllowLateSubmission = a.AllowLateSubmission,
                Status = a.Status, AttachmentName = a.AttachmentName, AttachmentPath = a.AttachmentPath, AttachmentExtension = a.AttachmentExtension, AttachmentSize = a.AttachmentSize
            };
        }

        public async Task<string> SaveAsync(ClaimsPrincipal user, AssignmentDto dto, CancellationToken ct = default)
        {
            var (tenant, by, scope) = await CtxAsync(user, ct);
            if (dto == null) throw Err("Nothing to save.");
            var title = (dto.Title ?? "").Trim();
            if (title.Length == 0) throw Err("Enter the assignment title.");
            if (title.Length > 200) throw Err("The title is too long (maximum 200 characters).");
            var instr = string.IsNullOrWhiteSpace(dto.Instructions) ? null : dto.Instructions.Trim();
            if (instr != null && instr.Length > 2000) throw Err("The instructions are too long (maximum 2000 characters).");
            if (dto.MaxMarks <= 0 || dto.MaxMarks > 1000) throw Err("Maximum marks must be between 0 and 1000.");
            if (!AssignmentStatus.All.Contains(dto.Status)) throw Err("Choose a valid status.");
            if (dto.DueDate == default) throw Err("Enter the due date.");

            var batch = await Batches(tenant, scope).FirstOrDefaultAsync(b => b.Id == dto.TrainingBatchId, ct) ?? throw Err("Select a batch.");
            if (batch.Status == TrainingBatchStatus.Cancelled) throw Err("Assignments cannot be added to a cancelled batch.");

            TrainingAssignment a; bool isNew = string.IsNullOrEmpty(dto.Id);
            if (isNew)
            {
                a = new TrainingAssignment { Id = new TrainingAssignment().GetNewId(), TenantId = tenant, CreatedBy = by, CreatedOn = DateTime.UtcNow };
                int n = await _db.TrainingAssignments.IgnoreQueryFilters().CountAsync(x => x.TenantId == tenant, ct) + 1; string code;
                do { code = $"ASG-{n:0000}"; n++; } while (await _db.TrainingAssignments.IgnoreQueryFilters().AnyAsync(x => x.TenantId == tenant && x.Code == code, ct));
                a.Code = code; _db.TrainingAssignments.Add(a);
            }
            else
            {
                a = await AssignmentAsync(tenant, scope, dto.Id!, ct);
                if (a.TrainingBatchId != dto.TrainingBatchId && await _db.TrainingAssignmentSubmissions.AnyAsync(s => s.TenantId == tenant && s.TrainingAssignmentId == a.Id, ct))
                    throw Err("The batch cannot be changed because trainees have already submitted.");
                a.ModifiedBy = by; a.ModifiedOn = DateTime.UtcNow;
            }
            a.TrainingBatchId = batch.Id; a.Title = title; a.Instructions = instr; a.DueDate = dto.DueDate; a.MaxMarks = dto.MaxMarks; a.AllowLateSubmission = dto.AllowLateSubmission; a.Status = dto.Status;
            if (dto.ReplaceAttachment && !string.IsNullOrEmpty(dto.AttachmentPath))
            { a.AttachmentPath = dto.AttachmentPath; a.AttachmentName = dto.AttachmentName; a.AttachmentExtension = dto.AttachmentExtension; a.AttachmentSize = dto.AttachmentSize; }
            else if (dto.RemoveAttachment) { a.AttachmentPath = null; a.AttachmentName = null; a.AttachmentExtension = null; a.AttachmentSize = 0; }

            _db.TrainingAuditLogs.Add(new TrainingAuditLog { Id = new TrainingAuditLog().GetNewId(), TenantId = tenant, EntityType = "Assignment", EntityId = a.Id, Action = isNew ? "Created" : "Updated",
                Summary = $"{a.Code} '{a.Title}' ({a.Status})", ActionBy = by, ActionOn = DateTime.UtcNow, CreatedBy = by, CreatedOn = DateTime.UtcNow });
            await _db.SaveChangesAsync(ct);
            return a.Id;
        }

        public async Task DeleteAsync(ClaimsPrincipal user, string id, CancellationToken ct = default)
        {
            var (tenant, by, scope) = await CtxAsync(user, ct);
            var a = await AssignmentAsync(tenant, scope, id, ct);
            if (await _db.TrainingAssignmentSubmissions.AnyAsync(s => s.TenantId == tenant && s.TrainingAssignmentId == a.Id, ct)) throw Err("Trainees have already submitted. Close the assignment instead of deleting it.");
            _db.TrainingAssignments.Remove(a);
            _db.TrainingAuditLogs.Add(new TrainingAuditLog { Id = new TrainingAuditLog().GetNewId(), TenantId = tenant, EntityType = "Assignment", EntityId = a.Id, Action = "Deleted", Summary = $"{a.Code} '{a.Title}'",
                ActionBy = by, ActionOn = DateTime.UtcNow, CreatedBy = by, CreatedOn = DateTime.UtcNow });
            await _db.SaveChangesAsync(ct);
        }

        public async Task<AssignmentSubmissionsDto> SubmissionsAsync(ClaimsPrincipal user, string assignmentId, CancellationToken ct = default)
        {
            var (tenant, _, scope) = await CtxAsync(user, ct);
            var a = await AssignmentAsync(tenant, scope, assignmentId, ct);
            var item = (await ItemsAsync(tenant, _db.TrainingAssignments.Where(x => x.Id == a.Id), ct)).Single();
            var trainees = await (from bt in _db.TrainingBatchTrainees.AsNoTracking() join t in _db.Trainees.AsNoTracking() on bt.TraineeId equals t.Id
                                  where bt.TenantId == tenant && bt.TrainingBatchId == a.TrainingBatchId && bt.Status == "Enrolled" orderby t.FullName select new { t.Id, t.TraineeCode, t.FullName }).ToListAsync(ct);
            var subs = (await _db.TrainingAssignmentSubmissions.AsNoTracking().Where(s => s.TenantId == tenant && s.TrainingAssignmentId == a.Id).ToListAsync(ct))
                .GroupBy(s => s.TraineeId).ToDictionary(g => g.Key, g => g.First());
            return new AssignmentSubmissionsDto
            {
                Assignment = item, Instructions = a.Instructions,
                Rows = trainees.Select(t =>
                {
                    subs.TryGetValue(t.Id, out var s);
                    return new AssignmentSubmissionRow
                    {
                        SubmissionId = s?.Id, TraineeId = t.Id, TraineeCode = t.TraineeCode, TraineeName = t.FullName, Status = s?.Status ?? "Not submitted", SubmittedOn = s?.SubmittedOn, IsLate = s?.IsLate ?? false,
                        AttemptCount = s?.AttemptCount ?? 0, AnswerText = s?.AnswerText, FileName = s?.FileName, Marks = s?.Marks, Feedback = s?.Feedback
                    };
                }).ToList()
            };
        }

        private async Task<(TrainingAssignmentSubmission S, TrainingAssignment A)> SubmissionAsync(string tenant, Application.DTOs.Dropdown.BranchAccessScope scope, string id, CancellationToken ct)
        {
            var s = await _db.TrainingAssignmentSubmissions.FirstOrDefaultAsync(x => x.Id == id && x.TenantId == tenant, ct) ?? throw Err("Submission not found.");
            var a = await AssignmentAsync(tenant, scope, s.TrainingAssignmentId, ct);
            return (s, a);
        }

        private static string? Feedback(string? f)
        {
            var v = string.IsNullOrWhiteSpace(f) ? null : f.Trim();
            if (v != null && v.Length > 1000) throw Err("The feedback is too long (maximum 1000 characters).");
            return v;
        }

        public async Task GradeAsync(ClaimsPrincipal user, AssignmentReviewRequest req, CancellationToken ct = default)
        {
            var (tenant, by, scope) = await CtxAsync(user, ct);
            var (s, a) = await SubmissionAsync(tenant, scope, req?.SubmissionId ?? "", ct);
            if (s.Status == AssignmentSubmissionStatus.Returned) throw Err("This submission was returned; wait for the trainee to submit again.");
            if (req!.Marks == null || req.Marks < 0 || req.Marks > a.MaxMarks) throw Err($"Marks must be between 0 and {a.MaxMarks:0.##}.");
            s.Marks = req.Marks; s.Feedback = Feedback(req.Feedback); s.Status = AssignmentSubmissionStatus.Graded; s.GradedBy = by; s.GradedOn = DateTime.UtcNow; s.ModifiedBy = by; s.ModifiedOn = DateTime.UtcNow;
            _db.TrainingAuditLogs.Add(new TrainingAuditLog { Id = new TrainingAuditLog().GetNewId(), TenantId = tenant, EntityType = "Assignment", EntityId = a.Id, Action = "Graded", Summary = $"Submission graded {req.Marks:0.##}/{a.MaxMarks:0.##}",
                ActionBy = by, ActionOn = DateTime.UtcNow, CreatedBy = by, CreatedOn = DateTime.UtcNow });
            await _db.SaveChangesAsync(ct);
        }

        public async Task ReturnAsync(ClaimsPrincipal user, AssignmentReviewRequest req, CancellationToken ct = default)
        {
            var (tenant, by, scope) = await CtxAsync(user, ct);
            var (s, a) = await SubmissionAsync(tenant, scope, req?.SubmissionId ?? "", ct);
            if (a.Status != AssignmentStatus.Published) throw Err("Only a published assignment can be returned for re-submission.");
            var fb = Feedback(req!.Feedback) ?? throw Err("Enter feedback so the trainee knows what to fix.");
            s.Status = AssignmentSubmissionStatus.Returned; s.Feedback = fb; s.Marks = null; s.GradedBy = by; s.GradedOn = DateTime.UtcNow; s.ModifiedBy = by; s.ModifiedOn = DateTime.UtcNow;
            _db.TrainingAuditLogs.Add(new TrainingAuditLog { Id = new TrainingAuditLog().GetNewId(), TenantId = tenant, EntityType = "Assignment", EntityId = a.Id, Action = "Returned", Summary = "Submission returned for re-submission",
                ActionBy = by, ActionOn = DateTime.UtcNow, CreatedBy = by, CreatedOn = DateTime.UtcNow });
            await _db.SaveChangesAsync(ct);
        }

        public async Task<StoredFileInfo> SubmissionFileAsync(ClaimsPrincipal user, string submissionId, CancellationToken ct = default)
        {
            var (tenant, _, scope) = await CtxAsync(user, ct);
            var (s, _) = await SubmissionAsync(tenant, scope, submissionId, ct);
            if (string.IsNullOrEmpty(s.StoredPath)) throw Err("This submission has no file.");
            return new StoredFileInfo { StoredPath = s.StoredPath, FileName = s.FileName, Extension = s.Extension };
        }
    }
}
