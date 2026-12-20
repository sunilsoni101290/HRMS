using Application.DTOs.Ess;
using Application.DTOs.Leaves;
using Application.Interfaces.Ess;
using Application.Interfaces.Leaves;
using Domain.Entities;
using Infrastructure;
using Microsoft.EntityFrameworkCore;
using static Domain.Enums.EnumExtensions;

namespace Application.Services.Ess
{
    /// <summary>
    /// ESS leave: own balances + own requests, and self-cancellation. Cancelling is limited to the employee's own requests that are
    /// still Pending, or Approved and not started yet (a started / past leave needs HR). The balance credit-back, approval history and
    /// notifications are done by the existing <see cref="ILeaveApplicationService.CancelLeaveAsync"/>.
    /// </summary>
    public class EssLeaveService : IEssLeaveService
    {
        private readonly ApplicationDbContext _db;
        private readonly IProfileChangeService _profile;
        private readonly ILeaveApplicationService _leave;
        public EssLeaveService(ApplicationDbContext db, IProfileChangeService profile, ILeaveApplicationService leave) { _db = db; _profile = profile; _leave = leave; }

        private static bool Cancellable(ApprovalStatus s, DateTime from)
            => s == ApprovalStatus.Pending || (s == ApprovalStatus.Approved && from.Date > DateTime.Today);

        public async Task<EssLeaveDto> MyLeaveAsync(string userId, string tenantId, int year, CancellationToken ct = default)
        {
            if (year < 2000 || year > 2100) year = DateTime.Today.Year;
            var res = new EssLeaveDto { Year = year };
            var empId = await _profile.ResolveEmployeeIdAsync(userId, ct);
            if (string.IsNullOrEmpty(empId)) return res;
            res.HasEmployee = true;

            var yStart = new DateTime(year, 1, 1); var yEnd = yStart.AddYears(1);
            var apps = await _db.LeaveApplications.AsNoTracking()
                .Where(l => l.EmployeeId == empId && !l.IsDeleted && l.FromDate < yEnd && l.ToDate >= yStart)
                .OrderByDescending(l => l.FromDate).Take(200)
                .Select(l => new { l.Id, l.LeaveTypeId, Type = l.LeaveType != null ? l.LeaveType.Name : "", l.FromDate, l.ToDate, l.TotalDays, l.Status, l.Reason, l.RejectedReason })
                .ToListAsync(ct);
            var pendingByType = apps.Where(a => a.Status == ApprovalStatus.Pending).GroupBy(a => a.LeaveTypeId).ToDictionary(g => g.Key, g => g.Sum(x => x.TotalDays));

            res.Balances = await _db.LeaveBalances.AsNoTracking()
                .Where(b => b.EmployeeId == empId && b.Year == year && !b.IsDeleted)
                .OrderBy(b => b.LeaveType.Name)
                .Select(b => new EssLeaveBalanceDto
                {
                    LeaveTypeId = b.LeaveTypeId, LeaveType = b.LeaveType != null ? b.LeaveType.Name : "", Opening = b.OpeningBalance, Allocated = b.Allocated,
                    Credited = b.Credited, CarryForward = b.CarryForward, Used = b.Used, Available = b.Balance
                }).ToListAsync(ct);
            foreach (var b in res.Balances) b.Pending = pendingByType.TryGetValue(b.LeaveTypeId, out var p) ? p : 0;

            res.Requests = apps.Select(a => new EssLeaveItemDto
            {
                Id = a.Id, LeaveType = a.Type, FromDate = a.FromDate, ToDate = a.ToDate, Days = a.TotalDays, Status = a.Status.ToString(),
                Reason = a.Reason, RejectedReason = a.RejectedReason, CanCancel = Cancellable(a.Status, a.FromDate)
            }).ToList();
            res.TotalAvailable = res.Balances.Sum(b => b.Available);
            res.TotalUsed = res.Balances.Sum(b => b.Used);
            res.TotalPending = res.Balances.Sum(b => b.Pending);
            return res;
        }

        public async Task<EssResult> CancelAsync(string userId, string tenantId, string leaveApplicationId, CancellationToken ct = default)
        {
            var empId = await _profile.ResolveEmployeeIdAsync(userId, ct);
            if (string.IsNullOrEmpty(empId)) throw new InvalidOperationException("Your login is not linked to an employee record.");
            var l = await _db.LeaveApplications.AsNoTracking().Where(x => x.Id == leaveApplicationId && x.EmployeeId == empId && !x.IsDeleted)
                .Select(x => new { x.Status, x.FromDate }).FirstOrDefaultAsync(ct)
                ?? throw new InvalidOperationException("Leave request not found.");   // someone else's id looks exactly like a missing one
            if (!Cancellable(l.Status, l.FromDate))
                throw new InvalidOperationException(l.Status == ApprovalStatus.Approved
                    ? "This leave has already started or is in the past. Please contact HR to cancel it."
                    : $"A {l.Status.ToString().ToLowerInvariant()} request cannot be cancelled.");
            var ok = await _leave.CancelLeaveAsync(new CancelLeaveRequestDto { LeaveApplicationId = leaveApplicationId, CancelledBy = userId, CancelledOn = DateTime.UtcNow });
            if (!ok) throw new InvalidOperationException("The leave could not be cancelled. Please try again or contact HR.");
            return new EssResult { Id = leaveApplicationId, Message = "Leave request cancelled." };
        }
    }
}
