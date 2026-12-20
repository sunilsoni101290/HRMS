using Application.DTOs.Ess;
using Application.Interfaces.Ess;
using Infrastructure;
using Microsoft.EntityFrameworkCore;
using static Domain.Enums.EnumExtensions;

namespace Application.Services.Ess
{
    /// <summary>Read-only aggregation of the employee's OWN requests. Every query is filtered by the employee resolved from the JWT user; creating / cancelling / approving stays in each module.</summary>
    public class EssRequestsService : IEssRequestsService
    {
        private const int PerType = 40;
        private readonly ApplicationDbContext _db;
        private readonly IProfileChangeService _profile;
        public EssRequestsService(ApplicationDbContext db, IProfileChangeService profile) { _db = db; _profile = profile; }

        private static string Range(DateTime a, DateTime b) => a.Date == b.Date ? a.ToString("dd MMM yyyy") : $"{a:dd MMM} – {b:dd MMM yyyy}";

        public async Task<EssRequestsDto> MyRequestsAsync(string userId, string tenantId, CancellationToken ct = default)
        {
            var res = new EssRequestsDto();
            var e = await _profile.ResolveEmployeeIdAsync(userId, ct);
            if (string.IsNullOrEmpty(e)) return res;
            res.HasEmployee = true;
            var rows = new List<EssRequestRowDto>();

            foreach (var x in await _db.LeaveApplications.AsNoTracking().Where(x => x.EmployeeId == e && !x.IsDeleted).OrderByDescending(x => x.CreatedOn).Take(PerType)
                .Select(x => new { x.Id, x.FromDate, x.ToDate, x.Status, x.CreatedOn }).ToListAsync(ct))
                rows.Add(new() { Type = "Leave", Id = x.Id, Period = Range(x.FromDate, x.ToDate), Status = x.Status.ToString(), IsPending = x.Status == ApprovalStatus.Pending, SubmittedOn = x.CreatedOn, DetailsController = "LeaveApplication" });

            foreach (var x in await _db.AttendanceRegularizations.AsNoTracking().Where(x => x.EmployeeId == e && !x.IsDeleted).OrderByDescending(x => x.CreatedOn).Take(PerType)
                .Select(x => new { x.Id, x.Date, x.Status, x.CreatedOn }).ToListAsync(ct))
                rows.Add(new() { Type = "Regularization", Id = x.Id, Period = x.Date.ToString("dd MMM yyyy"), Status = x.Status.ToString(), IsPending = x.Status == ApprovalStatus.Pending, SubmittedOn = x.CreatedOn, DetailsController = "AttendanceRegularization" });

            foreach (var x in await _db.WfhRequests.AsNoTracking().Where(x => x.EmployeeId == e && !x.IsDeleted).OrderByDescending(x => x.CreatedOn).Take(PerType)
                .Select(x => new { x.Id, x.FromDate, x.ToDate, x.Status, x.CreatedOn }).ToListAsync(ct))
                rows.Add(new() { Type = "Work From Home", Id = x.Id, Period = Range(x.FromDate, x.ToDate), Status = x.Status.ToString(), IsPending = x.Status == WfhRequestStatus.Pending, SubmittedOn = x.CreatedOn, DetailsController = "WfhRequest" });

            foreach (var x in await _db.OnDutyRequests.AsNoTracking().Where(x => x.EmployeeId == e && !x.IsDeleted).OrderByDescending(x => x.CreatedOn).Take(PerType)
                .Select(x => new { x.Id, x.FromDate, x.ToDate, x.Status, x.CreatedOn }).ToListAsync(ct))
                rows.Add(new() { Type = "On Duty", Id = x.Id, Period = Range(x.FromDate, x.ToDate), Status = x.Status.ToString(), IsPending = x.Status == OnDutyRequestStatus.Pending, SubmittedOn = x.CreatedOn, DetailsController = "OnDutyRequest" });

            foreach (var x in await _db.ShortLeaveRequests.AsNoTracking().Where(x => x.EmployeeId == e && !x.IsDeleted).OrderByDescending(x => x.CreatedOn).Take(PerType)
                .Select(x => new { x.Id, x.Date, x.Status, x.CreatedOn }).ToListAsync(ct))
                rows.Add(new() { Type = "Short Leave", Id = x.Id, Period = x.Date.ToString("dd MMM yyyy"), Status = x.Status.ToString(), IsPending = x.Status == ShortLeaveRequestStatus.Pending, SubmittedOn = x.CreatedOn, DetailsController = "ShortLeaveRequest" });

            foreach (var x in await _db.OvertimeRequests.AsNoTracking().Where(x => x.EmployeeId == e && !x.IsDeleted).OrderByDescending(x => x.CreatedOn).Take(PerType)
                .Select(x => new { x.Id, x.OtDate, x.Status, x.CreatedOn }).ToListAsync(ct))
                rows.Add(new() { Type = "Overtime", Id = x.Id, Period = x.OtDate.ToString("dd MMM yyyy"), Status = x.Status.ToString(), IsPending = x.Status == OvertimeRequestStatus.Pending, SubmittedOn = x.CreatedOn, DetailsController = "OvertimeRequest" });

            foreach (var x in await _db.PayslipRequests.AsNoTracking().Where(x => x.EmployeeId == e && !x.IsDeleted).OrderByDescending(x => x.CreatedOn).Take(PerType)
                .Select(x => new { x.Id, x.PayrollYear, x.PayrollMonth, x.Status, x.CreatedOn }).ToListAsync(ct))
                rows.Add(new() { Type = "Payslip", Id = x.Id, Period = new DateTime(x.PayrollYear, Math.Clamp(x.PayrollMonth, 1, 12), 1).ToString("MMM yyyy"), Status = x.Status.ToString(),
                    IsPending = x.Status == PayslipRequestStatus.PendingManagerApproval || x.Status == PayslipRequestStatus.ApprovedByManager || x.Status == PayslipRequestStatus.PendingFinanceAction || x.Status == PayslipRequestStatus.PayslipGenerated,
                    SubmittedOn = x.CreatedOn, DetailsController = "PayslipRequest" });

            foreach (var x in await _db.EmployeeProfileChangeRequests.AsNoTracking().Where(x => x.EmployeeId == e && !x.IsDeleted).OrderByDescending(x => x.SubmittedOn).Take(PerType)
                .Select(x => new { x.Id, x.Category, x.Status, x.SubmittedOn }).ToListAsync(ct))
                rows.Add(new() { Type = "Profile Change", Id = x.Id, Period = x.Category, Status = x.Status, IsPending = x.Status == Domain.Entities.ProfileChangeStatus.Pending, SubmittedOn = x.SubmittedOn, DetailsController = "EssProfile", DetailsAction = "RequestDetails" });

            foreach (var x in await _db.SupportTickets.AsNoTracking().Where(x => x.EmployeeId == e && !x.IsDeleted).OrderByDescending(x => x.CreatedOn).Take(PerType)
                .Select(x => new { x.Id, x.Subject, x.Status, x.CreatedOn }).ToListAsync(ct))
                rows.Add(new() { Type = "Helpdesk", Id = x.Id, Period = x.Subject, Status = x.Status.ToString(), IsPending = x.Status == TicketStatus.Open || x.Status == TicketStatus.InProgress, SubmittedOn = x.CreatedOn, DetailsController = "SupportTicket" });

            res.Rows = rows.OrderByDescending(r => r.SubmittedOn).Take(300).ToList();
            res.PendingCount = res.Rows.Count(r => r.IsPending);
            res.Types = res.Rows.Select(r => r.Type).Distinct().OrderBy(t => t).ToList();
            return res;
        }
    }
}
