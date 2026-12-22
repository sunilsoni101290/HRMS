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
    /// <summary>HR side of attendance corrections: list (branch scoped), approve (writes the attendance mark) and reject (reason required).</summary>
    public class TraineeAttendanceCorrectionAdminService : ITraineeAttendanceCorrectionAdminService
    {
        private readonly ApplicationDbContext _db;
        private readonly IBranchEmployeeService _branchScope;
        public TraineeAttendanceCorrectionAdminService(ApplicationDbContext db, IBranchEmployeeService branchScope) { _db = db; _branchScope = branchScope; }

        private static InvalidOperationException Err(string m) => new(m);

        private async Task<(string Tenant, string By, Application.DTOs.Dropdown.BranchAccessScope Scope)> CtxAsync(ClaimsPrincipal u, CancellationToken ct)
        {
            var scope = await _branchScope.GetScopeAsync(u, ct);
            var tenant = !string.IsNullOrEmpty(scope.TenantId) ? scope.TenantId : (u.FindFirst("TenantId")?.Value ?? "");
            if (string.IsNullOrEmpty(tenant)) throw new UnauthorizedAccessException("Session expired.");
            return (tenant, u.FindFirst("UserId")?.Value ?? "System", scope);
        }

        public async Task<List<AttendanceCorrectionItem>> ListAsync(ClaimsPrincipal user, EnrollmentRequestQuery q, CancellationToken ct = default)
        {
            var (tenant, _, scope) = await CtxAsync(user, ct);
            return await CorrectionQueries.LoadAsync(_db, tenant, null, q?.Status, q?.Search, scope.AllBranches ? null : scope.BranchIds.ToList(), ct);
        }

        private async Task<TraineeAttendanceCorrection> PendingAsync(string tenant, Application.DTOs.Dropdown.BranchAccessScope scope, string id, CancellationToken ct)
        {
            var c = await _db.TraineeAttendanceCorrections.FirstOrDefaultAsync(x => x.Id == id && x.TenantId == tenant, ct) ?? throw Err("Request not found.");
            var tq = _db.Trainees.Where(t => t.TenantId == tenant && t.Id == c.TraineeId);
            if (!scope.AllBranches) { var ids = scope.BranchIds.ToList(); tq = tq.Where(t => t.BranchId != null && ids.Contains(t.BranchId)); }
            if (!await tq.AnyAsync(ct)) throw Err("Request not found.");
            if (c.Status != EnrollmentRequestStatus.Pending) throw Err($"This request is already {c.Status}.");
            return c;
        }

        private static string? Trim(string? s)
        {
            var v = string.IsNullOrWhiteSpace(s) ? null : s.Trim();
            if (v != null && v.Length > 500) throw Err("Remarks are too long (maximum 500 characters).");
            return v;
        }

        public async Task ApproveAsync(ClaimsPrincipal user, EnrollmentRequestDecision req, CancellationToken ct = default)
        {
            var (tenant, by, scope) = await CtxAsync(user, ct);
            var c = await PendingAsync(tenant, scope, req?.Id ?? "", ct);
            var remarks = Trim(req?.Remarks);
            var s = await _db.TrainingSessions.FirstOrDefaultAsync(x => x.Id == c.TrainingSessionId && x.TenantId == tenant, ct) ?? throw Err("The session no longer exists.");
            if (s.Status == TrainingSessionStatus.Cancelled) throw Err("The session was cancelled; reject this request.");
            if (!await _db.TrainingBatchTrainees.AnyAsync(x => x.TenantId == tenant && x.TrainingBatchId == s.TrainingBatchId && x.TraineeId == c.TraineeId && x.Status == "Enrolled", ct))
                throw Err("The trainee is no longer enrolled in this batch; reject this request.");

            var note = ("Corrected on trainee request: " + c.Reason); if (note.Length > 300) note = note.Substring(0, 300);
            var m = await _db.TrainingAttendances.FirstOrDefaultAsync(x => x.TenantId == tenant && x.TrainingSessionId == s.Id && x.TraineeId == c.TraineeId, ct);
            if (m == null)
                _db.TrainingAttendances.Add(new TrainingAttendance { Id = new TrainingAttendance().GetNewId(), TenantId = tenant, TrainingSessionId = s.Id, TraineeId = c.TraineeId, Status = c.RequestedStatus, Remarks = note, CreatedBy = by, CreatedOn = DateTime.UtcNow });
            else { m.Status = c.RequestedStatus; m.Remarks = note; m.ModifiedBy = by; m.ModifiedOn = DateTime.UtcNow; }

            c.Status = EnrollmentRequestStatus.Approved; c.DecidedBy = by; c.DecidedOn = DateTime.UtcNow; c.DecisionRemarks = remarks; c.ModifiedBy = by; c.ModifiedOn = DateTime.UtcNow;
            Audit(tenant, by, c.Id, "Approved", $"Attendance changed {c.CurrentStatus} to {c.RequestedStatus} for session {s.Code}" + (remarks != null ? ": " + remarks : ""));
            await _db.SaveChangesAsync(ct);
        }

        public async Task RejectAsync(ClaimsPrincipal user, EnrollmentRequestDecision req, CancellationToken ct = default)
        {
            var (tenant, by, scope) = await CtxAsync(user, ct);
            var remarks = Trim(req?.Remarks) ?? throw Err("Enter a reason for rejecting the request.");
            var c = await PendingAsync(tenant, scope, req?.Id ?? "", ct);
            c.Status = EnrollmentRequestStatus.Rejected; c.DecidedBy = by; c.DecidedOn = DateTime.UtcNow; c.DecisionRemarks = remarks; c.ModifiedBy = by; c.ModifiedOn = DateTime.UtcNow;
            Audit(tenant, by, c.Id, "Rejected", "Attendance correction rejected: " + remarks);
            await _db.SaveChangesAsync(ct);
        }

        private void Audit(string tenant, string by, string id, string action, string summary) =>
            _db.TrainingAuditLogs.Add(new TrainingAuditLog { Id = new TrainingAuditLog().GetNewId(), TenantId = tenant, EntityType = "AttendanceCorrection", EntityId = id, Action = action, Summary = summary,
                ActionBy = by, ActionOn = DateTime.UtcNow, CreatedBy = by, CreatedOn = DateTime.UtcNow });
    }
}
