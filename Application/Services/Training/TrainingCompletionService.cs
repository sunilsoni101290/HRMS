using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Claims;
using System.Security.Cryptography;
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
    /// Phase 5 - completion evaluation, certificates and trainee -> employee conversion.
    /// Completion criteria are computed from Phase 3 data (attendance, sessions, assessments) against per-program rules; nothing is typed in or hard-coded.
    /// Conversion LINKS a completed trainee to an Employee created in Employee Master (no duplicate employee is ever created here).
    /// Everything is tenant + branch scoped and audited.
    /// </summary>
    public class TrainingCompletionService : ITrainingCompletionService
    {
        private const int ExportCap = 20000;
        private static readonly string[] Open = { TrainingCompletionStatus.InProgress, TrainingCompletionStatus.Extended, TrainingCompletionStatus.OnHold };

        private readonly ApplicationDbContext _db;
        private readonly IBranchEmployeeService _branchScope;
        public TrainingCompletionService(ApplicationDbContext db, IBranchEmployeeService branchScope) { _db = db; _branchScope = branchScope; }

        // ------------------------------------------------------------------ helpers
        private static InvalidOperationException Err(string m) => new(m);
        private static string UserId(ClaimsPrincipal u) => u.FindFirst("UserId")?.Value ?? "System";
        private static string? Clean(string? v, int max) { v = v?.Trim(); if (string.IsNullOrEmpty(v)) return null; return v.Length > max ? v[..max] : v; }
        private static string Like(string s) => s.Trim();

        private async Task<(string Tenant, BranchAccessScope Scope)> ScopeAsync(ClaimsPrincipal u, CancellationToken ct)
        {
            var scope = await _branchScope.GetScopeAsync(u, ct);
            var tenant = !string.IsNullOrEmpty(scope.TenantId) ? scope.TenantId : (u.FindFirst("TenantId")?.Value ?? "");
            if (string.IsNullOrEmpty(tenant)) throw new UnauthorizedAccessException("Session expired.");
            return (tenant, scope);
        }

        private IQueryable<Trainee> ScopedTrainees(string tenant, BranchAccessScope scope)
        {
            var q = _db.Trainees.Where(x => x.TenantId == tenant);
            if (!scope.AllBranches) { var ids = scope.BranchIds.ToList(); q = q.Where(x => x.BranchId != null && ids.Contains(x.BranchId)); }
            return q;
        }

        private IQueryable<TrainingBatch> ScopedBatches(string tenant, BranchAccessScope scope)
        {
            var q = _db.TrainingBatches.Where(x => x.TenantId == tenant);
            if (!scope.AllBranches) { var ids = scope.BranchIds.ToList(); q = q.Where(x => ids.Contains(x.BranchId)); }
            return q;
        }

        private void Audit(string tenant, string by, string type, string id, string action, string summary) =>
            _db.TrainingAuditLogs.Add(new TrainingAuditLog
            { Id = new TrainingAuditLog().GetNewId(),
                TenantId = tenant, EntityType = type, EntityId = id, Action = action, Summary = summary,
                ActionBy = by, ActionOn = DateTime.UtcNow, CreatedBy = by, CreatedOn = DateTime.UtcNow
            });

        private async Task<Dictionary<string, string>> UserNamesAsync(IEnumerable<string?> ids, CancellationToken ct)
        {
            var list = ids.Where(x => !string.IsNullOrEmpty(x)).Distinct().ToList();
            return await _db.Users.AsNoTracking().Where(u => list.Contains(u.Id)).ToDictionaryAsync(u => u.Id, u => u.Username, ct);
        }

        private static (int Page, int Size) Paging(int page, int size) => (Math.Max(1, page), Math.Clamp(size <= 0 ? 25 : size, 5, 200));

        public async Task<OpsLookups> GetLookupsAsync(ClaimsPrincipal user, CancellationToken ct = default)
        {
            var (tenant, scope) = await ScopeAsync(user, ct);
            var batches = await ScopedBatches(tenant, scope).AsNoTracking().OrderByDescending(b => b.StartDate)
                .Select(b => new TrainingLookupItem { Id = b.Id, Code = b.Code, Name = b.Name }).ToListAsync(ct);
            var programs = await _db.TrainingPrograms.AsNoTracking().Where(p => p.TenantId == tenant).OrderBy(p => p.Name)
                .Select(p => new TrainingLookupItem { Id = p.Id, Code = p.Code, Name = p.Name }).ToListAsync(ct);
            return new OpsLookups { Batches = batches, Programs = programs };
        }

        // ================================================================== completion
        private static bool AllMet(TrainingCompletion c) => c.AttendanceMet && c.SessionsMet && c.AssessmentMet && c.PracticalMet;

        private async Task<TrainingBatch> LoadBatchAsync(string tenant, BranchAccessScope scope, string batchId, CancellationToken ct)
        {
            var b = await ScopedBatches(tenant, scope).Include(x => x.TrainingProgram).FirstOrDefaultAsync(x => x.Id == batchId, ct);
            return b ?? throw Err("Batch not found.");
        }

        public async Task<CompletionBatchDto> BatchAsync(ClaimsPrincipal user, string batchId, CancellationToken ct = default)
        {
            var (tenant, scope) = await ScopeAsync(user, ct);
            var b = await LoadBatchAsync(tenant, scope, batchId, ct);
            var enrolled = await _db.TrainingBatchTrainees.AsNoTracking().Where(x => x.TrainingBatchId == batchId && x.Status == "Enrolled")
                .Select(x => x.TraineeId).ToListAsync(ct);
            var trainees = await ScopedTrainees(tenant, scope).AsNoTracking().Where(t => enrolled.Contains(t.Id)).ToListAsync(ct);
            var comps = await _db.TrainingCompletions.AsNoTracking().Where(c => c.TenantId == tenant && c.TrainingBatchId == batchId).ToListAsync(ct);
            var certs = await _db.TrainingCertificates.AsNoTracking().Where(c => c.TenantId == tenant && c.TrainingBatchId == batchId && c.Status == TrainingCertificateStatus.Issued)
                .Select(c => c.TraineeId).ToListAsync(ct);
            var dto = new CompletionBatchDto
            {
                BatchId = b.Id, BatchCode = b.Code, BatchName = b.Name, ProgramName = b.TrainingProgram?.Name ?? "", BatchStatus = b.Status,
                MinAttendancePercentage = b.TrainingProgram?.MinAttendancePercentage, RequirePractical = b.TrainingProgram?.RequirePractical ?? false
            };
            foreach (var t in trainees.OrderBy(t => t.TraineeCode))
            {
                var c = comps.FirstOrDefault(x => x.TraineeId == t.Id);
                dto.Rows.Add(new CompletionRowDto
                {
                    Id = c?.Id ?? "", TraineeId = t.Id, TraineeCode = t.TraineeCode, TraineeName = t.FullName, TraineeStatus = t.Status,
                    Status = c?.Status ?? TrainingCompletionStatus.InProgress,
                    SessionsHeld = c?.SessionsHeld ?? 0, SessionsAttended = c?.SessionsAttended ?? 0, PendingSessions = c?.PendingSessions ?? 0,
                    AttendancePercentage = c?.AttendancePercentage ?? 0, AssessmentsTotal = c?.AssessmentsTotal ?? 0, AssessmentsPassed = c?.AssessmentsPassed ?? 0,
                    AttendanceMet = c?.AttendanceMet ?? false, SessionsMet = c?.SessionsMet ?? false, AssessmentMet = c?.AssessmentMet ?? false, PracticalMet = c?.PracticalMet ?? false,
                    AllCriteriaMet = c != null && AllMet(c), TrainerApproved = c?.TrainerApproved ?? false, TrainerRemarks = c?.TrainerRemarks,
                    CompletionDate = c?.CompletionDate, Grade = c?.Grade, DecisionRemarks = c?.DecisionRemarks, EvaluatedOn = c?.EvaluatedOn,
                    HasCertificate = certs.Contains(t.Id)
                });
            }
            return dto;
        }

        /// <summary>Recomputes the criteria snapshot for every enrolled trainee whose completion is still open. Decided rows are frozen.</summary>
        public async Task<TrainingActionResult> EvaluateAsync(ClaimsPrincipal user, string batchId, CancellationToken ct = default)
        {
            var (tenant, scope) = await ScopeAsync(user, ct);
            var by = UserId(user);
            var b = await LoadBatchAsync(tenant, scope, batchId, ct);
            var prog = b.TrainingProgram;

            var enrolled = await _db.TrainingBatchTrainees.AsNoTracking().Where(x => x.TrainingBatchId == batchId && x.Status == "Enrolled").Select(x => x.TraineeId).ToListAsync(ct);
            var traineeIds = await ScopedTrainees(tenant, scope).Where(t => enrolled.Contains(t.Id)).Select(t => t.Id).ToListAsync(ct);
            if (traineeIds.Count == 0) throw Err("No enrolled trainees in this batch.");

            var sessions = await _db.TrainingSessions.AsNoTracking().Where(s => s.TrainingBatchId == batchId && s.Status != TrainingSessionStatus.Cancelled)
                .Select(s => new { s.Id, s.Status }).ToListAsync(ct);
            var held = sessions.Where(s => s.Status == TrainingSessionStatus.Completed).Select(s => s.Id).ToList();
            var pending = sessions.Count(s => s.Status == TrainingSessionStatus.Scheduled);
            var att = await _db.TrainingAttendances.AsNoTracking().Where(a => held.Contains(a.TrainingSessionId) && traineeIds.Contains(a.TraineeId))
                .Select(a => new { a.TraineeId, a.Status }).ToListAsync(ct);

            var assessments = await _db.TrainingAssessments.AsNoTracking().Where(a => a.TrainingBatchId == batchId && a.Status != TrainingAssessmentStatus.Cancelled)
                .Select(a => new { a.Id, a.AssessmentType, a.PassMarks, a.Status }).ToListAsync(ct);
            var aIds = assessments.Select(a => a.Id).ToList();
            var results = await _db.TrainingAssessmentResults.AsNoTracking().Where(r => aIds.Contains(r.TrainingAssessmentId) && traineeIds.Contains(r.TraineeId))
                .Select(r => new { r.TraineeId, r.TrainingAssessmentId, r.MarksObtained, r.IsAbsent }).ToListAsync(ct);

            var existing = await _db.TrainingCompletions.Where(c => c.TenantId == tenant && c.TrainingBatchId == batchId).ToListAsync(ct);
            int touched = 0, skipped = 0;
            foreach (var tid in traineeIds)
            {
                var c = existing.FirstOrDefault(x => x.TraineeId == tid);
                if (c != null && !Open.Contains(c.Status)) { skipped++; continue; }
                if (c == null)
                {
                    c = new TrainingCompletion { Id = new TrainingCompletion().GetNewId(), TenantId = tenant, TraineeId = tid, TrainingBatchId = batchId, CreatedBy = by, CreatedOn = DateTime.UtcNow };
                    c.Id = c.GetNewId();
                    _db.TrainingCompletions.Add(c); existing.Add(c);
                }
                var mine = att.Where(a => a.TraineeId == tid).ToList();
                var present = mine.Count(a => a.Status is TrainingAttendanceStatus.Present or TrainingAttendanceStatus.Late);
                var excused = mine.Count(a => a.Status == TrainingAttendanceStatus.Excused);
                var denom = held.Count - excused;
                c.SessionsHeld = held.Count; c.SessionsAttended = present; c.PendingSessions = pending;
                c.AttendancePercentage = denom > 0 ? Math.Round(present * 100m / denom, 2) : 0;
                c.AttendanceMet = prog?.MinAttendancePercentage == null || (denom > 0 && c.AttendancePercentage >= prog.MinAttendancePercentage);
                c.SessionsMet = pending == 0 && held.Count > 0;

                var myRes = results.Where(r => r.TraineeId == tid).ToList();
                bool Passed(string aid, decimal pass) { var r = myRes.FirstOrDefault(x => x.TrainingAssessmentId == aid); return r != null && !r.IsAbsent && r.MarksObtained.HasValue && r.MarksObtained.Value >= pass; }
                c.AssessmentsTotal = assessments.Count;
                c.AssessmentsPassed = assessments.Count(a => a.Status == TrainingAssessmentStatus.Completed && Passed(a.Id, a.PassMarks));
                c.AssessmentMet = assessments.Count == 0 || c.AssessmentsPassed == assessments.Count;
                var practical = assessments.Where(a => a.AssessmentType == "Practical").ToList();
                c.PracticalMet = !(prog?.RequirePractical ?? false) || (practical.Count > 0 && practical.All(a => a.Status == TrainingAssessmentStatus.Completed && Passed(a.Id, a.PassMarks)));
                c.EvaluatedOn = DateTime.UtcNow; c.ModifiedBy = by; c.ModifiedOn = DateTime.UtcNow;
                touched++;
            }
            Audit(tenant, by, "TrainingBatch", batchId, "CompletionEvaluated", $"Completion criteria evaluated for {touched} trainee(s); {skipped} already decided.");
            await _db.SaveChangesAsync(ct);
            return new TrainingActionResult { Id = batchId, Message = $"Evaluated {touched} trainee(s)." + (skipped > 0 ? $" {skipped} already decided and left unchanged." : "") };
        }

        private async Task<TrainingCompletion> LoadCompletionAsync(string tenant, BranchAccessScope scope, string id, CancellationToken ct)
        {
            var c = await _db.TrainingCompletions.Include(x => x.Trainee).FirstOrDefaultAsync(x => x.Id == id && x.TenantId == tenant, ct);
            if (c == null || c.Trainee == null) throw Err("Completion record not found.");
            if (!await ScopedTrainees(tenant, scope).AnyAsync(t => t.Id == c.TraineeId, ct)) throw Err("Completion record not found.");
            return c;
        }

        public async Task<TrainingActionResult> TrainerApprovalAsync(ClaimsPrincipal user, string completionId, CompletionTrainerRequest req, CancellationToken ct = default)
        {
            var (tenant, scope) = await ScopeAsync(user, ct);
            var by = UserId(user);
            var c = await LoadCompletionAsync(tenant, scope, completionId, ct);
            if (!Open.Contains(c.Status)) throw Err($"This completion is already '{c.Status}'.");
            c.TrainerApproved = req.Approved; c.TrainerRemarks = Clean(req.Remarks, 500);
            c.TrainerApprovedBy = req.Approved ? by : null; c.TrainerApprovedOn = req.Approved ? DateTime.UtcNow : null;
            c.ModifiedBy = by; c.ModifiedOn = DateTime.UtcNow;
            Audit(tenant, by, "TrainingCompletion", c.Id, "TrainerEvaluation", $"{c.Trainee!.TraineeCode}: trainer evaluation {(req.Approved ? "approved" : "withdrawn")}.");
            await _db.SaveChangesAsync(ct);
            return new TrainingActionResult { Id = c.Id, Message = req.Approved ? "Trainer evaluation approved." : "Trainer approval withdrawn." };
        }

        private static readonly Dictionary<string, string> ToTrainee = new()
        {
            [TrainingCompletionStatus.Completed] = TraineeStatus.Completed,
            [TrainingCompletionStatus.Failed] = TraineeStatus.Failed,
            [TrainingCompletionStatus.Extended] = TraineeStatus.Extended,
            [TrainingCompletionStatus.Discontinued] = TraineeStatus.Discontinued,
            [TrainingCompletionStatus.OnHold] = TraineeStatus.OnHold
        };
        private static readonly Dictionary<string, string[]> TraineeMoves = new()
        {
            [TraineeStatus.Registered] = new[] { TraineeStatus.OnHold, TraineeStatus.Discontinued },
            [TraineeStatus.InTraining] = new[] { TraineeStatus.OnHold, TraineeStatus.Extended, TraineeStatus.Completed, TraineeStatus.Failed, TraineeStatus.Discontinued },
            [TraineeStatus.OnHold] = new[] { TraineeStatus.Discontinued },
            [TraineeStatus.Extended] = new[] { TraineeStatus.OnHold, TraineeStatus.Completed, TraineeStatus.Failed, TraineeStatus.Discontinued },
            [TraineeStatus.Failed] = new[] { TraineeStatus.Discontinued }
        };

        public async Task<TrainingActionResult> DecideAsync(ClaimsPrincipal user, string completionId, CompletionDecisionRequest req, CancellationToken ct = default)
        {
            var (tenant, scope) = await ScopeAsync(user, ct);
            var by = UserId(user);
            var c = await LoadCompletionAsync(tenant, scope, completionId, ct);
            var decision = req.Decision?.Trim() ?? "";
            if (!TrainingCompletionStatus.Decisions.Contains(decision)) throw Err("Select a valid decision.");
            if (!Open.Contains(c.Status)) throw Err($"This completion is already '{c.Status}'.");
            var remarks = Clean(req.Remarks, 500);
            if (decision != TrainingCompletionStatus.Completed && remarks == null) throw Err($"Remarks are required for '{decision}'.");
            var t = c.Trainee!;

            DateTime? completionDate = null;
            if (decision == TrainingCompletionStatus.Completed)
            {
                if (!AllMet(c)) throw Err("All completion criteria must be met. Re-evaluate the batch after attendance and assessments are final.");
                if (!c.TrainerApproved) throw Err("The trainer evaluation must be approved before completion.");
                completionDate = (req.CompletionDate ?? DateTime.Today).Date;
                if (completionDate < t.JoiningDate.Date) throw Err("Completion date cannot be before the joining date.");
                if (completionDate > DateTime.Today) throw Err("Completion date cannot be in the future.");
            }

            var target = ToTrainee[decision];
            if (t.Status != target)
            {
                if (!TraineeMoves.TryGetValue(t.Status, out var allowed) || !allowed.Contains(target))
                    throw Err($"The trainee is '{t.Status}' and cannot move to '{target}' from here. Change the trainee status first.");
                var from = t.Status; var eff = completionDate ?? DateTime.Today;
                t.Status = target; t.ModifiedBy = by; t.ModifiedOn = DateTime.UtcNow;
                if (target is TraineeStatus.Completed or TraineeStatus.Failed or TraineeStatus.Discontinued) t.ActualEndDate = eff;
                if (target == TraineeStatus.Extended) t.ActualEndDate = null;
                var h = new TraineeStatusHistory { Id = new TraineeStatusHistory().GetNewId(), TenantId = tenant, TraineeId = t.Id, FromStatus = from, ToStatus = target, EffectiveDate = eff, Remarks = remarks ?? "Training completed", ChangedBy = by, ChangedOn = DateTime.UtcNow, CreatedBy = by, CreatedOn = DateTime.UtcNow };
                h.Id = h.GetNewId(); _db.TraineeStatusHistories.Add(h);
                Audit(tenant, by, "Trainee", t.Id, "Status", $"{from} -> {target} (completion decision).");
            }

            c.Status = decision; c.DecisionRemarks = remarks; c.DecidedBy = by; c.DecidedOn = DateTime.UtcNow;
            c.Grade = decision == TrainingCompletionStatus.Completed ? Clean(req.Grade, 30) : null;
            c.CompletionDate = completionDate; c.ModifiedBy = by; c.ModifiedOn = DateTime.UtcNow;
            Audit(tenant, by, "TrainingCompletion", c.Id, "Decision", $"{t.TraineeCode}: {decision}." + (c.Grade != null ? $" Grade {c.Grade}." : ""));
            await _db.SaveChangesAsync(ct);
            return new TrainingActionResult { Id = c.Id, Message = $"Marked as {decision}." };
        }

        // ================================================================== certificates
        private IQueryable<TrainingCertificate> CertQuery(string tenant, BranchAccessScope scope, CertificateQuery q)
        {
            var query = _db.TrainingCertificates.AsNoTracking().Where(c => c.TenantId == tenant);
            if (!scope.AllBranches)
            {
                var ids = scope.BranchIds.ToList();
                query = query.Where(c => c.Trainee != null && c.Trainee.BranchId != null && ids.Contains(c.Trainee.BranchId));
            }
            if (!string.IsNullOrWhiteSpace(q.Status)) query = query.Where(c => c.Status == q.Status);
            if (!string.IsNullOrWhiteSpace(q.Search))
            {
                var s = Like(q.Search!);
                query = query.Where(c => c.CertificateNumber.Contains(s) || c.TraineeName.Contains(s) || c.TraineeCode.Contains(s) || c.ProgramName.Contains(s));
            }
            return query;
        }

        private static CertificateDto Map(TrainingCertificate c, Dictionary<string, string>? users = null) => new()
        {
            Id = c.Id, CertificateNumber = c.CertificateNumber, VerificationCode = c.VerificationCode, TraineeId = c.TraineeId, TraineeCode = c.TraineeCode,
            TraineeName = c.TraineeName, ProgramName = c.ProgramName, BatchName = c.BatchName, TrainingFrom = c.TrainingFrom, TrainingTo = c.TrainingTo,
            CompletionDate = c.CompletionDate, Grade = c.Grade, TrainerName = c.TrainerName, AuthorizedSignatory = c.AuthorizedSignatory, Status = c.Status,
            IssuedOn = c.IssuedOn, IssuedBy = c.IssuedBy != null && users != null && users.TryGetValue(c.IssuedBy, out var n) ? n : c.IssuedBy,
            CancelReason = c.CancelReason, IsReissue = c.ReissueOfId != null
        };

        public async Task<CertificateListResult> CertificatesAsync(ClaimsPrincipal user, CertificateQuery q, CancellationToken ct = default)
        {
            var (tenant, scope) = await ScopeAsync(user, ct);
            var (page, size) = Paging(q.Page, q.PageSize);
            var all = _db.TrainingCertificates.AsNoTracking().Where(c => c.TenantId == tenant);
            var query = CertQuery(tenant, scope, q);
            var total = await query.CountAsync(ct);
            var rows = await query.OrderByDescending(c => c.IssuedOn).Skip((page - 1) * size).Take(size).ToListAsync(ct);
            var users = await UserNamesAsync(rows.Select(r => r.IssuedBy), ct);
            var baseQ = CertQuery(tenant, scope, new CertificateQuery());
            var res = new CertificateListResult { Items = rows.Select(r => Map(r, users)).ToList(), TotalCount = total, Page = page, PageSize = size };
            res.Summary.Total = await baseQ.CountAsync(ct);
            res.Summary.Issued = await baseQ.CountAsync(c => c.Status == TrainingCertificateStatus.Issued, ct);
            res.Summary.Cancelled = await baseQ.CountAsync(c => c.Status == TrainingCertificateStatus.Cancelled, ct);
            // completed (decision) with no live certificate yet
            var certified = _db.TrainingCertificates.Where(c => c.TenantId == tenant && c.Status == TrainingCertificateStatus.Issued).Select(c => c.TrainingCompletionId);
            var comp = _db.TrainingCompletions.Where(c => c.TenantId == tenant && c.Status == TrainingCompletionStatus.Completed && !certified.Contains(c.Id));
            if (!scope.AllBranches) { var ids = scope.BranchIds.ToList(); comp = comp.Where(c => c.Trainee!.BranchId != null && ids.Contains(c.Trainee.BranchId)); }
            res.Summary.Pending = await comp.CountAsync(ct);
            return res;
        }

        public async Task<List<CertificateDto>> CertificatesExportAsync(ClaimsPrincipal user, CertificateQuery q, CancellationToken ct = default)
        {
            var (tenant, scope) = await ScopeAsync(user, ct);
            var rows = await CertQuery(tenant, scope, q).OrderByDescending(c => c.IssuedOn).Take(ExportCap).ToListAsync(ct);
            var users = await UserNamesAsync(rows.Select(r => r.IssuedBy), ct);
            return rows.Select(r => Map(r, users)).ToList();
        }

        public async Task<CertificateDto?> GetCertificateAsync(ClaimsPrincipal user, string id, CancellationToken ct = default)
        {
            var (tenant, scope) = await ScopeAsync(user, ct);
            var c = await CertQuery(tenant, scope, new CertificateQuery()).FirstOrDefaultAsync(x => x.Id == id, ct);
            if (c == null) return null;
            var users = await UserNamesAsync(new[] { c.IssuedBy }, ct);
            return await WithBrandAsync(Map(c, users), tenant, ct);
        }

        /// <summary>Adds the institute name and logo from Company master (the same logo the rest of the application uses).</summary>
        private async Task<CertificateDto> WithBrandAsync(CertificateDto dto, string tenant, CancellationToken ct)
        {
            var co = await _db.Companies.AsNoTracking().Where(x => x.TenantId == tenant).OrderBy(x => x.CreatedOn).Select(x => new { x.Name, x.Logo }).FirstOrDefaultAsync(ct);
            dto.CompanyName = co?.Name; dto.CompanyLogoUrl = co?.Logo;
            return dto;
        }

        /// <summary>Verification by certificate number or verification code. Tenant scoped (not branch scoped, so any HR user can verify).</summary>
        public async Task<CertificateDto?> VerifyAsync(ClaimsPrincipal user, string? numberOrCode, CancellationToken ct = default)
        {
            var (tenant, _) = await ScopeAsync(user, ct);
            var key = numberOrCode?.Trim();
            if (string.IsNullOrEmpty(key)) return null;
            var c = await _db.TrainingCertificates.AsNoTracking().FirstOrDefaultAsync(x => x.TenantId == tenant && (x.CertificateNumber == key || x.VerificationCode == key), ct);
            return c == null ? null : await WithBrandAsync(Map(c), tenant, ct);
        }

        private static string NewVerificationCode()
        {
            const string alphabet = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";
            Span<byte> b = stackalloc byte[10]; RandomNumberGenerator.Fill(b);
            return new string(b.ToArray().Select(x => alphabet[x % alphabet.Length]).ToArray());
        }

        private async Task<string> NextCertificateNumberAsync(string tenant, CancellationToken ct)
        {
            var prefix = $"CERT-{DateTime.Today:yyyy}-";
            var existing = await _db.TrainingCertificates.IgnoreQueryFilters().Where(c => c.TenantId == tenant && c.CertificateNumber.StartsWith(prefix)).Select(c => c.CertificateNumber).ToListAsync(ct);
            int max = 0;
            foreach (var n in existing) if (int.TryParse(n[prefix.Length..], out var v) && v > max) max = v;
            return $"{prefix}{max + 1:00000}";
        }

        private async Task<TrainingCertificate> BuildCertificateAsync(string tenant, string by, TrainingCompletion comp, string? signatory, string? reissueOf, CancellationToken ct)
        {
            var t = comp.Trainee!;
            var b = await _db.TrainingBatches.AsNoTracking().Include(x => x.TrainingProgram).Include(x => x.Trainer).FirstOrDefaultAsync(x => x.Id == comp.TrainingBatchId, ct) ?? throw Err("Batch not found.");
            var cert = new TrainingCertificate
            { Id = new TrainingCertificate().GetNewId(),
                TenantId = tenant, CertificateNumber = await NextCertificateNumberAsync(tenant, ct), VerificationCode = NewVerificationCode(),
                TraineeId = t.Id, TrainingCompletionId = comp.Id, TrainingBatchId = b.Id, TraineeName = t.FullName, TraineeCode = t.TraineeCode,
                ProgramName = b.TrainingProgram?.Name ?? "", BatchName = b.Name, TrainingFrom = b.StartDate, TrainingTo = b.EndDate,
                CompletionDate = comp.CompletionDate ?? DateTime.Today, Grade = comp.Grade, TrainerName = b.Trainer?.Name,
                AuthorizedSignatory = Clean(signatory, 150), Status = TrainingCertificateStatus.Issued, IssuedOn = DateTime.UtcNow, IssuedBy = by,
                ReissueOfId = reissueOf, CreatedBy = by, CreatedOn = DateTime.UtcNow
            };
            cert.Id = cert.GetNewId();
            _db.TrainingCertificates.Add(cert);
            return cert;
        }

        public async Task<TrainingActionResult> IssueCertificateAsync(ClaimsPrincipal user, CertificateIssueRequest req, CancellationToken ct = default)
        {
            var (tenant, scope) = await ScopeAsync(user, ct);
            var by = UserId(user);
            if (string.IsNullOrEmpty(req?.CompletionId)) throw Err("Select a completed trainee.");
            var comp = await LoadCompletionAsync(tenant, scope, req.CompletionId!, ct);
            if (comp.Status != TrainingCompletionStatus.Completed) throw Err("A certificate can be issued only for a completed training.");
            if (await _db.TrainingCertificates.AnyAsync(c => c.TrainingCompletionId == comp.Id && c.Status == TrainingCertificateStatus.Issued, ct))
                throw Err("A valid certificate already exists for this completion. Cancel it first to reissue.");
            var cert = await BuildCertificateAsync(tenant, by, comp, req.AuthorizedSignatory, null, ct);
            Audit(tenant, by, "TrainingCertificate", cert.Id, "Issued", $"{cert.CertificateNumber} issued to {cert.TraineeName} ({cert.TraineeCode}).");
            Audit(tenant, by, "Trainee", comp.TraineeId, "Certificate", $"Certificate {cert.CertificateNumber} issued.");
            await _db.SaveChangesAsync(ct);
            return new TrainingActionResult { Id = cert.Id, Message = $"Certificate {cert.CertificateNumber} issued." };
        }

        private async Task<TrainingCertificate> LoadCertAsync(string tenant, BranchAccessScope scope, string id, CancellationToken ct)
        {
            var c = await _db.TrainingCertificates.FirstOrDefaultAsync(x => x.Id == id && x.TenantId == tenant, ct) ?? throw Err("Certificate not found.");
            if (!await ScopedTrainees(tenant, scope).AnyAsync(t => t.Id == c.TraineeId, ct)) throw Err("Certificate not found.");
            return c;
        }

        public async Task<TrainingActionResult> CancelCertificateAsync(ClaimsPrincipal user, string id, CertificateReasonRequest req, CancellationToken ct = default)
        {
            var (tenant, scope) = await ScopeAsync(user, ct);
            var by = UserId(user);
            var c = await LoadCertAsync(tenant, scope, id, ct);
            if (c.Status != TrainingCertificateStatus.Issued) throw Err("This certificate is already cancelled.");
            var reason = Clean(req?.Remarks, 500) ?? throw Err("A cancellation reason is required.");
            c.Status = TrainingCertificateStatus.Cancelled; c.CancelReason = reason; c.CancelledBy = by; c.CancelledOn = DateTime.UtcNow; c.ModifiedBy = by; c.ModifiedOn = DateTime.UtcNow;
            Audit(tenant, by, "TrainingCertificate", c.Id, "Cancelled", $"{c.CertificateNumber} cancelled: {reason}");
            await _db.SaveChangesAsync(ct);
            return new TrainingActionResult { Id = c.Id, Message = $"Certificate {c.CertificateNumber} cancelled." };
        }

        public async Task<TrainingActionResult> ReissueCertificateAsync(ClaimsPrincipal user, string id, CertificateReasonRequest req, CancellationToken ct = default)
        {
            var (tenant, scope) = await ScopeAsync(user, ct);
            var by = UserId(user);
            var old = await LoadCertAsync(tenant, scope, id, ct);
            var reason = Clean(req?.Remarks, 500) ?? throw Err("A reason for reissue is required.");
            var comp = await LoadCompletionAsync(tenant, scope, old.TrainingCompletionId, ct);
            if (comp.Status != TrainingCompletionStatus.Completed) throw Err("The training completion is no longer valid.");
            if (old.Status == TrainingCertificateStatus.Issued)
            {
                old.Status = TrainingCertificateStatus.Cancelled; old.CancelReason = $"Reissued: {reason}"; old.CancelledBy = by; old.CancelledOn = DateTime.UtcNow; old.ModifiedBy = by; old.ModifiedOn = DateTime.UtcNow;
            }
            else if (await _db.TrainingCertificates.AnyAsync(c => c.TrainingCompletionId == comp.Id && c.Status == TrainingCertificateStatus.Issued, ct))
                throw Err("A valid certificate already exists for this completion.");
            var cert = await BuildCertificateAsync(tenant, by, comp, req!.AuthorizedSignatory ?? old.AuthorizedSignatory, old.Id, ct);
            Audit(tenant, by, "TrainingCertificate", cert.Id, "Reissued", $"{cert.CertificateNumber} reissued (replaces {old.CertificateNumber}): {reason}");
            Audit(tenant, by, "TrainingCertificate", old.Id, "Superseded", $"Replaced by {cert.CertificateNumber}.");
            await _db.SaveChangesAsync(ct);
            return new TrainingActionResult { Id = cert.Id, Message = $"Certificate reissued as {cert.CertificateNumber}." };
        }

        // ================================================================== conversion
        private IQueryable<TrainingConversion> ConvQuery(string tenant, BranchAccessScope scope, ConversionQuery q)
        {
            var query = _db.TrainingConversions.AsNoTracking().Where(c => c.TenantId == tenant);
            if (!scope.AllBranches) { var ids = scope.BranchIds.ToList(); query = query.Where(c => c.Trainee!.BranchId != null && ids.Contains(c.Trainee.BranchId)); }
            if (!string.IsNullOrWhiteSpace(q.Status)) query = query.Where(c => c.Status == q.Status);
            if (!string.IsNullOrWhiteSpace(q.Search)) { var s = Like(q.Search!); query = query.Where(c => c.Trainee!.FullName.Contains(s) || c.Trainee.TraineeCode.Contains(s)); }
            return query;
        }

        private async Task<List<ConversionDto>> MapConvAsync(IEnumerable<TrainingConversion> rows, CancellationToken ct)
        {
            var list = rows.ToList();
            var tIds = list.Select(r => r.TraineeId).Distinct().ToList();
            var trainees = await _db.Trainees.AsNoTracking().Where(t => tIds.Contains(t.Id))
                .Select(t => new { t.Id, t.TraineeCode, t.FullName, t.Mobile, t.Email, t.ActualEndDate, Edu = t.Education.Count, Docs = t.Documents.Count }).ToListAsync(ct);
            var bIds = list.Select(r => r.BranchId).Where(x => x != null).Distinct().ToList();
            var dIds = list.Select(r => r.DepartmentId).Where(x => x != null).Distinct().ToList();
            var gIds = list.Select(r => r.DesignationId).Where(x => x != null).Distinct().ToList();
            var eIds = list.Select(r => r.EmployeeId).Where(x => x != null).Distinct().ToList();
            var branches = await _db.Branches.AsNoTracking().Where(x => bIds.Contains(x.Id)).ToDictionaryAsync(x => x.Id, x => x.Name, ct);
            var depts = await _db.Departments.AsNoTracking().Where(x => dIds.Contains(x.Id)).ToDictionaryAsync(x => x.Id, x => x.Name, ct);
            var desigs = await _db.Designations.AsNoTracking().Where(x => gIds.Contains(x.Id)).ToDictionaryAsync(x => x.Id, x => x.Name, ct);
            var emps = await _db.Employees.AsNoTracking().Where(x => eIds.Contains(x.Id)).Select(x => new { x.Id, x.EmployeeCode, x.FirstName, x.LastName }).ToDictionaryAsync(x => x.Id, ct);
            return list.Select(r =>
            {
                var t = trainees.FirstOrDefault(x => x.Id == r.TraineeId);
                emps.TryGetValue(r.EmployeeId ?? "", out var e);
                return new ConversionDto
                {
                    Id = r.Id, TraineeId = r.TraineeId, TraineeCode = t?.TraineeCode, TraineeName = t?.FullName, Status = r.Status,
                    BranchId = r.BranchId, BranchName = r.BranchId != null && branches.TryGetValue(r.BranchId, out var bn) ? bn : null,
                    DepartmentId = r.DepartmentId, DepartmentName = r.DepartmentId != null && depts.TryGetValue(r.DepartmentId, out var dn) ? dn : null,
                    DesignationId = r.DesignationId, DesignationName = r.DesignationId != null && desigs.TryGetValue(r.DesignationId, out var gn) ? gn : null,
                    ProposedJoiningDate = r.ProposedJoiningDate, InitiateProbation = r.InitiateProbation, Remarks = r.Remarks,
                    EmployeeId = r.EmployeeId, EmployeeCode = e?.EmployeeCode, EmployeeName = e == null ? null : $"{e.FirstName} {e.LastName}".Trim(),
                    ConvertedOn = r.ConvertedOn, CancelReason = r.CancelReason, EducationCount = t?.Edu ?? 0, DocumentCount = t?.Docs ?? 0,
                    Mobile = t?.Mobile, Email = t?.Email, TraineeEndDate = t?.ActualEndDate
                };
            }).ToList();
        }

        public async Task<ConversionLookups> ConversionLookupsAsync(ClaimsPrincipal user, CancellationToken ct = default)
        {
            var (tenant, scope) = await ScopeAsync(user, ct);
            var busy = _db.TrainingConversions.Where(c => c.TenantId == tenant && c.Status != TrainingConversionStatus.Cancelled).Select(c => c.TraineeId);
            var items = await ScopedTrainees(tenant, scope).AsNoTracking().Where(t => t.Status == TraineeStatus.Completed && !busy.Contains(t.Id))
                .OrderBy(t => t.TraineeCode).Take(500)
                .Select(t => new EligibleTraineeItem { Id = t.Id, TraineeCode = t.TraineeCode, FullName = t.FullName, Mobile = t.Mobile, Status = t.Status }).ToListAsync(ct);
            return new ConversionLookups { Trainees = items };
        }

        public async Task<ConversionListResult> ConversionsAsync(ClaimsPrincipal user, ConversionQuery q, CancellationToken ct = default)
        {
            var (tenant, scope) = await ScopeAsync(user, ct);
            var (page, size) = Paging(q.Page, q.PageSize);
            var query = ConvQuery(tenant, scope, q);
            var total = await query.CountAsync(ct);
            var rows = await query.OrderByDescending(c => c.CreatedOn).Skip((page - 1) * size).Take(size).ToListAsync(ct);
            var res = new ConversionListResult { Items = await MapConvAsync(rows, ct), TotalCount = total, Page = page, PageSize = size };
            var all = ConvQuery(tenant, scope, new ConversionQuery());
            res.Summary.Initiated = await all.CountAsync(c => c.Status == TrainingConversionStatus.Initiated, ct);
            res.Summary.Converted = await all.CountAsync(c => c.Status == TrainingConversionStatus.Converted, ct);
            res.Summary.Cancelled = await all.CountAsync(c => c.Status == TrainingConversionStatus.Cancelled, ct);
            var busy = _db.TrainingConversions.Where(c => c.TenantId == tenant && c.Status != TrainingConversionStatus.Cancelled).Select(c => c.TraineeId);
            res.Summary.Eligible = await ScopedTrainees(tenant, scope).CountAsync(t => t.Status == TraineeStatus.Completed && !busy.Contains(t.Id), ct);
            return res;
        }

        public async Task<ConversionDto?> GetConversionAsync(ClaimsPrincipal user, string id, CancellationToken ct = default)
        {
            var (tenant, scope) = await ScopeAsync(user, ct);
            var c = await ConvQuery(tenant, scope, new ConversionQuery()).FirstOrDefaultAsync(x => x.Id == id, ct);
            return c == null ? null : (await MapConvAsync(new[] { c }, ct)).First();
        }

        /// <summary>Pre-fills a new conversion from the trainee's own profile (branch / department / designation / end date).</summary>
        public async Task<ConversionDto?> PreviewConversionAsync(ClaimsPrincipal user, string traineeId, CancellationToken ct = default)
        {
            var (tenant, scope) = await ScopeAsync(user, ct);
            var t = await ScopedTrainees(tenant, scope).AsNoTracking().Include(x => x.Education).Include(x => x.Documents).FirstOrDefaultAsync(x => x.Id == traineeId, ct);
            if (t == null) return null;
            var c = new TrainingConversion { Id = new TrainingConversion().GetNewId(), TraineeId = t.Id, BranchId = t.BranchId, DepartmentId = t.DepartmentId, DesignationId = t.DesignationId, ProposedJoiningDate = DateTime.Today };
            var d = (await MapConvAsync(new[] { c }, ct)).First();
            d.Id = null; d.Status = null; d.TraineeCode = t.TraineeCode; d.TraineeName = t.FullName;
            return d;
        }

        public async Task<TrainingActionResult> InitiateConversionAsync(ClaimsPrincipal user, ConversionDto dto, CancellationToken ct = default)
        {
            var (tenant, scope) = await ScopeAsync(user, ct);
            var by = UserId(user);
            if (string.IsNullOrEmpty(dto?.TraineeId)) throw Err("Select a trainee.");
            var t = await ScopedTrainees(tenant, scope).FirstOrDefaultAsync(x => x.Id == dto.TraineeId, ct) ?? throw Err("Trainee not found.");
            if (t.Status != TraineeStatus.Completed) throw Err("Only trainees who have completed training can be converted.");
            if (await _db.TrainingConversions.AnyAsync(c => c.TraineeId == t.Id && c.Status != TrainingConversionStatus.Cancelled, ct)) throw Err("A conversion already exists for this trainee.");
            var completed = await _db.TrainingCompletions.AnyAsync(c => c.TraineeId == t.Id && c.Status == TrainingCompletionStatus.Completed, ct);
            if (!completed) throw Err("No approved training completion was found for this trainee. Complete the evaluation first.");
            if (string.IsNullOrEmpty(dto.BranchId)) throw Err("Branch is required.");
            if (string.IsNullOrEmpty(dto.DepartmentId)) throw Err("Department is required.");
            if (string.IsNullOrEmpty(dto.DesignationId)) throw Err("Designation is required.");
            if (dto.ProposedJoiningDate == null) throw Err("Joining date is required.");
            if (dto.ProposedJoiningDate.Value.Date < (t.ActualEndDate ?? t.JoiningDate).Date) throw Err("Joining date cannot be before the training end date.");
            if (!scope.AllBranches && !scope.BranchIds.Contains(dto.BranchId!)) throw Err("You cannot convert into a branch outside your access.");
            if (!await _db.Branches.AnyAsync(x => x.Id == dto.BranchId && x.TenantId == tenant, ct)) throw Err("Invalid branch.");
            if (!await _db.Departments.AnyAsync(x => x.Id == dto.DepartmentId && x.TenantId == tenant, ct)) throw Err("Invalid department.");
            if (!await _db.Designations.AnyAsync(x => x.Id == dto.DesignationId && x.TenantId == tenant, ct)) throw Err("Invalid designation.");

            var c = new TrainingConversion
            { Id = new TrainingConversion().GetNewId(),
                TenantId = tenant, TraineeId = t.Id, Status = TrainingConversionStatus.Initiated, BranchId = dto.BranchId, DepartmentId = dto.DepartmentId, DesignationId = dto.DesignationId,
                ProposedJoiningDate = dto.ProposedJoiningDate.Value.Date, InitiateProbation = dto.InitiateProbation, Remarks = Clean(dto.Remarks, 500), CreatedBy = by, CreatedOn = DateTime.UtcNow
            };
            c.Id = c.GetNewId();
            _db.TrainingConversions.Add(c);
            Audit(tenant, by, "TrainingConversion", c.Id, "Initiated", $"Conversion initiated for {t.TraineeCode} {t.FullName}.");
            Audit(tenant, by, "Trainee", t.Id, "Conversion", "Employee conversion initiated.");
            await _db.SaveChangesAsync(ct);
            return new TrainingActionResult { Id = c.Id, Message = "Conversion initiated. Create the employee in Employee Master, then link it here." };
        }

        public async Task<TrainingActionResult> LinkEmployeeAsync(ClaimsPrincipal user, string id, ConversionLinkRequest req, CancellationToken ct = default)
        {
            var (tenant, scope) = await ScopeAsync(user, ct);
            var by = UserId(user);
            var c = await _db.TrainingConversions.Include(x => x.Trainee).FirstOrDefaultAsync(x => x.Id == id && x.TenantId == tenant, ct) ?? throw Err("Conversion not found.");
            if (c.Trainee == null || !await ScopedTrainees(tenant, scope).AnyAsync(t => t.Id == c.TraineeId, ct)) throw Err("Conversion not found.");
            if (c.Status != TrainingConversionStatus.Initiated) throw Err($"This conversion is already '{c.Status}'.");
            if (string.IsNullOrEmpty(req?.EmployeeId)) throw Err("Select the employee.");
            var emp = await _db.Employees.FirstOrDefaultAsync(e => e.Id == req.EmployeeId && e.TenantId == tenant, ct) ?? throw Err("Employee not found.");
            if (await _db.TrainingConversions.AnyAsync(x => x.EmployeeId == emp.Id && x.Status == TrainingConversionStatus.Converted, ct)) throw Err("This employee is already linked to another trainee.");
            if (c.Trainee.Status != TraineeStatus.Completed) throw Err("The trainee is no longer in 'Completed' status.");

            var from = c.Trainee.Status;
            c.EmployeeId = emp.Id; c.Status = TrainingConversionStatus.Converted; c.ConvertedOn = DateTime.UtcNow; c.ConvertedBy = by;
            c.Remarks = Clean(req.Remarks, 500) ?? c.Remarks; c.ModifiedBy = by; c.ModifiedOn = DateTime.UtcNow;
            c.Trainee.Status = TraineeStatus.Converted; c.Trainee.ModifiedBy = by; c.Trainee.ModifiedOn = DateTime.UtcNow;
            var h = new TraineeStatusHistory { Id = new TraineeStatusHistory().GetNewId(), TenantId = tenant, TraineeId = c.TraineeId, FromStatus = from, ToStatus = TraineeStatus.Converted, EffectiveDate = DateTime.Today, Remarks = $"Converted to employee {emp.EmployeeCode}", ChangedBy = by, ChangedOn = DateTime.UtcNow, CreatedBy = by, CreatedOn = DateTime.UtcNow };
            h.Id = h.GetNewId(); _db.TraineeStatusHistories.Add(h);
            Audit(tenant, by, "TrainingConversion", c.Id, "Converted", $"{c.Trainee.TraineeCode} linked to employee {emp.EmployeeCode}.");
            Audit(tenant, by, "Trainee", c.TraineeId, "Status", $"{from} -> {TraineeStatus.Converted} (employee {emp.EmployeeCode}).");
            await _db.SaveChangesAsync(ct);
            return new TrainingActionResult { Id = c.Id, Message = $"Linked to employee {emp.EmployeeCode}. Trainee marked as Converted." };
        }

        public async Task<TrainingActionResult> CancelConversionAsync(ClaimsPrincipal user, string id, CertificateReasonRequest req, CancellationToken ct = default)
        {
            var (tenant, scope) = await ScopeAsync(user, ct);
            var by = UserId(user);
            var c = await _db.TrainingConversions.Include(x => x.Trainee).FirstOrDefaultAsync(x => x.Id == id && x.TenantId == tenant, ct) ?? throw Err("Conversion not found.");
            if (!await ScopedTrainees(tenant, scope).AnyAsync(t => t.Id == c.TraineeId, ct)) throw Err("Conversion not found.");
            if (c.Status != TrainingConversionStatus.Initiated) throw Err("Only an initiated conversion can be cancelled.");
            var reason = Clean(req?.Remarks, 500) ?? throw Err("A cancellation reason is required.");
            c.Status = TrainingConversionStatus.Cancelled; c.CancelReason = reason; c.ModifiedBy = by; c.ModifiedOn = DateTime.UtcNow;
            Audit(tenant, by, "TrainingConversion", c.Id, "Cancelled", $"Conversion cancelled: {reason}");
            await _db.SaveChangesAsync(ct);
            return new TrainingActionResult { Id = c.Id, Message = "Conversion cancelled." };
        }

        private async Task<bool> LoadCompletionOrNullAsync(string tenant, BranchAccessScope scope, string id, CancellationToken ct)
        {
            var tid = await _db.TrainingCompletions.AsNoTracking().Where(x => x.Id == id && x.TenantId == tenant).Select(x => x.TraineeId).FirstOrDefaultAsync(ct);
            return tid != null && await ScopedTrainees(tenant, scope).AnyAsync(t => t.Id == tid, ct);
        }

        public async Task<List<TraineeHistoryItem>> HistoryAsync(ClaimsPrincipal user, string entityType, string entityId, CancellationToken ct = default)
        {
            var (tenant, scope) = await ScopeAsync(user, ct);
            var allowed = entityType switch
            {
                "TrainingCompletion" => await LoadCompletionOrNullAsync(tenant, scope, entityId, ct),
                "TrainingCertificate" => await CertQuery(tenant, scope, new CertificateQuery()).AnyAsync(x => x.Id == entityId, ct),
                "TrainingConversion" => await ConvQuery(tenant, scope, new ConversionQuery()).AnyAsync(x => x.Id == entityId, ct),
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
