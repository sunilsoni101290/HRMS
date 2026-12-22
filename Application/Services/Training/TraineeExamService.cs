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
    /// Trainee Self Service Portal - Phase 5: online exams and results. A trainee can only start exams of batches they are enrolled in that HR has published,
    /// has exactly one attempt, the deadline is enforced on the server, and the correct answers never leave the server before the exam is submitted.
    /// The final score is written into the existing TrainingAssessmentResult so HR reports, completion and certification keep working unchanged.
    /// </summary>
    public class TraineeExamService : ITraineeExamService
    {
        /// <summary>Seconds after the deadline during which the final Submit still carries its answers (network delay).</summary>
        internal const int GraceSeconds = 30;
        private readonly ApplicationDbContext _db;
        public TraineeExamService(ApplicationDbContext db) { _db = db; }

        private static InvalidOperationException Err(string m) => new(m);
        private static readonly string[] Keys = { "A", "B", "C", "D" };

        private async Task<List<string>> BatchIdsAsync(string tenant, string traineeId, CancellationToken ct) =>
            await _db.TrainingBatchTrainees.AsNoTracking().Where(x => x.TenantId == tenant && x.TraineeId == traineeId && x.Status == "Enrolled").Select(x => x.TrainingBatchId).ToListAsync(ct);

        /// <summary>The assessment + config when the trainee may take it (own batch, published, not cancelled), otherwise an error.</summary>
        private async Task<(TrainingAssessment A, OnlineExamConfig C)> LoadAsync(string tenant, string traineeId, string assessmentId, CancellationToken ct)
        {
            var batches = await BatchIdsAsync(tenant, traineeId, ct);
            var a = await _db.TrainingAssessments.FirstOrDefaultAsync(x => x.Id == assessmentId && x.TenantId == tenant && batches.Contains(x.TrainingBatchId), ct) ?? throw Err("Exam not found.");
            var c = await _db.OnlineExamConfigs.FirstOrDefaultAsync(x => x.TenantId == tenant && x.TrainingAssessmentId == a.Id && x.IsPublished, ct) ?? throw Err("Exam not found.");
            return (a, c);
        }

        private static decimal Scale(decimal got, decimal total, decimal max) => total <= 0 ? 0 : Math.Round(got / total * max, 2, MidpointRounding.AwayFromZero);

        // ------------------------------------------------------------------ finishing
        /// <summary>Scores the saved answers, closes the attempt and writes / updates the assessment result. Idempotent.</summary>
        private async Task FinalizeAsync(OnlineExamAttempt at, TrainingAssessment a, string status, string by, CancellationToken ct)
        {
            if (at.Status != ExamAttemptStatus.InProgress) return;
            var qs = await _db.OnlineExamQuestions.Where(q => q.TenantId == at.TenantId && q.TrainingAssessmentId == a.Id).ToListAsync(ct);
            var ans = await _db.OnlineExamAnswers.Where(x => x.TenantId == at.TenantId && x.OnlineExamAttemptId == at.Id).ToListAsync(ct);
            decimal got = 0; int correct = 0;
            foreach (var x in ans)
            {
                var q = qs.FirstOrDefault(z => z.Id == x.OnlineExamQuestionId);
                x.IsCorrect = q != null && q.CorrectOption == x.SelectedOption;
                if (x.IsCorrect == true) { got += q!.Marks; correct++; }
            }
            var total = qs.Sum(q => q.Marks);
            at.Score = Scale(got, total, a.MaxMarks); at.CorrectCount = correct; at.QuestionCount = qs.Count;
            at.Status = status; at.SubmittedOn = DateTime.UtcNow; at.ModifiedBy = by; at.ModifiedOn = DateTime.UtcNow;

            var res = await _db.TrainingAssessmentResults.FirstOrDefaultAsync(r => r.TenantId == at.TenantId && r.TrainingAssessmentId == a.Id && r.TraineeId == at.TraineeId, ct);
            if (res == null)
            {
                res = new TrainingAssessmentResult { Id = new TrainingAssessmentResult().GetNewId(), TenantId = at.TenantId, TrainingAssessmentId = a.Id, TraineeId = at.TraineeId, CreatedBy = by, CreatedOn = DateTime.UtcNow };
                _db.TrainingAssessmentResults.Add(res);
            }
            else { res.ModifiedBy = by; res.ModifiedOn = DateTime.UtcNow; }
            res.MarksObtained = at.Score; res.IsAbsent = false; res.Remarks = "Online exam";
            await _db.SaveChangesAsync(ct);
        }

        private async Task ExpireIfNeededAsync(OnlineExamAttempt at, TrainingAssessment a, CancellationToken ct)
        {
            if (at.Status == ExamAttemptStatus.InProgress && DateTime.UtcNow > at.DeadlineOn) await FinalizeAsync(at, a, ExamAttemptStatus.Expired, at.TraineeId, ct);
        }

        // ------------------------------------------------------------------ overview
        public async Task<TraineeExamsPage> OverviewAsync(string traineeId, string tenantId, CancellationToken ct = default)
        {
            var page = new TraineeExamsPage();
            var batches = await BatchIdsAsync(tenantId, traineeId, ct);
            if (batches.Count == 0) return page;
            var now = DateTime.Now;

            var rows = await (from a in _db.TrainingAssessments.AsNoTracking()
                              join b in _db.TrainingBatches.AsNoTracking() on a.TrainingBatchId equals b.Id
                              join p in _db.TrainingPrograms.AsNoTracking() on b.TrainingProgramId equals p.Id
                              where a.TenantId == tenantId && batches.Contains(a.TrainingBatchId) && a.Status != TrainingAssessmentStatus.Cancelled
                              select new { A = a, BatchName = b.Name, Program = p.Name }).ToListAsync(ct);
            var ids = rows.Select(r => r.A.Id).ToList();
            var cfgs = (await _db.OnlineExamConfigs.AsNoTracking().Where(c => c.TenantId == tenantId && ids.Contains(c.TrainingAssessmentId)).ToListAsync(ct)).ToDictionary(c => c.TrainingAssessmentId);
            var qCount = (await _db.OnlineExamQuestions.AsNoTracking().Where(q => q.TenantId == tenantId && ids.Contains(q.TrainingAssessmentId)).GroupBy(q => q.TrainingAssessmentId)
                .Select(g => new { Id = g.Key, N = g.Count() }).ToListAsync(ct)).ToDictionary(x => x.Id, x => x.N);
            var attempts = await _db.OnlineExamAttempts.Where(x => x.TenantId == tenantId && x.TraineeId == traineeId && ids.Contains(x.TrainingAssessmentId)).ToListAsync(ct);
            foreach (var at in attempts.Where(x => x.Status == ExamAttemptStatus.InProgress && DateTime.UtcNow > x.DeadlineOn))
                await ExpireIfNeededAsync(at, rows.First(r => r.A.Id == at.TrainingAssessmentId).A, ct);
            var results = (await _db.TrainingAssessmentResults.AsNoTracking().Where(r => r.TenantId == tenantId && r.TraineeId == traineeId && ids.Contains(r.TrainingAssessmentId)).ToListAsync(ct)).ToDictionary(r => r.TrainingAssessmentId);

            foreach (var r in rows.OrderByDescending(x => x.A.AssessmentDate))
            {
                var a = r.A; cfgs.TryGetValue(a.Id, out var cfg); var online = cfg != null && cfg.IsPublished && qCount.GetValueOrDefault(a.Id) > 0;
                var at = attempts.FirstOrDefault(x => x.TrainingAssessmentId == a.Id);
                results.TryGetValue(a.Id, out var res);

                if (online)
                {
                    string st = at == null ? (cfg!.OpensOn.HasValue && now < cfg.OpensOn ? "NotOpen" : (cfg.ClosesOn.HasValue && now > cfg.ClosesOn ? "Missed" : (a.Status == TrainingAssessmentStatus.Completed ? "Missed" : "Available")))
                              : at.Status == ExamAttemptStatus.InProgress ? "InProgress" : "Submitted";
                    page.Exams.Add(new TraineeExamItem
                    {
                        AssessmentId = a.Id, Code = a.Code, Title = a.Title, AssessmentType = a.AssessmentType, ProgramName = r.Program, BatchName = r.BatchName, MaxMarks = a.MaxMarks, PassMarks = a.PassMarks,
                        DurationMinutes = cfg!.DurationMinutes, QuestionCount = qCount.GetValueOrDefault(a.Id), OpensOn = cfg.OpensOn, ClosesOn = cfg.ClosesOn, MyStatus = st,
                        Score = st == "Submitted" ? at!.Score : null, Result = st == "Submitted" && at!.Score.HasValue ? (at.Score >= a.PassMarks ? "Pass" : "Fail") : null
                    });
                }

                if (res != null && (res.IsAbsent || res.MarksObtained.HasValue))
                    page.Results.Add(new TraineeResultItem
                    {
                        AssessmentId = a.Id, Title = a.Title, AssessmentType = a.AssessmentType, ProgramName = r.Program, BatchName = r.BatchName, AssessmentDate = a.AssessmentDate, MaxMarks = a.MaxMarks, PassMarks = a.PassMarks,
                        Marks = res.MarksObtained, IsAbsent = res.IsAbsent, Percent = res.MarksObtained.HasValue && a.MaxMarks > 0 ? Math.Round(res.MarksObtained.Value / a.MaxMarks * 100, 1) : null,
                        Result = res.IsAbsent ? TrainingAssessmentResultStatus.Absent : (res.MarksObtained >= a.PassMarks ? TrainingAssessmentResultStatus.Pass : TrainingAssessmentResultStatus.Fail),
                        IsOnline = at != null && at.Status != ExamAttemptStatus.InProgress, Remarks = res.Remarks
                    });
            }
            return page;
        }

        // ------------------------------------------------------------------ taking the exam
        private async Task<List<OnlineExamQuestion>> QuestionsAsync(string tenant, string assessmentId, CancellationToken ct) =>
            await _db.OnlineExamQuestions.AsNoTracking().Where(q => q.TenantId == tenant && q.TrainingAssessmentId == assessmentId).OrderBy(q => q.SortOrder).ThenBy(q => q.CreatedOn).ToListAsync(ct);

        private static Dictionary<string, string> Opts(OnlineExamQuestion q)
        {
            var d = new Dictionary<string, string> { ["A"] = q.OptionA, ["B"] = q.OptionB };
            if (!string.IsNullOrWhiteSpace(q.OptionC)) d["C"] = q.OptionC!;
            if (!string.IsNullOrWhiteSpace(q.OptionD)) d["D"] = q.OptionD!;
            return d;
        }

        public async Task<ExamSession> StartAsync(string traineeId, string tenantId, string userId, string assessmentId, CancellationToken ct = default)
        {
            var (a, c) = await LoadAsync(tenantId, traineeId, assessmentId, ct);
            var qs = await QuestionsAsync(tenantId, a.Id, ct);
            if (qs.Count == 0) throw Err("This exam has no questions yet.");

            var at = await _db.OnlineExamAttempts.FirstOrDefaultAsync(x => x.TenantId == tenantId && x.TrainingAssessmentId == a.Id && x.TraineeId == traineeId, ct);
            if (at != null)
            {
                await ExpireIfNeededAsync(at, a, ct);
                if (at.Status != ExamAttemptStatus.InProgress) throw Err("You have already taken this exam.");
            }
            else
            {
                var now = DateTime.Now;
                if (a.Status == TrainingAssessmentStatus.Completed) throw Err("This assessment is closed.");
                if (c.OpensOn.HasValue && now < c.OpensOn) throw Err($"The exam opens on {c.OpensOn:dd-MMM-yyyy hh:mm tt}.");
                if (c.ClosesOn.HasValue && now > c.ClosesOn) throw Err("The exam window is closed.");
                var deadline = DateTime.UtcNow.AddMinutes(c.DurationMinutes);
                if (c.ClosesOn.HasValue) { var closeUtc = DateTime.UtcNow + (c.ClosesOn.Value - now); if (closeUtc < deadline) deadline = closeUtc; }
                at = new OnlineExamAttempt { Id = new OnlineExamAttempt().GetNewId(), TenantId = tenantId, TrainingAssessmentId = a.Id, TraineeId = traineeId, StartedOn = DateTime.UtcNow, DeadlineOn = deadline,
                    Status = ExamAttemptStatus.InProgress, QuestionCount = qs.Count, CreatedBy = userId, CreatedOn = DateTime.UtcNow };
                _db.OnlineExamAttempts.Add(at);
                await _db.SaveChangesAsync(ct);
            }

            var saved = (await _db.OnlineExamAnswers.AsNoTracking().Where(x => x.TenantId == tenantId && x.OnlineExamAttemptId == at.Id).ToListAsync(ct)).ToDictionary(x => x.OnlineExamQuestionId, x => x.SelectedOption);
            var batch = await _db.TrainingBatches.AsNoTracking().Where(b => b.Id == a.TrainingBatchId).Select(b => b.Name).FirstOrDefaultAsync(ct) ?? "";
            int n = 0;
            return new ExamSession
            {
                AssessmentId = a.Id, Title = a.Title, BatchName = batch, MaxMarks = a.MaxMarks, DurationMinutes = c.DurationMinutes,
                RemainingSeconds = Math.Max(0, (int)(at.DeadlineOn - DateTime.UtcNow).TotalSeconds),
                Questions = qs.Select(q => new ExamQuestionView { Id = q.Id, No = ++n, Text = q.Text, Marks = q.Marks, Options = Opts(q), Selected = saved.GetValueOrDefault(q.Id) }).ToList()
            };
        }

        private async Task<(OnlineExamAttempt At, TrainingAssessment A)> OpenAttemptAsync(string tenant, string traineeId, string assessmentId, CancellationToken ct)
        {
            var (a, _) = await LoadAsync(tenant, traineeId, assessmentId, ct);
            var at = await _db.OnlineExamAttempts.FirstOrDefaultAsync(x => x.TenantId == tenant && x.TrainingAssessmentId == a.Id && x.TraineeId == traineeId, ct) ?? throw Err("Start the exam first.");
            return (at, a);
        }

        private async Task UpsertAnswerAsync(OnlineExamAttempt at, List<OnlineExamQuestion> qs, ExamAnswerRequest req, CancellationToken ct)
        {
            var q = qs.FirstOrDefault(x => x.Id == req.QuestionId) ?? throw Err("Unknown question.");
            var cur = await _db.OnlineExamAnswers.FirstOrDefaultAsync(x => x.TenantId == at.TenantId && x.OnlineExamAttemptId == at.Id && x.OnlineExamQuestionId == q.Id, ct);
            var opt = (req.Option ?? "").Trim().ToUpperInvariant();
            if (opt.Length == 0) { if (cur != null) { cur.IsDeleted = true; } return; }
            if (!Opts(q).ContainsKey(opt)) throw Err("Choose one of the listed options.");
            if (cur == null) _db.OnlineExamAnswers.Add(new OnlineExamAnswer { Id = new OnlineExamAnswer().GetNewId(), TenantId = at.TenantId, OnlineExamAttemptId = at.Id, OnlineExamQuestionId = q.Id, SelectedOption = opt, CreatedBy = at.TraineeId, CreatedOn = DateTime.UtcNow });
            else { cur.SelectedOption = opt; cur.ModifiedOn = DateTime.UtcNow; cur.ModifiedBy = at.TraineeId; }
        }

        public async Task SaveAnswerAsync(string traineeId, string tenantId, string assessmentId, ExamAnswerRequest req, CancellationToken ct = default)
        {
            var (at, a) = await OpenAttemptAsync(tenantId, traineeId, assessmentId, ct);
            if (at.Status != ExamAttemptStatus.InProgress) throw Err("This exam is already submitted.");
            if (DateTime.UtcNow > at.DeadlineOn.AddSeconds(GraceSeconds)) { await ExpireIfNeededAsync(at, a, ct); throw Err("Time is over. Your exam was submitted automatically."); }
            await UpsertAnswerAsync(at, await QuestionsAsync(tenantId, a.Id, ct), req, ct);
            await _db.SaveChangesAsync(ct);
        }

        public async Task<ExamResultView> SubmitAsync(string traineeId, string tenantId, string userId, string assessmentId, ExamSubmitRequest? req, CancellationToken ct = default)
        {
            var (at, a) = await OpenAttemptAsync(tenantId, traineeId, assessmentId, ct);
            if (at.Status == ExamAttemptStatus.InProgress)
            {
                // answers sent with the final submit count only while inside the deadline (+ small grace); later the saved answers decide
                if (req?.Answers != null && DateTime.UtcNow <= at.DeadlineOn.AddSeconds(GraceSeconds))
                {
                    var qs = await QuestionsAsync(tenantId, a.Id, ct);
                    foreach (var x in req.Answers) await UpsertAnswerAsync(at, qs, x, ct);
                    await _db.SaveChangesAsync(ct);
                }
                var late = DateTime.UtcNow > at.DeadlineOn;
                await FinalizeAsync(at, a, late ? ExamAttemptStatus.Expired : ExamAttemptStatus.Submitted, userId, ct);
            }
            return await ResultAsync(traineeId, tenantId, assessmentId, ct);
        }

        public async Task<ExamResultView> ResultAsync(string traineeId, string tenantId, string assessmentId, CancellationToken ct = default)
        {
            var (a, c) = await LoadAsync(tenantId, traineeId, assessmentId, ct);
            var at = await _db.OnlineExamAttempts.FirstOrDefaultAsync(x => x.TenantId == tenantId && x.TrainingAssessmentId == a.Id && x.TraineeId == traineeId, ct) ?? throw Err("You have not taken this exam.");
            await ExpireIfNeededAsync(at, a, ct);
            if (at.Status == ExamAttemptStatus.InProgress) throw Err("The exam is still in progress.");
            var batch = await _db.TrainingBatches.AsNoTracking().Where(b => b.Id == a.TrainingBatchId).Select(b => b.Name).FirstOrDefaultAsync(ct) ?? "";
            var score = at.Score ?? 0;
            var v = new ExamResultView
            {
                AssessmentId = a.Id, Title = a.Title, BatchName = batch, Status = at.Status, SubmittedOn = at.SubmittedOn, MaxMarks = a.MaxMarks, PassMarks = a.PassMarks, Score = score,
                Percent = a.MaxMarks > 0 ? Math.Round(score / a.MaxMarks * 100, 1) : 0, CorrectCount = at.CorrectCount, QuestionCount = at.QuestionCount,
                Result = score >= a.PassMarks ? "Pass" : "Fail", ShowAnswers = c.ShowAnswersAfterSubmit
            };
            if (c.ShowAnswersAfterSubmit)
            {
                var saved = (await _db.OnlineExamAnswers.AsNoTracking().Where(x => x.TenantId == tenantId && x.OnlineExamAttemptId == at.Id).ToListAsync(ct)).ToDictionary(x => x.OnlineExamQuestionId, x => x.SelectedOption);
                int n = 0;
                v.Review = (await QuestionsAsync(tenantId, a.Id, ct)).Select(q => new ExamQuestionView
                {
                    Id = q.Id, No = ++n, Text = q.Text, Marks = q.Marks, Options = Opts(q), Selected = saved.GetValueOrDefault(q.Id), CorrectOption = q.CorrectOption, Explanation = q.Explanation,
                    IsCorrect = saved.TryGetValue(q.Id, out var s) ? s == q.CorrectOption : (bool?)null
                }).ToList();
            }
            return v;
        }
    }
}
