using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Claims;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Application.DTOs.Training;
using Application.Interfaces;
using Application.Interfaces.Training;
using Domain.Entities;
using Domain.Helper;
using Infrastructure;
using Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace Application.Services.Training
{
    /// <summary>
    /// HR side of the Trainee Self Service Portal: creates / activates / deactivates the login of a trainee and resets its password.
    /// Uses the existing Users / Roles / UserRoles tables (role code TRAINEE) plus TraineeUserMappings - no second authentication system.
    /// Every call is tenant scoped and limited to the caller's branch scope.
    /// </summary>
    public class TraineeAccessService : ITraineeAccessService
    {
        private static readonly Regex UserRx = new(@"^[A-Za-z0-9._@\-]{4,100}$", RegexOptions.Compiled);

        private readonly ApplicationDbContext _db;
        private readonly IBranchEmployeeService _branchScope;
        public TraineeAccessService(ApplicationDbContext db, IBranchEmployeeService branchScope) { _db = db; _branchScope = branchScope; }

        private static InvalidOperationException Err(string m) => new(m);

        private async Task<(string Tenant, string By, string CompanyId, Application.DTOs.Dropdown.BranchAccessScope Scope)> CtxAsync(ClaimsPrincipal u, CancellationToken ct)
        {
            var scope = await _branchScope.GetScopeAsync(u, ct);
            var tenant = !string.IsNullOrEmpty(scope.TenantId) ? scope.TenantId : (u.FindFirst("TenantId")?.Value ?? "");
            if (string.IsNullOrEmpty(tenant)) throw new UnauthorizedAccessException("Session expired.");
            return (tenant, u.FindFirst("UserId")?.Value ?? "System", u.FindFirst("CompanyId")?.Value ?? "", scope);
        }

        private IQueryable<Trainee> Scoped(string tenant, Application.DTOs.Dropdown.BranchAccessScope scope)
        {
            var q = _db.Trainees.Where(x => x.TenantId == tenant);
            if (!scope.AllBranches)
            {
                var ids = scope.BranchIds.ToList();
                q = q.Where(x => x.BranchId != null && ids.Contains(x.BranchId));
            }
            if (!string.IsNullOrEmpty(scope.DepartmentId)) { var d = scope.DepartmentId; q = q.Where(x => x.DepartmentId == d); }
            return q;
        }

        private static void CheckPassword(string? pw)
        {
            if (string.IsNullOrWhiteSpace(pw) || pw.Length < 8) throw Err("Password must be at least 8 characters.");
            if (!pw.Any(char.IsLetter) || !pw.Any(char.IsDigit)) throw Err("Password must contain at least one letter and one digit.");
        }

        public async Task<List<TraineeAccessItem>> ListAsync(ClaimsPrincipal user, TraineeAccessQuery query, CancellationToken ct = default)
        {
            var (tenant, _, _, scope) = await CtxAsync(user, ct);
            var q = Scoped(tenant, scope).AsNoTracking();
            if (!string.IsNullOrWhiteSpace(query?.Search))
            {
                var s = query.Search.Trim();
                q = q.Where(x => x.TraineeCode.Contains(s) || x.FullName.Contains(s) || (x.Mobile != null && x.Mobile.Contains(s)) || (x.Email != null && x.Email.Contains(s)));
            }
            if (!string.IsNullOrWhiteSpace(query?.Status)) { var st = query.Status.Trim(); q = q.Where(x => x.Status == st); }

            var rows = await (from t in q
                              join b in _db.Branches.AsNoTracking() on t.BranchId equals b.Id into bj
                              from b in bj.DefaultIfEmpty()
                              join m in _db.TraineeUserMappings.AsNoTracking() on t.Id equals m.TraineeId into mj
                              from m in mj.DefaultIfEmpty()
                              join u in _db.Users.AsNoTracking() on m.UserId equals u.Id into uj
                              from u in uj.DefaultIfEmpty()
                              orderby t.TraineeCode
                              select new TraineeAccessItem
                              {
                                  TraineeId = t.Id, TraineeCode = t.TraineeCode, FullName = t.FullName, Email = t.Email, Mobile = t.Mobile,
                                  Branch = b != null ? b.Name : null, TraineeStatus = t.Status,
                                  HasLogin = m != null, LoginActive = m != null && m.IsActive && u != null && u.IsActive,
                                  Username = u != null ? u.Username : null, LastLogin = u != null ? u.LastLoginDate : null,
                                  ActivatedOn = m != null ? m.ActivatedOn : (DateTime?)null, DeactivationReason = m != null ? m.DeactivationReason : null
                              }).Take(2000).ToListAsync(ct);
            return rows;
        }

        public async Task CreateLoginAsync(ClaimsPrincipal user, TraineeLoginCreateRequest req, CancellationToken ct = default)
        {
            var (tenant, by, actingCompany, scope) = await CtxAsync(user, ct);
            if (req == null || string.IsNullOrWhiteSpace(req.TraineeId)) throw Err("Select a trainee.");
            var t = await Scoped(tenant, scope).FirstOrDefaultAsync(x => x.Id == req.TraineeId, ct) ?? throw Err("Trainee not found.");
            if (t.Status == TraineeStatus.Converted) throw Err("A converted trainee is an employee now and should use the employee login.");
            if (await _db.TraineeUserMappings.AnyAsync(x => x.TraineeId == t.Id && x.TenantId == tenant, ct)) throw Err("This trainee already has a login. Use Activate or Reset Password.");

            var username = (string.IsNullOrWhiteSpace(req.Username) ? t.TraineeCode : req.Username).Trim();
            if (!UserRx.IsMatch(username)) throw Err("Username must be 4 to 100 characters: letters, digits and . _ @ - only.");
            CheckPassword(req.Password);
            if (await _db.Users.IgnoreQueryFilters().AnyAsync(x => x.Username == username, ct)) throw Err("This username is already taken. Choose another one.");

            var companyId = !string.IsNullOrEmpty(t.CompanyId) ? t.CompanyId : actingCompany;
            if (string.IsNullOrEmpty(companyId)) throw Err("The company of this trainee could not be determined.");

            var role = await _db.Roles.FirstOrDefaultAsync(x => x.TenantId == tenant && x.Code == ConstantHelper.TRAINEE, ct);
            if (role == null)
            {
                role = new Role { Id = new Role().GetNewId(), Name = "Trainee", Code = ConstantHelper.TRAINEE, Description = "Trainee Self Service Portal user", TenantId = tenant, CreatedBy = by, CreatedOn = DateTime.UtcNow };
                _db.Roles.Add(role);
            }

            var u = new User
            {
                Id = new User().GetNewId(), Username = username, Email = t.Email, PhoneNumber = t.Mobile != null && t.Mobile.Length <= 15 ? t.Mobile : null,
                TenantId = tenant, CompanyId = companyId, BranchId = t.BranchId, EmployeeId = null,
                PasswordHash = BCrypt.Net.BCrypt.HashPassword(req.Password), PasswordChangedOn = DateTime.UtcNow,
                CreatedBy = by, CreatedOn = DateTime.UtcNow
            };
            _db.Users.Add(u);
            _db.UserRoles.Add(new UserRole { Id = new UserRole().GetNewId(), UserId = u.Id, RoleId = role.Id, CreatedBy = by, CreatedOn = DateTime.UtcNow });
            _db.TraineeUserMappings.Add(new TraineeUserMapping { Id = new TraineeUserMapping().GetNewId(), TenantId = tenant, TraineeId = t.Id, UserId = u.Id, ActivatedOn = DateTime.UtcNow, CreatedBy = by, CreatedOn = DateTime.UtcNow });
            Audit(tenant, by, t.Id, "LoginCreated", $"{t.TraineeCode}: portal login '{username}' created.");
            await _db.SaveChangesAsync(ct);
        }

        public async Task ResetPasswordAsync(ClaimsPrincipal user, TraineeLoginPasswordRequest req, CancellationToken ct = default)
        {
            var (tenant, by, _, scope) = await CtxAsync(user, ct);
            var (t, m, u) = await LoadAsync(tenant, scope, req?.TraineeId, ct);
            CheckPassword(req!.Password);
            u.PasswordHash = BCrypt.Net.BCrypt.HashPassword(req.Password);
            u.PasswordChangedOn = DateTime.UtcNow; u.IsLocked = false; u.AccessFailedCount = 0; u.LockoutEnd = null;
            m.PasswordResetOn = DateTime.UtcNow; m.ModifiedBy = by;
            Audit(tenant, by, t.Id, "PasswordReset", $"{t.TraineeCode}: portal password reset.");
            await _db.SaveChangesAsync(ct);
        }

        public async Task SetActiveAsync(ClaimsPrincipal user, string traineeId, bool active, string? reason, CancellationToken ct = default)
        {
            var (tenant, by, _, scope) = await CtxAsync(user, ct);
            var (t, m, u) = await LoadAsync(tenant, scope, traineeId, ct);
            if (!active && string.IsNullOrWhiteSpace(reason)) throw Err("A reason is required to deactivate a login.");
            if (active && t.Status == TraineeStatus.Converted) throw Err("A converted trainee cannot use the trainee portal.");
            m.IsActive = active; u.IsActive = active; m.ModifiedBy = by;
            m.DeactivatedOn = active ? null : DateTime.UtcNow;
            m.DeactivationReason = active ? null : reason!.Trim().Substring(0, Math.Min(300, reason.Trim().Length));
            if (active) m.ActivatedOn = DateTime.UtcNow;
            Audit(tenant, by, t.Id, active ? "LoginActivated" : "LoginDeactivated", $"{t.TraineeCode}: portal login {(active ? "activated" : "deactivated")}.");
            await _db.SaveChangesAsync(ct);
        }

        private async Task<(Trainee T, TraineeUserMapping M, User U)> LoadAsync(string tenant, Application.DTOs.Dropdown.BranchAccessScope scope, string? traineeId, CancellationToken ct)
        {
            if (string.IsNullOrWhiteSpace(traineeId)) throw Err("Select a trainee.");
            var t = await Scoped(tenant, scope).FirstOrDefaultAsync(x => x.Id == traineeId, ct) ?? throw Err("Trainee not found.");
            var m = await _db.TraineeUserMappings.FirstOrDefaultAsync(x => x.TraineeId == t.Id && x.TenantId == tenant, ct) ?? throw Err("This trainee does not have a login yet.");
            var u = await _db.Users.FirstOrDefaultAsync(x => x.Id == m.UserId, ct) ?? throw Err("The login account was not found.");
            return (t, m, u);
        }

        private void Audit(string tenant, string by, string traineeId, string action, string summary) =>
            _db.TrainingAuditLogs.Add(new TrainingAuditLog
            { Id = new TrainingAuditLog().GetNewId(),
                TenantId = tenant, EntityType = "Trainee", EntityId = traineeId, Action = action, Summary = summary,
                ActionBy = by, ActionOn = DateTime.UtcNow, CreatedBy = by, CreatedOn = DateTime.UtcNow });
    }
}
