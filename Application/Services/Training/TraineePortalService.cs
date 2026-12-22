using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Application.DTOs.Training;
using Application.Interfaces.Training;
using Domain.Entities;
using Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace Application.Services.Training
{
    public class TraineePortalService : ITraineePortalService
    {
        private readonly ApplicationDbContext _db;
        public TraineePortalService(ApplicationDbContext db) { _db = db; }

        private sealed class SessionRow
        {
            public string Id { get; set; } = "";
            public string TrainingBatchId { get; set; } = "";
            public string Title { get; set; } = "";
            public string? Topic { get; set; }
            public DateTime SessionDate { get; set; }
            public TimeSpan StartTime { get; set; }
            public TimeSpan EndTime { get; set; }
            public string Status { get; set; } = "";
            public string? TrainerId { get; set; }
            public string? TrainingLocationId { get; set; }
        }

        private static InvalidOperationException Err(string m) => new(m);
        private static string Hm(TimeSpan t) => DateTime.Today.Add(t).ToString("hh:mm tt");

        public async Task<string?> ResolveTraineeIdAsync(string userId, string tenantId, CancellationToken ct = default)
        {
            if (string.IsNullOrWhiteSpace(userId) || string.IsNullOrWhiteSpace(tenantId)) return null;
            return await (from m in _db.TraineeUserMappings.AsNoTracking()
                          join u in _db.Users.AsNoTracking() on m.UserId equals u.Id
                          join t in _db.Trainees.AsNoTracking() on m.TraineeId equals t.Id
                          where m.UserId == userId && m.TenantId == tenantId && m.IsActive && u.IsActive && t.TenantId == tenantId
                          select m.TraineeId).FirstOrDefaultAsync(ct);
        }

        public async Task<TraineePortalDashboardDto> DashboardAsync(string userId, string tenantId, CancellationToken ct = default)
        {
            var tid = await ResolveTraineeIdAsync(userId, tenantId, ct)
                ?? throw Err("No active trainee profile is linked to this login. Please contact HR.");
            var today = DateTime.Today;
            var dto = new TraineePortalDashboardDto();

            // ---------------------------------------------------------------- profile
            var t = await _db.Trainees.AsNoTracking().Where(x => x.Id == tid && x.TenantId == tenantId).FirstAsync(ct);
            var p = dto.Profile;
            p.TraineeCode = t.TraineeCode; p.FullName = t.FullName; p.Status = t.Status; p.Email = t.Email; p.Mobile = t.Mobile;
            p.JoiningDate = t.JoiningDate; p.TrainingStartDate = t.TrainingStartDate; p.ExpectedEndDate = t.ExpectedEndDate;
            p.Category = await _db.TrainingCategories.AsNoTracking().Where(x => x.Id == t.TrainingCategoryId).Select(x => x.Name).FirstOrDefaultAsync(ct);
            if (t.TrainingTypeId != null) p.TrainingType = await _db.TrainingTypes.AsNoTracking().Where(x => x.Id == t.TrainingTypeId).Select(x => x.Name).FirstOrDefaultAsync(ct);
            if (t.BranchId != null) p.Branch = await _db.Branches.AsNoTracking().Where(x => x.Id == t.BranchId).Select(x => x.Name).FirstOrDefaultAsync(ct);
            if (t.DepartmentId != null) p.Department = await _db.Departments.AsNoTracking().Where(x => x.Id == t.DepartmentId).Select(x => x.Name).FirstOrDefaultAsync(ct);
            if (t.DesignationId != null) p.Designation = await _db.Designations.AsNoTracking().Where(x => x.Id == t.DesignationId).Select(x => x.Name).FirstOrDefaultAsync(ct);
            if (t.AssignedTrainerId != null) p.Trainer = await _db.TrainingTrainers.AsNoTracking().Where(x => x.Id == t.AssignedTrainerId).Select(x => x.Name).FirstOrDefaultAsync(ct);
            if (t.ReportingManagerId != null)
                p.ReportingManager = await _db.Employees.AsNoTracking().Where(x => x.Id == t.ReportingManagerId)
                    .Select(x => (x.FirstName + " " + (x.LastName ?? "")).Trim()).FirstOrDefaultAsync(ct);

            // ---------------------------------------------------------------- enrolments (this trainee only)
            var enr = await (from bt in _db.TrainingBatchTrainees.AsNoTracking()
                             join b in _db.TrainingBatches.AsNoTracking() on bt.TrainingBatchId equals b.Id
                             join pr in _db.TrainingPrograms.AsNoTracking() on b.TrainingProgramId equals pr.Id
                             where bt.TraineeId == tid && bt.TenantId == tenantId && bt.Status == "Enrolled"
                             orderby b.StartDate descending
                             select new { BatchId = b.Id, b.Code, BatchName = b.Name, ProgramId = pr.Id, ProgramName = pr.Name, b.Status, b.StartDate, b.EndDate, b.TrainerId })
                            .ToListAsync(ct);
            var batchIds = enr.Select(x => x.BatchId).ToList();
            var current = enr.FirstOrDefault(x => x.Status == TrainingBatchStatus.Ongoing) ?? enr.FirstOrDefault(x => x.Status == TrainingBatchStatus.Planned) ?? enr.FirstOrDefault();
            if (current != null) { p.Program = current.ProgramName; p.Batch = current.Code + " - " + current.BatchName; }

            // ---------------------------------------------------------------- sessions + attendance
            var sessions = await _db.TrainingSessions.AsNoTracking()
                .Where(s => batchIds.Contains(s.TrainingBatchId) && s.TenantId == tenantId)
                .Select(s => new SessionRow { Id = s.Id, TrainingBatchId = s.TrainingBatchId, Title = s.Title, Topic = s.Topic, SessionDate = s.SessionDate, StartTime = s.StartTime, EndTime = s.EndTime, Status = s.Status, TrainerId = s.TrainerId, TrainingLocationId = s.TrainingLocationId })
                .ToListAsync(ct);
            var sessionIds = sessions.Select(s => s.Id).ToList();
            var marks = await _db.TrainingAttendances.AsNoTracking()
                .Where(a => a.TraineeId == tid && a.TenantId == tenantId && sessionIds.Contains(a.TrainingSessionId))
                .Select(a => new { a.TrainingSessionId, a.Status }).ToListAsync(ct);
            var markBySession = marks.GroupBy(m => m.TrainingSessionId).ToDictionary(g => g.Key, g => g.First().Status);

            var att = dto.Attendance;
            att.Total = marks.Count;
            att.Present = marks.Count(m => m.Status == TrainingAttendanceStatus.Present);
            att.Late = marks.Count(m => m.Status == "Late");
            att.Absent = marks.Count(m => m.Status == "Absent");
            att.Excused = marks.Count(m => m.Status == "Excused");
            var counted = att.Present + att.Late + att.Absent;
            att.Percent = counted == 0 ? null : Math.Round((decimal)(att.Present + att.Late) * 100m / counted, 1);
            att.Hours = Math.Round(sessions.Where(s => markBySession.TryGetValue(s.Id, out var st) && (st == TrainingAttendanceStatus.Present || st == "Late"))
                .Sum(s => (decimal)(s.EndTime - s.StartTime).TotalHours), 1);

            // ---------------------------------------------------------------- active trainings with progress
            foreach (var e in enr.Where(x => x.Status == TrainingBatchStatus.Ongoing || x.Status == TrainingBatchStatus.Planned))
            {
                var bs = sessions.Where(s => s.TrainingBatchId == e.BatchId && s.Status != TrainingSessionStatus.Cancelled).ToList();
                var done = bs.Count(s => s.Status == TrainingSessionStatus.Completed);
                dto.ActiveTrainings.Add(new TraineePortalTrainingDto
                {
                    BatchCode = e.Code, BatchName = e.BatchName, ProgramName = e.ProgramName, Status = e.Status, StartDate = e.StartDate, EndDate = e.EndDate,
                    SessionsTotal = bs.Count, SessionsCompleted = done,
                    SessionsAttended = bs.Count(s => markBySession.TryGetValue(s.Id, out var st) && (st == TrainingAttendanceStatus.Present || st == "Late")),
                    ProgressPercent = bs.Count == 0 ? 0 : (int)Math.Round(done * 100m / bs.Count)
                });
            }

            // ---------------------------------------------------------------- today / upcoming sessions
            var trainerNames = await _db.TrainingTrainers.AsNoTracking().Where(x => x.TenantId == tenantId).ToDictionaryAsync(x => x.Id, x => x.Name, ct);
            var locNames = await _db.TrainingLocations.AsNoTracking().Where(x => x.TenantId == tenantId).ToDictionaryAsync(x => x.Id, x => x.Name, ct);
            var batchLabel = enr.GroupBy(x => x.BatchId).ToDictionary(g => g.Key, g => g.First().Code);
            var batchTrainer = enr.GroupBy(x => x.BatchId).ToDictionary(g => g.Key, g => g.First().TrainerId);
            TraineePortalSessionDto Map(SessionRow s)
            {
                string? trId = s.TrainerId ?? batchTrainer.GetValueOrDefault(s.TrainingBatchId);
                string? locId = s.TrainingLocationId;
                return new TraineePortalSessionDto
                {
                    Title = s.Title, Topic = s.Topic, Date = s.SessionDate, Start = Hm(s.StartTime), End = Hm(s.EndTime), Status = s.Status,
                    Batch = batchLabel.GetValueOrDefault(s.TrainingBatchId) ?? "",
                    Trainer = trId != null ? trainerNames.GetValueOrDefault(trId) : null,
                    Location = locId != null ? locNames.GetValueOrDefault(locId) : null
                };
            }
            var live = sessions.Where(s => s.Status != TrainingSessionStatus.Cancelled).ToList();
            dto.TodaySessions = live.Where(s => s.SessionDate.Date == today).OrderBy(s => s.StartTime).Select(Map).ToList();
            dto.UpcomingSessions = live.Where(s => s.SessionDate.Date > today && s.Status == TrainingSessionStatus.Scheduled)
                .OrderBy(s => s.SessionDate).ThenBy(s => s.StartTime).Take(5).Select(Map).ToList();
            dto.SessionDates = live.Where(s => s.SessionDate.Date >= today.AddDays(-31) && s.SessionDate.Date <= today.AddDays(62))
                .Select(s => s.SessionDate.Date).Distinct().OrderBy(d => d).ToList();

            // ---------------------------------------------------------------- assessments still to be taken (no result entered yet)
            var allAssessments = await _db.TrainingAssessments.AsNoTracking()
                .Where(a => batchIds.Contains(a.TrainingBatchId) && a.TenantId == tenantId && a.Status != TrainingAssessmentStatus.Cancelled)
                .Select(a => new { a.Id, a.Title, a.AssessmentType, a.TrainingBatchId, a.AssessmentDate, a.MaxMarks, a.PassMarks, a.Status }).ToListAsync(ct);
            var assessIds = allAssessments.Select(a => a.Id).ToList();
            var resulted = await _db.TrainingAssessmentResults.AsNoTracking()
                .Where(r => r.TraineeId == tid && assessIds.Contains(r.TrainingAssessmentId)).Select(r => r.TrainingAssessmentId).ToListAsync(ct);
            dto.AssessmentsTotal = allAssessments.Count;
            dto.AssessmentsDone = allAssessments.Count(a => resulted.Contains(a.Id));
            dto.PendingAssessments = allAssessments.Where(a => a.Status == TrainingAssessmentStatus.Scheduled && !resulted.Contains(a.Id)).OrderBy(a => a.AssessmentDate).Take(5)
                .Select(a => new TraineePortalAssessmentDto
                {
                    Title = a.Title, AssessmentType = a.AssessmentType, Batch = batchLabel.GetValueOrDefault(a.TrainingBatchId) ?? "",
                    Date = a.AssessmentDate, MaxMarks = a.MaxMarks, PassMarks = a.PassMarks
                }).ToList();

            // ---------------------------------------------------------------- materials of the trainee's own programs / batches only
            var programIds = enr.Select(x => x.ProgramId).Distinct().ToList();
            dto.RecentMaterials = await (from m in _db.TrainingMaterials.AsNoTracking()
                                         join pr in _db.TrainingPrograms.AsNoTracking() on m.TrainingProgramId equals pr.Id
                                         where m.TenantId == tenantId && programIds.Contains(m.TrainingProgramId)
                                               && (m.TrainingBatchId == null || batchIds.Contains(m.TrainingBatchId))
                                         orderby m.CreatedOn descending
                                         select new TraineePortalMaterialDto { Title = m.Title, MaterialType = m.MaterialType, Program = pr.Name, ExternalUrl = m.ExternalUrl, UploadedOn = m.CreatedOn })
                                        .Take(5).ToListAsync(ct);

            // ---------------------------------------------------------------- completion / certificates / feedback
            var completed = await _db.TrainingCompletions.AsNoTracking()
                .CountAsync(c => c.TraineeId == tid && c.TenantId == tenantId && c.Status == TrainingCompletionStatus.Completed, ct);
            var certs = await _db.TrainingCertificates.AsNoTracking()
                .CountAsync(c => c.TraineeId == tid && c.TenantId == tenantId && c.Status == TrainingCertificateStatus.Issued, ct);
            var fbDone = await _db.TrainingFeedbacks.AsNoTracking().Where(f => f.TraineeId == tid).Select(f => f.TrainingBatchId).ToListAsync(ct);
            dto.FeedbackPending = enr.Count(x => x.Status == TrainingBatchStatus.Completed && !fbDone.Contains(x.BatchId));

            // assignments that still need the trainee's work: published, still open (or late allowed) and not submitted (a returned one needs re-submission)
            var nowLocal = DateTime.Now;
            var publishedAsg = await _db.TrainingAssignments.AsNoTracking()
                .Where(a => a.TenantId == tenantId && batchIds.Contains(a.TrainingBatchId) && a.Status == AssignmentStatus.Published)
                .Select(a => new { a.Id, a.Title, a.DueDate, a.AllowLateSubmission }).ToListAsync(ct);
            var asgIds = publishedAsg.Select(a => a.Id).ToList();
            var doneAsg = await _db.TrainingAssignmentSubmissions.AsNoTracking()
                .Where(s => s.TenantId == tenantId && s.TraineeId == tid && asgIds.Contains(s.TrainingAssignmentId) && s.Status != AssignmentSubmissionStatus.Returned)
                .Select(s => s.TrainingAssignmentId).ToListAsync(ct);
            var pendingAsg = publishedAsg.Where(a => (a.DueDate >= nowLocal || a.AllowLateSubmission) && !doneAsg.Contains(a.Id)).OrderBy(a => a.DueDate).ToList();
            dto.PendingAssignments = pendingAsg.Count;
            dto.PendingAssignmentItems = pendingAsg.Take(3).Select(a => new TraineePortalPendingAssignmentDto { Id = a.Id, Title = a.Title, DueDate = a.DueDate }).ToList();
            dto.AssignmentsTotal = publishedAsg.Count;
            dto.AssignmentsDone = publishedAsg.Count(a => doneAsg.Contains(a.Id));

            dto.Kpis = new TraineePortalKpiDto
            {
                EnrolledPrograms = enr.Select(x => x.ProgramId).Distinct().Count(),
                ActivePrograms = enr.Where(x => x.Status == TrainingBatchStatus.Ongoing).Select(x => x.ProgramId).Distinct().Count(),
                CompletedPrograms = completed,
                AttendancePercent = att.Percent,
                PendingAssessments = dto.PendingAssessments.Count,
                CertificatesEarned = certs
            };

            // ---------------------------------------------------------------- stipend: read-only, only approved / paid runs
            var line = await (from l in _db.TraineeStipendRunLines.AsNoTracking()
                              join r in _db.TraineeStipendRuns.AsNoTracking() on l.RunId equals r.Id
                              where l.TraineeId == tid && l.TenantId == tenantId && !l.Excluded && (r.Status == "Approved" || r.Status == "Paid")
                              orderby r.PeriodYear descending, r.PeriodMonth descending
                              select new { r.PeriodYear, r.PeriodMonth, RunStatus = r.Status, l.PayableDays, l.AbsentDays, l.GrossAmount, l.DeductionAmount, l.NetAmount, l.PaymentStatus })
                             .FirstOrDefaultAsync(ct);
            if (line != null)
                dto.Stipend = new TraineePortalStipendDto
                {
                    Period = new DateTime(line.PeriodYear, line.PeriodMonth, 1).ToString("MMM yyyy"),
                    PayableDays = line.PayableDays, AbsentDays = line.AbsentDays, Gross = line.GrossAmount, Deductions = line.DeductionAmount,
                    Net = line.NetAmount, RunStatus = line.RunStatus, PaymentStatus = line.PaymentStatus
                };
            return dto;
        }
    }
}
