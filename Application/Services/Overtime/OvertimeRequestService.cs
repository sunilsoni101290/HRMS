using Application.DTOs.Overtime;
using Application.Interfaces.Overtime;
using Domain.Entities;
using Domain.Helper;
using Infrastructure;
using Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using static Domain.Enums.EnumExtensions;

namespace Application.Services.Overtime
{
    // OT pre-approval workflow: Submit -> Manager/HR approve|reject ->
    // (OT performed) -> attendance verified -> payable computed ->
    // finalised -> payroll feed. Pre-approval is never silently bypassed.
    public class OvertimeRequestService : IOvertimeRequestService
    {
        private readonly ApplicationDbContext _context;
        private readonly IOvertimePolicyService _policyService;
        private readonly IOvertimeCalculationService _calc;

        public OvertimeRequestService(ApplicationDbContext context, IOvertimePolicyService policyService, IOvertimeCalculationService calc)
        {
            _context = context; _policyService = policyService; _calc = calc;
        }

        #region Create

        public async Task<OvertimeRequestDto> CreateAsync(CreateOvertimeRequestDto dto, string tenantId, string actingUserId)
        {
            if (dto == null) throw new ArgumentNullException(nameof(dto));

            var employee = await _context.Employees.FirstOrDefaultAsync(x => x.Id == dto.EmployeeId && x.TenantId == tenantId && !x.IsDeleted);
            if (employee == null) throw new Exception("Employee not found.");
            if (!employee.IsActive) throw new Exception("Employee is not active and is not eligible for overtime.");

            var isHr = await OvertimeAccess.IsHrOrAdminAsync(_context, actingUserId);
            if (!isHr)
            {
                var actingEmp = await OvertimeAccess.GetActingEmployeeIdAsync(_context, actingUserId);
                if (string.IsNullOrEmpty(actingEmp) || actingEmp != dto.EmployeeId)
                    throw new UnauthorizedAccessException("You can only submit an OT request for yourself.");
            }

            if (string.IsNullOrWhiteSpace(dto.Reason)) throw new Exception("Reason for overtime is required.");
            if (dto.PlannedStart == dto.PlannedEnd) throw new Exception("Planned OT end time must differ from the start time.");

            var otDate = dto.OtDate.Date;
            var policy = await _policyService.GetEffectiveAsync(tenantId, employee.CompanyId, otDate);

            // ---- shift for that date
            var shift = await ResolveShiftAsync(employee.Id, tenantId, otDate);
            if (shift == null) throw new Exception("No shift is assigned to this employee for the OT date.");

            // ---- day type (weekly-off / holiday follow existing policy)
            var dayType = await ResolveDayTypeAsync(tenantId, otDate);
            if (dayType == OvertimeDayType.WeekOff && !policy.AllowOtOnWeekOff)
                throw new Exception("OT on a weekly off is not allowed by the company OT policy (see Comp Off).");
            if (dayType == OvertimeDayType.Holiday && !policy.AllowOtOnHoliday)
                throw new Exception("OT on a holiday is not allowed by the company OT policy (see Comp Off).");

            // ---- approved full-day leave
            var onLeave = await _context.LeaveApplications.AsNoTracking().AnyAsync(l => l.EmployeeId == employee.Id
                && l.Status == ApprovalStatus.Approved && !l.IsHalfDay && l.FromDate <= otDate && l.ToDate >= otDate);
            if (onLeave) throw new Exception("The employee is on approved leave on the OT date.");

            // ---- planned window as absolute datetimes
            var hours = OvertimeMath.PlannedHours(dto.PlannedStart, dto.PlannedEnd);
            if (hours <= 0) throw new Exception("Planned OT duration must be greater than zero.");
            if (hours >= 24) throw new Exception("Planned OT duration must be less than 24 hours.");

            var (shiftStart, shiftEnd) = OvertimeMath.ShiftWindow(otDate, shift.StartTime, shift.EndTime);
            var plannedStartDt = otDate + dto.PlannedStart;
            if (shift.EndTime <= shift.StartTime && dto.PlannedStart < shift.StartTime) plannedStartDt = plannedStartDt.AddDays(1);
            var plannedEndDt = plannedStartDt.AddMinutes((double)(hours * 60m));

            if (dayType == OvertimeDayType.WorkingDay)
            {
                // OT only after the scheduled shift (or fully before it when policy allows pre-shift OT).
                var after = plannedStartDt >= shiftEnd;
                var before = policy.AllowPreShiftOt && plannedEndDt <= shiftStart;
                if (!after && !before)
                    throw new Exception($"Planned OT must start at or after the scheduled shift end ({shiftEnd:HH:mm}).");
            }

            // ---- pre-approval: must be requested before OT is worked
            if (plannedStartDt <= DateTime.Now && !(policy.AllowRetroactiveRequests && isHr))
                throw new Exception("OT must be requested and approved before the overtime work starts.");

            // ---- overlap with existing live requests (same day)
            var existing = await _context.OvertimeRequests.AsNoTracking()
                .Where(r => r.EmployeeId == employee.Id && r.OtDate == otDate && !r.IsDeleted
                    && (r.Status == OvertimeRequestStatus.Pending || r.Status == OvertimeRequestStatus.Approved || r.Status == OvertimeRequestStatus.Completed))
                .ToListAsync();
            if (existing.Any(r => OvertimeMath.Overlaps(otDate, r.PlannedStart, r.PlannedEnd, dto.PlannedStart, dto.PlannedEnd)))
                throw new Exception("An OT request already exists for this employee that overlaps the planned time.");

            for (var attempt = 0; ; attempt++)
            {
                var entity = new OvertimeRequest
                {
                    Id = IDManager.GetNewId(new OvertimeRequest()),
                    TenantId = tenantId,
                    RequestNo = await NextRequestNoAsync(tenantId, otDate.Year),
                    EmployeeId = employee.Id,
                    ShiftId = shift.Id,
                    OtDate = otDate,
                    ScheduledStart = shift.StartTime, ScheduledEnd = shift.EndTime,
                    PlannedStart = dto.PlannedStart, PlannedEnd = dto.PlannedEnd,
                    CrossesMidnight = plannedEndDt.Date > otDate,
                    DayType = dayType,
                    RequestedHours = hours,
                    Reason = dto.Reason.Trim(), Remarks = dto.Remarks?.Trim(),
                    SupportingDocumentPath = dto.SupportingDocumentPath,
                    Status = OvertimeRequestStatus.Pending,
                    CreatedBy = actingUserId, CreatedOn = DateTime.UtcNow
                };
                _context.OvertimeRequests.Add(entity);
                AddHistory(entity, "Submitted", null, OvertimeRequestStatus.Pending, null, hours, actingUserId, dto.Remarks);
                try
                {
                    await _context.SaveChangesAsync();
                    return await GetByIdInternalAsync(entity.Id, tenantId);
                }
                catch (DbUpdateException) when (attempt < 2)
                {
                    // RequestNo collision from a concurrent submit - detach and retry with a fresh number.
                    foreach (var e in _context.ChangeTracker.Entries().Where(x => x.State == EntityState.Added).ToList())
                        e.State = EntityState.Detached;
                }
            }
        }

        #endregion

        public async Task<OvertimeContextDto> GetContextAsync(string employeeId, DateTime date, string tenantId, string actingUserId)
        {
            var isHr = await OvertimeAccess.IsHrOrAdminAsync(_context, actingUserId);
            if (!isHr && await OvertimeAccess.GetActingEmployeeIdAsync(_context, actingUserId) != employeeId)
                throw new UnauthorizedAccessException("You can only view your own OT context.");

            var emp = await _context.Employees.AsNoTracking().Include(e => e.Department).Include(e => e.Designation)
                .FirstOrDefaultAsync(e => e.Id == employeeId && e.TenantId == tenantId && !e.IsDeleted);
            if (emp == null) throw new Exception("Employee not found.");

            var d = date.Date;
            var policy = await _policyService.GetEffectiveAsync(tenantId, emp.CompanyId, d);
            var shift = await ResolveShiftAsync(emp.Id, tenantId, d);
            var dayType = await ResolveDayTypeAsync(tenantId, d);

            var ctx = new OvertimeContextDto
            {
                EmployeeId = emp.Id, EmployeeCode = emp.EmployeeCode, EmployeeName = OvertimeAccess.FullName(emp),
                DepartmentName = emp.Department?.Name, DesignationName = emp.Designation?.Name,
                DayTypeName = dayType == OvertimeDayType.WeekOff ? "Weekly Off" : dayType == OvertimeDayType.Holiday ? "Holiday" : "Working Day"
            };
            if (shift == null) { ctx.Allowed = false; ctx.Message = "No shift is assigned for this date."; return ctx; }

            ctx.ShiftName = shift.Name; ctx.ScheduledStart = shift.StartTime; ctx.ScheduledEnd = shift.EndTime;
            ctx.ScheduledWorkingHours = OvertimeMath.ToHours(OvertimeMath.ScheduledWorking(shift.StartTime, shift.EndTime, shift.MinimumWorkingMinutes));
            if (dayType == OvertimeDayType.WeekOff && !policy.AllowOtOnWeekOff) { ctx.Allowed = false; ctx.Message = "OT on a weekly off is not allowed by the company OT policy."; }
            else if (dayType == OvertimeDayType.Holiday && !policy.AllowOtOnHoliday) { ctx.Allowed = false; ctx.Message = "OT on a holiday is not allowed by the company OT policy."; }
            else if (dayType == OvertimeDayType.WorkingDay) ctx.Message = $"OT must start at or after the shift end ({shift.EndTime:hh\\:mm}).";
            return ctx;
        }

        #region Queries

        public async Task<OvertimeRequestDto> GetByIdAsync(string id, string tenantId, string actingUserId)
        {
            var e = await LoadAsync(id, tenantId);
            var actingEmp = await OvertimeAccess.GetActingEmployeeIdAsync(_context, actingUserId);
            var own = !string.IsNullOrEmpty(actingEmp) && e.EmployeeId == actingEmp;
            var mgr = !string.IsNullOrEmpty(actingEmp) && e.Employee?.ReportingManagerId == actingEmp;
            if (!own && !mgr && !await OvertimeAccess.IsHrOrAdminAsync(_context, actingUserId))
                throw new UnauthorizedAccessException("You are not authorized to view this OT request.");
            return await AssembleAsync(e, true);
        }

        public async Task<OvertimeRequestListDto> GetAllAsync(string tenantId, string actingUserId, OvertimeRequestFilterDto filter)
        {
            var q = BaseQuery(tenantId);
            var isHr = await OvertimeAccess.IsHrOrAdminAsync(_context, actingUserId);
            if (!isHr)
            {
                var emp = await OvertimeAccess.GetActingEmployeeIdAsync(_context, actingUserId);
                if (string.IsNullOrEmpty(emp)) return new OvertimeRequestListDto();
                q = q.Where(x => x.EmployeeId == emp || x.Employee.ReportingManagerId == emp);
            }
            return await RunListAsync(q, filter);
        }

        public async Task<OvertimeRequestListDto> GetMyRequestsAsync(string actingUserId, string tenantId, OvertimeRequestFilterDto filter)
        {
            var emp = await OvertimeAccess.GetActingEmployeeIdAsync(_context, actingUserId);
            if (string.IsNullOrEmpty(emp)) return new OvertimeRequestListDto();
            return await RunListAsync(BaseQuery(tenantId).Where(x => x.EmployeeId == emp), filter);
        }

        public async Task<List<OvertimeRequestDto>> GetPendingForApproverAsync(string actingUserId, string tenantId)
        {
            var isHr = await OvertimeAccess.IsHrOrAdminAsync(_context, actingUserId);
            var emp = await OvertimeAccess.GetActingEmployeeIdAsync(_context, actingUserId);
            var q = BaseQuery(tenantId).Where(x => x.Status == OvertimeRequestStatus.Pending);
            if (!isHr)
            {
                if (string.IsNullOrEmpty(emp)) return new List<OvertimeRequestDto>();
                q = q.Where(x => x.Employee.ReportingManagerId == emp);
            }
            var list = await q.OrderBy(x => x.CreatedOn).ToListAsync();
            return await AssembleListAsync(list);
        }

        private IQueryable<OvertimeRequest> BaseQuery(string tenantId) => _context.OvertimeRequests
            .Include(x => x.Employee).ThenInclude(e => e.Department)
            .Include(x => x.Employee).ThenInclude(e => e.Designation)
            .Include(x => x.Employee).ThenInclude(e => e.ReportingManager)
            .Include(x => x.Shift)
            .Where(x => x.TenantId == tenantId && !x.IsDeleted);

        private async Task<OvertimeRequestListDto> RunListAsync(IQueryable<OvertimeRequest> q, OvertimeRequestFilterDto? f)
        {
            f ??= new OvertimeRequestFilterDto();
            if (!string.IsNullOrWhiteSpace(f.Status) && Enum.TryParse<OvertimeRequestStatus>(f.Status, true, out var st))
                q = q.Where(x => x.Status == st);
            if (!string.IsNullOrWhiteSpace(f.DepartmentId)) q = q.Where(x => x.Employee.DepartmentId == f.DepartmentId);
            if (f.FromDate.HasValue) q = q.Where(x => x.OtDate >= f.FromDate.Value.Date);
            if (f.ToDate.HasValue) q = q.Where(x => x.OtDate <= f.ToDate.Value.Date);
            if (!string.IsNullOrWhiteSpace(f.Search))
            {
                var t = f.Search.Trim();
                q = q.Where(x => x.RequestNo.Contains(t) || x.Reason.Contains(t) || x.Employee.EmployeeCode.Contains(t)
                                 || (x.Employee.FirstName + " " + x.Employee.LastName).Contains(t));
            }

            var list = await q.OrderByDescending(x => x.OtDate).ThenByDescending(x => x.CreatedOn).ToListAsync();
            var items = await AssembleListAsync(list);
            return new OvertimeRequestListDto
            {
                Items = items,
                Summary = new OvertimeRequestSummaryDto
                {
                    TotalRequests = list.Count,
                    Pending = list.Count(x => x.Status == OvertimeRequestStatus.Pending),
                    Approved = list.Count(x => x.Status == OvertimeRequestStatus.Approved || x.Status == OvertimeRequestStatus.Completed),
                    Rejected = list.Count(x => x.Status == OvertimeRequestStatus.Rejected),
                    TotalApprovedHours = list.Where(x => x.Status == OvertimeRequestStatus.Approved || x.Status == OvertimeRequestStatus.Completed).Sum(x => x.ApprovedHours)
                }
            };
        }

        #endregion

        #region Workflow

        public async Task<OvertimeRequestDto> ApproveAsync(string id, OvertimeApproveDto dto, string actingUserId, string tenantId)
        {
            var r = await LoadAsync(id, tenantId);
            if (r.Status != OvertimeRequestStatus.Pending) throw new Exception("Only pending requests can be approved.");
            await EnsureApproverAsync(r, actingUserId, forApproval: true);

            var hours = dto?.ApprovedHours ?? r.RequestedHours;
            if (hours <= 0) throw new Exception("Approved hours must be greater than zero.");
            if (hours > r.RequestedHours) throw new Exception("Approved hours cannot exceed the requested hours. Use additional approval (HR) if more is needed.");

            var prev = r.Status;
            r.Status = OvertimeRequestStatus.Approved;
            r.ApprovedHours = OvertimeMath.Round2(hours);
            r.ApprovedBy = actingUserId; r.ApprovedOn = DateTime.UtcNow; r.ApprovalRemarks = dto?.Remarks?.Trim();
            r.ModifiedBy = actingUserId; r.ModifiedOn = DateTime.UtcNow;
            AddHistory(r, "Approved", prev, r.Status, r.RequestedHours, r.ApprovedHours, actingUserId, dto?.Remarks);
            await _context.SaveChangesAsync();
            return await GetByIdInternalAsync(r.Id, tenantId);
        }

        public async Task<OvertimeRequestDto> RejectAsync(string id, string? reason, string actingUserId, string tenantId)
        {
            if (string.IsNullOrWhiteSpace(reason)) throw new Exception("Rejection reason is required.");
            var r = await LoadAsync(id, tenantId);
            if (r.Status != OvertimeRequestStatus.Pending) throw new Exception("Only pending requests can be rejected.");
            await EnsureApproverAsync(r, actingUserId, forApproval: true);

            var prev = r.Status;
            r.Status = OvertimeRequestStatus.Rejected;
            r.RejectedBy = actingUserId; r.RejectedOn = DateTime.UtcNow; r.RejectedReason = reason.Trim();
            r.ApprovedHours = 0; r.PayableHours = 0; r.ActualOtHours = 0;
            r.ModifiedBy = actingUserId; r.ModifiedOn = DateTime.UtcNow;
            AddHistory(r, "Rejected", prev, r.Status, null, null, actingUserId, reason);
            await _context.SaveChangesAsync();
            return await GetByIdInternalAsync(r.Id, tenantId);
        }

        public async Task<OvertimeRequestDto> CancelAsync(string id, string actingUserId, string tenantId)
        {
            var r = await LoadAsync(id, tenantId);
            var actingEmp = await OvertimeAccess.GetActingEmployeeIdAsync(_context, actingUserId);
            if (string.IsNullOrEmpty(actingEmp) || actingEmp != r.EmployeeId)
                throw new UnauthorizedAccessException("You can only cancel your own OT request.");
            if (r.Status != OvertimeRequestStatus.Pending && r.Status != OvertimeRequestStatus.Approved)
                throw new Exception("Only pending or approved (not yet worked/finalised) requests can be cancelled.");
            if (r.IsFinalized || r.PayrollId != null) throw new Exception("This request is already finalised for payroll and cannot be cancelled.");

            var prev = r.Status;
            r.Status = OvertimeRequestStatus.Cancelled;
            r.CancelledBy = actingUserId; r.CancelledOn = DateTime.UtcNow;
            r.PayableHours = 0; r.ActualOtHours = 0;
            r.ModifiedBy = actingUserId; r.ModifiedOn = DateTime.UtcNow;
            AddHistory(r, "Cancelled", prev, r.Status, r.ApprovedHours, 0m, actingUserId, null);
            await _context.SaveChangesAsync();
            return await GetByIdInternalAsync(r.Id, tenantId);
        }

        public async Task<OvertimeRequestDto> AdditionalApprovalAsync(string id, OvertimeAdditionalApprovalDto dto, string actingUserId, string tenantId)
        {
            if (!await OvertimeAccess.IsHrOrAdminAsync(_context, actingUserId))
                throw new UnauthorizedAccessException("Only HR/Admin can authorise additional OT hours.");
            var r = await LoadAsync(id, tenantId);
            if (r.Status != OvertimeRequestStatus.Approved && r.Status != OvertimeRequestStatus.Completed)
                throw new Exception("Additional approval applies only to approved requests.");
            if (r.IsFinalized || r.PayrollId != null) throw new Exception("This request is already finalised for payroll.");
            if (dto == null || dto.ApprovedHours <= r.ApprovedHours) throw new Exception("Additional approval must increase the approved hours.");
            if (string.IsNullOrWhiteSpace(dto.Remarks)) throw new Exception("A remark is required for additional approval.");

            var before = r.ApprovedHours;
            r.ApprovedHours = OvertimeMath.Round2(dto.ApprovedHours);
            r.ModifiedBy = actingUserId; r.ModifiedOn = DateTime.UtcNow;
            AddHistory(r, "AdditionalApproval", r.Status, r.Status, before, r.ApprovedHours, actingUserId, dto.Remarks);
            await _context.SaveChangesAsync();

            await _calc.RefreshWeekAsync(r.EmployeeId, r.OtDate, tenantId, actingUserId);
            return await GetByIdInternalAsync(r.Id, tenantId);
        }

        public async Task<OvertimeRequestDto> VerifyAsync(string id, string actingUserId, string tenantId)
        {
            var r = await LoadAsync(id, tenantId);
            await EnsureApproverAsync(r, actingUserId, forApproval: false);
            if (r.Status != OvertimeRequestStatus.Approved && r.Status != OvertimeRequestStatus.Completed)
                throw new Exception("Only approved requests can be verified against attendance.");
            if (r.IsFinalized || r.PayrollId != null)
                throw new Exception("This request is finalised for payroll; its verified hours are locked.");

            var before = r.PayableHours;
            await _calc.RefreshWeekAsync(r.EmployeeId, r.OtDate, tenantId, actingUserId);

            var fresh = await LoadAsync(id, tenantId);
            AddHistory(fresh, "Verified", fresh.Status, fresh.Status, before, fresh.PayableHours, actingUserId,
                $"Actual {fresh.ActualOtHours:0.00}h, approved {fresh.ApprovedHours:0.00}h, payable {fresh.PayableHours:0.00}h");
            await _context.SaveChangesAsync();
            return await GetByIdInternalAsync(id, tenantId);
        }

        public async Task<int> FinalizeWeekAsync(OvertimeFinalizeDto dto, string actingUserId, string tenantId)
        {
            if (!await OvertimeAccess.IsHrOrAdminAsync(_context, actingUserId))
                throw new UnauthorizedAccessException("Only HR/Admin can finalise OT for payroll.");
            if (dto == null) throw new ArgumentNullException(nameof(dto));

            var policy = await _policyService.GetEffectiveAsync(tenantId, null, dto.WeekStartDate);
            var (ws, we) = OvertimeMath.GetWeek(dto.WeekStartDate, (DayOfWeek)policy.WeekStartDay);
            if (we >= DateTime.Today) throw new Exception("A week can be finalised only after it has ended.");

            var empIds = await _context.OvertimeRequests.AsNoTracking()
                .Where(r => r.TenantId == tenantId && !r.IsDeleted && r.OtDate >= ws && r.OtDate <= we
                            && (r.Status == OvertimeRequestStatus.Approved || r.Status == OvertimeRequestStatus.Completed)
                            && (dto.EmployeeId == null || r.EmployeeId == dto.EmployeeId))
                .Select(r => r.EmployeeId).Distinct().ToListAsync();

            var count = 0;
            foreach (var empId in empIds)
            {
                await _calc.RefreshWeekAsync(empId, ws, tenantId, actingUserId);

                var reqs = await _context.OvertimeRequests.Where(r => r.TenantId == tenantId && r.EmployeeId == empId && !r.IsDeleted
                    && r.OtDate >= ws && r.OtDate <= we && !r.IsFinalized && r.PayrollId == null
                    && r.Status == OvertimeRequestStatus.Completed).ToListAsync();
                foreach (var r in reqs)
                {
                    r.IsFinalized = true; r.FinalizedOn = DateTime.UtcNow; r.FinalizedBy = actingUserId;
                    AddHistory(r, "Finalized", r.Status, r.Status, null, r.PayableHours, actingUserId, "Locked for payroll");
                    count++;
                }
                var summary = await _context.OvertimeWeeklySummaries.FirstOrDefaultAsync(s => s.EmployeeId == empId && s.WeekStartDate == ws);
                if (summary != null && !summary.IsFinalized)
                { summary.IsFinalized = true; summary.FinalizedOn = DateTime.UtcNow; summary.FinalizedBy = actingUserId; }
                await _context.SaveChangesAsync();
            }
            return count;
        }

        #endregion

        public Task<bool> IsHrOrAdminAsync(string actingUserId) => OvertimeAccess.IsHrOrAdminAsync(_context, actingUserId);
        public Task<string?> GetActingEmployeeIdAsync(string actingUserId) => OvertimeAccess.GetActingEmployeeIdAsync(_context, actingUserId);

        #region Payroll feed

        public async Task<List<OvertimePayrollEntryDto>> GetPayrollEntriesAsync(string tenantId, DateTime fromDate, DateTime toDate, string? employeeId)
        {
            var q = _context.OvertimeRequests.AsNoTracking().Include(r => r.Employee)
                .Where(r => r.TenantId == tenantId && !r.IsDeleted && r.IsFinalized && r.PayrollId == null
                            && r.PayableHours > 0 && r.Status == OvertimeRequestStatus.Completed
                            && r.OtDate >= fromDate.Date && r.OtDate <= toDate.Date);
            if (!string.IsNullOrEmpty(employeeId)) q = q.Where(r => r.EmployeeId == employeeId);
            var list = await q.OrderBy(r => r.OtDate).ToListAsync();

            var policies = new Dictionary<string, OvertimePolicyDto>();
            var res = new List<OvertimePayrollEntryDto>();
            foreach (var r in list)
            {
                var cid = r.Employee.CompanyId ?? "";
                if (!policies.TryGetValue(cid, out var p)) { p = await _policyService.GetEffectiveAsync(tenantId, r.Employee.CompanyId, r.OtDate); policies[cid] = p; }
                var mult = r.DayType == OvertimeDayType.Holiday ? p.HolidayMultiplier
                         : r.DayType == OvertimeDayType.WeekOff ? p.WeekOffMultiplier : p.WorkingDayMultiplier;
                res.Add(new OvertimePayrollEntryDto
                {
                    OvertimeRequestId = r.Id, RequestNo = r.RequestNo, EmployeeId = r.EmployeeId,
                    EmployeeCode = r.Employee.EmployeeCode, EmployeeName = OvertimeAccess.FullName(r.Employee),
                    OtDate = r.OtDate, DayTypeName = r.DayType.ToString(), PayableHours = r.PayableHours, Multiplier = mult
                });
            }
            return res;
        }

        // Marks requests as consumed by a payroll run exactly once. The
        // conditional UPDATE (PayrollId IS NULL) inside a transaction makes a
        // duplicate/concurrent inclusion impossible - all-or-nothing.
        public async Task<int> MarkIncludedInPayrollAsync(OvertimePayrollMarkDto dto, string actingUserId, string tenantId)
        {
            if (!await OvertimeAccess.IsHrOrAdminAsync(_context, actingUserId))
                throw new UnauthorizedAccessException("Only HR/Admin/Payroll can mark OT as included in payroll.");
            if (dto == null || string.IsNullOrWhiteSpace(dto.PayrollId) || dto.OvertimeRequestIds.Count == 0)
                throw new Exception("PayrollId and at least one OT request are required.");

            var ids = dto.OvertimeRequestIds.Distinct().ToList();
            await using var tx = await _context.Database.BeginTransactionAsync();
            var now = DateTime.UtcNow;
            var updated = await _context.OvertimeRequests
                .Where(r => ids.Contains(r.Id) && r.TenantId == tenantId && r.IsFinalized && r.PayrollId == null
                            && r.Status == OvertimeRequestStatus.Completed && r.PayableHours > 0)
                .ExecuteUpdateAsync(s => s.SetProperty(r => r.PayrollId, dto.PayrollId)
                                          .SetProperty(r => r.PayrollIncludedOn, now)
                                          .SetProperty(r => r.ModifiedBy, actingUserId)
                                          .SetProperty(r => r.ModifiedOn, now));
            if (updated != ids.Count)
            {
                await tx.RollbackAsync();
                throw new Exception("One or more OT entries are not finalised, have no payable hours, or were already included in a payroll. Nothing was marked.");
            }
            foreach (var id in ids)
                _context.OvertimeApprovalHistories.Add(NewHistory(id, "IncludedInPayroll", OvertimeRequestStatus.Completed, OvertimeRequestStatus.Completed, null, null, actingUserId, $"Payroll {dto.PayrollId}"));
            await _context.SaveChangesAsync();
            await tx.CommitAsync();
            return updated;
        }

        #endregion

        #region Helpers

        private async Task<OvertimeRequest> LoadAsync(string id, string tenantId)
        {
            var e = await _context.OvertimeRequests
                .Include(x => x.Employee).ThenInclude(x => x.Department)
                .Include(x => x.Employee).ThenInclude(x => x.Designation)
                .Include(x => x.Employee).ThenInclude(x => x.ReportingManager)
                .Include(x => x.Shift)
                .FirstOrDefaultAsync(x => x.Id == id && x.TenantId == tenantId && !x.IsDeleted);
            if (e == null) throw new Exception("OT request not found.");
            return e;
        }

        private async Task<Shift?> ResolveShiftAsync(string employeeId, string tenantId, DateTime date)
        {
            var mapped = await _context.EmployeeShiftMappings.AsNoTracking().Include(m => m.Shift)
                .Where(m => m.EmployeeId == employeeId && !m.IsDeleted && m.EffectiveFrom <= date && (m.EffectiveTo == null || m.EffectiveTo >= date))
                .OrderByDescending(m => m.EffectiveFrom).Select(m => m.Shift).FirstOrDefaultAsync();
            return mapped ?? await _context.Shifts.AsNoTracking().FirstOrDefaultAsync(s => s.TenantId == tenantId && !s.IsDeleted && s.IsDefaultShift);
        }

        private async Task<OvertimeDayType> ResolveDayTypeAsync(string tenantId, DateTime date)
        {
            if (await _context.HolidayGroupDetails.AsNoTracking().AnyAsync(h => h.TenantId == tenantId && h.HolidayDate.Date == date))
                return OvertimeDayType.Holiday;
            var configs = await _context.WeekOffs.AsNoTracking().Include(w => w.Occurrences).Where(w => w.TenantId == tenantId).ToListAsync();
            return WeekOffCalculator.IsWeekOffDate(date, configs) ? OvertimeDayType.WeekOff : OvertimeDayType.WorkingDay;
        }

        private async Task<string> NextRequestNoAsync(string tenantId, int year)
        {
            var prefix = $"OT-{year}-";
            var nos = await _context.OvertimeRequests.IgnoreQueryFilters().AsNoTracking()
                .Where(r => r.TenantId == tenantId && r.RequestNo.StartsWith(prefix)).Select(r => r.RequestNo).ToListAsync();
            var max = nos.Select(n => int.TryParse(n.Substring(prefix.Length), out var v) ? v : 0).DefaultIfEmpty(0).Max();
            return $"{prefix}{max + 1:00000}";
        }

        // Manager of the employee, or HR/Admin. Nobody approves their own
        // request unless policy allows self-approval AND they are HR/Admin.
        private async Task EnsureApproverAsync(OvertimeRequest r, string actingUserId, bool forApproval)
        {
            var actingEmp = await OvertimeAccess.GetActingEmployeeIdAsync(_context, actingUserId);
            var isHr = await OvertimeAccess.IsHrOrAdminAsync(_context, actingUserId);
            var isMgr = !string.IsNullOrEmpty(actingEmp) && r.Employee?.ReportingManagerId == actingEmp;

            if (forApproval && !string.IsNullOrEmpty(actingEmp) && actingEmp == r.EmployeeId)
            {
                var policy = await _policyService.GetEffectiveAsync(r.TenantId ?? string.Empty, r.Employee?.CompanyId, r.OtDate);
                if (!(policy.AllowSelfApproval && isHr))
                    throw new UnauthorizedAccessException("You cannot approve or reject your own OT request.");
                return;
            }
            if (!isMgr && !isHr) throw new UnauthorizedAccessException("You are not authorized to act on this OT request.");
        }

        private void AddHistory(OvertimeRequest r, string action, OvertimeRequestStatus? fromStatus, OvertimeRequestStatus to,
            decimal? before, decimal? after, string? by, string? remarks)
            => _context.OvertimeApprovalHistories.Add(NewHistory(r.Id, action, fromStatus, to, before, after, by, remarks));

        private static OvertimeApprovalHistory NewHistory(string requestId, string action, OvertimeRequestStatus? fromStatus,
            OvertimeRequestStatus to, decimal? before, decimal? after, string? by, string? remarks) => new()
        {
            Id = IDManager.GetNewId(new OvertimeApprovalHistory()),
            OvertimeRequestId = requestId, Action = action, FromStatus = fromStatus, ToStatus = to,
            HoursBefore = before, HoursAfter = after, ActedBy = by, ActedOn = DateTime.UtcNow,
            Remarks = remarks == null ? null : (remarks.Length > 500 ? remarks.Substring(0, 500) : remarks),
            CreatedBy = by ?? "System", CreatedOn = DateTime.UtcNow
        };

        private async Task<OvertimeRequestDto> GetByIdInternalAsync(string id, string tenantId)
            => await AssembleAsync(await LoadAsync(id, tenantId), true);

        private async Task<List<OvertimeRequestDto>> AssembleListAsync(List<OvertimeRequest> list)
        {
            var names = await BuildUserNamesAsync(list.Select(x => x.ApprovedBy));
            return list.Select(x => ToDto(x, names)).ToList();
        }

        private async Task<OvertimeRequestDto> AssembleAsync(OvertimeRequest r, bool withHistory)
        {
            var hist = withHistory
                ? await _context.OvertimeApprovalHistories.AsNoTracking().Where(h => h.OvertimeRequestId == r.Id).OrderBy(h => h.ActedOn).ToListAsync()
                : new List<OvertimeApprovalHistory>();
            var names = await BuildUserNamesAsync(hist.Select(h => h.ActedBy).Concat(new[] { r.ApprovedBy }));
            var dto = ToDto(r, names);
            dto.History = hist.Select(h => new OvertimeHistoryDto
            {
                Action = h.Action, FromStatus = h.FromStatus?.ToString(), ToStatus = h.ToStatus.ToString(),
                HoursBefore = h.HoursBefore, HoursAfter = h.HoursAfter,
                ActedByName = h.ActedBy != null && names.TryGetValue(h.ActedBy, out var n) ? n : h.ActedBy,
                ActedOn = h.ActedOn, Remarks = h.Remarks
            }).ToList();
            return dto;
        }

        private async Task<Dictionary<string, string>> BuildUserNamesAsync(IEnumerable<string?> userIds)
        {
            var ids = userIds.Where(x => !string.IsNullOrEmpty(x)).Select(x => x!).Distinct().ToList();
            if (ids.Count == 0) return new Dictionary<string, string>();
            var users = await _context.Users.AsNoTracking().Include(u => u.Employee).Where(u => ids.Contains(u.Id)).ToListAsync();
            return users.ToDictionary(u => u.Id, u => u.Employee != null ? OvertimeAccess.FullName(u.Employee) : u.Username);
        }

        private static OvertimeRequestDto ToDto(OvertimeRequest x, Dictionary<string, string> names) => new()
        {
            Id = x.Id, RequestNo = x.RequestNo, EmployeeId = x.EmployeeId,
            EmployeeCode = x.Employee?.EmployeeCode, EmployeeName = OvertimeAccess.FullName(x.Employee),
            DepartmentName = x.Employee?.Department?.Name, DesignationName = x.Employee?.Designation?.Name,
            ReportingManagerName = x.Employee?.ReportingManager != null ? OvertimeAccess.FullName(x.Employee.ReportingManager) : null,
            ShiftName = x.Shift?.Name, OtDate = x.OtDate,
            ScheduledStart = x.ScheduledStart, ScheduledEnd = x.ScheduledEnd,
            PlannedStart = x.PlannedStart, PlannedEnd = x.PlannedEnd, CrossesMidnight = x.CrossesMidnight,
            DayType = (int)x.DayType, DayTypeName = x.DayType == OvertimeDayType.WeekOff ? "Weekly Off" : x.DayType == OvertimeDayType.Holiday ? "Holiday" : "Working Day",
            RequestedHours = x.RequestedHours, ApprovedHours = x.ApprovedHours, ActualOtHours = x.ActualOtHours,
            PayableHours = x.PayableHours, UnapprovedExcessHours = x.UnapprovedExcessHours,
            Reason = x.Reason, Remarks = x.Remarks, SupportingDocumentPath = x.SupportingDocumentPath,
            Status = (int)x.Status, StatusName = x.Status.ToString(),
            ApprovedByName = x.ApprovedBy != null && names.TryGetValue(x.ApprovedBy, out var n) ? n : null,
            ApprovedOn = x.ApprovedOn, ApprovalRemarks = x.ApprovalRemarks,
            RejectedReason = x.RejectedReason, RejectedOn = x.RejectedOn, CancelledOn = x.CancelledOn,
            VerifiedOn = x.VerifiedOn, IsFinalized = x.IsFinalized, FinalizedOn = x.FinalizedOn,
            PayrollId = x.PayrollId, PayrollIncludedOn = x.PayrollIncludedOn, CreatedOn = x.CreatedOn
        };

        #endregion
    }
}
