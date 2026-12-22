using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Application.DTOs.Training;
using Application.Interfaces.Training;
using Domain.Entities;
using Infrastructure;
using Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace Application.Services.Training
{
    /// <summary>
    /// Trainee Self Service Portal - Phase 4: learning materials and assignments. A trainee only ever sees materials of the programs / batches
    /// they are enrolled in and Published assignments of those batches. The trainee id comes from the login mapping.
    /// </summary>
    public class TraineeCourseworkService : ITraineeCourseworkService
    {
        private readonly ApplicationDbContext _db;
        public TraineeCourseworkService(ApplicationDbContext db) { _db = db; }

        private static InvalidOperationException Err(string m) => new(m);

        private async Task<List<(string BatchId, string ProgramId, string BatchName)>> MineAsync(string tenant, string traineeId, CancellationToken ct)
        {
            var rows = await (from bt in _db.TrainingBatchTrainees.AsNoTracking()
                              join b in _db.TrainingBatches.AsNoTracking() on bt.TrainingBatchId equals b.Id
                              where bt.TenantId == tenant && bt.TraineeId == traineeId && bt.Status == "Enrolled"
                              select new { b.Id, b.TrainingProgramId, b.Name }).ToListAsync(ct);
            return rows.Select(r => (r.Id, r.TrainingProgramId, r.Name)).ToList();
        }

        // ------------------------------------------------------------------ materials
        private IQueryable<TrainingMaterial> Visible(string tenant, List<(string BatchId, string ProgramId, string BatchName)> mine, string? batchId)
        {
            var batchIds = mine.Select(x => x.BatchId).ToList();
            var programIds = mine.Select(x => x.ProgramId).Distinct().ToList();
            var q = _db.TrainingMaterials.AsNoTracking().Where(m => m.TenantId == tenant && programIds.Contains(m.TrainingProgramId) && (m.TrainingBatchId == null || batchIds.Contains(m.TrainingBatchId)));
            if (!string.IsNullOrEmpty(batchId))
            {
                var b = mine.FirstOrDefault(x => x.BatchId == batchId);
                if (b.BatchId == null) return q.Where(m => false);
                var pid = b.ProgramId;
                q = q.Where(m => m.TrainingBatchId == batchId || (m.TrainingBatchId == null && m.TrainingProgramId == pid));
            }
            return q;
        }

        public async Task<List<TraineeMaterialItem>> MaterialsAsync(string traineeId, string tenantId, string? batchId, string? search, string? type, CancellationToken ct = default)
        {
            var mine = await MineAsync(tenantId, traineeId, ct);
            if (mine.Count == 0) return new();
            var q = Visible(tenantId, mine, batchId);
            if (!string.IsNullOrWhiteSpace(search)) { var s = search.Trim(); q = q.Where(m => m.Title.Contains(s) || (m.Description != null && m.Description.Contains(s))); }
            if (!string.IsNullOrWhiteSpace(type)) { var t = type.Trim(); q = q.Where(m => m.MaterialType == t); }
            var rows = await q.OrderByDescending(m => m.CreatedOn).Take(300).ToListAsync(ct);
            var programNames = await _db.TrainingPrograms.AsNoTracking().Where(p => p.TenantId == tenantId).ToDictionaryAsync(p => p.Id, p => p.Name, ct);
            var batchNames = mine.ToDictionary(x => x.BatchId, x => x.BatchName);
            return rows.Select(m => new TraineeMaterialItem
            {
                Id = m.Id, Title = m.Title, MaterialType = m.MaterialType, Description = m.Description, ProgramName = programNames.GetValueOrDefault(m.TrainingProgramId) ?? "",
                BatchName = m.TrainingBatchId == null ? null : batchNames.GetValueOrDefault(m.TrainingBatchId), HasFile = !string.IsNullOrEmpty(m.StoredPath),
                HasLink = !string.IsNullOrEmpty(m.ExternalUrl), FileName = m.FileName, FileSize = m.FileSize, UploadedOn = m.CreatedOn
            }).ToList();
        }

        public async Task<StoredFileInfo> MaterialFileAsync(string traineeId, string tenantId, string materialId, CancellationToken ct = default)
        {
            var mine = await MineAsync(tenantId, traineeId, ct);
            var m = await Visible(tenantId, mine, null).FirstOrDefaultAsync(x => x.Id == materialId, ct) ?? throw Err("Material not found.");
            return new StoredFileInfo { StoredPath = m.StoredPath, FileName = m.FileName ?? m.Title, Extension = m.Extension, ExternalUrl = m.ExternalUrl };
        }

        // ------------------------------------------------------------------ assignments
        internal static string StatusFor(string assignmentStatus, DateTime due, bool allowLate, TrainingAssignmentSubmission? sub, DateTime now)
        {
            if (sub != null) return sub.Status;
            if (assignmentStatus == AssignmentStatus.Closed) return "Missed";
            if (now > due) return allowLate ? "Overdue" : "Missed";
            return "Pending";
        }

        public async Task<List<TraineeAssignmentItem>> AssignmentsAsync(string traineeId, string tenantId, CancellationToken ct = default)
        {
            var mine = await MineAsync(tenantId, traineeId, ct);
            if (mine.Count == 0) return new();
            var batchIds = mine.Select(x => x.BatchId).ToList();
            var list = await _db.TrainingAssignments.AsNoTracking().Where(a => a.TenantId == tenantId && batchIds.Contains(a.TrainingBatchId) && a.Status != AssignmentStatus.Draft)
                .OrderBy(a => a.DueDate).ToListAsync(ct);
            var ids = list.Select(a => a.Id).ToList();
            var subs = (await _db.TrainingAssignmentSubmissions.AsNoTracking().Where(s => s.TenantId == tenantId && s.TraineeId == traineeId && ids.Contains(s.TrainingAssignmentId)).ToListAsync(ct))
                .GroupBy(s => s.TrainingAssignmentId).ToDictionary(g => g.Key, g => g.First());
            var programByBatch = await (from b in _db.TrainingBatches.AsNoTracking() join p in _db.TrainingPrograms.AsNoTracking() on b.TrainingProgramId equals p.Id
                                        where b.TenantId == tenantId && batchIds.Contains(b.Id) select new { b.Id, Program = p.Name }).ToDictionaryAsync(x => x.Id, x => x.Program, ct);
            var now = DateTime.Now;
            return list.Select(a => Map(a, subs.GetValueOrDefault(a.Id), mine.First(m => m.BatchId == a.TrainingBatchId).BatchName, programByBatch.GetValueOrDefault(a.TrainingBatchId) ?? "", now))
                .OrderBy(x => x.MyStatus is "Pending" or "Overdue" or "Returned" ? 0 : 1).ThenBy(x => x.DueDate).ToList();
        }

        private static TraineeAssignmentItem Map(TrainingAssignment a, TrainingAssignmentSubmission? s, string batchName, string program, DateTime now) => new()
        {
            Id = a.Id, Code = a.Code, Title = a.Title, ProgramName = program, BatchName = batchName, DueDate = a.DueDate, MaxMarks = a.MaxMarks, AllowLateSubmission = a.AllowLateSubmission,
            MyStatus = StatusFor(a.Status, a.DueDate, a.AllowLateSubmission, s, now), Marks = s?.Status == AssignmentSubmissionStatus.Graded ? s.Marks : null, SubmittedOn = s?.SubmittedOn, IsLate = s?.IsLate ?? false
        };

        private async Task<(TrainingAssignment A, TrainingAssignmentSubmission? S, string BatchName, string Program)> LoadAsync(string traineeId, string tenant, string assignmentId, CancellationToken ct)
        {
            var mine = await MineAsync(tenant, traineeId, ct);
            var batchIds = mine.Select(x => x.BatchId).ToList();
            var a = await _db.TrainingAssignments.FirstOrDefaultAsync(x => x.Id == assignmentId && x.TenantId == tenant && batchIds.Contains(x.TrainingBatchId) && x.Status != AssignmentStatus.Draft, ct) ?? throw Err("Assignment not found.");
            var s = await _db.TrainingAssignmentSubmissions.FirstOrDefaultAsync(x => x.TenantId == tenant && x.TraineeId == traineeId && x.TrainingAssignmentId == a.Id, ct);
            var m = mine.First(x => x.BatchId == a.TrainingBatchId);
            var program = await _db.TrainingPrograms.AsNoTracking().Where(p => p.Id == m.ProgramId).Select(p => p.Name).FirstOrDefaultAsync(ct) ?? "";
            return (a, s, m.BatchName, program);
        }

        public async Task<TraineeAssignmentDetail> AssignmentAsync(string traineeId, string tenantId, string assignmentId, CancellationToken ct = default)
        {
            var (a, s, batch, program) = await LoadAsync(traineeId, tenantId, assignmentId, ct);
            var now = DateTime.Now;
            var d = new TraineeAssignmentDetail
            {
                Item = Map(a, s, batch, program, now), Instructions = a.Instructions, HasAttachment = !string.IsNullOrEmpty(a.AttachmentPath), AttachmentName = a.AttachmentName,
                Submission = s == null ? null : new TraineeSubmissionView
                {
                    SubmittedOn = s.SubmittedOn, AnswerText = s.AnswerText, FileName = s.FileName, FileSize = s.FileSize, IsLate = s.IsLate, AttemptCount = s.AttemptCount, Status = s.Status,
                    Marks = s.Status == AssignmentSubmissionStatus.Graded ? s.Marks : null, Feedback = s.Status is AssignmentSubmissionStatus.Graded or AssignmentSubmissionStatus.Returned ? s.Feedback : null, GradedOn = s.GradedOn
                }
            };
            d.CannotSubmitReason = CannotSubmit(a, s, now);
            d.CanSubmit = d.CannotSubmitReason == null;
            return d;
        }

        private static string? CannotSubmit(TrainingAssignment a, TrainingAssignmentSubmission? s, DateTime now)
        {
            if (a.Status != AssignmentStatus.Published) return "This assignment is closed.";
            if (s?.Status == AssignmentSubmissionStatus.Graded) return "Your submission has been graded.";
            if (now > a.DueDate && !a.AllowLateSubmission) return "The due date has passed and late submissions are not accepted.";
            return null;
        }

        public async Task<StoredFileInfo> AssignmentFileAsync(string traineeId, string tenantId, string assignmentId, bool mine, CancellationToken ct = default)
        {
            var (a, s, _, _) = await LoadAsync(traineeId, tenantId, assignmentId, ct);
            if (mine)
            {
                if (s == null || string.IsNullOrEmpty(s.StoredPath)) throw Err("File not found.");
                return new StoredFileInfo { StoredPath = s.StoredPath, FileName = s.FileName, Extension = s.Extension };
            }
            if (string.IsNullOrEmpty(a.AttachmentPath)) throw Err("File not found.");
            return new StoredFileInfo { StoredPath = a.AttachmentPath, FileName = a.AttachmentName, Extension = a.AttachmentExtension };
        }

        public async Task<AssignmentSubmitResult> SubmitAsync(string traineeId, string tenantId, string userId, string assignmentId, AssignmentSubmitPayload req, CancellationToken ct = default)
        {
            req ??= new AssignmentSubmitPayload();
            var (a, s, _, _) = await LoadAsync(traineeId, tenantId, assignmentId, ct);
            var now = DateTime.Now;
            var block = CannotSubmit(a, s, now); if (block != null) throw Err(block);

            var text = string.IsNullOrWhiteSpace(req.AnswerText) ? null : req.AnswerText.Trim();
            if (text != null && text.Length > 4000) throw Err("The answer is too long (maximum 4000 characters). Attach a file for longer work.");
            bool newFile = !string.IsNullOrEmpty(req.StoredPath);
            if (text == null && !newFile && string.IsNullOrEmpty(s?.StoredPath)) throw Err("Write your answer or attach a file.");

            string? replaced = null;
            var late = now > a.DueDate;
            if (s == null)
            {
                s = new TrainingAssignmentSubmission { Id = new TrainingAssignmentSubmission().GetNewId(), TenantId = tenantId, TrainingAssignmentId = a.Id, TraineeId = traineeId, CreatedBy = userId, CreatedOn = DateTime.UtcNow, AttemptCount = 1 };
                _db.TrainingAssignmentSubmissions.Add(s);
            }
            else { s.AttemptCount++; s.ModifiedBy = userId; s.ModifiedOn = DateTime.UtcNow; }
            s.AnswerText = text; s.SubmittedOn = DateTime.UtcNow; s.IsLate = late; s.Status = AssignmentSubmissionStatus.Submitted; s.Marks = null; s.GradedBy = null; s.GradedOn = null;
            if (newFile)
            {
                if (!string.IsNullOrEmpty(s.StoredPath) && s.StoredPath != req.StoredPath) replaced = s.StoredPath;
                s.StoredPath = req.StoredPath; s.FileName = req.FileName; s.Extension = req.Extension; s.FileSize = req.FileSize;
            }
            _db.TrainingAuditLogs.Add(new TrainingAuditLog { Id = new TrainingAuditLog().GetNewId(), TenantId = tenantId, EntityType = "Assignment", EntityId = a.Id, Action = "Submitted",
                Summary = $"Trainee submitted '{a.Title}' (attempt {s.AttemptCount}{(late ? ", late" : "")})", ActionBy = userId, ActionOn = DateTime.UtcNow, CreatedBy = userId, CreatedOn = DateTime.UtcNow });
            await _db.SaveChangesAsync(ct);
            return new AssignmentSubmitResult { Id = s.Id, Message = late ? "Submitted (marked late)." : "Assignment submitted.", ReplacedPath = replaced };
        }
    }
}
