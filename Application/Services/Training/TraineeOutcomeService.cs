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
    /// Trainee Self Service Portal - Phase 6. The trainee submits feedback on their own batches (stored in the existing TrainingFeedback table so HR reports stay the same),
    /// follows completion progress (read-only, decided by HR) and opens / prints their own certificates.
    /// </summary>
    public class TraineeOutcomeService : ITraineeOutcomeService
    {
        /// <summary>Days during which a trainee may still edit feedback they submitted themselves.</summary>
        internal const int EditWindowDays = 7;
        private readonly ApplicationDbContext _db;
        public TraineeOutcomeService(ApplicationDbContext db) { _db = db; }

        private static InvalidOperationException Err(string m) => new(m);

        private async Task<List<(string BatchId, string Name, string Program, string Status, DateTime End)>> MineAsync(string tenant, string traineeId, CancellationToken ct)
        {
            var rows = await (from bt in _db.TrainingBatchTrainees.AsNoTracking()
                              join b in _db.TrainingBatches.AsNoTracking() on bt.TrainingBatchId equals b.Id
                              join p in _db.TrainingPrograms.AsNoTracking() on b.TrainingProgramId equals p.Id
                              where bt.TenantId == tenant && bt.TraineeId == traineeId && bt.Status == "Enrolled"
                              orderby b.StartDate descending
                              select new { b.Id, b.Name, Program = p.Name, b.Status, b.EndDate }).ToListAsync(ct);
            return rows.Select(r => (r.Id, r.Name, r.Program, r.Status, r.EndDate)).ToList();
        }

        private static bool Eligible(string batchStatus) => batchStatus == TrainingBatchStatus.Ongoing || batchStatus == TrainingBatchStatus.Completed;

        // ------------------------------------------------------------------ feedback
        public async Task<List<TraineeFeedbackItem>> FeedbackAsync(string traineeId, string tenantId, CancellationToken ct = default)
        {
            var mine = await MineAsync(tenantId, traineeId, ct);
            var ids = mine.Select(x => x.BatchId).ToList();
            var fbs = (await _db.TrainingFeedbacks.AsNoTracking().Where(f => f.TenantId == tenantId && f.TraineeId == traineeId && ids.Contains(f.TrainingBatchId)).ToListAsync(ct)).ToDictionary(f => f.TrainingBatchId);
            var items = new List<TraineeFeedbackItem>();
            foreach (var m in mine)
            {
                var it = new TraineeFeedbackItem { BatchId = m.BatchId, BatchName = m.Name, ProgramName = m.Program, BatchStatus = m.Status, EndDate = m.End };
                if (fbs.TryGetValue(m.BatchId, out var f))
                {
                    it.Submitted = true; it.ContentRating = f.ContentRating; it.TrainerRating = f.TrainerRating; it.FacilityRating = f.FacilityRating; it.OverallRating = f.OverallRating;
                    it.WouldRecommend = f.WouldRecommend; it.Comments = f.Comments; it.SubmittedOn = f.CreatedOn;
                    bool own = f.CreatedBy == null || f.CreatedBy == "" ? false : await IsOwnAsync(tenantId, traineeId, f.CreatedBy, ct);
                    if (!own) it.Note = "Recorded by the training team.";
                    else if (DateTime.UtcNow > f.CreatedOn.AddDays(EditWindowDays)) it.Note = $"Feedback can be edited only within {EditWindowDays} days of submitting.";
                    else it.CanSubmit = Eligible(m.Status);
                }
                else if (Eligible(m.Status)) it.CanSubmit = true;
                else it.Note = "Feedback opens when the batch starts.";
                items.Add(it);
            }
            return items;
        }

        private async Task<bool> IsOwnAsync(string tenant, string traineeId, string userId, CancellationToken ct) =>
            await _db.TraineeUserMappings.AsNoTracking().AnyAsync(m => m.TenantId == tenant && m.TraineeId == traineeId && m.UserId == userId, ct);

        private static int Rate(int v, string what) => v is >= 1 and <= 5 ? v : throw Err($"{what} rating must be between 1 and 5.");

        public async Task SaveFeedbackAsync(string traineeId, string tenantId, string userId, TraineeFeedbackSave req, CancellationToken ct = default)
        {
            if (req == null || string.IsNullOrEmpty(req.BatchId)) throw Err("Choose a batch.");
            var batch = (await MineAsync(tenantId, traineeId, ct)).FirstOrDefault(x => x.BatchId == req.BatchId);
            if (batch.BatchId == null) throw Err("Batch not found.");
            if (!Eligible(batch.Status)) throw Err($"Feedback can be given only for an Ongoing or Completed batch (this batch is {batch.Status}).");
            int content = Rate(req.ContentRating, "Content"), trainer = Rate(req.TrainerRating, "Trainer"), facility = Rate(req.FacilityRating, "Facility"), overall = Rate(req.OverallRating, "Overall");
            var comments = string.IsNullOrWhiteSpace(req.Comments) ? null : req.Comments.Trim();
            if (comments != null && comments.Length > 1000) throw Err("Comments are too long (maximum 1000 characters).");

            var f = await _db.TrainingFeedbacks.FirstOrDefaultAsync(x => x.TenantId == tenantId && x.TrainingBatchId == req.BatchId && x.TraineeId == traineeId, ct);
            bool isNew = f == null;
            if (isNew)
            {
                f = new TrainingFeedback { Id = new TrainingFeedback().GetNewId(), TenantId = tenantId, TrainingBatchId = req.BatchId, TraineeId = traineeId, CreatedBy = userId, CreatedOn = DateTime.UtcNow };
                _db.TrainingFeedbacks.Add(f);
            }
            else
            {
                if (!await IsOwnAsync(tenantId, traineeId, f!.CreatedBy ?? "", ct)) throw Err("Feedback for this batch was recorded by the training team and cannot be changed here.");
                if (DateTime.UtcNow > f.CreatedOn.AddDays(EditWindowDays)) throw Err($"Feedback can be edited only within {EditWindowDays} days of submitting.");
                f.ModifiedBy = userId; f.ModifiedOn = DateTime.UtcNow;
            }
            f.ContentRating = content; f.TrainerRating = trainer; f.FacilityRating = facility; f.OverallRating = overall; f.WouldRecommend = req.WouldRecommend; f.Comments = comments;
            _db.TrainingAuditLogs.Add(new TrainingAuditLog { Id = new TrainingAuditLog().GetNewId(), TenantId = tenantId, EntityType = "Feedback", EntityId = f.Id, Action = isNew ? "Created" : "Updated",
                Summary = $"Trainee feedback, overall {overall}/5", ActionBy = userId, ActionOn = DateTime.UtcNow, CreatedBy = userId, CreatedOn = DateTime.UtcNow });
            await _db.SaveChangesAsync(ct);
        }

        // ------------------------------------------------------------------ completion + certificates
        public async Task<TraineeCertificationPage> CertificationAsync(string traineeId, string tenantId, CancellationToken ct = default)
        {
            var page = new TraineeCertificationPage();
            page.Completions = await (from c in _db.TrainingCompletions.AsNoTracking()
                                      join b in _db.TrainingBatches.AsNoTracking() on c.TrainingBatchId equals b.Id
                                      join p in _db.TrainingPrograms.AsNoTracking() on b.TrainingProgramId equals p.Id
                                      where c.TenantId == tenantId && c.TraineeId == traineeId
                                      orderby b.StartDate descending
                                      select new TraineeCompletionItem
                                      {
                                          BatchId = b.Id, BatchName = b.Name, ProgramName = p.Name, Status = c.Status, SessionsHeld = c.SessionsHeld, SessionsAttended = c.SessionsAttended, PendingSessions = c.PendingSessions,
                                          AttendancePercentage = c.AttendancePercentage, AssessmentsTotal = c.AssessmentsTotal, AssessmentsPassed = c.AssessmentsPassed, AttendanceMet = c.AttendanceMet, SessionsMet = c.SessionsMet,
                                          AssessmentMet = c.AssessmentMet, PracticalMet = c.PracticalMet, TrainerApproved = c.TrainerApproved, CompletionDate = c.CompletionDate, Grade = c.Grade, Remarks = c.DecisionRemarks
                                      }).ToListAsync(ct);
            page.Certificates = await _db.TrainingCertificates.AsNoTracking().Where(c => c.TenantId == tenantId && c.TraineeId == traineeId).OrderByDescending(c => c.IssuedOn)
                .Select(c => new TraineeCertificateItem { Id = c.Id, CertificateNumber = c.CertificateNumber, VerificationCode = c.VerificationCode, ProgramName = c.ProgramName, BatchName = c.BatchName,
                    CompletionDate = c.CompletionDate, IssuedOn = c.IssuedOn, Grade = c.Grade, Status = c.Status }).ToListAsync(ct);
            return page;
        }

        public async Task<CertificateDto> CertificateAsync(string traineeId, string tenantId, string certificateId, CancellationToken ct = default)
        {
            var c = await _db.TrainingCertificates.AsNoTracking().FirstOrDefaultAsync(x => x.Id == certificateId && x.TenantId == tenantId && x.TraineeId == traineeId, ct) ?? throw Err("Certificate not found.");
            var co = await _db.Companies.AsNoTracking().Where(x => x.TenantId == tenantId).OrderBy(x => x.CreatedOn).Select(x => new { x.Name, x.Logo }).FirstOrDefaultAsync(ct);
            return new CertificateDto
            {
                CompanyName = co?.Name, CompanyLogoUrl = co?.Logo,
                Id = c.Id, CertificateNumber = c.CertificateNumber, VerificationCode = c.VerificationCode, TraineeId = c.TraineeId, TraineeCode = c.TraineeCode, TraineeName = c.TraineeName, ProgramName = c.ProgramName,
                BatchName = c.BatchName, TrainingFrom = c.TrainingFrom, TrainingTo = c.TrainingTo, CompletionDate = c.CompletionDate, Grade = c.Grade, TrainerName = c.TrainerName, AuthorizedSignatory = c.AuthorizedSignatory,
                Status = c.Status, IssuedOn = c.IssuedOn, CancelReason = c.CancelReason
            };
        }
    }
}
