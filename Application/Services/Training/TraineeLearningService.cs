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
    /// Trainee Self Service Portal - Phase 3: My Learning, session calendar, attendance and attendance correction requests.
    /// Everything is limited to the batches the signed-in trainee is enrolled in (trainee id comes from the login mapping, tenant scoped).
    /// A correction request never edits attendance - HR approval does.
    /// </summary>
    public class TraineeLearningService : ITraineeLearningService
    {
        /// <summary>A trainee may ask for a correction only for sessions within this many days before today.</summary>
        public const int CorrectionWindowDays = 7;
        private static readonly string[] Requestable = { TrainingAttendanceStatus.Present, TrainingAttendanceStatus.Late, TrainingAttendanceStatus.Excused };

        private readonly ApplicationDbContext _db;
        public TraineeLearningService(ApplicationDbContext db) { _db = db; }

        private static InvalidOperationException Err(string m) => new(m);

        private Task<List<string>> MyBatchIdsAsync(string tenant, string traineeId, CancellationToken ct) =>
            _db.TrainingBatchTrainees.AsNoTracking().Where(x => x.TenantId == tenant && x.TraineeId == traineeId && x.Status == "Enrolled")
                .Select(x => x.TrainingBatchId).Distinct().ToListAsync(ct);

        public static LearningAttendanceSummary Summarize(IEnumerable<LearningSessionItem> sessions)
        {
            var today = DateTime.Today;
            var s = new LearningAttendanceSummary();
            foreach (var x in sessions.Where(x => x.Date.Date <= today && x.Status != TrainingSessionStatus.Cancelled))
            {
                s.Total++;
                switch (x.AttendanceStatus)
                {
                    case TrainingAttendanceStatus.Present: s.Present++; break;
                    case TrainingAttendanceStatus.Late: s.Late++; break;
                    case TrainingAttendanceStatus.Excused: s.Excused++; break;
                    case TrainingAttendanceStatus.Absent: s.Absent++; break;
                    default: s.NotMarked++; break;
                }
            }
            int den = s.Present + s.Late + s.Absent;
            s.Percent = den > 0 ? Math.Round((s.Present + s.Late) * 100m / den, 1) : null;
            return s;
        }

        private async Task<List<LearningSessionItem>> SessionsAsync(string tenant, string traineeId, List<string> batchIds, DateTime? fromDate, DateTime? toExclusive, CancellationToken ct)
        {
            if (batchIds.Count == 0) return new();
            var q = _db.TrainingSessions.AsNoTracking().Where(s => s.TenantId == tenant && batchIds.Contains(s.TrainingBatchId));
            if (fromDate.HasValue) { var f = fromDate.Value.Date; q = q.Where(s => s.SessionDate >= f); }
            if (toExclusive.HasValue) { var t = toExclusive.Value.Date; q = q.Where(s => s.SessionDate < t); }
            var rows = await (from s in q
                              join b in _db.TrainingBatches.AsNoTracking() on s.TrainingBatchId equals b.Id
                              join p in _db.TrainingPrograms.AsNoTracking() on b.TrainingProgramId equals p.Id
                              orderby s.SessionDate, s.StartTime
                              select new { S = s, BatchName = b.Name, Program = p.Name, BatchTrainer = b.TrainerId, BatchLoc = b.TrainingLocationId }).ToListAsync(ct);
            var ids = rows.Select(r => r.S.Id).ToList();
            var att = (await _db.TrainingAttendances.AsNoTracking().Where(a => a.TenantId == tenant && a.TraineeId == traineeId && ids.Contains(a.TrainingSessionId))
                    .Select(a => new { a.TrainingSessionId, a.Status, a.Remarks }).ToListAsync(ct))
                .GroupBy(a => a.TrainingSessionId).ToDictionary(g => g.Key, g => g.First());
            var pending = (await _db.TraineeAttendanceCorrections.AsNoTracking().Where(c => c.TenantId == tenant && c.TraineeId == traineeId && c.Status == EnrollmentRequestStatus.Pending && ids.Contains(c.TrainingSessionId))
                    .Select(c => c.TrainingSessionId).ToListAsync(ct)).ToHashSet();
            var trainers = await _db.TrainingTrainers.AsNoTracking().Where(x => x.TenantId == tenant).ToDictionaryAsync(x => x.Id, x => x.Name, ct);
            var locs = await _db.TrainingLocations.AsNoTracking().Where(x => x.TenantId == tenant).ToDictionaryAsync(x => x.Id, x => x.Name, ct);

            var today = DateTime.Today;
            return rows.Select(r =>
            {
                att.TryGetValue(r.S.Id, out var a);
                var tid = r.S.TrainerId ?? r.BatchTrainer; var lid = r.S.TrainingLocationId ?? r.BatchLoc;
                bool isPending = pending.Contains(r.S.Id);
                var d = r.S.SessionDate.Date;
                return new LearningSessionItem
                {
                    SessionId = r.S.Id, BatchId = r.S.TrainingBatchId, BatchName = r.BatchName, ProgramName = r.Program, Code = r.S.Code, Title = r.S.Title, Topic = r.S.Topic,
                    Date = d, StartTime = r.S.StartTime, EndTime = r.S.EndTime, Status = r.S.Status,
                    Trainer = tid == null ? null : trainers.GetValueOrDefault(tid), Location = lid == null ? null : locs.GetValueOrDefault(lid),
                    AttendanceStatus = a?.Status, AttendanceRemarks = a?.Remarks, CorrectionPending = isPending,
                    CanRequestCorrection = !isPending && r.S.Status != TrainingSessionStatus.Cancelled && d <= today && d >= today.AddDays(-CorrectionWindowDays) && a?.Status != TrainingAttendanceStatus.Present
                };
            }).ToList();
        }

        private async Task<List<LearningBatchItem>> BatchItemsAsync(string tenant, string traineeId, List<string> batchIds, CancellationToken ct)
        {
            if (batchIds.Count == 0) return new();
            var batches = await (from b in _db.TrainingBatches.AsNoTracking()
                                 join p in _db.TrainingPrograms.AsNoTracking() on b.TrainingProgramId equals p.Id
                                 where b.TenantId == tenant && batchIds.Contains(b.Id)
                                 orderby b.StartDate descending
                                 select new { B = b, Program = p.Name }).ToListAsync(ct);
            var sessions = await SessionsAsync(tenant, traineeId, batchIds, null, null, ct);
            var trainers = await _db.TrainingTrainers.AsNoTracking().Where(x => x.TenantId == tenant).ToDictionaryAsync(x => x.Id, x => x.Name, ct);
            var locs = await _db.TrainingLocations.AsNoTracking().Where(x => x.TenantId == tenant).ToDictionaryAsync(x => x.Id, x => x.Name, ct);
            return batches.Select(x =>
            {
                var ss = sessions.Where(s => s.BatchId == x.B.Id).ToList();
                int live = ss.Count(s => s.Status != TrainingSessionStatus.Cancelled);
                int done = ss.Count(s => s.Status == TrainingSessionStatus.Completed);
                return new LearningBatchItem
                {
                    BatchId = x.B.Id, Code = x.B.Code, Name = x.B.Name, ProgramId = x.B.TrainingProgramId, ProgramName = x.Program, Status = x.B.Status,
                    StartDate = x.B.StartDate, EndDate = x.B.EndDate, Trainer = x.B.TrainerId == null ? null : trainers.GetValueOrDefault(x.B.TrainerId),
                    Location = x.B.TrainingLocationId == null ? null : locs.GetValueOrDefault(x.B.TrainingLocationId),
                    TotalSessions = live, CompletedSessions = done, ProgressPercent = live == 0 ? 0 : (int)Math.Round(done * 100.0 / live),
                    AttendancePercent = Summarize(ss).Percent
                };
            }).ToList();
        }

        public async Task<List<LearningBatchItem>> MyBatchesAsync(string traineeId, string tenantId, CancellationToken ct = default) =>
            await BatchItemsAsync(tenantId, traineeId, await MyBatchIdsAsync(tenantId, traineeId, ct), ct);

        public async Task<LearningBatchDetailDto> BatchDetailAsync(string traineeId, string tenantId, string batchId, CancellationToken ct = default)
        {
            var mine = await MyBatchIdsAsync(tenantId, traineeId, ct);
            if (string.IsNullOrEmpty(batchId) || !mine.Contains(batchId)) throw Err("Batch not found.");
            var one = new List<string> { batchId };
            var sessions = await SessionsAsync(tenantId, traineeId, one, null, null, ct);
            return new LearningBatchDetailDto { Batch = (await BatchItemsAsync(tenantId, traineeId, one, ct)).Single(), Sessions = sessions, Attendance = Summarize(sessions) };
        }

        public async Task<LearningCalendarDto> CalendarAsync(string traineeId, string tenantId, int year, int month, CancellationToken ct = default)
        {
            if (year < 2000 || year > 2100 || month < 1 || month > 12) { year = DateTime.Today.Year; month = DateTime.Today.Month; }
            var first = new DateTime(year, month, 1);
            var sessions = await SessionsAsync(tenantId, traineeId, await MyBatchIdsAsync(tenantId, traineeId, ct), first, first.AddMonths(1), ct);
            return new LearningCalendarDto { Year = year, Month = month, Sessions = sessions };
        }

        public async Task<LearningAttendancePageDto> AttendanceAsync(string traineeId, string tenantId, string? batchId, DateTime? from, DateTime? to, CancellationToken ct = default)
        {
            var today = DateTime.Today;
            var f = (from ?? today.AddDays(-60)).Date; var t = (to ?? today).Date;
            if (t < f) (f, t) = (t, f);
            if (t > today) t = today;
            var mine = await MyBatchIdsAsync(tenantId, traineeId, ct);
            var ids = string.IsNullOrEmpty(batchId) ? mine : mine.Where(x => x == batchId).ToList();
            var rows = (await SessionsAsync(tenantId, traineeId, ids, f, t.AddDays(1), ct)).Where(s => s.Status != TrainingSessionStatus.Cancelled).OrderByDescending(s => s.Date).ThenByDescending(s => s.StartTime).ToList();
            return new LearningAttendancePageDto
            {
                From = f, To = t, CorrectionWindowDays = CorrectionWindowDays, Rows = rows, Summary = Summarize(rows),
                Batches = await BatchItemsAsync(tenantId, traineeId, mine, ct),
                Corrections = await CorrectionQueries.LoadAsync(_db, tenantId, traineeId, null, null, null, ct)
            };
        }

        public async Task<string> RequestCorrectionAsync(string traineeId, string tenantId, string userId, AttendanceCorrectionCreate req, CancellationToken ct = default)
        {
            if (req == null || string.IsNullOrWhiteSpace(req.SessionId)) throw Err("Select a session.");
            var status = Requestable.FirstOrDefault(x => x == req.RequestedStatus) ?? throw Err("Choose Present, Late or Excused.");
            var reason = (req.Reason ?? "").Trim();
            if (reason.Length < 5) throw Err("Enter the reason for the correction (at least 5 characters).");
            if (reason.Length > 500) throw Err("The reason is too long (maximum 500 characters).");

            var s = await _db.TrainingSessions.AsNoTracking().FirstOrDefaultAsync(x => x.Id == req.SessionId && x.TenantId == tenantId, ct) ?? throw Err("Session not found.");
            if (!(await MyBatchIdsAsync(tenantId, traineeId, ct)).Contains(s.TrainingBatchId)) throw Err("Session not found.");
            var today = DateTime.Today; var d = s.SessionDate.Date;
            if (s.Status == TrainingSessionStatus.Cancelled) throw Err("This session was cancelled.");
            if (d > today) throw Err("This session has not happened yet.");
            if (d < today.AddDays(-CorrectionWindowDays)) throw Err($"Corrections can be requested only within {CorrectionWindowDays} days of the session. Please contact HR.");

            var cur = await _db.TrainingAttendances.AsNoTracking().Where(a => a.TenantId == tenantId && a.TraineeId == traineeId && a.TrainingSessionId == s.Id).Select(a => a.Status).FirstOrDefaultAsync(ct);
            if (cur == status) throw Err($"Your attendance is already marked {status}.");
            if (await _db.TraineeAttendanceCorrections.AnyAsync(c => c.TenantId == tenantId && c.TraineeId == traineeId && c.TrainingSessionId == s.Id && c.Status == EnrollmentRequestStatus.Pending, ct))
                throw Err("You already have a pending correction request for this session.");

            var c = new TraineeAttendanceCorrection { Id = new TraineeAttendanceCorrection().GetNewId(), TenantId = tenantId, TraineeId = traineeId, TrainingSessionId = s.Id,
                CurrentStatus = cur ?? "Not marked", RequestedStatus = status, Reason = reason, RequestedOn = DateTime.UtcNow, Status = EnrollmentRequestStatus.Pending, CreatedBy = userId, CreatedOn = DateTime.UtcNow };
            _db.TraineeAttendanceCorrections.Add(c);
            _db.TrainingAuditLogs.Add(new TrainingAuditLog { Id = new TrainingAuditLog().GetNewId(), TenantId = tenantId, EntityType = "AttendanceCorrection", EntityId = c.Id, Action = "Requested",
                Summary = $"Trainee asked to change {c.CurrentStatus} to {status} for session {s.Code}", ActionBy = userId, ActionOn = DateTime.UtcNow, CreatedBy = userId, CreatedOn = DateTime.UtcNow });
            await _db.SaveChangesAsync(ct);
            return c.Id;
        }

        public async Task CancelCorrectionAsync(string traineeId, string tenantId, string userId, string correctionId, CancellationToken ct = default)
        {
            var c = await _db.TraineeAttendanceCorrections.FirstOrDefaultAsync(x => x.Id == correctionId && x.TenantId == tenantId && x.TraineeId == traineeId, ct) ?? throw Err("Request not found.");
            if (c.Status != EnrollmentRequestStatus.Pending) throw Err($"Only a pending request can be cancelled (this one is {c.Status}).");
            c.Status = EnrollmentRequestStatus.Cancelled; c.DecidedBy = userId; c.DecidedOn = DateTime.UtcNow; c.ModifiedBy = userId; c.ModifiedOn = DateTime.UtcNow;
            _db.TrainingAuditLogs.Add(new TrainingAuditLog { Id = new TrainingAuditLog().GetNewId(), TenantId = tenantId, EntityType = "AttendanceCorrection", EntityId = c.Id, Action = "Cancelled",
                Summary = "Trainee cancelled the correction request", ActionBy = userId, ActionOn = DateTime.UtcNow, CreatedBy = userId, CreatedOn = DateTime.UtcNow });
            await _db.SaveChangesAsync(ct);
        }
    }

    internal static class CorrectionQueries
    {
        internal static async Task<List<AttendanceCorrectionItem>> LoadAsync(ApplicationDbContext db, string tenant, string? traineeId, string? status, string? search, List<string>? branchIds, CancellationToken ct, int take = 500)
        {
            var q = from c in db.TraineeAttendanceCorrections.AsNoTracking()
                    join t in db.Trainees.AsNoTracking() on c.TraineeId equals t.Id
                    join s in db.TrainingSessions.AsNoTracking() on c.TrainingSessionId equals s.Id
                    join b in db.TrainingBatches.AsNoTracking() on s.TrainingBatchId equals b.Id
                    join p in db.TrainingPrograms.AsNoTracking() on b.TrainingProgramId equals p.Id
                    where c.TenantId == tenant
                    select new { c, t.TraineeCode, t.FullName, t.BranchId, s.Title, s.SessionDate, BCode = b.Code, Program = p.Name };
            if (!string.IsNullOrEmpty(traineeId)) q = q.Where(x => x.c.TraineeId == traineeId);
            if (!string.IsNullOrWhiteSpace(status)) { var st = status.Trim(); q = q.Where(x => x.c.Status == st); }
            if (branchIds != null) q = q.Where(x => x.BranchId != null && branchIds.Contains(x.BranchId));
            if (!string.IsNullOrWhiteSpace(search)) { var s2 = search.Trim(); q = q.Where(x => x.TraineeCode.Contains(s2) || x.FullName.Contains(s2) || x.BCode.Contains(s2) || x.Title.Contains(s2)); }
            var rows = await q.OrderByDescending(x => x.c.RequestedOn).Take(take).ToListAsync(ct);
            var branchNames = await db.Branches.AsNoTracking().ToDictionaryAsync(x => x.Id, x => x.Name, ct);
            return rows.Select(x => new AttendanceCorrectionItem
            {
                Id = x.c.Id, TraineeId = x.c.TraineeId, TraineeCode = x.TraineeCode, TraineeName = x.FullName, Branch = x.BranchId == null ? null : branchNames.GetValueOrDefault(x.BranchId),
                SessionId = x.c.TrainingSessionId, SessionTitle = x.Title, SessionDate = x.SessionDate.Date, BatchCode = x.BCode, ProgramName = x.Program,
                CurrentStatus = x.c.CurrentStatus, RequestedStatus = x.c.RequestedStatus, Reason = x.c.Reason, RequestedOn = x.c.RequestedOn, Status = x.c.Status,
                DecidedOn = x.c.DecidedOn, DecisionRemarks = x.c.DecisionRemarks
            }).ToList();
        }
    }
}
