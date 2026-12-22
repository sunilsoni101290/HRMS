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
using Microsoft.EntityFrameworkCore;

namespace Application.Services.Training
{
    /// <summary>
    /// Phase 6 - dashboard + reports. Read-only, every number comes from the database, tenant + branch scoped.
    /// Stipend / cost data is only produced when the controller says the caller holds the stipend permission.
    /// </summary>
    public class TrainingReportService : ITrainingReportService
    {
        private const int RowCap = 5000;
        private static readonly string[] ActiveStatuses = { TraineeStatus.InTraining, TraineeStatus.Extended };
        private static readonly string[] CountedRun = { TraineeStipendRunStatus.Approved, TraineeStipendRunStatus.Paid };

        private static readonly (string Key, string Name, bool Restricted)[] Types =
        {
            ("trainee-register", "Trainee Register", false), ("trainee-joining", "Trainee Joining Report", false), ("active-trainees", "Active Trainee Report", false),
            ("training-history", "Training History (status changes)", false), ("attendance", "Training Attendance", false), ("batch-progress", "Batch-wise Progress", false),
            ("trainer-wise", "Trainer-wise Report", false), ("assessment-results", "Assessment Results", false), ("pass-fail", "Pass / Fail Report", false),
            ("completion", "Training Completion Report", false), ("certification", "Certification Register", false), ("department-wise", "Department-wise Training", false),
            ("skill-matrix", "Skill Matrix", false), ("effectiveness", "Training Effectiveness Report", false),
            ("stipend-register", "Monthly Stipend Register", true), ("training-cost", "Training Cost Report (stipend)", true)
        };

        private readonly ApplicationDbContext _db;
        private readonly IBranchEmployeeService _branchScope;
        public TrainingReportService(ApplicationDbContext db, IBranchEmployeeService branchScope) { _db = db; _branchScope = branchScope; }

        private static InvalidOperationException Err(string m) => new(m);
        private static string Dt(DateTime? d) => d.HasValue ? d.Value.ToString("dd-MMM-yyyy") : "";
        private static string N(decimal v) => v.ToString("0.00");
        private static decimal Pct(decimal a, decimal b) => b > 0 ? Math.Round(a * 100m / b, 1) : 0;

        private async Task<(string Tenant, BranchAccessScope Scope)> ScopeAsync(ClaimsPrincipal u, CancellationToken ct)
        {
            var scope = await _branchScope.GetScopeAsync(u, ct);
            var tenant = !string.IsNullOrEmpty(scope.TenantId) ? scope.TenantId : (u.FindFirst("TenantId")?.Value ?? "");
            if (string.IsNullOrEmpty(tenant)) throw new UnauthorizedAccessException("Session expired.");
            return (tenant, scope);
        }

        private IQueryable<Trainee> Trainees(string tenant, BranchAccessScope scope)
        {
            var q = _db.Trainees.AsNoTracking().Where(x => x.TenantId == tenant);
            if (!scope.AllBranches) { var ids = scope.BranchIds.ToList(); q = q.Where(x => x.BranchId != null && ids.Contains(x.BranchId)); }
            return q;
        }

        private IQueryable<TrainingBatch> Batches(string tenant, BranchAccessScope scope)
        {
            var q = _db.TrainingBatches.AsNoTracking().Where(x => x.TenantId == tenant);
            if (!scope.AllBranches) { var ids = scope.BranchIds.ToList(); q = q.Where(x => ids.Contains(x.BranchId)); }
            return q;
        }

        // ================================================================== dashboard
        public async Task<TrainingDashboardDto> DashboardAsync(ClaimsPrincipal user, bool includeStipend, CancellationToken ct = default)
        {
            var (tenant, scope) = await ScopeAsync(user, ct);
            var today = DateTime.Today; var tomorrow = today.AddDays(1);
            var tr = Trainees(tenant, scope);
            var bt = Batches(tenant, scope);
            var d = new TrainingDashboardDto { GeneratedOn = DateTime.Now, StipendVisible = includeStipend };

            d.TotalTrainees = await tr.CountAsync(ct);
            d.ActiveTrainees = await tr.CountAsync(t => t.Status == TraineeStatus.InTraining || t.Status == TraineeStatus.Extended, ct);
            d.CompletedTrainees = await tr.CountAsync(t => t.Status == TraineeStatus.Completed || t.Status == TraineeStatus.Converted, ct);
            d.DiscontinuedTrainees = await tr.CountAsync(t => t.Status == TraineeStatus.Discontinued, ct);
            d.TotalPrograms = await _db.TrainingPrograms.CountAsync(p => p.TenantId == tenant, ct);
            d.ActiveBatches = await bt.CountAsync(b => b.Status == TrainingBatchStatus.Ongoing, ct);
            d.UpcomingBatches = await bt.CountAsync(b => b.Status == TrainingBatchStatus.Planned && b.StartDate >= today, ct);
            var batchIds = bt.Select(b => b.Id);
            d.PendingAssessments = await _db.TrainingAssessments.AsNoTracking().CountAsync(a => a.TenantId == tenant && a.Status == TrainingAssessmentStatus.Scheduled && batchIds.Contains(a.TrainingBatchId), ct);

            var traineeIds = tr.Select(t => t.Id);
            var certified = _db.TrainingCertificates.Where(c => c.TenantId == tenant && c.Status == TrainingCertificateStatus.Issued).Select(c => c.TrainingCompletionId);
            var pendingCert = _db.TrainingCompletions.AsNoTracking().Where(c => c.TenantId == tenant && c.Status == TrainingCompletionStatus.Completed && traineeIds.Contains(c.TraineeId) && !certified.Contains(c.Id));
            d.CertificatesPending = await pendingCert.CountAsync(ct);

            // ---- monthly statistics (last 6 months)
            var start = new DateTime(today.Year, today.Month, 1).AddMonths(-5);
            var reg = await tr.Where(t => t.JoiningDate >= start).Select(t => t.JoiningDate).ToListAsync(ct);
            var done = await _db.TrainingCompletions.AsNoTracking().Where(c => c.TenantId == tenant && c.Status == TrainingCompletionStatus.Completed && c.CompletionDate >= start && traineeIds.Contains(c.TraineeId))
                .Select(c => c.CompletionDate!.Value).ToListAsync(ct);
            for (int i = 0; i < 6; i++)
            {
                var m = start.AddMonths(i);
                d.MonthlyStats.Add(new DashChartPoint { Label = m.ToString("MMM yy"), Value = reg.Count(x => x.Year == m.Year && x.Month == m.Month), Value2 = done.Count(x => x.Year == m.Year && x.Month == m.Month) });
            }

            // ---- department-wise
            var dep = await tr.GroupBy(t => t.Department != null ? t.Department.Name : "Unassigned").Select(g => new { g.Key, C = g.Count() }).OrderByDescending(x => x.C).Take(10).ToListAsync(ct);
            d.DepartmentWise = dep.Select(x => new DashChartPoint { Label = x.Key, Value = x.C }).ToList();

            // ---- batch progress (ongoing + planned)
            var live = await bt.Where(b => b.Status == TrainingBatchStatus.Ongoing || b.Status == TrainingBatchStatus.Planned).OrderBy(b => b.StartDate).Take(8).Select(b => new { b.Id, b.Name }).ToListAsync(ct);
            var liveIds = live.Select(x => x.Id).ToList();
            var sess = await _db.TrainingSessions.AsNoTracking().Where(s => liveIds.Contains(s.TrainingBatchId) && s.Status != TrainingSessionStatus.Cancelled).Select(s => new { s.TrainingBatchId, s.Status }).ToListAsync(ct);
            d.BatchProgress = live.Select(b => { var s = sess.Where(x => x.TrainingBatchId == b.Id).ToList(); return new DashChartPoint { Label = b.Name, Value = Pct(s.Count(x => x.Status == TrainingSessionStatus.Completed), s.Count) }; }).ToList();

            // ---- completion outcome
            var statusCounts = await tr.GroupBy(t => t.Status).Select(g => new { g.Key, C = g.Count() }).ToListAsync(ct);
            int Cnt(params string[] k) => statusCounts.Where(x => k.Contains(x.Key)).Sum(x => x.C);
            d.CompletionRate = new List<DashChartPoint>
            {
                new() { Label = "Completed", Value = Cnt(TraineeStatus.Completed, TraineeStatus.Converted) }, new() { Label = "In training", Value = Cnt(TraineeStatus.InTraining, TraineeStatus.Extended, TraineeStatus.OnHold, TraineeStatus.Registered) },
                new() { Label = "Failed", Value = Cnt(TraineeStatus.Failed) }, new() { Label = "Discontinued", Value = Cnt(TraineeStatus.Discontinued) }
            };

            // ---- attendance by mark
            var att = await (from a in _db.TrainingAttendances.AsNoTracking() join s in _db.TrainingSessions on a.TrainingSessionId equals s.Id
                             where a.TenantId == tenant && traineeIds.Contains(a.TraineeId) && s.SessionDate >= start group a by a.Status into g select new { g.Key, C = g.Count() }).ToListAsync(ct);
            d.Attendance = att.OrderBy(x => x.Key).Select(x => new DashChartPoint { Label = x.Key, Value = x.C }).ToList();

            // ---- pass / fail across all completed assessments in scope
            var res = await (from r in _db.TrainingAssessmentResults.AsNoTracking() join a in _db.TrainingAssessments on r.TrainingAssessmentId equals a.Id
                             where r.TenantId == tenant && a.Status == TrainingAssessmentStatus.Completed && batchIds.Contains(a.TrainingBatchId)
                             select new { r.IsAbsent, r.MarksObtained, a.PassMarks }).ToListAsync(ct);
            d.PassFail = new List<DashChartPoint>
            {
                new() { Label = "Pass", Value = res.Count(x => !x.IsAbsent && x.MarksObtained >= x.PassMarks) },
                new() { Label = "Fail", Value = res.Count(x => !x.IsAbsent && x.MarksObtained < x.PassMarks) },
                new() { Label = "Absent", Value = res.Count(x => x.IsAbsent) }
            };

            // ---- stipend (restricted)
            if (includeStipend)
            {
                var runs = await _db.TraineeStipendRuns.AsNoTracking().Where(r => r.TenantId == tenant && CountedRun.Contains(r.Status) && (r.PeriodYear * 12 + r.PeriodMonth) >= (start.Year * 12 + start.Month))
                    .Select(r => new { r.PeriodYear, r.PeriodMonth, r.TotalNet }).ToListAsync(ct);
                for (int i = 0; i < 6; i++)
                {
                    var m = start.AddMonths(i);
                    d.Expense.Add(new DashChartPoint { Label = m.ToString("MMM yy"), Value = runs.Where(r => r.PeriodYear == m.Year && r.PeriodMonth == m.Month).Sum(r => r.TotalNet) });
                }
                d.MonthlyStipendExpense = d.Expense.Last().Value;
            }

            // ---- tables
            var ts = await (from s in _db.TrainingSessions.AsNoTracking() join b in bt on s.TrainingBatchId equals b.Id
                            where s.TenantId == tenant && s.SessionDate >= today && s.SessionDate < tomorrow && s.Status != TrainingSessionStatus.Cancelled orderby s.StartTime
                            select new { s.Title, Batch = b.Name, s.StartTime, s.EndTime, s.Status, s.SessionDate }).Take(15).ToListAsync(ct);
            d.TodaySessions = ts.Select(s => new DashRow { Title = s.Title, Sub = s.Batch, Meta = $"{s.StartTime:hh\\:mm} - {s.EndTime:hh\\:mm} · {s.Status}", On = s.SessionDate }).ToList();

            var up = await bt.Where(b => b.Status == TrainingBatchStatus.Planned && b.StartDate >= today).OrderBy(b => b.StartDate).Take(8).Select(b => new { b.Name, Program = b.TrainingProgram!.Name, b.StartDate }).ToListAsync(ct);
            d.UpcomingTraining = up.Select(b => new DashRow { Title = b.Name, Sub = b.Program, On = b.StartDate }).ToList();

            var rec = await tr.OrderByDescending(t => t.CreatedOn).Take(8).Select(t => new { t.Id, t.FullName, t.TraineeCode, t.Status, t.JoiningDate }).ToListAsync(ct);
            d.RecentTrainees = rec.Select(t => new DashRow { Title = t.FullName, Sub = t.TraineeCode, Meta = t.Status, On = t.JoiningDate, Link = t.Id }).ToList();

            var pa = await _db.TrainingAssessments.AsNoTracking().Where(a => a.TenantId == tenant && a.Status == TrainingAssessmentStatus.Scheduled && batchIds.Contains(a.TrainingBatchId)).OrderBy(a => a.AssessmentDate).Take(8)
                .Select(a => new { a.Title, Batch = a.TrainingBatch!.Name, a.AssessmentType, a.AssessmentDate }).ToListAsync(ct);
            d.PendingAssessmentRows = pa.Select(a => new DashRow { Title = a.Title, Sub = a.Batch, Meta = a.AssessmentType, On = a.AssessmentDate }).ToList();

            var pc = await pendingCert.OrderBy(c => c.CompletionDate).Take(8).Select(c => new { c.Trainee!.FullName, c.Trainee.TraineeCode, c.CompletionDate }).ToListAsync(ct);
            d.CertificatesToIssue = pc.Select(c => new DashRow { Title = c.FullName, Sub = c.TraineeCode, On = c.CompletionDate }).ToList();

            // pending approvals: completions ready for HR decision, conversions awaiting link, draft stipend runs (stipend permission only)
            var ready = await _db.TrainingCompletions.AsNoTracking().Where(c => c.TenantId == tenant && (c.Status == TrainingCompletionStatus.InProgress || c.Status == TrainingCompletionStatus.Extended)
                    && c.TrainerApproved && c.AttendanceMet && c.SessionsMet && c.AssessmentMet && c.PracticalMet && traineeIds.Contains(c.TraineeId))
                .OrderBy(c => c.TrainerApprovedOn).Take(6).Select(c => new { c.Trainee!.FullName, c.Trainee.TraineeCode, c.TrainerApprovedOn }).ToListAsync(ct);
            d.PendingApprovals.AddRange(ready.Select(c => new DashRow { Title = c.FullName, Sub = c.TraineeCode, Meta = "Completion - awaiting HR decision", On = c.TrainerApprovedOn }));
            var conv = await _db.TrainingConversions.AsNoTracking().Where(c => c.TenantId == tenant && c.Status == TrainingConversionStatus.Initiated && traineeIds.Contains(c.TraineeId))
                .OrderBy(c => c.CreatedOn).Take(6).Select(c => new { c.Trainee!.FullName, c.Trainee.TraineeCode, c.CreatedOn }).ToListAsync(ct);
            d.PendingApprovals.AddRange(conv.Select(c => new DashRow { Title = c.FullName, Sub = c.TraineeCode, Meta = "Conversion - employee not linked yet", On = c.CreatedOn }));
            // trainee self-service work that is waiting for staff: enrollment requests, attendance corrections, submissions to grade
            var pendEnr = await _db.TraineeEnrollmentRequests.AsNoTracking().CountAsync(r => r.TenantId == tenant && r.Status == EnrollmentRequestStatus.Pending && traineeIds.Contains(r.TraineeId), ct);
            if (pendEnr > 0) d.PendingApprovals.Add(new DashRow { Title = pendEnr + " enrollment request(s)", Sub = "Trainee Portal", Meta = "Awaiting HR approval - Trainee > Enrollment Requests", Link = "/TraineeEnrollmentRequests" });
            var pendCor = await _db.TraineeAttendanceCorrections.AsNoTracking().CountAsync(r => r.TenantId == tenant && r.Status == EnrollmentRequestStatus.Pending && traineeIds.Contains(r.TraineeId), ct);
            if (pendCor > 0) d.PendingApprovals.Add(new DashRow { Title = pendCor + " attendance correction(s)", Sub = "Trainee Portal", Meta = "Awaiting review - Attendance Corrections", Link = "/TraineeAttendanceCorrections" });
            var toGrade = await _db.TrainingAssignmentSubmissions.AsNoTracking().CountAsync(s => s.TenantId == tenant && s.Status == AssignmentSubmissionStatus.Submitted && traineeIds.Contains(s.TraineeId), ct);
            if (toGrade > 0) d.PendingApprovals.Add(new DashRow { Title = toGrade + " assignment submission(s)", Sub = "Trainee Portal", Meta = "Waiting to be graded - Training Assignments", Link = "/TrainingAssignment" });
            if (includeStipend)
            {
                var drafts = await _db.TraineeStipendRuns.AsNoTracking().Where(r => r.TenantId == tenant && r.Status == TraineeStipendRunStatus.Draft).OrderBy(r => r.CreatedOn).Take(6).Select(r => new { r.RunNumber, r.PeriodMonth, r.PeriodYear, r.CreatedOn }).ToListAsync(ct);
                d.PendingApprovals.AddRange(drafts.Select(r => new DashRow { Title = r.RunNumber, Sub = $"{r.PeriodMonth:00}/{r.PeriodYear}", Meta = "Stipend run - draft", On = r.CreatedOn }));
            }
            return d;
        }

        // ================================================================== reports
        public async Task<ReportLookups> LookupsAsync(ClaimsPrincipal user, bool includeStipend, CancellationToken ct = default)
        {
            var (tenant, scope) = await ScopeAsync(user, ct);
            var lk = new ReportLookups
            {
                Types = Types.Where(t => includeStipend || !t.Restricted).Select(t => new ReportTypeItem { Key = t.Key, Name = t.Name, Restricted = t.Restricted }).ToList()
            };
            var bq = _db.Branches.AsNoTracking().Where(b => b.TenantId == tenant);
            if (!scope.AllBranches) { var ids = scope.BranchIds.ToList(); bq = bq.Where(b => ids.Contains(b.Id)); }
            lk.Branches = await bq.OrderBy(b => b.Name).Select(b => new TrainingLookupItem { Id = b.Id, Name = b.Name }).ToListAsync(ct);
            lk.Departments = await _db.Departments.AsNoTracking().Where(x => x.TenantId == tenant).OrderBy(x => x.Name).Select(x => new TrainingLookupItem { Id = x.Id, Name = x.Name }).ToListAsync(ct);
            lk.Programs = await _db.TrainingPrograms.AsNoTracking().Where(x => x.TenantId == tenant).OrderBy(x => x.Name).Select(x => new TrainingLookupItem { Id = x.Id, Code = x.Code, Name = x.Name }).ToListAsync(ct);
            lk.Batches = await Batches(tenant, scope).OrderByDescending(x => x.StartDate).Select(x => new TrainingLookupItem { Id = x.Id, Code = x.Code, Name = x.Name }).ToListAsync(ct);
            return lk;
        }

        private static ReportResult Make(string key, string title, string[] cols, IEnumerable<string[]> rows)
        {
            var r = new ReportResult { Key = key, Title = title, Columns = cols.ToList(), GeneratedOn = DateTime.Now };
            foreach (var row in rows) { if (r.Rows.Count >= RowCap) { r.Truncated = true; break; } r.Rows.Add(row.ToList()); }
            return r;
        }

        public async Task<ReportResult> RunAsync(ClaimsPrincipal user, ReportQuery q, bool includeStipend, CancellationToken ct = default)
        {
            var (tenant, scope) = await ScopeAsync(user, ct);
            var def = Types.FirstOrDefault(t => t.Key == q.Type);
            if (def.Key == null) throw Err("Select a report.");
            if (def.Restricted && !includeStipend) throw new UnauthorizedAccessException("You do not have permission to view stipend reports.");
            if (q.From.HasValue && q.To.HasValue && q.From > q.To) throw Err("From date cannot be after To date.");
            var dFrom = q.From?.Date; var dTo = q.To?.Date.AddDays(1);

            IQueryable<Trainee> TQ()
            {
                var t = Trainees(tenant, scope);
                if (!string.IsNullOrEmpty(q.BranchId)) t = t.Where(x => x.BranchId == q.BranchId);
                if (!string.IsNullOrEmpty(q.DepartmentId)) t = t.Where(x => x.DepartmentId == q.DepartmentId);
                if (!string.IsNullOrEmpty(q.Status)) t = t.Where(x => x.Status == q.Status);
                return t;
            }
            IQueryable<TrainingBatch> BQ()
            {
                var b = Batches(tenant, scope);
                if (!string.IsNullOrEmpty(q.BranchId)) b = b.Where(x => x.BranchId == q.BranchId);
                if (!string.IsNullOrEmpty(q.ProgramId)) b = b.Where(x => x.TrainingProgramId == q.ProgramId);
                if (!string.IsNullOrEmpty(q.BatchId)) b = b.Where(x => x.Id == q.BatchId);
                if (dFrom.HasValue) b = b.Where(x => x.EndDate >= dFrom);
                if (dTo.HasValue) b = b.Where(x => x.StartDate < dTo);
                return b;
            }

            switch (q.Type)
            {
                case "trainee-register":
                case "trainee-joining":
                case "active-trainees":
                {
                    var t = TQ();
                    if (q.Type == "active-trainees") t = t.Where(x => x.Status == TraineeStatus.InTraining || x.Status == TraineeStatus.Extended);
                    if (dFrom.HasValue) t = t.Where(x => x.JoiningDate >= dFrom);
                    if (dTo.HasValue) t = t.Where(x => x.JoiningDate < dTo);
                    var list = await t.OrderBy(x => x.JoiningDate).ThenBy(x => x.TraineeCode).Take(RowCap + 1)
                        .Select(x => new { x.TraineeCode, x.FullName, x.Gender, x.Mobile, Branch = x.Branch!.Name, Dept = x.Department!.Name, Desig = x.Designation!.Name, Trainer = x.AssignedTrainer!.Name, x.JoiningDate, x.ExpectedEndDate, x.Status }).ToListAsync(ct);
                    return Make(q.Type!, def.Name, new[] { "Trainee ID", "Name", "Gender", "Mobile", "Branch", "Department", "Designation", "Trainer", "Joining", "Expected End", "Status" },
                        list.Select(x => new[] { x.TraineeCode, x.FullName, x.Gender, x.Mobile ?? "", x.Branch ?? "", x.Dept ?? "", x.Desig ?? "", x.Trainer ?? "", Dt(x.JoiningDate), Dt(x.ExpectedEndDate), x.Status }));
                }
                case "training-history":
                {
                    var ids = TQ().Select(x => x.Id);
                    var h = _db.TraineeStatusHistories.AsNoTracking().Where(x => x.TenantId == tenant && ids.Contains(x.TraineeId));
                    if (dFrom.HasValue) h = h.Where(x => x.EffectiveDate >= dFrom);
                    if (dTo.HasValue) h = h.Where(x => x.EffectiveDate < dTo);
                    var list = await h.OrderByDescending(x => x.EffectiveDate).Take(RowCap + 1).Select(x => new { x.Trainee!.TraineeCode, x.Trainee.FullName, x.FromStatus, x.ToStatus, x.EffectiveDate, x.Remarks }).ToListAsync(ct);
                    return Make(q.Type!, def.Name, new[] { "Trainee ID", "Name", "From", "To", "Effective", "Remarks" }, list.Select(x => new[] { x.TraineeCode, x.FullName, x.FromStatus ?? "", x.ToStatus, Dt(x.EffectiveDate), x.Remarks ?? "" }));
                }
                case "attendance":
                {
                    var bids = BQ().Select(b => b.Id);
                    var tids = TQ().Select(t => t.Id);
                    var raw = await (from a in _db.TrainingAttendances.AsNoTracking() join s in _db.TrainingSessions on a.TrainingSessionId equals s.Id
                                     where a.TenantId == tenant && bids.Contains(s.TrainingBatchId) && tids.Contains(a.TraineeId)
                                     select new { s.TrainingBatchId, a.TraineeId, a.Status }).ToListAsync(ct);
                    var rawIds = raw.Select(r => r.TraineeId).Distinct().ToList();
                    var names = await TQ().Where(t => rawIds.Contains(t.Id)).Select(t => new { t.Id, t.TraineeCode, t.FullName }).ToDictionaryAsync(t => t.Id, ct);
                    var bn = await BQ().Select(b => new { b.Id, b.Name }).ToDictionaryAsync(b => b.Id, b => b.Name, ct);
                    var rows = raw.GroupBy(r => new { r.TrainingBatchId, r.TraineeId }).Select(g =>
                    {
                        int p = g.Count(x => x.Status == TrainingAttendanceStatus.Present), l = g.Count(x => x.Status == TrainingAttendanceStatus.Late), a = g.Count(x => x.Status == TrainingAttendanceStatus.Absent), e = g.Count(x => x.Status == TrainingAttendanceStatus.Excused);
                        var n = names.GetValueOrDefault(g.Key.TraineeId);
                        return new[] { bn.GetValueOrDefault(g.Key.TrainingBatchId) ?? "", n?.TraineeCode ?? "", n?.FullName ?? "", p.ToString(), l.ToString(), a.ToString(), e.ToString(), Pct(p + l, p + l + a).ToString("0.0") + "%" };
                    }).OrderBy(r => r[0]).ThenBy(r => r[1]);
                    return Make(q.Type!, def.Name, new[] { "Batch", "Trainee ID", "Name", "Present", "Late", "Absent", "Excused", "Attendance %" }, rows);
                }
                case "batch-progress":
                {
                    var list = await BQ().OrderByDescending(b => b.StartDate).Take(RowCap + 1).Select(b => new { b.Id, b.Code, b.Name, Program = b.TrainingProgram!.Name, Trainer = b.Trainer!.Name, b.StartDate, b.EndDate, b.Status, Branch = b.Branch!.Name }).ToListAsync(ct);
                    var ids = list.Select(b => b.Id).ToList();
                    var enr = await _db.TrainingBatchTrainees.AsNoTracking().Where(x => ids.Contains(x.TrainingBatchId) && x.Status == "Enrolled").GroupBy(x => x.TrainingBatchId).Select(g => new { g.Key, C = g.Count() }).ToDictionaryAsync(x => x.Key, x => x.C, ct);
                    var ses = await _db.TrainingSessions.AsNoTracking().Where(s => ids.Contains(s.TrainingBatchId) && s.Status != TrainingSessionStatus.Cancelled).Select(s => new { s.TrainingBatchId, s.Status }).ToListAsync(ct);
                    return Make(q.Type!, def.Name, new[] { "Code", "Batch", "Program", "Branch", "Trainer", "Start", "End", "Status", "Enrolled", "Sessions", "Held", "Progress %" },
                        list.Select(b => { var s = ses.Where(x => x.TrainingBatchId == b.Id).ToList(); int held = s.Count(x => x.Status == TrainingSessionStatus.Completed);
                            return new[] { b.Code, b.Name, b.Program ?? "", b.Branch ?? "", b.Trainer ?? "", Dt(b.StartDate), Dt(b.EndDate), b.Status, enr.GetValueOrDefault(b.Id).ToString(), s.Count.ToString(), held.ToString(), Pct(held, s.Count).ToString("0.0") }; }));
                }
                case "trainer-wise":
                {
                    var list = await BQ().Select(b => new { b.Id, b.TrainerId, Trainer = b.Trainer!.Name }).ToListAsync(ct);
                    var ids = list.Select(b => b.Id).ToList();
                    var enr = await _db.TrainingBatchTrainees.AsNoTracking().Where(x => ids.Contains(x.TrainingBatchId) && x.Status == "Enrolled").GroupBy(x => x.TrainingBatchId).Select(g => new { g.Key, C = g.Count() }).ToDictionaryAsync(x => x.Key, x => x.C, ct);
                    var ses = await _db.TrainingSessions.AsNoTracking().Where(s => ids.Contains(s.TrainingBatchId) && s.Status == TrainingSessionStatus.Completed).GroupBy(s => s.TrainingBatchId).Select(g => new { g.Key, C = g.Count() }).ToDictionaryAsync(x => x.Key, x => x.C, ct);
                    var rows = list.GroupBy(b => b.Trainer ?? "Unassigned").Select(g => new[] { g.Key, g.Count().ToString(), g.Sum(b => enr.GetValueOrDefault(b.Id)).ToString(), g.Sum(b => ses.GetValueOrDefault(b.Id)).ToString() }).OrderBy(r => r[0]);
                    return Make(q.Type!, def.Name, new[] { "Trainer", "Batches", "Trainees (enrolled)", "Sessions held" }, rows);
                }
                case "assessment-results":
                case "pass-fail":
                {
                    var bids = BQ().Select(b => b.Id);
                    var tids = TQ().Select(t => t.Id);
                    var raw = await (from r in _db.TrainingAssessmentResults.AsNoTracking() join a in _db.TrainingAssessments on r.TrainingAssessmentId equals a.Id
                                     where r.TenantId == tenant && bids.Contains(a.TrainingBatchId) && tids.Contains(r.TraineeId) && a.Status == TrainingAssessmentStatus.Completed
                                     orderby a.AssessmentDate descending
                                     select new { a.Id, a.Title, a.AssessmentType, Batch = a.TrainingBatch!.Name, a.MaxMarks, a.PassMarks, r.TraineeId, r.MarksObtained, r.IsAbsent }).Take(RowCap * 4).ToListAsync(ct);
                    string Res(bool abs, decimal? m, decimal pass) => abs ? "Absent" : (m.HasValue && m >= pass ? "Pass" : "Fail");
                    if (q.Type == "pass-fail")
                    {
                        var rows = raw.GroupBy(x => new { x.Id, x.Title, x.Batch, x.AssessmentType }).Select(g =>
                        { int p = g.Count(x => Res(x.IsAbsent, x.MarksObtained, x.PassMarks) == "Pass"), f = g.Count(x => Res(x.IsAbsent, x.MarksObtained, x.PassMarks) == "Fail"), ab = g.Count(x => x.IsAbsent);
                          return new[] { g.Key.Batch, g.Key.Title, g.Key.AssessmentType, g.Count().ToString(), p.ToString(), f.ToString(), ab.ToString(), Pct(p, p + f).ToString("0.0") + "%" }; });
                        return Make(q.Type!, def.Name, new[] { "Batch", "Assessment", "Type", "Appeared/Listed", "Pass", "Fail", "Absent", "Pass %" }, rows);
                    }
                    var ids = raw.Select(x => x.TraineeId).Distinct().ToList();
                    var names = await _db.Trainees.AsNoTracking().Where(t => ids.Contains(t.Id)).ToDictionaryAsync(t => t.Id, t => new[] { t.TraineeCode, t.FullName }, ct);
                    return Make(q.Type!, def.Name, new[] { "Batch", "Assessment", "Type", "Trainee ID", "Name", "Marks", "Max", "Pass marks", "Result" },
                        raw.Select(x => new[] { x.Batch, x.Title, x.AssessmentType, names.GetValueOrDefault(x.TraineeId)?[0] ?? "", names.GetValueOrDefault(x.TraineeId)?[1] ?? "", x.IsAbsent ? "" : (x.MarksObtained?.ToString("0.##") ?? ""), x.MaxMarks.ToString("0.##"), x.PassMarks.ToString("0.##"), Res(x.IsAbsent, x.MarksObtained, x.PassMarks) }));
                }
                case "completion":
                {
                    var bids = BQ().Select(b => b.Id); var tids = TQ().Select(t => t.Id);
                    var c = _db.TrainingCompletions.AsNoTracking().Where(x => x.TenantId == tenant && bids.Contains(x.TrainingBatchId) && tids.Contains(x.TraineeId));
                    var list = await c.OrderBy(x => x.TrainingBatch!.Name).ThenBy(x => x.Trainee!.TraineeCode).Take(RowCap + 1).Select(x => new { Batch = x.TrainingBatch!.Name, x.Trainee!.TraineeCode, x.Trainee.FullName, x.Status, x.AttendancePercentage, x.AssessmentsPassed, x.AssessmentsTotal, x.TrainerApproved, x.CompletionDate, x.Grade }).ToListAsync(ct);
                    return Make(q.Type!, def.Name, new[] { "Batch", "Trainee ID", "Name", "Status", "Attendance %", "Assessments passed", "Trainer approved", "Completion date", "Grade" },
                        list.Select(x => new[] { x.Batch, x.TraineeCode, x.FullName, x.Status, x.AttendancePercentage.ToString("0.0"), $"{x.AssessmentsPassed}/{x.AssessmentsTotal}", x.TrainerApproved ? "Yes" : "No", Dt(x.CompletionDate), x.Grade ?? "" }));
                }
                case "certification":
                {
                    var tids = TQ().Select(t => t.Id);
                    var c = _db.TrainingCertificates.AsNoTracking().Where(x => x.TenantId == tenant && tids.Contains(x.TraineeId));
                    if (!string.IsNullOrEmpty(q.BatchId)) c = c.Where(x => x.TrainingBatchId == q.BatchId);
                    if (dFrom.HasValue) c = c.Where(x => x.IssuedOn >= dFrom);
                    if (dTo.HasValue) c = c.Where(x => x.IssuedOn < dTo);
                    var list = await c.OrderByDescending(x => x.IssuedOn).Take(RowCap + 1).ToListAsync(ct);
                    return Make(q.Type!, def.Name, new[] { "Certificate No", "Trainee ID", "Name", "Program", "Batch", "Completion", "Grade", "Issued", "Status" },
                        list.Select(x => new[] { x.CertificateNumber, x.TraineeCode, x.TraineeName, x.ProgramName, x.BatchName, Dt(x.CompletionDate), x.Grade ?? "", Dt(x.IssuedOn), x.Status }));
                }
                case "department-wise":
                {
                    var t = TQ();
                    if (dFrom.HasValue) t = t.Where(x => x.JoiningDate >= dFrom);
                    if (dTo.HasValue) t = t.Where(x => x.JoiningDate < dTo);
                    var list = await t.Select(x => new { Dept = x.Department != null ? x.Department.Name : "Unassigned", x.Status }).ToListAsync(ct);
                    var rows = list.GroupBy(x => x.Dept).OrderBy(g => g.Key).Select(g => new[] { g.Key, g.Count().ToString(), g.Count(x => ActiveStatuses.Contains(x.Status)).ToString(), g.Count(x => x.Status is TraineeStatus.Completed or TraineeStatus.Converted).ToString(), g.Count(x => x.Status == TraineeStatus.Failed).ToString(), g.Count(x => x.Status == TraineeStatus.Discontinued).ToString(), Pct(g.Count(x => x.Status is TraineeStatus.Completed or TraineeStatus.Converted), g.Count()).ToString("0.0") + "%" });
                    return Make(q.Type!, def.Name, new[] { "Department", "Total", "Active", "Completed", "Failed", "Discontinued", "Completion %" }, rows);
                }
                case "skill-matrix":
                {
                    var tids = TQ().Select(t => t.Id);
                    var comp = await (from c in _db.TrainingCompletions.AsNoTracking() join b in _db.TrainingBatches on c.TrainingBatchId equals b.Id
                                      where c.TenantId == tenant && c.Status == TrainingCompletionStatus.Completed && tids.Contains(c.TraineeId)
                                      select new { c.TraineeId, c.CompletionDate, b.TrainingProgramId, Program = b.TrainingProgram!.Name }).ToListAsync(ct);
                    if (!string.IsNullOrEmpty(q.ProgramId)) comp = comp.Where(c => c.TrainingProgramId == q.ProgramId).ToList();
                    var pids = comp.Select(c => c.TrainingProgramId).Distinct().ToList();
                    var skills = await _db.TrainingProgramSkills.AsNoTracking().Where(s => pids.Contains(s.TrainingProgramId)).Select(s => new { s.TrainingProgramId, Skill = s.TrainingSkill!.Name, s.TrainingSkill.SkillGroup }).ToListAsync(ct);
                    var compIds = comp.Select(c => c.TraineeId).Distinct().ToList();
                    var tn = await _db.Trainees.AsNoTracking().Where(t => compIds.Contains(t.Id)).ToDictionaryAsync(t => t.Id, t => new[] { t.TraineeCode, t.FullName }, ct);
                    var rows = from c in comp from s in skills.Where(s => s.TrainingProgramId == c.TrainingProgramId)
                               orderby tn.GetValueOrDefault(c.TraineeId)?[0], s.Skill
                               select new[] { tn.GetValueOrDefault(c.TraineeId)?[0] ?? "", tn.GetValueOrDefault(c.TraineeId)?[1] ?? "", s.Skill ?? "", s.SkillGroup ?? "", c.Program ?? "", Dt(c.CompletionDate) };
                    return Make(q.Type!, def.Name, new[] { "Trainee ID", "Name", "Skill", "Skill group", "Program", "Acquired on" }, rows);
                }
                case "effectiveness":
                {
                    var list = await BQ().OrderByDescending(b => b.StartDate).Take(RowCap + 1).Select(b => new { b.Id, b.Name, Program = b.TrainingProgram!.Name }).ToListAsync(ct);
                    var ids = list.Select(b => b.Id).ToList();
                    var comps = await _db.TrainingCompletions.AsNoTracking().Where(c => ids.Contains(c.TrainingBatchId)).Select(c => new { c.TrainingBatchId, c.Status, c.AttendancePercentage }).ToListAsync(ct);
                    var fb = await _db.TrainingFeedbacks.AsNoTracking().Where(f => ids.Contains(f.TrainingBatchId)).Select(f => new { f.TrainingBatchId, f.OverallRating, f.ContentRating, f.TrainerRating }).ToListAsync(ct);
                    var res = await (from r in _db.TrainingAssessmentResults.AsNoTracking() join a in _db.TrainingAssessments on r.TrainingAssessmentId equals a.Id
                                     where ids.Contains(a.TrainingBatchId) && a.Status == TrainingAssessmentStatus.Completed && !r.IsAbsent select new { a.TrainingBatchId, r.MarksObtained, a.PassMarks }).ToListAsync(ct);
                    return Make(q.Type!, def.Name, new[] { "Batch", "Program", "Evaluated", "Completed", "Completion %", "Avg attendance %", "Assessment pass %", "Feedback count", "Avg overall rating", "Avg content", "Avg trainer" },
                        list.Select(b => { var c = comps.Where(x => x.TrainingBatchId == b.Id).ToList(); var f = fb.Where(x => x.TrainingBatchId == b.Id).ToList(); var r = res.Where(x => x.TrainingBatchId == b.Id).ToList();
                            return new[] { b.Name, b.Program ?? "", c.Count.ToString(), c.Count(x => x.Status == TrainingCompletionStatus.Completed).ToString(), Pct(c.Count(x => x.Status == TrainingCompletionStatus.Completed), c.Count).ToString("0.0"),
                                c.Count > 0 ? c.Average(x => x.AttendancePercentage).ToString("0.0") : "", r.Count > 0 ? Pct(r.Count(x => x.MarksObtained >= x.PassMarks), r.Count).ToString("0.0") : "", f.Count.ToString(),
                                f.Count > 0 ? f.Average(x => x.OverallRating).ToString("0.0") : "", f.Count > 0 ? f.Average(x => x.ContentRating).ToString("0.0") : "", f.Count > 0 ? f.Average(x => x.TrainerRating).ToString("0.0") : "" }; }));
                }
                case "stipend-register":
                {
                    var tids = TQ().Select(t => t.Id);
                    var l = _db.TraineeStipendRunLines.AsNoTracking().Where(x => x.TenantId == tenant && tids.Contains(x.TraineeId) && x.Run!.Status != TraineeStipendRunStatus.Cancelled);
                    if (dFrom.HasValue) l = l.Where(x => x.Run!.PeriodTo >= dFrom);
                    if (dTo.HasValue) l = l.Where(x => x.Run!.PeriodFrom < dTo);
                    var list = await l.OrderBy(x => x.Run!.PeriodYear).ThenBy(x => x.Run!.PeriodMonth).ThenBy(x => x.Trainee!.TraineeCode).Take(RowCap + 1)
                        .Select(x => new { Run = x.Run!.RunNumber, x.PeriodMonth, x.PeriodYear, RunStatus = x.Run.Status, x.Trainee!.TraineeCode, x.Trainee.FullName, x.PayableDays, x.GrossAmount, x.DeductionAmount, x.NetAmount, x.Excluded, x.PaymentStatus }).ToListAsync(ct);
                    return Make(q.Type!, def.Name, new[] { "Run", "Period", "Run status", "Trainee ID", "Name", "Payable days", "Gross", "Deduction", "Net", "Excluded", "Payment" },
                        list.Select(x => new[] { x.Run, $"{x.PeriodMonth:00}/{x.PeriodYear}", x.RunStatus, x.TraineeCode, x.FullName, x.PayableDays.ToString("0.##"), N(x.GrossAmount), N(x.DeductionAmount), N(x.NetAmount), x.Excluded ? "Yes" : "", x.PaymentStatus }));
                }
                case "training-cost":
                {
                    var r = _db.TraineeStipendRuns.AsNoTracking().Where(x => x.TenantId == tenant && x.Status != TraineeStipendRunStatus.Cancelled);
                    if (dFrom.HasValue) r = r.Where(x => x.PeriodTo >= dFrom);
                    if (dTo.HasValue) r = r.Where(x => x.PeriodFrom < dTo);
                    var list = await r.OrderBy(x => x.PeriodYear).ThenBy(x => x.PeriodMonth).Select(x => new { x.RunNumber, x.PeriodMonth, x.PeriodYear, x.Status, x.TotalTrainees, x.TotalGross, x.TotalDeductions, x.TotalNet }).ToListAsync(ct);
                    var res = Make(q.Type!, def.Name, new[] { "Run", "Period", "Status", "Trainees", "Gross", "Deductions", "Net" },
                        list.Select(x => new[] { x.RunNumber, $"{x.PeriodMonth:00}/{x.PeriodYear}", x.Status, x.TotalTrainees.ToString(), N(x.TotalGross), N(x.TotalDeductions), N(x.TotalNet) }));
                    res.Rows.Add(new List<string> { "TOTAL", "", "", list.Sum(x => x.TotalTrainees).ToString(), N(list.Sum(x => x.TotalGross)), N(list.Sum(x => x.TotalDeductions)), N(list.Sum(x => x.TotalNet)) });
                    return res;
                }
            }
            throw Err("Unknown report.");
        }
    }
}
