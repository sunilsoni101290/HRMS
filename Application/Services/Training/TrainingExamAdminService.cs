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
    /// <summary>HR / trainer side of online exams. Tenant scoped and limited to the batches of the caller's branch scope.</summary>
    public class TrainingExamAdminService : ITrainingExamAdminService
    {
        private readonly ApplicationDbContext _db;
        private readonly IBranchEmployeeService _branchScope;
        public TrainingExamAdminService(ApplicationDbContext db, IBranchEmployeeService branchScope) { _db = db; _branchScope = branchScope; }

        private static InvalidOperationException Err(string m) => new(m);

        private async Task<(string Tenant, string By, Application.DTOs.Dropdown.BranchAccessScope Scope)> CtxAsync(ClaimsPrincipal u, CancellationToken ct)
        {
            var scope = await _branchScope.GetScopeAsync(u, ct);
            var tenant = !string.IsNullOrEmpty(scope.TenantId) ? scope.TenantId : (u.FindFirst("TenantId")?.Value ?? "");
            if (string.IsNullOrEmpty(tenant)) throw new UnauthorizedAccessException("Session expired.");
            return (tenant, u.FindFirst("UserId")?.Value ?? "System", scope);
        }

        private IQueryable<TrainingAssessment> Scoped(string tenant, Application.DTOs.Dropdown.BranchAccessScope scope)
        {
            var b = _db.TrainingBatches.Where(x => x.TenantId == tenant);
            if (!scope.AllBranches) { var ids = scope.BranchIds.ToList(); b = b.Where(x => ids.Contains(x.BranchId)); }
            var batchIds = b.Select(x => x.Id);
            return _db.TrainingAssessments.Where(a => a.TenantId == tenant && batchIds.Contains(a.TrainingBatchId));
        }

        private async Task<TrainingAssessment> AssessmentAsync(string tenant, Application.DTOs.Dropdown.BranchAccessScope scope, string id, CancellationToken ct) =>
            await Scoped(tenant, scope).FirstOrDefaultAsync(a => a.Id == id, ct) ?? throw Err("Assessment not found.");

        public async Task<List<ExamAssessmentRow>> AssessmentsAsync(ClaimsPrincipal user, string? search, CancellationToken ct = default)
        {
            var (tenant, _, scope) = await CtxAsync(user, ct);
            var q = Scoped(tenant, scope).AsNoTracking().Where(a => a.Status != TrainingAssessmentStatus.Cancelled);
            if (!string.IsNullOrWhiteSpace(search)) { var s = search.Trim(); q = q.Where(a => a.Title.Contains(s) || a.Code.Contains(s)); }
            var rows = await (from a in q join b in _db.TrainingBatches.AsNoTracking() on a.TrainingBatchId equals b.Id join p in _db.TrainingPrograms.AsNoTracking() on b.TrainingProgramId equals p.Id
                              orderby a.AssessmentDate descending select new { A = a, Batch = b.Name, Program = p.Name }).Take(500).ToListAsync(ct);
            var ids = rows.Select(r => r.A.Id).ToList();
            var qn = (await _db.OnlineExamQuestions.AsNoTracking().Where(x => x.TenantId == tenant && ids.Contains(x.TrainingAssessmentId)).GroupBy(x => x.TrainingAssessmentId).Select(g => new { g.Key, N = g.Count() }).ToListAsync(ct)).ToDictionary(x => x.Key, x => x.N);
            var an = (await _db.OnlineExamAttempts.AsNoTracking().Where(x => x.TenantId == tenant && ids.Contains(x.TrainingAssessmentId)).GroupBy(x => x.TrainingAssessmentId).Select(g => new { g.Key, N = g.Count() }).ToListAsync(ct)).ToDictionary(x => x.Key, x => x.N);
            var pub = (await _db.OnlineExamConfigs.AsNoTracking().Where(x => x.TenantId == tenant && ids.Contains(x.TrainingAssessmentId) && x.IsPublished).Select(x => x.TrainingAssessmentId).ToListAsync(ct)).ToHashSet();
            return rows.Select(r => new ExamAssessmentRow
            {
                AssessmentId = r.A.Id, Code = r.A.Code, Title = r.A.Title, AssessmentType = r.A.AssessmentType, BatchName = r.Batch, ProgramName = r.Program, AssessmentDate = r.A.AssessmentDate, Status = r.A.Status, MaxMarks = r.A.MaxMarks,
                Questions = qn.GetValueOrDefault(r.A.Id), Attempts = an.GetValueOrDefault(r.A.Id), IsPublished = pub.Contains(r.A.Id)
            }).ToList();
        }

        private static ExamQuestionDto ToDto(OnlineExamQuestion q) => new() { Id = q.Id, TrainingAssessmentId = q.TrainingAssessmentId, SortOrder = q.SortOrder, Text = q.Text, OptionA = q.OptionA, OptionB = q.OptionB, OptionC = q.OptionC, OptionD = q.OptionD, CorrectOption = q.CorrectOption, Marks = q.Marks, Explanation = q.Explanation };

        public async Task<ExamAdminDto> GetAsync(ClaimsPrincipal user, string assessmentId, CancellationToken ct = default)
        {
            var (tenant, _, scope) = await CtxAsync(user, ct);
            var a = await AssessmentAsync(tenant, scope, assessmentId, ct);
            var info = await (from b in _db.TrainingBatches.AsNoTracking() join p in _db.TrainingPrograms.AsNoTracking() on b.TrainingProgramId equals p.Id where b.Id == a.TrainingBatchId select new { b.Name, Program = p.Name }).FirstAsync(ct);
            var cfg = await _db.OnlineExamConfigs.AsNoTracking().FirstOrDefaultAsync(c => c.TenantId == tenant && c.TrainingAssessmentId == a.Id, ct);
            var qs = await _db.OnlineExamQuestions.AsNoTracking().Where(x => x.TenantId == tenant && x.TrainingAssessmentId == a.Id).OrderBy(x => x.SortOrder).ThenBy(x => x.CreatedOn).ToListAsync(ct);
            var at = await (from x in _db.OnlineExamAttempts.AsNoTracking() join t in _db.Trainees.AsNoTracking() on x.TraineeId equals t.Id where x.TenantId == tenant && x.TrainingAssessmentId == a.Id orderby t.TraineeCode
                            select new ExamAttemptRow { AttemptId = x.Id, TraineeCode = t.TraineeCode, TraineeName = t.FullName, Status = x.Status, StartedOn = x.StartedOn, SubmittedOn = x.SubmittedOn, CorrectCount = x.CorrectCount, QuestionCount = x.QuestionCount, Score = x.Score }).ToListAsync(ct);
            return new ExamAdminDto
            {
                Assessment = new ExamAssessmentRow { AssessmentId = a.Id, Code = a.Code, Title = a.Title, AssessmentType = a.AssessmentType, BatchName = info.Name, ProgramName = info.Program, AssessmentDate = a.AssessmentDate, Status = a.Status, MaxMarks = a.MaxMarks, Questions = qs.Count, IsPublished = cfg?.IsPublished == true, Attempts = at.Count },
                PassMarks = a.PassMarks,
                Config = cfg == null ? new ExamConfigDto { TrainingAssessmentId = a.Id } : new ExamConfigDto { TrainingAssessmentId = a.Id, DurationMinutes = cfg.DurationMinutes, OpensOn = cfg.OpensOn, ClosesOn = cfg.ClosesOn, IsPublished = cfg.IsPublished, ShowAnswersAfterSubmit = cfg.ShowAnswersAfterSubmit },
                Questions = qs.Select(ToDto).ToList(), Attempts = at, TotalQuestionMarks = qs.Sum(x => x.Marks)
            };
        }

        private async Task Audit(string tenant, string by, string entityId, string action, string summary, CancellationToken ct)
        {
            _db.TrainingAuditLogs.Add(new TrainingAuditLog { Id = new TrainingAuditLog().GetNewId(), TenantId = tenant, EntityType = "OnlineExam", EntityId = entityId, Action = action, Summary = summary, ActionBy = by, ActionOn = DateTime.UtcNow, CreatedBy = by, CreatedOn = DateTime.UtcNow });
            await Task.CompletedTask;
        }

        public async Task SaveConfigAsync(ClaimsPrincipal user, ExamConfigDto dto, CancellationToken ct = default)
        {
            var (tenant, by, scope) = await CtxAsync(user, ct);
            if (dto == null) throw Err("Nothing to save.");
            var a = await AssessmentAsync(tenant, scope, dto.TrainingAssessmentId, ct);
            if (a.Status != TrainingAssessmentStatus.Scheduled) throw Err("Online exam settings can be changed only while the assessment is Scheduled.");
            if (dto.DurationMinutes < 1 || dto.DurationMinutes > 300) throw Err("Duration must be between 1 and 300 minutes.");
            if (dto.OpensOn.HasValue && dto.ClosesOn.HasValue && dto.ClosesOn <= dto.OpensOn) throw Err("The closing time must be after the opening time.");
            var attempts = await _db.OnlineExamAttempts.AnyAsync(x => x.TenantId == tenant && x.TrainingAssessmentId == a.Id, ct);
            var cfg = await _db.OnlineExamConfigs.FirstOrDefaultAsync(c => c.TenantId == tenant && c.TrainingAssessmentId == a.Id, ct);
            if (dto.IsPublished)
            {
                var qs = await _db.OnlineExamQuestions.Where(x => x.TenantId == tenant && x.TrainingAssessmentId == a.Id).ToListAsync(ct);
                if (qs.Count == 0) throw Err("Add at least one question before publishing the exam.");
                if (qs.Sum(x => x.Marks) <= 0) throw Err("The questions must carry marks.");
            }
            if (cfg != null && attempts && (cfg.DurationMinutes != dto.DurationMinutes)) throw Err("The duration cannot be changed after trainees have started the exam.");
            if (cfg == null) { cfg = new OnlineExamConfig { Id = new OnlineExamConfig().GetNewId(), TenantId = tenant, TrainingAssessmentId = a.Id, CreatedBy = by, CreatedOn = DateTime.UtcNow }; _db.OnlineExamConfigs.Add(cfg); }
            else { cfg.ModifiedBy = by; cfg.ModifiedOn = DateTime.UtcNow; }
            cfg.DurationMinutes = dto.DurationMinutes; cfg.OpensOn = dto.OpensOn; cfg.ClosesOn = dto.ClosesOn; cfg.IsPublished = dto.IsPublished; cfg.ShowAnswersAfterSubmit = dto.ShowAnswersAfterSubmit;
            await Audit(tenant, by, a.Id, "ExamSettings", $"Online exam '{a.Title}' {(cfg.IsPublished ? "published" : "saved as draft")} ({cfg.DurationMinutes} min)", ct);
            await _db.SaveChangesAsync(ct);
        }

        public async Task<string> SaveQuestionAsync(ClaimsPrincipal user, ExamQuestionDto dto, CancellationToken ct = default)
        {
            var (tenant, by, scope) = await CtxAsync(user, ct);
            if (dto == null) throw Err("Nothing to save.");
            var a = await AssessmentAsync(tenant, scope, dto.TrainingAssessmentId, ct);
            if (a.Status != TrainingAssessmentStatus.Scheduled) throw Err("Questions can be changed only while the assessment is Scheduled.");
            if (await _db.OnlineExamAttempts.AnyAsync(x => x.TenantId == tenant && x.TrainingAssessmentId == a.Id, ct)) throw Err("Questions cannot be changed after trainees have started the exam. Reset the attempts first.");
            var text = (dto.Text ?? "").Trim();
            if (text.Length == 0) throw Err("Enter the question.");
            if (text.Length > 1000) throw Err("The question is too long (maximum 1000 characters).");
            string? Clean(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();
            var oa = Clean(dto.OptionA); var ob = Clean(dto.OptionB); var oc = Clean(dto.OptionC); var od = Clean(dto.OptionD);
            if (oa == null || ob == null) throw Err("Options A and B are required.");
            if (od != null && oc == null) throw Err("Fill option C before option D.");
            if (new[] { oa, ob, oc, od }.Any(x => x != null && x.Length > 300)) throw Err("An option is too long (maximum 300 characters).");
            var present = new[] { oa, ob, oc, od }.Where(x => x != null).Select(x => x!.ToLowerInvariant()).ToList();
            if (present.Distinct().Count() != present.Count) throw Err("Two options are identical.");
            var correct = (dto.CorrectOption ?? "").Trim().ToUpperInvariant();
            if (!(correct == "A" || correct == "B" || (correct == "C" && oc != null) || (correct == "D" && od != null))) throw Err("Choose a correct option that exists.");
            if (dto.Marks <= 0 || dto.Marks > 100) throw Err("Marks must be between 0 and 100.");
            var expl = Clean(dto.Explanation); if (expl != null && expl.Length > 500) throw Err("The explanation is too long (maximum 500 characters).");

            OnlineExamQuestion q; bool isNew = string.IsNullOrEmpty(dto.Id);
            if (isNew)
            {
                var next = (await _db.OnlineExamQuestions.Where(x => x.TenantId == tenant && x.TrainingAssessmentId == a.Id).MaxAsync(x => (int?)x.SortOrder, ct) ?? 0) + 1;
                q = new OnlineExamQuestion { Id = new OnlineExamQuestion().GetNewId(), TenantId = tenant, TrainingAssessmentId = a.Id, SortOrder = dto.SortOrder > 0 ? dto.SortOrder : next, CreatedBy = by, CreatedOn = DateTime.UtcNow };
                _db.OnlineExamQuestions.Add(q);
            }
            else
            {
                q = await _db.OnlineExamQuestions.FirstOrDefaultAsync(x => x.Id == dto.Id && x.TenantId == tenant && x.TrainingAssessmentId == a.Id, ct) ?? throw Err("Question not found.");
                if (dto.SortOrder > 0) q.SortOrder = dto.SortOrder;
                q.ModifiedBy = by; q.ModifiedOn = DateTime.UtcNow;
            }
            q.Text = text; q.OptionA = oa; q.OptionB = ob; q.OptionC = oc; q.OptionD = od; q.CorrectOption = correct; q.Marks = dto.Marks; q.Explanation = expl;
            await Audit(tenant, by, a.Id, isNew ? "QuestionAdded" : "QuestionUpdated", $"Exam '{a.Title}' question saved", ct);
            await _db.SaveChangesAsync(ct);
            return q.Id;
        }

        public async Task DeleteQuestionAsync(ClaimsPrincipal user, string questionId, CancellationToken ct = default)
        {
            var (tenant, by, scope) = await CtxAsync(user, ct);
            var q = await _db.OnlineExamQuestions.FirstOrDefaultAsync(x => x.Id == questionId && x.TenantId == tenant, ct) ?? throw Err("Question not found.");
            var a = await AssessmentAsync(tenant, scope, q.TrainingAssessmentId, ct);
            if (a.Status != TrainingAssessmentStatus.Scheduled) throw Err("Questions can be changed only while the assessment is Scheduled.");
            if (await _db.OnlineExamAttempts.AnyAsync(x => x.TenantId == tenant && x.TrainingAssessmentId == a.Id, ct)) throw Err("Questions cannot be deleted after trainees have started the exam.");
            q.IsDeleted = true; q.ModifiedBy = by; q.ModifiedOn = DateTime.UtcNow;
            // a published exam must keep at least one question
            var left = await _db.OnlineExamQuestions.CountAsync(x => x.TenantId == tenant && x.TrainingAssessmentId == a.Id && x.Id != q.Id, ct);
            if (left == 0)
            {
                var cfg = await _db.OnlineExamConfigs.FirstOrDefaultAsync(c => c.TenantId == tenant && c.TrainingAssessmentId == a.Id, ct);
                if (cfg != null) cfg.IsPublished = false;
            }
            await Audit(tenant, by, a.Id, "QuestionDeleted", $"Exam '{a.Title}' question deleted", ct);
            await _db.SaveChangesAsync(ct);
        }

        public async Task ResetAttemptAsync(ClaimsPrincipal user, string attemptId, CancellationToken ct = default)
        {
            var (tenant, by, scope) = await CtxAsync(user, ct);
            var at = await _db.OnlineExamAttempts.FirstOrDefaultAsync(x => x.Id == attemptId && x.TenantId == tenant, ct) ?? throw Err("Attempt not found.");
            var a = await AssessmentAsync(tenant, scope, at.TrainingAssessmentId, ct);
            if (a.Status != TrainingAssessmentStatus.Scheduled) throw Err("Attempts can be reset only while the assessment is Scheduled.");
            foreach (var x in await _db.OnlineExamAnswers.Where(x => x.TenantId == tenant && x.OnlineExamAttemptId == at.Id).ToListAsync(ct)) x.IsDeleted = true;
            at.IsDeleted = true; at.ModifiedBy = by; at.ModifiedOn = DateTime.UtcNow;
            var res = await _db.TrainingAssessmentResults.FirstOrDefaultAsync(r => r.TenantId == tenant && r.TrainingAssessmentId == a.Id && r.TraineeId == at.TraineeId && r.Remarks == "Online exam", ct);
            if (res != null) { res.MarksObtained = null; res.Remarks = null; res.ModifiedBy = by; res.ModifiedOn = DateTime.UtcNow; }
            await Audit(tenant, by, a.Id, "AttemptReset", $"Exam '{a.Title}' attempt reset so the trainee can retake it", ct);
            await _db.SaveChangesAsync(ct);
        }
    }
}
