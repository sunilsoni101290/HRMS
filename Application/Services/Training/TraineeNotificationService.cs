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
    /// Trainee notifications. Instead of changing every module that produces an event, new notifications are derived from the real records
    /// (published assignments / exams, grading, enrollment and attendance decisions, approved stipend, issued certificates, completion decisions) and stored once per
    /// (trainee, SourceKey). The same event can therefore never notify twice, older events are picked up retroactively, and a trainee sees only their own rows.
    /// </summary>
    public class TraineeNotificationService : ITraineeNotificationService
    {
        /// <summary>Only events newer than this many days are turned into notifications.</summary>
        internal const int LookBackDays = 60;
        private readonly ApplicationDbContext _db;
        public TraineeNotificationService(ApplicationDbContext db) { _db = db; }

        private static InvalidOperationException Err(string m) => new(m);

        private sealed record Candidate(string Key, string Category, string Title, string? Message, string? Link, DateTime On);

        private async Task SyncAsync(string traineeId, string tenant, CancellationToken ct)
        {
            var since = DateTime.UtcNow.AddDays(-LookBackDays);
            var c = new List<Candidate>();
            var batchIds = await _db.TrainingBatchTrainees.AsNoTracking().Where(x => x.TenantId == tenant && x.TraineeId == traineeId && x.Status == "Enrolled").Select(x => x.TrainingBatchId).ToListAsync(ct);

            // assignments published to my batches, graded / returned work
            var asg = await _db.TrainingAssignments.AsNoTracking().Where(a => a.TenantId == tenant && batchIds.Contains(a.TrainingBatchId) && a.Status == AssignmentStatus.Published && a.CreatedOn >= since).ToListAsync(ct);
            foreach (var a in asg) c.Add(new($"ASG:{a.Id}", "Assignment", "New assignment: " + a.Title, $"Due {a.DueDate:dd-MMM-yyyy hh:mm tt}.", $"/TraineePortal/Assignments/Detail/{a.Id}", a.CreatedOn));
            var subs = await (from s in _db.TrainingAssignmentSubmissions.AsNoTracking() join a in _db.TrainingAssignments.AsNoTracking() on s.TrainingAssignmentId equals a.Id
                              where s.TenantId == tenant && s.TraineeId == traineeId && s.Status != AssignmentSubmissionStatus.Submitted && s.GradedOn != null && s.GradedOn >= since
                              select new { s.Id, s.Status, s.AttemptCount, s.Marks, s.GradedOn, AId = a.Id, a.Title, a.MaxMarks }).ToListAsync(ct);
            foreach (var s in subs)
                c.Add(new($"ASGR:{s.Id}:{s.Status}:{s.AttemptCount}", "Assignment", s.Status == AssignmentSubmissionStatus.Graded ? "Assignment graded: " + s.Title : "Assignment returned: " + s.Title,
                    s.Status == AssignmentSubmissionStatus.Graded ? $"You scored {s.Marks:0.##} / {s.MaxMarks:0.##}." : "Please read the feedback and submit again.", $"/TraineePortal/Assignments/Detail/{s.AId}", s.GradedOn!.Value));

            // online exams published for my batches
            var exams = await (from cfg in _db.OnlineExamConfigs.AsNoTracking() join a in _db.TrainingAssessments.AsNoTracking() on cfg.TrainingAssessmentId equals a.Id
                               where cfg.TenantId == tenant && cfg.IsPublished && batchIds.Contains(a.TrainingBatchId) && a.Status == TrainingAssessmentStatus.Scheduled && (cfg.ModifiedOn ?? cfg.CreatedOn) >= since
                               select new { a.Id, a.Title, cfg.OpensOn, cfg.ClosesOn, cfg.DurationMinutes, On = cfg.ModifiedOn ?? cfg.CreatedOn }).ToListAsync(ct);
            foreach (var e in exams)
                c.Add(new($"EXAM:{e.Id}", "Exam", "Online exam available: " + e.Title, $"{e.DurationMinutes} minutes" + (e.ClosesOn.HasValue ? $", closes {e.ClosesOn:dd-MMM hh:mm tt}." : "."), "/TraineePortal/Exams", e.On));

            // decisions on my requests
            var enr = await (from r in _db.TraineeEnrollmentRequests.AsNoTracking() join b in _db.TrainingBatches.AsNoTracking() on r.TrainingBatchId equals b.Id
                             where r.TenantId == tenant && r.TraineeId == traineeId && (r.Status == EnrollmentRequestStatus.Approved || r.Status == EnrollmentRequestStatus.Rejected) && r.DecidedOn != null && r.DecidedOn >= since
                             select new { r.Id, r.Status, r.DecisionRemarks, r.DecidedOn, b.Name }).ToListAsync(ct);
            foreach (var r in enr)
                c.Add(new($"ENR:{r.Id}:{r.Status}", "Enrollment", $"Enrollment request {r.Status.ToLowerInvariant()}: {r.Name}", r.DecisionRemarks, "/TraineePortal/Enrollment", r.DecidedOn!.Value));
            var cor = await _db.TraineeAttendanceCorrections.AsNoTracking().Where(r => r.TenantId == tenant && r.TraineeId == traineeId && (r.Status == EnrollmentRequestStatus.Approved || r.Status == EnrollmentRequestStatus.Rejected) && r.DecidedOn != null && r.DecidedOn >= since).ToListAsync(ct);
            foreach (var r in cor)
                c.Add(new($"ATC:{r.Id}:{r.Status}", "Attendance", $"Attendance correction {r.Status.ToLowerInvariant()}", r.DecisionRemarks, "/TraineePortal/Attendance", r.DecidedOn!.Value));

            // completion decisions and certificates
            var cmp = await _db.TrainingCompletions.AsNoTracking().Where(x => x.TenantId == tenant && x.TraineeId == traineeId && x.DecidedOn != null && x.DecidedOn >= since && x.Status != TrainingCompletionStatus.InProgress).ToListAsync(ct);
            foreach (var x in cmp) c.Add(new($"CMP:{x.Id}:{x.Status}", "Completion", "Training completion update: " + x.Status, x.DecisionRemarks, "/TraineePortal/Certification", x.DecidedOn!.Value));
            var certs = await _db.TrainingCertificates.AsNoTracking().Where(x => x.TenantId == tenant && x.TraineeId == traineeId && x.IssuedOn >= since).ToListAsync(ct);
            foreach (var x in certs) c.Add(new($"CERT:{x.Id}:{x.Status}", "Certificate", x.Status == TrainingCertificateStatus.Issued ? "Certificate issued: " + x.ProgramName : "Certificate cancelled: " + x.ProgramName, "Certificate no. " + x.CertificateNumber, "/TraineePortal/Certification", x.IssuedOn));

            // stipend: approved or paid runs
            var stp = await (from l in _db.TraineeStipendRunLines.AsNoTracking() join r in _db.TraineeStipendRuns.AsNoTracking() on l.RunId equals r.Id
                             where l.TenantId == tenant && l.TraineeId == traineeId && !l.Excluded && (r.Status == TraineeStipendRunStatus.Approved || r.Status == TraineeStipendRunStatus.Paid) && (r.PaidOn ?? r.ApprovedOn ?? r.CreatedOn) >= since
                             select new { l.Id, l.NetAmount, l.PeriodYear, l.PeriodMonth, r.Status, On = r.PaidOn ?? r.ApprovedOn ?? r.CreatedOn }).ToListAsync(ct);
            foreach (var s in stp)
                c.Add(new($"STP:{s.Id}:{s.Status}", "Stipend", s.Status == TraineeStipendRunStatus.Paid ? "Stipend paid" : "Stipend approved", $"{new DateTime(s.PeriodYear, Math.Clamp(s.PeriodMonth, 1, 12), 1):MMMM yyyy}: net {s.NetAmount:N2}.", "/TraineePortal/Stipend", s.On));

            if (c.Count == 0) return;
            var keys = c.Select(x => x.Key).ToList();
            var have = (await _db.TraineeNotifications.IgnoreQueryFilters().Where(n => n.TenantId == tenant && n.TraineeId == traineeId && keys.Contains(n.SourceKey)).Select(n => n.SourceKey).ToListAsync(ct)).ToHashSet();
            foreach (var x in c.Where(x => !have.Contains(x.Key)))
                _db.TraineeNotifications.Add(new TraineeNotification
                {
                    Id = new TraineeNotification().GetNewId(), TenantId = tenant, TraineeId = traineeId, Category = x.Category, Title = Trunc(x.Title, 150), Message = x.Message == null ? null : Trunc(x.Message, 500),
                    LinkUrl = x.Link, SourceKey = x.Key, EventOn = x.On, CreatedBy = "system", CreatedOn = DateTime.UtcNow
                });
            try { await _db.SaveChangesAsync(ct); }
            catch (DbUpdateException)
            {
                // a parallel request inserted the same events first: drop ours, the rows already exist
                foreach (var e in _db.ChangeTracker.Entries<TraineeNotification>().Where(e => e.State == EntityState.Added).ToList()) e.State = EntityState.Detached;
            }
        }

        private static string Trunc(string s, int n) => s.Length <= n ? s : s.Substring(0, n);

        public async Task<TraineeNotificationsPage> ListAsync(string traineeId, string tenantId, bool unreadOnly, CancellationToken ct = default)
        {
            await SyncAsync(traineeId, tenantId, ct);
            var q = _db.TraineeNotifications.AsNoTracking().Where(n => n.TenantId == tenantId && n.TraineeId == traineeId);
            var unread = await q.CountAsync(n => !n.IsRead, ct);
            if (unreadOnly) q = q.Where(n => !n.IsRead);
            var items = await q.OrderByDescending(n => n.EventOn).Take(200)
                .Select(n => new TraineeNotificationItem { Id = n.Id, Category = n.Category, Title = n.Title, Message = n.Message, LinkUrl = n.LinkUrl, EventOn = n.EventOn, IsRead = n.IsRead }).ToListAsync(ct);
            return new TraineeNotificationsPage { Items = items, Unread = unread };
        }

        public async Task<int> UnreadCountAsync(string traineeId, string tenantId, CancellationToken ct = default)
        {
            await SyncAsync(traineeId, tenantId, ct);
            return await _db.TraineeNotifications.AsNoTracking().CountAsync(n => n.TenantId == tenantId && n.TraineeId == traineeId && !n.IsRead, ct);
        }

        public async Task MarkReadAsync(string traineeId, string tenantId, string id, CancellationToken ct = default)
        {
            var n = await _db.TraineeNotifications.FirstOrDefaultAsync(x => x.Id == id && x.TenantId == tenantId && x.TraineeId == traineeId, ct) ?? throw Err("Notification not found.");
            if (n.IsRead) return;
            n.IsRead = true; n.ReadOn = DateTime.UtcNow; n.ModifiedBy = traineeId; n.ModifiedOn = DateTime.UtcNow;
            await _db.SaveChangesAsync(ct);
        }

        public async Task MarkAllReadAsync(string traineeId, string tenantId, CancellationToken ct = default)
        {
            var list = await _db.TraineeNotifications.Where(x => x.TenantId == tenantId && x.TraineeId == traineeId && !x.IsRead).ToListAsync(ct);
            foreach (var n in list) { n.IsRead = true; n.ReadOn = DateTime.UtcNow; n.ModifiedBy = traineeId; n.ModifiedOn = DateTime.UtcNow; }
            if (list.Count > 0) await _db.SaveChangesAsync(ct);
        }
    }
}
