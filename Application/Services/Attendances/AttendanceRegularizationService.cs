using Application.DTOs.Attendances;
using Application.Interfaces.Attendances;
using Application.Interfaces.Communication;
using Domain.Entities;
using Domain.Helper;
using Domain.Interfaces;
using Infrastructure;
using Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using System;
using System.Collections.Generic;
using System.Text;
using static Domain.Enums.EnumExtensions;

namespace Application.Services.Attendances
{
    // Attendance Regularization - lets an employee submit the correct
    // First-In/Last-Out for a date (missing punch OR wrong punch time,
    // deliberately one unified form rather than two request types) and
    // routes it through the exact same multi-level approval chain as
    // Leave (LeaveApplicationService). The chain-resolution helpers below
    // are a deliberate copy of LeaveApplicationService's - each module in
    // this codebase hand-rolls its own chain rather than sharing one.
    public class AttendanceRegularizationService : IAttendanceRegularizationService
    {
        private readonly ApplicationDbContext _context;
        private readonly INotificationService _notificationService;

        public AttendanceRegularizationService(ApplicationDbContext context, INotificationService notificationService)
        {
            _context = context;
            _notificationService = notificationService;
        }

        #region Approval Chain Helpers

        // Level 1 = Reporting Manager, Level 2 = Department Head (the
        // employee holding the most senior Designation - lowest Level
        // number - in that department, excluding the applicant themself),
        // Level 3 = HR (role-based, not tied to one employee).

        private static string GetLevelName(int level) => level switch
        {
            1 => "Reporting Manager",
            2 => "Department Head",
            3 => "HR",
            _ => "Unknown"
        };

        private async Task<string?> GetDepartmentHeadIdAsync(string? departmentId, string applicantEmployeeId)
        {
            if (string.IsNullOrEmpty(departmentId))
                return null;

            return await _context.Employees
                .Where(e =>
                    e.DepartmentId == departmentId &&
                    e.Id != applicantEmployeeId &&
                    e.DesignationId != null)
                .OrderBy(e => e.Designation.Level)
                .Select(e => e.Id)
                .FirstOrDefaultAsync();
        }

        // Bulk version for list screens - avoids one query per row by
        // pre-computing, per department, the seniority-ordered employee
        // list once and reusing it for every request in the list.
        private async Task<Dictionary<string, List<(string EmployeeId, int Level)>>> BuildDepartmentSeniorityMapAsync()
        {
            var employees = await _context.Employees
                .Where(x => x.DepartmentId != null && x.DesignationId != null)
                .Select(x => new { x.Id, x.DepartmentId, x.Designation.Level })
                .ToListAsync();

            return employees
                .GroupBy(x => x.DepartmentId!)
                .ToDictionary(
                    g => g.Key,
                    g => g.OrderBy(x => x.Level).Select(x => (x.Id, x.Level)).ToList());
        }

        private static string? GetDepartmentHeadIdFromMap(
            Dictionary<string, List<(string EmployeeId, int Level)>> map,
            string? departmentId,
            string applicantEmployeeId)
        {
            if (string.IsNullOrEmpty(departmentId) || !map.TryGetValue(departmentId, out var list))
                return null;

            foreach (var entry in list)
            {
                if (entry.EmployeeId != applicantEmployeeId)
                    return entry.EmployeeId;
            }

            return null;
        }

        private async Task<int> ResolveStartingLevelAsync(Employee employee)
        {
            if (!string.IsNullOrEmpty(employee.ReportingManagerId))
                return 1;

            var deptHead = await GetDepartmentHeadIdAsync(employee.DepartmentId, employee.Id);
            return !string.IsNullOrEmpty(deptHead) ? 2 : 3;
        }

        private async Task<int> ResolveNextLevelAsync(int currentLevel, Employee employee)
        {
            if (currentLevel <= 1)
            {
                var deptHead = await GetDepartmentHeadIdAsync(employee.DepartmentId, employee.Id);
                return !string.IsNullOrEmpty(deptHead) ? 2 : 3;
            }

            return 3;
        }

        // Resolves who is acting (their linked Employee + their role name)
        // from the caller's own UserId - never trusted from client input -
        // so authorization can't be spoofed by posting someone else's id.
        private async Task<(string? EmployeeId, string? RoleName)> GetActingContextAsync(string userId)
        {
            var user = await _context.Users
                .Include(x => x.UserRoles).ThenInclude(ur => ur.Role)
                .FirstOrDefaultAsync(x => x.Id == userId);

            var roleName = user?.UserRoles?
                .Select(ur => ur.Role?.Name)
                .FirstOrDefault(n => !string.IsNullOrEmpty(n));

            return (user?.EmployeeId, roleName);
        }

        private async Task<bool> IsAuthorizedForLevelAsync(
            AttendanceRegularization request,
            int level,
            string? actingEmployeeId,
            string? actingRoleName,
            string? actingUserId = null)
        {
            switch (level)
            {
                case 1:
                    var l1 = request.Employee?.ReportingManagerId;
                    return !string.IsNullOrEmpty(l1) &&
                           !string.IsNullOrEmpty(actingEmployeeId) &&
                           l1 == actingEmployeeId;

                case 2:
                    var l2 = await GetDepartmentHeadIdAsync(request.Employee?.DepartmentId, request.EmployeeId);
                    return !string.IsNullOrEmpty(l2) &&
                           !string.IsNullOrEmpty(actingEmployeeId) &&
                           l2 == actingEmployeeId;

                case 3:
                    // Formalized to a real permission check (mirrors
                    // LeaveApplicationService.IsHrApproverAsync) rather than
                    // a loose substring match on the acting user's role name.
                    return await IsHrApproverAsync(actingUserId);

                default:
                    return false;
            }
        }

        // Does the acting user (by User.Id) hold, through any Role assigned
        // to them, an allowed RolePermission for the "Approve" action on the
        // Attendance Regularization feature (seeded with canApprove: true in
        // DbSeeder.ReconcileModulesAsync, so ReconcilePermissionsAsync
        // auto-generates the matching Permission row). Soft-deleted
        // Users/UserRoles/RolePermissions/Permissions are already excluded by
        // the global query filter, so no explicit !IsDeleted checks needed.
        public async Task<bool> IsHrApproverAsync(string? actingUserId)
        {
            if (string.IsNullOrEmpty(actingUserId))
                return false;

            return await (
                from ur in _context.UserRoles
                join rp in _context.RolePermissions.Where(x => x.IsAllowed) on ur.RoleId equals rp.RoleId
                join p in _context.Permissions.Where(x =>
                        x.FeatureId == AppFeatureConstants.ATTENDANCE_REGULARIZATION && x.Action == Actions.Approve)
                    on rp.PermissionId equals p.Id
                where ur.UserId == actingUserId
                select p.Id
            ).AnyAsync();
        }

        private static AttendanceRegularizationDto AssembleDto(AttendanceRegularization x, string? currentApproverEmployeeId)
        {
            return new AttendanceRegularizationDto
            {
                Id = x.Id,

                EmployeeId = x.EmployeeId,
                EmployeeName = x.Employee != null ? $"{x.Employee.FirstName} {x.Employee.LastName}".Trim() : null,

                Date = x.Date,

                AttendanceId = x.AttendanceId,

                OriginalFirstIn = x.OriginalFirstIn,
                OriginalLastOut = x.OriginalLastOut,

                RequestedFirstIn = x.RequestedFirstIn,
                RequestedLastOut = x.RequestedLastOut,

                Reason = x.Reason,

                RequestNumber = x.RequestNumber,
                RegularizationType = x.RegularizationType,
                RegularizationTypeName = AttendanceRegularizationRules.GetTypeName(x.RegularizationType),
                ShiftId = x.ShiftId,
                SupportingDocument = x.SupportingDocument,
                ApprovedFirstIn = x.ApprovedFirstIn,
                ApprovedLastOut = x.ApprovedLastOut,
                FinalApprovalRemarks = x.FinalApprovalRemarks,
                AppliedDate = x.AppliedDate,
                IsApplied = x.AppliedDate.HasValue,

                Status = x.Status,

                ApprovedBy = x.ApprovedBy,
                ApprovedDate = x.ApprovedDate,

                RejectedReason = x.RejectedReason,

                CurrentLevel = x.CurrentLevel,
                CurrentLevelName = x.Status == ApprovalStatus.Pending ? GetLevelName(x.CurrentLevel) : null,
                CurrentApproverEmployeeId = x.Status == ApprovalStatus.Pending ? currentApproverEmployeeId : null,
                SendBackReason = x.SendBackReason,

                CreatedOn = x.CreatedOn,
                CreatedBy = x.CreatedBy,

                ModifiedOn = x.ModifiedOn,
                ModifiedBy = x.ModifiedBy
            };
        }

        // ApprovedBy/RejectedBy store the acting User.Id (not EmployeeId) -
        // resolve a display name via the linked Employee if one exists,
        // else fall back to the account's Username.
        private async Task<Dictionary<string, string>> BuildApprovedByNameMapAsync(IEnumerable<AttendanceRegularization> entities)
        {
            var userIds = entities
                .Where(x => !string.IsNullOrEmpty(x.ApprovedBy))
                .Select(x => x.ApprovedBy)
                .Distinct()
                .ToList();

            if (userIds.Count == 0)
                return new Dictionary<string, string>();

            var users = await _context.Users
                .Include(u => u.Employee)
                .Where(u => userIds.Contains(u.Id))
                .ToListAsync();

            return users.ToDictionary(
                u => u.Id,
                u => u.Employee != null ? $"{u.Employee.FirstName} {u.Employee.LastName}".Trim() : u.Username);
        }

        private async Task<AttendanceRegularizationDto> AssembleDtoAsync(AttendanceRegularization x)
        {
            string? approverId = null;

            if (x.Status == ApprovalStatus.Pending)
            {
                approverId = x.CurrentLevel switch
                {
                    1 => x.Employee?.ReportingManagerId,
                    2 => await GetDepartmentHeadIdAsync(x.Employee?.DepartmentId, x.EmployeeId),
                    _ => null
                };
            }

            var dto = AssembleDto(x, approverId);

            if (!string.IsNullOrEmpty(x.ApprovedBy))
            {
                var nameMap = await BuildApprovedByNameMapAsync(new[] { x });
                dto.ApprovedByName = nameMap.TryGetValue(x.ApprovedBy, out var name) ? name : null;
            }

            if (!string.IsNullOrEmpty(x.ShiftId))
            {
                var shift = await _context.Shifts.AsNoTracking().FirstOrDefaultAsync(s => s.Id == x.ShiftId);
                ApplyShiftInfo(dto, shift);
            }

            return dto;
        }

        private async Task<List<AttendanceRegularizationDto>> AssembleDtoList(
            List<AttendanceRegularization> entities,
            Dictionary<string, List<(string EmployeeId, int Level)>> deptSeniorityMap)
        {
            var approvedByNameMap = await BuildApprovedByNameMapAsync(entities);

            var shiftIds = entities.Where(e => !string.IsNullOrEmpty(e.ShiftId)).Select(e => e.ShiftId!).Distinct().ToList();
            var shiftMap = shiftIds.Count == 0
                ? new Dictionary<string, Shift>()
                : await _context.Shifts.AsNoTracking().Where(s => shiftIds.Contains(s.Id)).ToDictionaryAsync(s => s.Id);

            var list = new List<AttendanceRegularizationDto>();

            foreach (var x in entities)
            {
                string? approverId = null;

                if (x.Status == ApprovalStatus.Pending)
                {
                    approverId = x.CurrentLevel switch
                    {
                        1 => x.Employee?.ReportingManagerId,
                        2 => GetDepartmentHeadIdFromMap(deptSeniorityMap, x.Employee?.DepartmentId, x.EmployeeId),
                        _ => null
                    };
                }

                var dto = AssembleDto(x, approverId);

                if (!string.IsNullOrEmpty(x.ApprovedBy) && approvedByNameMap.TryGetValue(x.ApprovedBy, out var name))
                    dto.ApprovedByName = name;

                if (!string.IsNullOrEmpty(x.ShiftId) && shiftMap.TryGetValue(x.ShiftId, out var rowShift))
                    ApplyShiftInfo(dto, rowShift);

                list.Add(dto);
            }

            return list;
        }

        private static void ApplyShiftInfo(AttendanceRegularizationDto dto, Shift? shift)
        {
            if (shift == null) return;

            dto.ShiftName = shift.Name;
            dto.ScheduledIn = DateTime.Today.Add(shift.StartTime).ToString("hh:mm tt");
            dto.ScheduledOut = DateTime.Today.Add(shift.EndTime).ToString("hh:mm tt");
        }

        #endregion

        #region Policy / Notification Helpers

        // Active AttendancePolicy for the employee's tenant/company (same
        // resolution as AttendancePolicyService.GetActiveForTenantAsync:
        // company-specific first, then the tenant-wide default). Null when
        // the tenant has no active policy - rules then fall back to "no
        // limit / attachment optional".
        private async Task<AttendancePolicy?> GetActivePolicyAsync(Employee employee)
        {
            var today = DateTime.UtcNow.Date;
            var tenantId = employee.TenantId;

            var query = _context.AttendancePolicies
                .AsNoTracking()
                .Where(x => x.TenantId == tenantId && x.IsActive && x.EffectiveFrom.Date <= today);

            AttendancePolicy? policy = null;

            if (!string.IsNullOrWhiteSpace(employee.CompanyId))
            {
                policy = await query
                    .Where(x => x.CompanyId == employee.CompanyId)
                    .OrderByDescending(x => x.EffectiveFrom)
                    .FirstOrDefaultAsync();
            }

            policy ??= await query
                .Where(x => x.CompanyId == null)
                .OrderByDescending(x => x.EffectiveFrom)
                .FirstOrDefaultAsync();

            return policy;
        }

        private async Task<bool> IsAdminOrHrAsync(string? userId, string? roleName)
        {
            if (!string.IsNullOrEmpty(roleName) && roleName.Contains("admin", StringComparison.OrdinalIgnoreCase))
                return true;

            return await IsHrApproverAsync(userId);
        }

        private async Task<List<string>> GetUserIdsForEmployeeAsync(string? employeeId)
        {
            if (string.IsNullOrEmpty(employeeId))
                return new List<string>();

            return await _context.Users
                .Where(u => u.EmployeeId == employeeId)
                .Select(u => u.Id)
                .ToListAsync();
        }

        private async Task<List<string>> GetHrApproverUserIdsAsync()
        {
            return await (
                from ur in _context.UserRoles
                join rp in _context.RolePermissions.Where(x => x.IsAllowed) on ur.RoleId equals rp.RoleId
                join p in _context.Permissions.Where(x =>
                        x.FeatureId == AppFeatureConstants.ATTENDANCE_REGULARIZATION && x.Action == Actions.Approve)
                    on rp.PermissionId equals p.Id
                select ur.UserId
            ).Distinct().ToListAsync();
        }

        // The user account(s) that can act on the request at the given level.
        private async Task<List<string>> ResolveApproverUserIdsAsync(AttendanceRegularization request, int level)
        {
            switch (level)
            {
                case 1:
                    return await GetUserIdsForEmployeeAsync(request.Employee?.ReportingManagerId);
                case 2:
                    var headId = await GetDepartmentHeadIdAsync(request.Employee?.DepartmentId, request.EmployeeId);
                    return await GetUserIdsForEmployeeAsync(headId);
                default:
                    return await GetHrApproverUserIdsAsync();
            }
        }

        // Best-effort in-app notification: a notification problem must never
        // break the (already committed) workflow step. severity is one of
        // Info / Success / Warning / Error (what the Notification views use).
        private async Task NotifyAsync(
            IEnumerable<string> userIds,
            string title,
            string message,
            string severity,
            AttendanceRegularization request,
            string? actorUserId)
        {
            foreach (var userId in userIds.Where(x => !string.IsNullOrEmpty(x)).Distinct())
            {
                try
                {
                    await _notificationService.CreateDirectAsync(
                        userId,
                        title,
                        message,
                        severity,
                        redirectUrl: $"/AttendanceRegularization/Details/{request.Id}",
                        featureId: AppFeatureConstants.ATTENDANCE_REGULARIZATION,
                        referenceId: request.Id,
                        tenantId: request.TenantId,
                        createdBy: actorUserId ?? "System");
                }
                catch (Exception)
                {
                    // swallowed by design - see summary above
                }
            }
        }

        private string Describe(AttendanceRegularization r)
            => $"{r.RequestNumber ?? "Request"} for {r.Date:dd-MMM-yyyy}";

        // Next sequential number for the month: REG-yyyyMM-0001. A unique
        // index on RequestNumber guards against a concurrent duplicate (the
        // caller retries once on conflict).
        private async Task<string> GenerateRequestNumberAsync(string? tenantId, DateTime forDate)
        {
            var prefix = $"REG-{forDate:yyyyMM}-";

            var last = await _context.AttendanceRegularizations
                .IgnoreQueryFilters()
                .Where(x => x.RequestNumber != null && x.RequestNumber.StartsWith(prefix))
                .OrderByDescending(x => x.RequestNumber)
                .Select(x => x.RequestNumber)
                .FirstOrDefaultAsync();

            int next = 1;

            if (last != null && int.TryParse(last.Substring(prefix.Length), out var n))
                next = n + 1;

            return prefix + next.ToString("0000");
        }

        #endregion

        #region CRUD

        // Everything that must be true before a request is accepted (new or
        // resubmitted): own-attendance, type, past/in-window date, type-aware
        // times against the shift, attachment policy, duplicate + overlapping
        // requests and the monthly cap. Throws on the first violation with a
        // message the UI shows verbatim.
        private async Task ValidateRequestAsync(RequestRegularizationDto request, Employee applicant, string? existingRequestId)
        {
            if (string.IsNullOrEmpty(request.CreatedBy))
                throw new UnauthorizedAccessException("The acting user could not be determined.");

            // Rules 1 and 2 - enforced here, server side, from the acting
            // user's own linked employee, never from client-supplied input.
            var (actingEmployeeId, actingRoleName) = await GetActingContextAsync(request.CreatedBy);
            bool actingIsPrivileged = await IsAdminOrHrAsync(request.CreatedBy, actingRoleName);

            if (!AttendanceRegularizationRules.CanRequestFor(request.EmployeeId, actingEmployeeId, actingIsPrivileged))
                throw new UnauthorizedAccessException("You can only request regularization for your own attendance.");

            if (request.RegularizationType == null)
                throw new InvalidOperationException("Please select a regularization type.");

            var date = request.Date.Date;
            var policy = await GetActivePolicyAsync(applicant);

            var dateError = AttendanceRegularizationRules.ValidateDateEligibility(
                date, DateTime.UtcNow.Date, policy?.RegularizationWindowDays ?? 0);
            if (dateError != null) throw new InvalidOperationException(dateError);

            var attendance = await _context.Attendances.AsNoTracking()
                .FirstOrDefaultAsync(x => x.EmployeeId == request.EmployeeId && x.Date.Date == date);

            var shift = !string.IsNullOrEmpty(attendance?.ShiftId)
                ? await _context.Shifts.AsNoTracking().FirstOrDefaultAsync(s => s.Id == attendance!.ShiftId)
                : await ResolveShiftForDateAsync(applicant, date);

            var timeError = AttendanceRegularizationRules.ValidateTimes(
                request.RegularizationType.Value, date,
                request.RequestedFirstIn, request.RequestedLastOut,
                attendance?.FirstIn, attendance?.LastOut, shift);
            if (timeError != null) throw new InvalidOperationException(timeError);

            var attachmentError = AttendanceRegularizationRules.ValidateAttachment(
                policy?.RegularizationAttachmentRequired ?? false, request.SupportingDocument);
            if (attachmentError != null) throw new InvalidOperationException(attachmentError);

            // Rules 6 and 7 - an employee/date can only have one live request.
            var excludeId = existingRequestId ?? string.Empty;
            var live = AttendanceRegularizationRules.ActiveStatuses;

            bool duplicate = await _context.AttendanceRegularizations.AnyAsync(x =>
                x.EmployeeId == request.EmployeeId &&
                x.Date.Date == date &&
                live.Contains(x.Status) &&
                x.Id != excludeId);

            if (duplicate)
                throw new InvalidOperationException(
                    "You already have a regularization request awaiting action for this date.");

            // Overnight overlap: a live request on the adjacent day whose
            // requested window intersects this one.
            if (request.RequestedFirstIn.HasValue && request.RequestedLastOut.HasValue)
            {
                var rangeStart = date.AddDays(-1);
                var rangeEnd = date.AddDays(1);

                var neighbours = await _context.AttendanceRegularizations.AsNoTracking()
                    .Where(x => x.EmployeeId == request.EmployeeId &&
                                x.Date >= rangeStart && x.Date <= rangeEnd && x.Date != date &&
                                live.Contains(x.Status) &&
                                x.Id != excludeId &&
                                x.RequestedFirstIn != null && x.RequestedLastOut != null)
                    .ToListAsync();

                bool overlaps = neighbours.Any(n =>
                    request.RequestedFirstIn.Value < n.RequestedLastOut!.Value &&
                    n.RequestedFirstIn!.Value < request.RequestedLastOut.Value);

                if (overlaps)
                    throw new InvalidOperationException(
                        "This request overlaps another regularization request for an adjacent day.");
            }

            // Monthly cap from the attendance policy (0 = unlimited).
            if ((policy?.MaxRegularizationRequestsPerMonth ?? 0) > 0)
            {
                var monthStart = new DateTime(date.Year, date.Month, 1);
                var monthEnd = monthStart.AddMonths(1);

                int countThisMonth = await _context.AttendanceRegularizations.CountAsync(x =>
                    x.EmployeeId == request.EmployeeId &&
                    x.Date >= monthStart && x.Date < monthEnd &&
                    x.Status != ApprovalStatus.Cancelled &&
                    x.Status != ApprovalStatus.Rejected &&
                    x.Id != excludeId);

                var limitError = AttendanceRegularizationRules.ValidateMonthlyLimit(
                    policy!.MaxRegularizationRequestsPerMonth, countThisMonth);
                if (limitError != null) throw new InvalidOperationException(limitError);
            }
        }

        public async Task<AttendanceRegularizationDto> CreateAsync(RequestRegularizationDto request)
        {
            var applicant = await _context.Employees.FirstOrDefaultAsync(x => x.Id == request.EmployeeId);

            if (applicant == null)
                throw new InvalidOperationException("Employee not found.");

            await ValidateRequestAsync(request, applicant, existingRequestId: null);

            var date = request.Date.Date;

            // Snapshot whatever Attendance already has for this date (null if
            // the punch was fully missed and no Attendance row exists yet).
            var existingAttendance = await _context.Attendances
                .FirstOrDefaultAsync(x => x.EmployeeId == request.EmployeeId && x.Date.Date == date);

            var shift = !string.IsNullOrEmpty(existingAttendance?.ShiftId)
                ? await _context.Shifts.FirstOrDefaultAsync(s => s.Id == existingAttendance!.ShiftId)
                : await ResolveShiftForDateAsync(applicant, date);

            int startingLevel = await ResolveStartingLevelAsync(applicant);

            AttendanceRegularization entity = null!;

            for (int attempt = 0; ; attempt++)
            {
                entity = new AttendanceRegularization
                {
                    Id = IDManager.GetNewId(new AttendanceRegularization()),
                    TenantId = request.TenantId ?? applicant.TenantId,

                    RequestNumber = await GenerateRequestNumberAsync(applicant.TenantId, date),
                    RegularizationType = request.RegularizationType,
                    ShiftId = shift?.Id,
                    SupportingDocument = request.SupportingDocument,

                    EmployeeId = request.EmployeeId,
                    Date = date,

                    AttendanceId = existingAttendance?.Id,
                    OriginalFirstIn = existingAttendance?.FirstIn,
                    OriginalLastOut = existingAttendance?.LastOut,

                    RequestedFirstIn = request.RequestedFirstIn,
                    RequestedLastOut = request.RequestedLastOut,

                    Reason = request.Reason,

                    Status = ApprovalStatus.Pending,
                    CurrentLevel = startingLevel,

                    CreatedOn = DateTime.UtcNow,
                    CreatedBy = request.CreatedBy
                };

                _context.AttendanceRegularizations.Add(entity);

                try
                {
                    await _context.SaveChangesAsync();
                    break;
                }
                catch (DbUpdateException) when (attempt < 2)
                {
                    // Another request took the same RequestNumber at the same
                    // moment (unique index) - drop this attempt and retry.
                    _context.Entry(entity).State = EntityState.Detached;
                }
            }

            await CreateApprovalHistoryAsync(
                entity.Id,
                request.CreatedBy,
                ApprovalStatus.Pending,
                $"Regularization requested - awaiting {GetLevelName(startingLevel)} approval");

            entity.Employee = applicant;

            var approvers = await ResolveApproverUserIdsAsync(entity, startingLevel);
            await NotifyAsync(approvers,
                "Attendance regularization awaiting approval",
                $"{applicant.FirstName} {applicant.LastName} submitted {Describe(entity)}.",
                "Info", entity, request.CreatedBy);

            await NotifyAsync(await GetUserIdsForEmployeeAsync(applicant.Id),
                "Attendance regularization submitted",
                $"{Describe(entity)} was submitted and is awaiting {GetLevelName(startingLevel)} approval.",
                "Info", entity, request.CreatedBy);

            return await GetByIdAsync(entity.Id);
        }

        public async Task<AttendanceRegularizationDto> GetByIdAsync(string id)
        {
            try
            {
                var entity = await _context.AttendanceRegularizations
                    .Include(x => x.Employee)
                    .FirstOrDefaultAsync(x => x.Id == id);

                if (entity == null)
                    throw new Exception("Attendance regularization request not found.");

                return await AssembleDtoAsync(entity);
            }
            catch (Exception)
            {
                return null;
            }
        }

        public async Task<List<AttendanceRegularizationDto>> GetAllAsync()
        {
            try
            {
                var entities = await _context.AttendanceRegularizations
                    .Include(x => x.Employee)
                    .OrderByDescending(x => x.CreatedOn)
                    .ToListAsync();

                var deptMap = await BuildDepartmentSeniorityMapAsync();

                return await AssembleDtoList(entities, deptMap);
            }
            catch (Exception)
            {
                return new List<AttendanceRegularizationDto>();
            }
        }

        #endregion

        #region Workflow

        public async Task<bool> RequestRegularizationAsync(RequestRegularizationDto request)
        {
            var result = await CreateAsync(request);
            return result != null;
        }

        public async Task<bool> ApproveAsync(ApproveRegularizationRequestDto request)
        {
            var regularization =
                await _context.AttendanceRegularizations
                    .Include(x => x.Employee)
                        .ThenInclude(e => e.DefaultShift)
                    .FirstOrDefaultAsync(x => x.Id == request.AttendanceRegularizationId);

            if (regularization == null)
                throw new Exception("Attendance regularization request not found.");

            if (regularization.Status != ApprovalStatus.Pending)
                throw new Exception("Only pending requests can be approved.");

            var (actingEmployeeId, actingRoleName) = await GetActingContextAsync(request.ApprovedBy);

            // Spec section 6: nobody approves their own request.
            if (AttendanceRegularizationRules.IsSelfApproval(regularization.EmployeeId, actingEmployeeId))
                throw new UnauthorizedAccessException("You cannot approve your own regularization request.");

            if (!await IsAuthorizedForLevelAsync(regularization, regularization.CurrentLevel, actingEmployeeId, actingRoleName, request.ApprovedBy))
                throw new UnauthorizedAccessException(
                    $"You are not authorized to approve this request at the {GetLevelName(regularization.CurrentLevel)} level.");

            if (regularization.CurrentLevel >= 3)
            {
                await FinalApproveAndApplyAsync(regularization, request);
                return true;
            }

            int approvedAtLevel = regularization.CurrentLevel;

            regularization.CurrentLevel = await ResolveNextLevelAsync(regularization.CurrentLevel, regularization.Employee);

            regularization.ModifiedOn = DateTime.UtcNow;
            regularization.ModifiedBy = request.ApprovedBy;

            await _context.SaveChangesAsync();

            await CreateApprovalHistoryAsync(
                request.AttendanceRegularizationId,
                request.ApprovedBy,
                ApprovalStatus.Approved,
                request.Remarks ?? $"Approved by {GetLevelName(approvedAtLevel)} - forwarded to {GetLevelName(regularization.CurrentLevel)}.");

            await NotifyAsync(await ResolveApproverUserIdsAsync(regularization, regularization.CurrentLevel),
                "Attendance regularization awaiting approval",
                $"{Describe(regularization)} was approved by {GetLevelName(approvedAtLevel)} and now needs your approval.",
                "Info", regularization, request.ApprovedBy);

            await NotifyAsync(await GetUserIdsForEmployeeAsync(regularization.EmployeeId),
                "Attendance regularization approved at one level",
                $"{Describe(regularization)} was approved by {GetLevelName(approvedAtLevel)}; next: {GetLevelName(regularization.CurrentLevel)}.",
                "Info", regularization, request.ApprovedBy);

            return true;
        }

        // Final level: validates any approver-adjusted times, then in ONE
        // transaction writes the correction to Attendance, records the audit
        // row, marks the request Approved + applied and logs the history.
        // Either everything is saved or nothing is (no "approved but not
        // applied" or "applied but still pending" states).
        private async Task FinalApproveAndApplyAsync(AttendanceRegularization regularization, ApproveRegularizationRequestDto request)
        {
            var approvedIn = request.ApprovedFirstIn ?? regularization.RequestedFirstIn;
            var approvedOut = request.ApprovedLastOut ?? regularization.RequestedLastOut;

            if (request.ApprovedFirstIn.HasValue || request.ApprovedLastOut.HasValue)
            {
                var shift = !string.IsNullOrEmpty(regularization.ShiftId)
                    ? await _context.Shifts.AsNoTracking().FirstOrDefaultAsync(s => s.Id == regularization.ShiftId)
                    : null;

                var timeError = AttendanceRegularizationRules.ValidateTimes(
                    regularization.RegularizationType ?? RegularizationType.OtherAuthorizedReason,
                    regularization.Date, approvedIn, approvedOut,
                    regularization.OriginalFirstIn, regularization.OriginalLastOut, shift);

                if (timeError != null)
                    throw new InvalidOperationException("Approved times are not valid: " + timeError);
            }

            bool payrollAdjustment = false;

            var strategy = _context.Database.CreateExecutionStrategy();

            await strategy.ExecuteAsync(async () =>
            {
                await using var tx = await _context.Database.BeginTransactionAsync();

                regularization.ApprovedFirstIn = approvedIn;
                regularization.ApprovedLastOut = approvedOut;

                payrollAdjustment = await ApplyRegularizationToAttendanceAsync(regularization, request.ApprovedBy);

                regularization.Status = ApprovalStatus.Approved;
                regularization.ApprovedBy = request.ApprovedBy;
                regularization.ApprovedDate = DateTime.UtcNow;
                regularization.AppliedDate = DateTime.UtcNow;
                regularization.FinalApprovalRemarks = request.Remarks;
                regularization.ModifiedOn = DateTime.UtcNow;
                regularization.ModifiedBy = request.ApprovedBy;

                await _context.SaveChangesAsync();

                await CreateApprovalHistoryAsync(
                    regularization.Id,
                    request.ApprovedBy,
                    ApprovalStatus.Approved,
                    request.Remarks ?? $"Approved by {GetLevelName(regularization.CurrentLevel)} - fully approved and applied to attendance.");

                await tx.CommitAsync();
            });

            await NotifyAsync(await GetUserIdsForEmployeeAsync(regularization.EmployeeId),
                "Attendance correction applied",
                $"{Describe(regularization)} was approved and your attendance has been updated.",
                "Success", regularization, request.ApprovedBy);

            if (payrollAdjustment)
            {
                await NotifyAsync(await GetHrApproverUserIdsAsync(),
                    "Payroll adjustment required",
                    $"{Describe(regularization)} was applied after payroll for {regularization.Date:MMM yyyy} was processed. Run a payroll adjustment for this employee.",
                    "Warning", regularization, request.ApprovedBy);
            }
        }

        public async Task<bool> RejectAsync(RejectRegularizationRequestDto request)
        {
            var regularization =
                await _context.AttendanceRegularizations
                    .Include(x => x.Employee)
                    .FirstOrDefaultAsync(x => x.Id == request.AttendanceRegularizationId);

            if (regularization == null)
                throw new Exception("Attendance regularization request not found.");

            if (regularization.Status != ApprovalStatus.Pending)
                throw new Exception("Only pending requests can be rejected.");

            var (actingEmployeeId, actingRoleName) = await GetActingContextAsync(request.RejectedBy);

            if (!await IsAuthorizedForLevelAsync(regularization, regularization.CurrentLevel, actingEmployeeId, actingRoleName, request.RejectedBy))
                throw new UnauthorizedAccessException(
                    $"You are not authorized to reject this request at the {GetLevelName(regularization.CurrentLevel)} level.");

            try
            {
                int rejectedAtLevel = regularization.CurrentLevel;

                regularization.Status = ApprovalStatus.Rejected;

                regularization.ApprovedBy = request.RejectedBy;
                regularization.ApprovedDate = DateTime.UtcNow;

                regularization.RejectedReason = request.RejectedReason;

                regularization.ModifiedOn = DateTime.UtcNow;
                regularization.ModifiedBy = request.RejectedBy;

                await _context.SaveChangesAsync();

                await CreateApprovalHistoryAsync(
                    request.AttendanceRegularizationId,
                    request.RejectedBy,
                    ApprovalStatus.Rejected,
                    $"Rejected by {GetLevelName(rejectedAtLevel)}: {request.RejectedReason}");

                await NotifyAsync(await GetUserIdsForEmployeeAsync(regularization.EmployeeId),
                    "Attendance regularization rejected",
                    $"{Describe(regularization)} was rejected by {GetLevelName(rejectedAtLevel)}: {request.RejectedReason}",
                    "Error", regularization, request.RejectedBy);

                return true;
            }
            catch (Exception)
            {
                return false;
            }
        }

        public async Task<bool> SendBackAsync(SendBackRegularizationRequestDto request)
        {
            var regularization =
                await _context.AttendanceRegularizations
                    .Include(x => x.Employee)
                    .FirstOrDefaultAsync(x => x.Id == request.AttendanceRegularizationId);

            if (regularization == null)
                throw new Exception("Attendance regularization request not found.");

            if (regularization.Status != ApprovalStatus.Pending)
                throw new Exception("Only pending requests can be sent back.");

            var (actingEmployeeId, actingRoleName) = await GetActingContextAsync(request.ActionBy);

            if (!await IsAuthorizedForLevelAsync(regularization, regularization.CurrentLevel, actingEmployeeId, actingRoleName, request.ActionBy))
                throw new UnauthorizedAccessException(
                    $"You are not authorized to act on this request at the {GetLevelName(regularization.CurrentLevel)} level.");

            try
            {
                int sentBackFromLevel = regularization.CurrentLevel;

                regularization.Status = ApprovalStatus.ReturnedToEmployee;
                regularization.SendBackReason = request.SendBackReason;

                regularization.ModifiedOn = DateTime.UtcNow;
                regularization.ModifiedBy = request.ActionBy;

                await _context.SaveChangesAsync();

                await CreateApprovalHistoryAsync(
                    request.AttendanceRegularizationId,
                    request.ActionBy,
                    ApprovalStatus.ReturnedToEmployee,
                    $"Sent back by {GetLevelName(sentBackFromLevel)}: {request.SendBackReason}");

                await NotifyAsync(await GetUserIdsForEmployeeAsync(regularization.EmployeeId),
                    "Attendance regularization returned",
                    $"{Describe(regularization)} was returned for clarification by {GetLevelName(sentBackFromLevel)}: {request.SendBackReason}",
                    "Warning", regularization, request.ActionBy);

                return true;
            }
            catch (Exception)
            {
                return false;
            }
        }

        // The employee edits and resubmits a request that was sent back to
        // them - this restarts the approval chain from the top (Level 1),
        // it does not resume from wherever it was sent back from.
        public async Task<AttendanceRegularizationDto> ResubmitAsync(string id, RequestRegularizationDto request, string resubmittedBy)
        {
            var regularization =
                await _context.AttendanceRegularizations
                    .Include(x => x.Employee)
                    .FirstOrDefaultAsync(x => x.Id == id);

            if (regularization == null)
                throw new Exception("Attendance regularization request not found.");

            if (regularization.Status != ApprovalStatus.ReturnedToEmployee)
                throw new Exception("Only a request that was sent back can be resubmitted.");

            if (regularization.EmployeeId != request.EmployeeId)
                throw new UnauthorizedAccessException("You can only resubmit your own regularization request.");

            request.CreatedBy = resubmittedBy;

            await ValidateRequestAsync(request, regularization.Employee, existingRequestId: id);

            try
            {
                regularization.Date = request.Date.Date;
                regularization.RequestedFirstIn = request.RequestedFirstIn;
                regularization.RequestedLastOut = request.RequestedLastOut;
                regularization.Reason = request.Reason;
                regularization.RegularizationType = request.RegularizationType;
                regularization.SupportingDocument = request.SupportingDocument ?? regularization.SupportingDocument;

                var existingAttendance = await _context.Attendances
                    .FirstOrDefaultAsync(x =>
                        x.EmployeeId == regularization.EmployeeId &&
                        x.Date.Date == regularization.Date.Date);

                regularization.AttendanceId = existingAttendance?.Id;
                regularization.OriginalFirstIn = existingAttendance?.FirstIn;
                regularization.OriginalLastOut = existingAttendance?.LastOut;

                regularization.ShiftId = existingAttendance?.ShiftId
                    ?? (await ResolveShiftForDateAsync(regularization.Employee, regularization.Date))?.Id
                    ?? regularization.ShiftId;

                regularization.Status = ApprovalStatus.Pending;
                regularization.CurrentLevel = await ResolveStartingLevelAsync(regularization.Employee);
                regularization.SendBackReason = null;

                regularization.ModifiedOn = DateTime.UtcNow;
                regularization.ModifiedBy = resubmittedBy;

                await _context.SaveChangesAsync();

                await CreateApprovalHistoryAsync(
                    regularization.Id,
                    resubmittedBy,
                    ApprovalStatus.Pending,
                    $"Resubmitted by employee - awaiting {GetLevelName(regularization.CurrentLevel)} approval");

                await NotifyAsync(await ResolveApproverUserIdsAsync(regularization, regularization.CurrentLevel),
                    "Attendance regularization resubmitted",
                    $"{Describe(regularization)} was resubmitted and is awaiting your approval.",
                    "Info", regularization, resubmittedBy);

                return await GetByIdAsync(regularization.Id);
            }
            catch (Exception)
            {
                return null;
            }
        }

        public async Task<bool> CancelAsync(CancelRegularizationRequestDto request)
        {
            var regularization =
                await _context.AttendanceRegularizations
                    .Include(x => x.Employee)
                    .FirstOrDefaultAsync(x => x.Id == request.AttendanceRegularizationId);

            if (regularization == null)
                throw new Exception("Attendance regularization request not found.");

            // An Approved request has already been applied to attendance, so
            // it can no longer be cancelled (that would leave the corrected
            // attendance with no live request behind it).
            if (regularization.Status != ApprovalStatus.Pending &&
                regularization.Status != ApprovalStatus.ReturnedToEmployee &&
                regularization.Status != ApprovalStatus.ReSubmitted)
                throw new InvalidOperationException("Only a pending or returned request can be cancelled.");

            // Only the requester (or admin/HR) may cancel.
            var (actingEmployeeId, actingRoleName) = await GetActingContextAsync(request.CancelledBy);
            bool privileged = await IsAdminOrHrAsync(request.CancelledBy, actingRoleName);

            if (!AttendanceRegularizationRules.CanRequestFor(regularization.EmployeeId, actingEmployeeId, privileged))
                throw new UnauthorizedAccessException("You can only cancel your own regularization request.");

            regularization.Status = ApprovalStatus.Cancelled;

            regularization.ModifiedOn = DateTime.UtcNow;
            regularization.ModifiedBy = request.CancelledBy;

            await _context.SaveChangesAsync();

            await CreateApprovalHistoryAsync(
                request.AttendanceRegularizationId,
                request.CancelledBy,
                ApprovalStatus.Cancelled,
                "Regularization request cancelled");

            await NotifyAsync(await ResolveApproverUserIdsAsync(regularization, regularization.CurrentLevel),
                "Attendance regularization cancelled",
                $"{Describe(regularization)} was cancelled by the employee.",
                "Info", regularization, request.CancelledBy);

            return true;
        }

        #endregion

        #region Queries

        public async Task<List<AttendanceRegularizationDto>> GetEmployeeRequestsAsync(string employeeId)
        {
            var entities = await _context.AttendanceRegularizations
                .Include(x => x.Employee)
                .Where(x => x.EmployeeId == employeeId)
                .OrderByDescending(x => x.CreatedOn)
                .ToListAsync();

            var deptMap = await BuildDepartmentSeniorityMapAsync();

            return await AssembleDtoList(entities, deptMap);
        }

        public async Task<List<AttendanceRegularizationDto>> GetPendingAsync()
        {
            var entities = await _context.AttendanceRegularizations
                .Include(x => x.Employee)
                .Where(x => x.Status == ApprovalStatus.Pending)
                .OrderByDescending(x => x.CreatedOn)
                .ToListAsync();

            var deptMap = await BuildDepartmentSeniorityMapAsync();

            return await AssembleDtoList(entities, deptMap);
        }

        public async Task<List<AttendanceRegularizationDto>> GetPendingForApproverAsync(string? employeeId, string? userId)
        {
            bool isHr = await IsHrApproverAsync(userId);

            var pending = await _context.AttendanceRegularizations
                .Include(x => x.Employee)
                .Where(x => x.Status == ApprovalStatus.Pending)
                .OrderBy(x => x.CreatedOn)
                .ToListAsync();

            var deptMap = await BuildDepartmentSeniorityMapAsync();

            var mine = pending.Where(x =>
                x.CurrentLevel == 1
                    ? !string.IsNullOrEmpty(employeeId) && x.Employee?.ReportingManagerId == employeeId
                    : x.CurrentLevel == 2
                        ? !string.IsNullOrEmpty(employeeId) &&
                          GetDepartmentHeadIdFromMap(deptMap, x.Employee?.DepartmentId, x.EmployeeId) == employeeId
                        : isHr)
                .ToList();

            return await AssembleDtoList(mine, deptMap);
        }

        public async Task<List<AttendanceRegularizationDto>> GetApprovedAsync()
        {
            var entities = await _context.AttendanceRegularizations
                .Include(x => x.Employee)
                .Where(x => x.Status == ApprovalStatus.Approved)
                .OrderByDescending(x => x.ApprovedDate)
                .ToListAsync();

            var deptMap = await BuildDepartmentSeniorityMapAsync();

            return await AssembleDtoList(entities, deptMap);
        }

        public async Task<List<AttendanceRegularizationDto>> GetRejectedAsync()
        {
            var entities = await _context.AttendanceRegularizations
                .Include(x => x.Employee)
                .Where(x => x.Status == ApprovalStatus.Rejected)
                .OrderByDescending(x => x.ApprovedDate)
                .ToListAsync();

            var deptMap = await BuildDepartmentSeniorityMapAsync();

            return await AssembleDtoList(entities, deptMap);
        }

        public async Task<List<AttendanceRegularizationDto>> GetCancelledAsync()
        {
            var entities = await _context.AttendanceRegularizations
                .Include(x => x.Employee)
                .Where(x => x.Status == ApprovalStatus.Cancelled)
                .OrderByDescending(x => x.ModifiedOn)
                .ToListAsync();

            var deptMap = await BuildDepartmentSeniorityMapAsync();

            return await AssembleDtoList(entities, deptMap);
        }

        public async Task<List<AttendanceRegularizationDto>> GetFilteredAsync(AttendanceRegularizationFilterRequestDto request)
        {
            var query = _context.AttendanceRegularizations
                .Include(x => x.Employee)
                .AsQueryable();

            if (!string.IsNullOrWhiteSpace(request.EmployeeId))
            {
                query = query.Where(x =>
                    x.EmployeeId == request.EmployeeId);
            }

            if (request.Status.HasValue)
            {
                query = query.Where(x =>
                    x.Status == request.Status.Value);
            }

            if (request.FromDate.HasValue)
            {
                query = query.Where(x =>
                    x.Date.Date >= request.FromDate.Value.Date);
            }

            if (request.ToDate.HasValue)
            {
                query = query.Where(x =>
                    x.Date.Date <= request.ToDate.Value.Date);
            }

            var entities = await query
                .OrderByDescending(x => x.CreatedOn)
                .ToListAsync();

            var deptMap = await BuildDepartmentSeniorityMapAsync();

            return await AssembleDtoList(entities, deptMap);
        }

        #endregion

        #region Reports

        private RegularizationReportRowDto ToReportRow(AttendanceRegularization x, Dictionary<string, string> approverNames)
        {
            return new RegularizationReportRowDto
            {
                RequestNumber = x.RequestNumber,
                EmployeeCode = x.Employee?.EmployeeCode,
                EmployeeName = x.Employee != null ? $"{x.Employee.FirstName} {x.Employee.LastName}".Trim() : null,
                DepartmentName = x.Employee?.Department?.Name,
                Date = x.Date,
                RegularizationType = AttendanceRegularizationRules.GetTypeName(x.RegularizationType),
                OriginalFirstIn = x.OriginalFirstIn,
                OriginalLastOut = x.OriginalLastOut,
                RequestedFirstIn = x.RequestedFirstIn,
                RequestedLastOut = x.RequestedLastOut,
                ApprovedFirstIn = x.ApprovedFirstIn,
                ApprovedLastOut = x.ApprovedLastOut,
                Status = x.Status == ApprovalStatus.Approved && x.AppliedDate.HasValue ? "Applied" : x.Status.ToString(),
                Reason = x.Reason,
                SubmittedOn = x.CreatedOn,
                ApprovedByName = !string.IsNullOrEmpty(x.ApprovedBy) && approverNames.TryGetValue(x.ApprovedBy, out var n) ? n : null,
                AppliedDate = x.AppliedDate
            };
        }

        private static RegularizationReportSummaryRowDto AddCount(RegularizationReportSummaryRowDto row, ApprovalStatus status)
        {
            row.Total++;

            switch (status)
            {
                case ApprovalStatus.Pending:
                case ApprovalStatus.ReSubmitted:
                case ApprovalStatus.PartiallyApproved:
                    row.Pending++; break;
                case ApprovalStatus.Approved:
                    row.Approved++; break;
                case ApprovalStatus.Rejected:
                    row.Rejected++; break;
                case ApprovalStatus.ReturnedToEmployee:
                    row.Returned++; break;
                case ApprovalStatus.Cancelled:
                    row.Cancelled++; break;
            }

            return row;
        }

        public async Task<RegularizationReportDto> GetReportAsync(RegularizationReportRequestDto request)
        {
            var type = (request.ReportType ?? "employee").Trim().ToLowerInvariant();
            var report = new RegularizationReportDto { ReportType = type };

            var q = _context.AttendanceRegularizations
                .AsNoTracking()
                .Include(x => x.Employee).ThenInclude(e => e.Department)
                .AsQueryable();

            if (request.FromDate.HasValue) q = q.Where(x => x.Date >= request.FromDate.Value.Date);
            if (request.ToDate.HasValue) q = q.Where(x => x.Date <= request.ToDate.Value.Date);
            if (!string.IsNullOrEmpty(request.EmployeeId)) q = q.Where(x => x.EmployeeId == request.EmployeeId);
            if (!string.IsNullOrEmpty(request.DepartmentId)) q = q.Where(x => x.Employee.DepartmentId == request.DepartmentId);
            if (!string.IsNullOrEmpty(request.BranchId)) q = q.Where(x => x.Employee.BranchId == request.BranchId);
            if (request.Status.HasValue) q = q.Where(x => x.Status == request.Status.Value);

            switch (type)
            {
                case "pending":
                    report.Title = "Pending Regularization Report";
                    q = q.Where(x => x.Status == ApprovalStatus.Pending || x.Status == ApprovalStatus.ReturnedToEmployee);
                    break;
                case "approved":
                    report.Title = "Approved Regularization Report";
                    q = q.Where(x => x.Status == ApprovalStatus.Approved);
                    break;
                case "rejected":
                    report.Title = "Rejected Regularization Report";
                    q = q.Where(x => x.Status == ApprovalStatus.Rejected);
                    break;
                case "department":
                    report.Title = "Department-wise Regularization Report";
                    break;
                case "history":
                    report.Title = "Attendance Correction History";
                    return await BuildHistoryReportAsync(report, request);
                case "manager":
                    report.Title = "Manager-wise Approval Report";
                    return await BuildManagerReportAsync(report, request);
                case "monthly":
                    report.Title = "Monthly Regularization Summary";
                    var monthly = await q.ToListAsync();
                    report.Summary = monthly
                        .GroupBy(x => new { x.Date.Year, x.Date.Month })
                        .OrderBy(g => g.Key.Year).ThenBy(g => g.Key.Month)
                        .Select(g =>
                        {
                            var row = new RegularizationReportSummaryRowDto { Group = new DateTime(g.Key.Year, g.Key.Month, 1).ToString("MMM yyyy") };
                            foreach (var item in g) AddCount(row, item.Status);
                            return row;
                        })
                        .ToList();
                    return report;
                default:
                    report.ReportType = "employee";
                    report.Title = "Employee-wise Regularization Report";
                    break;
            }

            var entities = await q.ToListAsync();
            var names = await BuildApprovedByNameMapAsync(entities);

            var rows = entities.Select(x => ToReportRow(x, names));

            report.Rows = (report.ReportType == "department")
                ? rows.OrderBy(r => r.DepartmentName).ThenBy(r => r.EmployeeName).ThenBy(r => r.Date).ToList()
                : rows.OrderBy(r => r.EmployeeName).ThenBy(r => r.Date).ToList();

            return report;
        }

        // Applied corrections only: the before/after values from the audit
        // table (never from the live Attendance row).
        private async Task<RegularizationReportDto> BuildHistoryReportAsync(RegularizationReportDto report, RegularizationReportRequestDto request)
        {
            var q = _context.AttendanceRegularizationAudits
                .AsNoTracking()
                .Include(a => a.AttendanceRegularization).ThenInclude(r => r.Employee).ThenInclude(e => e.Department)
                .AsQueryable();

            if (request.FromDate.HasValue) q = q.Where(a => a.AttendanceDate >= request.FromDate.Value.Date);
            if (request.ToDate.HasValue) q = q.Where(a => a.AttendanceDate <= request.ToDate.Value.Date);
            if (!string.IsNullOrEmpty(request.EmployeeId)) q = q.Where(a => a.EmployeeId == request.EmployeeId);
            if (!string.IsNullOrEmpty(request.DepartmentId)) q = q.Where(a => a.AttendanceRegularization.Employee.DepartmentId == request.DepartmentId);
            if (!string.IsNullOrEmpty(request.BranchId)) q = q.Where(a => a.AttendanceRegularization.Employee.BranchId == request.BranchId);

            var audits = await q.OrderByDescending(a => a.AppliedDate).ToListAsync();

            var userIds = audits.Select(a => a.AppliedBy).Where(x => !string.IsNullOrEmpty(x)).Distinct().ToList();
            var users = userIds.Count == 0
                ? new Dictionary<string, string>()
                : (await _context.Users.Include(u => u.Employee).Where(u => userIds.Contains(u.Id)).ToListAsync())
                    .ToDictionary(u => u.Id, u => u.Employee != null ? $"{u.Employee.FirstName} {u.Employee.LastName}".Trim() : u.Username);

            report.Rows = audits.Select(a =>
            {
                var r = a.AttendanceRegularization;

                return new RegularizationReportRowDto
                {
                    RequestNumber = r?.RequestNumber,
                    EmployeeCode = r?.Employee?.EmployeeCode,
                    EmployeeName = r?.Employee != null ? $"{r.Employee.FirstName} {r.Employee.LastName}".Trim() : null,
                    DepartmentName = r?.Employee?.Department?.Name,
                    Date = a.AttendanceDate,
                    RegularizationType = AttendanceRegularizationRules.GetTypeName(r?.RegularizationType),
                    OriginalFirstIn = a.OriginalFirstIn,
                    OriginalLastOut = a.OriginalLastOut,
                    ApprovedFirstIn = a.CorrectedFirstIn,
                    ApprovedLastOut = a.CorrectedLastOut,
                    RequestedFirstIn = r?.RequestedFirstIn,
                    RequestedLastOut = r?.RequestedLastOut,
                    Status = "Applied",
                    Reason = a.ChangeReason,
                    SubmittedOn = r?.CreatedOn ?? a.AppliedDate,
                    ApprovedByName = users.TryGetValue(a.AppliedBy, out var n) ? n : null,
                    AppliedDate = a.AppliedDate,
                    OriginalStatus = a.OriginalStatus.ToString(),
                    CorrectedStatus = a.CorrectedStatus.ToString(),
                    OriginalWorkingHours = a.OriginalWorkingHours,
                    CorrectedWorkingHours = a.CorrectedWorkingHours,
                    PayrollAdjustmentRequired = a.PayrollAdjustmentRequired
                };
            }).ToList();

            return report;
        }

        // Approvals/rejections/returns per acting user, from the approval
        // history (every action a manager or HR user took).
        private async Task<RegularizationReportDto> BuildManagerReportAsync(RegularizationReportDto report, RegularizationReportRequestDto request)
        {
            var q = _context.AttendanceRegularizationApprovalHistories
                .AsNoTracking()
                .Where(h => h.Action == ApprovalStatus.Approved
                         || h.Action == ApprovalStatus.Rejected
                         || h.Action == ApprovalStatus.ReturnedToEmployee);

            if (request.FromDate.HasValue) q = q.Where(h => h.ActionDate >= request.FromDate.Value.Date);
            if (request.ToDate.HasValue) q = q.Where(h => h.ActionDate < request.ToDate.Value.Date.AddDays(1));
            if (!string.IsNullOrEmpty(request.DepartmentId))
                q = q.Where(h => h.AttendanceRegularization.Employee.DepartmentId == request.DepartmentId);
            if (!string.IsNullOrEmpty(request.BranchId))
                q = q.Where(h => h.AttendanceRegularization.Employee.BranchId == request.BranchId);

            var history = await q.ToListAsync();

            var userIds = history.Select(h => h.ActionBy).Distinct().ToList();
            var users = userIds.Count == 0
                ? new Dictionary<string, string>()
                : (await _context.Users.Include(u => u.Employee).Where(u => userIds.Contains(u.Id)).ToListAsync())
                    .ToDictionary(u => u.Id, u => u.Employee != null ? $"{u.Employee.FirstName} {u.Employee.LastName}".Trim() : u.Username);

            report.Summary = history
                .GroupBy(h => h.ActionBy)
                .Select(g =>
                {
                    var row = new RegularizationReportSummaryRowDto { Group = users.TryGetValue(g.Key, out var n) ? n : g.Key };
                    foreach (var h in g) AddCount(row, h.Action);
                    return row;
                })
                .OrderByDescending(r => r.Total)
                .ToList();

            return report;
        }

        #endregion

        #region Punch Logs

        public async Task<List<RegularizationPunchLogDto>> GetPunchLogsAsync(string requestId)
        {
            var request = await _context.AttendanceRegularizations
                .AsNoTracking()
                .FirstOrDefaultAsync(x => x.Id == requestId);

            if (request == null)
                return new List<RegularizationPunchLogDto>();

            // The request may predate the attendance row; fall back to the
            // employee/date match.
            var attendanceId = request.AttendanceId ??
                await _context.Attendances.AsNoTracking()
                    .Where(a => a.EmployeeId == request.EmployeeId && a.Date.Date == request.Date.Date)
                    .Select(a => a.Id)
                    .FirstOrDefaultAsync();

            if (string.IsNullOrEmpty(attendanceId))
                return new List<RegularizationPunchLogDto>();

            var logs = await _context.AttendanceLogs
                .AsNoTracking()
                .Where(l => l.AttendanceId == attendanceId)
                .OrderBy(l => l.PunchTime)
                .ToListAsync();

            return logs.Select(l => new RegularizationPunchLogDto
            {
                PunchTime = l.PunchTime,
                PunchType = l.PunchType.ToString(),
                Source = l.DeviceType == "Regularization" ? "Regularization"
                       : l.BiometricAttendanceLogId != null ? "Biometric"
                       : l.IsManual ? "Manual"
                       : "Device",
                DeviceId = l.DeviceId
            }).ToList();
        }

        #endregion

        #region Access Control

        public async Task<(string? EmployeeId, bool IsPrivileged)> GetCallerScopeAsync(string? userId)
        {
            if (string.IsNullOrEmpty(userId))
                return (null, false);

            var (employeeId, roleName) = await GetActingContextAsync(userId);

            return (employeeId, await IsAdminOrHrAsync(userId, roleName));
        }

        public async Task<bool> CanViewEmployeeAsync(string? userId, string employeeId)
        {
            var (actingEmployeeId, privileged) = await GetCallerScopeAsync(userId);

            if (privileged)
                return true;

            if (string.IsNullOrEmpty(actingEmployeeId))
                return false;

            if (actingEmployeeId == employeeId)
                return true;

            var employee = await _context.Employees.AsNoTracking().FirstOrDefaultAsync(e => e.Id == employeeId);

            if (employee == null)
                return false;

            if (employee.ReportingManagerId == actingEmployeeId)
                return true;

            var headId = await GetDepartmentHeadIdAsync(employee.DepartmentId, employee.Id);

            return !string.IsNullOrEmpty(headId) && headId == actingEmployeeId;
        }

        public async Task<bool> CanViewRequestAsync(string? userId, string requestId)
        {
            var request = await _context.AttendanceRegularizations
                .AsNoTracking()
                .FirstOrDefaultAsync(x => x.Id == requestId);

            if (request == null)
                return false;

            if (await CanViewEmployeeAsync(userId, request.EmployeeId))
                return true;

            // Anyone who already acted on the request (e.g. a delegate).
            return !string.IsNullOrEmpty(userId) &&
                   await _context.AttendanceRegularizationApprovalHistories
                       .AnyAsync(h => h.AttendanceRegularizationId == requestId && h.ActionBy == userId);
        }

        #endregion

        #region Approval History

        public async Task<List<AttendanceRegularizationApprovalHistoryDetailDto>> GetApprovalHistoryAsync(string attendanceRegularizationId)
        {
            return await _context.AttendanceRegularizationApprovalHistories
                .Include(x => x.AttendanceRegularization)
                    .ThenInclude(x => x.Employee)
                .Where(x => x.AttendanceRegularizationId == attendanceRegularizationId)
                .OrderBy(x => x.ActionDate)
                .Select(x => new AttendanceRegularizationApprovalHistoryDetailDto
                {
                    Id = x.Id,

                    AttendanceRegularizationId = x.AttendanceRegularizationId,

                    AttendanceRegularizationNo = x.AttendanceRegularization.Id,

                    EmployeeId = x.AttendanceRegularization.EmployeeId,

                    EmployeeName =
                        x.AttendanceRegularization.Employee.FirstName +
                        " " +
                        x.AttendanceRegularization.Employee.LastName,

                    Date = x.AttendanceRegularization.Date,

                    RequestedFirstIn = x.AttendanceRegularization.RequestedFirstIn,

                    RequestedLastOut = x.AttendanceRegularization.RequestedLastOut,

                    ActionBy = x.ActionBy,

                    Action = x.Action,

                    Remarks = x.Remarks,

                    ActionDate = x.ActionDate,

                    CreatedOn = x.CreatedOn,

                    CreatedBy = x.CreatedBy
                })
                .ToListAsync();
        }

        public async Task<List<AttendanceRegularizationApprovalHistoryDetailDto>> GetAllApprovalHistoryAsync()
        {
            try
            {
                var histories = await _context.AttendanceRegularizationApprovalHistories
                    .Include(x => x.AttendanceRegularization)
                        .ThenInclude(x => x.Employee)
                    .OrderByDescending(x => x.ActionDate)
                    .ToListAsync();

                var userIds = histories
                    .Select(x => x.ActionBy)
                    .Distinct()
                    .ToList();

                var users = await _context.Users
                    .Include(x => x.Employee)
                    .Where(x => userIds.Contains(x.Id))
                    .ToDictionaryAsync(x => x.Id);

                return histories.Select(x => new AttendanceRegularizationApprovalHistoryDetailDto
                {
                    Id = x.Id,

                    AttendanceRegularizationId = x.AttendanceRegularizationId,

                    AttendanceRegularizationNo = x.AttendanceRegularization.Id,

                    EmployeeId = x.AttendanceRegularization.EmployeeId,

                    EmployeeName =
                        x.AttendanceRegularization.Employee.FirstName + " " +
                        x.AttendanceRegularization.Employee.LastName,

                    Date = x.AttendanceRegularization.Date,

                    RequestedFirstIn = x.AttendanceRegularization.RequestedFirstIn,

                    RequestedLastOut = x.AttendanceRegularization.RequestedLastOut,

                    ActionBy = users.ContainsKey(x.ActionBy)
                        ? users[x.ActionBy].Employee.FirstName + " " +
                          users[x.ActionBy].Employee.LastName
                        : "",

                    Action = x.Action,

                    Remarks = x.Remarks,

                    ActionDate = x.ActionDate,

                    CreatedOn = x.CreatedOn,

                    CreatedBy = x.CreatedBy

                }).ToList();
            }
            catch (Exception)
            {
                return new List<AttendanceRegularizationApprovalHistoryDetailDto>();
            }
        }

        public async Task<AttendanceRegularizationApprovalHistoryDetailDto> GetApprovalHistoryByIdAsync(string id)
        {
            var data =
                await _context.AttendanceRegularizationApprovalHistories
                .Include(x => x.AttendanceRegularization)
                    .ThenInclude(x => x.Employee)
                .Where(x => x.Id == id)
                .Select(x => new AttendanceRegularizationApprovalHistoryDetailDto
                {
                    Id = x.Id,

                    AttendanceRegularizationId = x.AttendanceRegularizationId,

                    AttendanceRegularizationNo = x.AttendanceRegularization.Id,

                    EmployeeId = x.AttendanceRegularization.EmployeeId,

                    EmployeeName =
                        x.AttendanceRegularization.Employee.FirstName +
                        " " +
                        x.AttendanceRegularization.Employee.LastName,

                    Date = x.AttendanceRegularization.Date,

                    RequestedFirstIn = x.AttendanceRegularization.RequestedFirstIn,

                    RequestedLastOut = x.AttendanceRegularization.RequestedLastOut,

                    ActionBy = x.ActionBy,

                    Action = x.Action,

                    Remarks = x.Remarks,

                    ActionDate = x.ActionDate,

                    CreatedOn = x.CreatedOn,

                    CreatedBy = x.CreatedBy
                })
                .FirstOrDefaultAsync();

            if (data == null)
                throw new Exception("Approval history not found.");

            return data;
        }

        private async Task CreateApprovalHistoryAsync(string attendanceRegularizationId, string actionBy, ApprovalStatus action, string? remarks)
        {
            var history = new AttendanceRegularizationApprovalHistory
            {
                Id = IDManager.GetNewId(new AttendanceRegularizationApprovalHistory()),

                AttendanceRegularizationId = attendanceRegularizationId,

                ActionBy = actionBy,

                Action = action,

                Remarks = remarks,

                ActionDate = DateTime.UtcNow,

                CreatedOn = DateTime.UtcNow,
                CreatedBy = actionBy
            };

            _context.AttendanceRegularizationApprovalHistories.Add(history);

            await _context.SaveChangesAsync();
        }

        #endregion

        #region Attendance Write-Back

        // Final-level approval write-back: finds or creates the Attendance
        // row for (EmployeeId, Date), overwrites only whichever of
        // FirstIn/LastOut was actually requested (an existing correct value
        // that wasn't part of this request is left untouched), marks it as
        // a manual entry, inserts matching AttendanceLog row(s), and
        // recomputes TotalWorkingHours/OvertimeHours/IsLate/IsEarlyExit/
        // Status using exactly the same formulas AttendanceService uses for
        // a completed punch pair (see AttendanceService.PunchInAsync /
        // PunchOutAsync / CalculateWorkingHours / CalculateBreakHours) -
        // not an approximation of them.
        private async Task<bool> ApplyRegularizationToAttendanceAsync(AttendanceRegularization regularization, string approvedBy)
        {
            var employee = regularization.Employee ??
                await _context.Employees
                    .Include(x => x.DefaultShift)
                    .FirstOrDefaultAsync(x => x.Id == regularization.EmployeeId);

            if (employee == null)
                throw new Exception("Employee not found.");

            var date = regularization.Date.Date;

            var attendance = await _context.Attendances
                .Include(x => x.Logs)
                .Include(x => x.Shift)
                .FirstOrDefaultAsync(x =>
                    x.EmployeeId == regularization.EmployeeId &&
                    x.Date.Date == date);

            Shift? shift;
            bool created = false;

            if (attendance != null)
            {
                // An Attendance row already exists (e.g. only the Out punch
                // was missed) - reuse the shift it was originally created
                // against rather than re-resolving it, so night-shift date
                // boundaries stay consistent with how it was first recorded.
                shift = attendance.Shift ??
                    (!string.IsNullOrEmpty(attendance.ShiftId)
                        ? await _context.Shifts.FirstOrDefaultAsync(x => x.Id == attendance.ShiftId)
                        : null);
            }
            else
            {
                created = true;

                shift = await ResolveShiftForDateAsync(employee, date);

                if (shift == null)
                    throw new Exception(
                        "No shift is assigned to this employee - cannot create an attendance record for the regularized date.");

                attendance = new Attendance
                {
                    Id = IDManager.GetNewId(new Attendance()),

                    TenantId = employee.TenantId,
                    CompanyId = employee.CompanyId,
                    BranchId = employee.BranchId,

                    EmployeeId = employee.Id,

                    ShiftId = shift.Id,

                    Date = date,

                    Status = AttendanceStatus.Present,

                    CreatedBy = approvedBy,
                    CreatedOn = DateTime.UtcNow,

                    Logs = new List<AttendanceLog>()
                };

                _context.Attendances.Add(attendance);
            }

            // Values BEFORE the correction, for the audit row. (A brand-new
            // Attendance row has no original punches.)
            var originalFirstIn = created ? null : attendance.FirstIn;
            var originalLastOut = created ? null : attendance.LastOut;
            var originalStatus = created ? AttendanceStatus.None : attendance.Status;
            var originalHours = created ? 0m : attendance.TotalWorkingHours;

            // Only overwrite the punch(es) that were actually approved -
            // never null out an existing correct value that wasn't part of
            // this request.
            if (regularization.ApprovedFirstIn.HasValue)
            {
                attendance.FirstIn = regularization.ApprovedFirstIn;

                attendance.Logs.Add(new AttendanceLog
                {
                    Id = IDManager.GetNewId(new AttendanceLog()),

                    AttendanceId = attendance.Id,
                    EmployeeId = employee.Id,

                    PunchTime = regularization.ApprovedFirstIn.Value,
                    PunchType = PunchType.In,

                    IsManual = true,
                    DeviceType = "Regularization",

                    CreatedBy = approvedBy,
                    TenantId = employee.TenantId
                });
            }

            if (regularization.ApprovedLastOut.HasValue)
            {
                attendance.LastOut = regularization.ApprovedLastOut;

                attendance.Logs.Add(new AttendanceLog
                {
                    Id = IDManager.GetNewId(new AttendanceLog()),

                    AttendanceId = attendance.Id,
                    EmployeeId = employee.Id,

                    PunchTime = regularization.ApprovedLastOut.Value,
                    PunchType = PunchType.Out,

                    IsManual = true,
                    DeviceType = "Regularization",

                    CreatedBy = approvedBy,
                    TenantId = employee.TenantId
                });
            }

            attendance.IsManualEntry = true;
            attendance.ProcessedOn = DateTime.UtcNow;
            attendance.ProcessedBy = approvedBy;

            attendance.ModifiedOn = DateTime.UtcNow;
            attendance.ModifiedBy = approvedBy;

            RecomputeComputedFields(attendance, shift, date);

            regularization.AttendanceId = attendance.Id;

            // Payroll already Processed/Paid for this month? The correction
            // still stands (attendance must be right) but payroll is never
            // reopened here - flag it so HR runs a normal payroll adjustment.
            var payrollStatuses = await _context.Payrolls
                .AsNoTracking()
                .Where(p => p.EmployeeId == regularization.EmployeeId &&
                            p.SalaryYear == date.Year && p.SalaryMonth == date.Month)
                .Select(p => p.Status)
                .ToListAsync();

            bool payrollAdjustment = payrollStatuses.Any(AttendanceRegularizationRules.IsPayrollFinalized);

            _context.AttendanceRegularizationAudits.Add(new AttendanceRegularizationAudit
            {
                Id = IDManager.GetNewId(new AttendanceRegularizationAudit()),
                TenantId = employee.TenantId,

                AttendanceRegularizationId = regularization.Id,
                AttendanceId = attendance.Id,
                EmployeeId = employee.Id,
                AttendanceDate = date,

                OriginalFirstIn = originalFirstIn,
                OriginalLastOut = originalLastOut,
                CorrectedFirstIn = attendance.FirstIn,
                CorrectedLastOut = attendance.LastOut,

                OriginalStatus = originalStatus,
                CorrectedStatus = attendance.Status,

                OriginalWorkingHours = originalHours,
                CorrectedWorkingHours = attendance.TotalWorkingHours,

                AttendanceCreated = created,
                Source = "Regularization",
                PayrollAdjustmentRequired = payrollAdjustment,

                AppliedBy = approvedBy,
                AppliedDate = DateTime.UtcNow,
                ChangeReason = regularization.Reason,

                CreatedBy = approvedBy,
                CreatedOn = DateTime.UtcNow
            });

            await _context.SaveChangesAsync();

            return payrollAdjustment;
        }

        // Resolves the Shift that applies to the employee on the given date
        // - EmployeeShiftMapping (temporary/roster shift) takes priority
        // over the employee's DefaultShift, exactly like
        // AttendanceService.PunchInAsync/PunchOutAsync.
        private async Task<Shift?> ResolveShiftForDateAsync(Employee employee, DateTime date)
        {
            var shiftMapping = await _context.EmployeeShiftMappings
                .Include(x => x.Shift)
                .FirstOrDefaultAsync(x =>
                    x.EmployeeId == employee.Id &&
                    x.EffectiveFrom.Date <= date.Date &&
                    (x.EffectiveTo == null || x.EffectiveTo.Value.Date >= date.Date));

            if (shiftMapping != null)
                return shiftMapping.Shift;

            if (employee.DefaultShift != null)
                return employee.DefaultShift;

            if (!string.IsNullOrEmpty(employee.ShiftId))
                return await _context.Shifts.FirstOrDefaultAsync(x => x.Id == employee.ShiftId);

            return null;
        }

        // Recomputes TotalWorkingHours/BreakHours/OvertimeHours/IsLate/
        // IsEarlyExit/Status - mirrors AttendanceService's PunchInAsync/
        // PunchOutAsync + CalculateWorkingHours/CalculateBreakHours formulas
        // exactly, not an approximation of them.
        private void RecomputeComputedFields(Attendance attendance, Shift? shift, DateTime date)
        {
            // Working hours (gross - break) - same as
            // AttendanceService.CalculateWorkingHours.
            if (attendance.FirstIn == null || attendance.LastOut == null)
            {
                attendance.TotalWorkingHours = 0;
            }
            else
            {
                var grossHours = (decimal)(attendance.LastOut.Value - attendance.FirstIn.Value).TotalHours;
                var breakHours = CalculateBreakHours(attendance);

                attendance.TotalWorkingHours = Math.Round(grossHours - breakHours, 2);
            }

            if (shift == null)
                return;

            // Late check - same as AttendanceService.PunchInAsync.
            if (attendance.FirstIn.HasValue)
            {
                var shiftStartDateTime = date.Add(shift.StartTime);

                if (shift.IsNightShift && shift.EndTime < shift.StartTime &&
                    attendance.FirstIn.Value.TimeOfDay < shift.EndTime)
                {
                    shiftStartDateTime = shiftStartDateTime.AddDays(-1);
                }

                var allowedIn = shiftStartDateTime.AddMinutes(shift.GraceInMinutes);

                attendance.IsLate = attendance.FirstIn.Value > allowedIn;
            }

            // Early exit + overtime - same as AttendanceService.PunchOutAsync.
            if (attendance.LastOut.HasValue)
            {
                var shiftEndDateTime = date.Add(shift.EndTime);

                if (shift.IsNightShift && shift.EndTime < shift.StartTime)
                    shiftEndDateTime = shiftEndDateTime.AddDays(1);

                var allowedOut = shiftEndDateTime.AddMinutes(-shift.GraceOutMinutes);

                attendance.IsEarlyExit = attendance.LastOut.Value < allowedOut;

                if (attendance.FirstIn.HasValue)
                {
                    var totalMinutes = (decimal)(attendance.LastOut.Value - attendance.FirstIn.Value).TotalMinutes;

                    attendance.OvertimeHours = totalMinutes > shift.MinimumWorkingMinutes
                        ? Math.Round((totalMinutes - shift.MinimumWorkingMinutes) / 60, 2)
                        : 0;
                }
            }

            // Status - same as AttendanceService.GetAttendanceStatus.
            if (attendance.FirstIn.HasValue && attendance.LastOut.HasValue)
            {
                var workedMinutes = attendance.TotalWorkingHours * 60;

                attendance.Status = workedMinutes >= shift.FullDayMinutes
                    ? AttendanceStatus.Present
                    : workedMinutes >= shift.HalfDayMinutes
                        ? AttendanceStatus.HalfDay
                        : AttendanceStatus.Absent;
            }
            else if (attendance.FirstIn.HasValue)
            {
                // Only the In side was regularized - matches PunchInAsync,
                // which always marks Present as soon as there's a First In;
                // Late/Absent is only decided once there's an Out to
                // compute hours from.
                attendance.Status = AttendanceStatus.Present;
            }
        }

        // Same as AttendanceService.CalculateBreakHours - sums BreakOut ->
        // BreakIn pairs from the attendance's own logs.
        private decimal CalculateBreakHours(Attendance attendance)
        {
            decimal totalBreakHours = 0;

            var logs = attendance.Logs
                .OrderBy(x => x.PunchTime)
                .ToList();

            DateTime? breakOutTime = null;

            foreach (var log in logs)
            {
                if (log.PunchType == PunchType.BreakOut)
                {
                    breakOutTime = log.PunchTime;
                }

                if (log.PunchType == PunchType.BreakIn && breakOutTime != null)
                {
                    totalBreakHours += (decimal)(log.PunchTime - breakOutTime.Value).TotalHours;
                    breakOutTime = null;
                }
            }

            attendance.BreakHours = Math.Round(totalBreakHours, 2);

            return attendance.BreakHours;
        }

        #endregion
    }
}
