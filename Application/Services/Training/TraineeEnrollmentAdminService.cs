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
    /// <summary>
    /// HR side of enrollment requests. Approval delegates to the existing batch enrolment (TrainingPlanningService.EnrollAsync) so capacity,
    /// batch status, trainee status, branch scope and date-clash rules are enforced in exactly one place.
    /// </summary>
    public class TraineeEnrollmentAdminService : ITraineeEnrollmentAdminService
    {
        private readonly ApplicationDbContext _db;
        private readonly IBranchEmployeeService _branchScope;
        private readonly ITrainingPlanningService _planning;
        public TraineeEnrollmentAdminService(ApplicationDbContext db, IBranchEmployeeService branchScope, ITrainingPlanningService planning)
        { _db = db; _branchScope = branchScope; _planning = planning; }

        private static InvalidOperationException Err(string m) => new(m);

        private async Task<(string Tenant, string By, Application.DTOs.Dropdown.BranchAccessScope Scope)> CtxAsync(ClaimsPrincipal u, CancellationToken ct)
        {
            var scope = await _branchScope.GetScopeAsync(u, ct);
            var tenant = !string.IsNullOrEmpty(scope.TenantId) ? scope.TenantId : (u.FindFirst("TenantId")?.Value ?? "");
            if (string.IsNullOrEmpty(tenant)) throw new UnauthorizedAccessException("Session expired.");
            return (tenant, u.FindFirst("UserId")?.Value ?? "System", scope);
        }

        public async Task<List<EnrollmentRequestItem>> ListAsync(ClaimsPrincipal user, EnrollmentRequestQuery q, CancellationToken ct = default)
        {
            var (tenant, _, scope) = await CtxAsync(user, ct);
            return await EnrollmentRequestQueries.LoadAsync(_db, tenant, null, q?.Status, q?.Search, scope.AllBranches ? null : scope.BranchIds.ToList(), ct);
        }

        private async Task<TraineeEnrollmentRequest> PendingAsync(string tenant, Application.DTOs.Dropdown.BranchAccessScope scope, string id, CancellationToken ct)
        {
            var r = await _db.TraineeEnrollmentRequests.FirstOrDefaultAsync(x => x.Id == id && x.TenantId == tenant, ct) ?? throw Err("Request not found.");
            var tq = _db.Trainees.Where(t => t.TenantId == tenant && t.Id == r.TraineeId);
            if (!scope.AllBranches) { var ids = scope.BranchIds.ToList(); tq = tq.Where(t => t.BranchId != null && ids.Contains(t.BranchId)); }
            if (!await tq.AnyAsync(ct)) throw Err("Request not found.");
            if (r.Status != EnrollmentRequestStatus.Pending) throw Err($"This request is already {r.Status}.");
            return r;
        }

        public async Task ApproveAsync(ClaimsPrincipal user, EnrollmentRequestDecision req, CancellationToken ct = default)
        {
            var (tenant, by, scope) = await CtxAsync(user, ct);
            var r = await PendingAsync(tenant, scope, req?.Id ?? "", ct);
            var remarks = Trim(req?.Remarks);

            bool already = await _db.TrainingBatchTrainees.AnyAsync(x => x.TenantId == tenant && x.TrainingBatchId == r.TrainingBatchId && x.TraineeId == r.TraineeId && x.Status == "Enrolled", ct);
            if (!already)
                await _planning.EnrollAsync(user, r.TrainingBatchId, new BatchEnrollRequest { TraineeIds = new List<string> { r.TraineeId } }, ct); // throws a readable message when a rule fails; the request then stays Pending

            r.Status = EnrollmentRequestStatus.Approved; r.DecidedBy = by; r.DecidedOn = DateTime.UtcNow; r.DecisionRemarks = remarks; r.ModifiedBy = by; r.ModifiedOn = DateTime.UtcNow;
            Audit(tenant, by, r.Id, "Approved", "Enrollment request approved" + (remarks != null ? ": " + remarks : ""));
            await _db.SaveChangesAsync(ct);
        }

        public async Task RejectAsync(ClaimsPrincipal user, EnrollmentRequestDecision req, CancellationToken ct = default)
        {
            var (tenant, by, scope) = await CtxAsync(user, ct);
            var remarks = Trim(req?.Remarks) ?? throw Err("Enter a reason for rejecting the request.");
            var r = await PendingAsync(tenant, scope, req?.Id ?? "", ct);
            r.Status = EnrollmentRequestStatus.Rejected; r.DecidedBy = by; r.DecidedOn = DateTime.UtcNow; r.DecisionRemarks = remarks; r.ModifiedBy = by; r.ModifiedOn = DateTime.UtcNow;
            Audit(tenant, by, r.Id, "Rejected", "Enrollment request rejected: " + remarks);
            await _db.SaveChangesAsync(ct);
        }

        private static string? Trim(string? s)
        {
            var v = string.IsNullOrWhiteSpace(s) ? null : s.Trim();
            if (v != null && v.Length > 500) throw Err("Remarks are too long (maximum 500 characters).");
            return v;
        }

        private void Audit(string tenant, string by, string requestId, string action, string summary) =>
            _db.TrainingAuditLogs.Add(new TrainingAuditLog
            {
                Id = new TrainingAuditLog().GetNewId(), TenantId = tenant, EntityType = "EnrollmentRequest", EntityId = requestId, Action = action, Summary = summary,
                ActionBy = by, ActionOn = DateTime.UtcNow, CreatedBy = by, CreatedOn = DateTime.UtcNow
            });
    }
}
