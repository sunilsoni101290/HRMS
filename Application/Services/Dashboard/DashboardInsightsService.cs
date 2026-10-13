using Application.DTOs.Dashboard;
using Application.Interfaces.Dashboard;
using Application.Interfaces.Permissions;
using Application.Services.Permissions;
using Domain.Helper;
using Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using static Domain.Enums.EnumExtensions;

namespace Application.Services.Dashboard
{
    // Read-only aggregation behind the HRMS dashboard. All queries are
    // tenant-scoped, AsNoTracking, filtered/grouped in the database (no
    // table is loaded into memory) and gated per widget by the central
    // Feature+Action engine (IPermissionService) - never by role name.
    public class DashboardInsightsService : IDashboardInsightsService
    {
        private readonly ApplicationDbContext _db;
        private readonly IPermissionService _perm;
        private readonly IMemoryCache _cache;

        private static readonly TimeSpan CacheTtl = TimeSpan.FromSeconds(60);

        public DashboardInsightsService(ApplicationDbContext db, IPermissionService perm, IMemoryCache cache)
        {
            _db = db;
            _perm = perm;
            _cache = cache;
        }

        private Task<bool> Can(string userId, string feature) => _perm.HasPermissionAsync(userId, feature, Actions.View);

        // Explains, per dashboard feature (and the parent modules that gate
        // them), why View is granted or not. Mirrors the real engine:
        // permission row -> role assignment -> hierarchical MenuGate.
        public async Task<DashboardAccessDiagnosticsDto> GetAccessDiagnosticsAsync(string userId)
        {
            var result = new DashboardAccessDiagnosticsDto();
            if (string.IsNullOrWhiteSpace(userId)) return result;

            var roles = await (from ur in _db.UserRoles.AsNoTracking()
                               join r in _db.Roles.AsNoTracking() on ur.RoleId equals r.Id
                               where ur.UserId == userId && r.IsActive && !r.IsDeleted
                               select new { r.Id, r.Name }).Distinct().ToListAsync();
            result.ActiveRoleCount = roles.Count;
            result.ActiveRoles = roles.Select(r => r.Name).ToList();
            if (roles.Count == 0) return result;
            var roleIds = roles.Select(r => r.Id).ToList();

            // Features the dashboard widgets actually check, plus the modules.
            var leafCodes = new[]
            {
                AppFeatureConstants.EMPLOYEE, AppFeatureConstants.ATTENDANCE, AppFeatureConstants.LEAVE_APPLICATION,
                AppFeatureConstants.LEAVE_APPROVAL, AppFeatureConstants.ON_DUTY_REQUEST, AppFeatureConstants.SHORT_LEAVE_REQUEST,
                AppFeatureConstants.ATTENDANCE_REGULARIZATION, AppFeatureConstants.EMPLOYEE_DOCUMENT, AppFeatureConstants.PAYROLL,
                AppFeatureConstants.ANNOUNCEMENT
            };
            var moduleCodes = new[]
            {
                AppFeatureConstants.EMPLOYEE_MANAGEMENT, AppFeatureConstants.ATTENDANCE_MANAGEMENT, AppFeatureConstants.LEAVE_MANAGEMENT
            };

            var allFeatures = await _db.AppFeatures.AsNoTracking().Where(f => !f.IsDeleted)
                .Select(f => new { f.Id, f.Code, f.Name, f.ParentFeatureId }).ToListAsync();
            var byId = allFeatures.GroupBy(f => f.Id).ToDictionary(g => g.Key, g => g.First());

            // Leaf features, their ancestor modules (resolved from the hierarchy, not hard-coded), and the listed modules.
            var codes = new List<string>(leafCodes);
            foreach (var code in leafCodes)
            {
                var f = allFeatures.FirstOrDefault(x => string.Equals(x.Code, code, StringComparison.OrdinalIgnoreCase));
                var pid = f?.ParentFeatureId;
                for (var g = 0; !string.IsNullOrEmpty(pid) && g < 20 && byId.TryGetValue(pid, out var parent); g++)
                {
                    codes.Add(parent.Code);
                    pid = parent.ParentFeatureId;
                }
            }
            codes.AddRange(moduleCodes);
            codes = codes.Where(c => !string.IsNullOrEmpty(c)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();

            var viewPerms = await _db.Permissions.AsNoTracking()
                .Where(p => p.IsActive && !p.IsDeleted && p.Action == Actions.View && codes.Contains(p.FeatureId))
                .Select(p => new { p.Id, p.FeatureId }).ToListAsync();

            var assignedSet = (await _db.RolePermissions.AsNoTracking()
                    .Where(rp => rp.IsAllowed && !rp.IsDeleted && roleIds.Contains(rp.RoleId))
                    .Select(rp => rp.PermissionId).Distinct().ToListAsync())
                .ToHashSet();

            // Which feature codes does the user hold View on (before gating)?
            var heldViewCodes = viewPerms.Where(p => assignedSet.Contains(p.Id))
                .Select(p => p.FeatureId).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var blocked = await MenuGate.BlockedCodesAsync(_db, heldViewCodes);

            foreach (var code in codes)
            {
                var rows = viewPerms.Where(p => string.Equals(p.FeatureId, code, StringComparison.OrdinalIgnoreCase)).ToList();
                var d = new DashboardAccessDiagnosticDto
                {
                    Feature = code,
                    PermissionRowExists = rows.Count > 0,
                    AssignedToUserRoles = rows.Any(r => assignedSet.Contains(r.Id)),
                    BlockedByParentModule = blocked.Contains(code),
                    Allowed = await Can(userId, code)
                };
                d.Reason = d.Allowed ? "Granted"
                    : !d.PermissionRowExists ? "No active View permission exists for this feature (create it in Permission Management)"
                    : !d.AssignedToUserRoles ? "View permission exists but is not assigned to any of the user's active roles"
                    : d.BlockedByParentModule ? "Assigned, but blocked because a parent module's View is not enabled (Menu Access)"
                    : "Assigned, but the permission engine still denies it (check role/permission active flags and cache)";
                result.Features.Add(d);
            }

            result.Features = result.Features
                .OrderBy(f => f.Allowed).ThenBy(f => f.Feature, StringComparer.OrdinalIgnoreCase).ToList();
            return result;
        }

        private static string Route(string controller, string action = "Index") => $"/{controller}/{action}";

        // Short-lived cache for stable aggregates. Keyed by tenant (+ args);
        // expires in 60s, so changed data shows up within a minute.
        private async Task<T> Cached<T>(string key, Func<Task<T>> factory)
        {
            if (_cache.TryGetValue(key, out T? hit) && hit != null) return hit;
            var value = await factory();
            _cache.Set(key, value, CacheTtl);
            return value;
        }

        private IQueryable<Domain.Entities.Employee> Employees(string tenantId)
            => _db.Employees.AsNoTracking().Where(e => e.TenantId == tenantId && !e.IsDeleted);

        private static decimal? Pct(int current, int previous)
            => previous > 0 ? Math.Round((current - previous) * 100m / previous, 0) : (decimal?)null;

        // ==================================================================
        // KPI cards
        // ==================================================================
        public async Task<DashboardKpiResultDto> GetKpisAsync(string tenantId, string userId)
        {
            var result = new DashboardKpiResultDto();
            var today = DateTime.Today;
            var monthStart = new DateTime(today.Year, today.Month, 1);
            var prevMonthStart = monthStart.AddMonths(-1);
            var prevMonthEnd = monthStart.AddDays(-1);

            if (await Can(userId, AppFeatureConstants.EMPLOYEE))
            {
                var emp = Employees(tenantId);
                var total = await emp.CountAsync();
                var active = await emp.CountAsync(e => e.IsActive);
                var joined = await emp.CountAsync(e => e.JoiningDate >= monthStart && e.JoiningDate <= today);
                var joinedPrev = await emp.CountAsync(e => e.JoiningDate >= prevMonthStart && e.JoiningDate <= prevMonthEnd);
                var resigned = await emp.CountAsync(e => e.RelievingDate != null && e.RelievingDate >= monthStart && e.RelievingDate <= today);
                var resignedPrev = await emp.CountAsync(e => e.RelievingDate != null && e.RelievingDate >= prevMonthStart && e.RelievingDate <= prevMonthEnd);
                var totalPrev = await emp.CountAsync(e => e.JoiningDate <= prevMonthEnd);
                var activePrev = await emp.CountAsync(e => e.JoiningDate <= prevMonthEnd && (e.RelievingDate == null || e.RelievingDate > prevMonthEnd));

                var url = Route(AppFeatureConstants.EMPLOYEE_CONTROLLER);
                result.Cards.Add(new DashboardKpiCardDto { Key = "total", Label = "Total Employees", Value = total, TrendPercent = Pct(total, totalPrev), TrendLabel = "vs last month", Url = url });
                result.Cards.Add(new DashboardKpiCardDto { Key = "active", Label = "Active Employees", Value = active, TrendPercent = Pct(active, activePrev), TrendLabel = "vs last month", Url = url });
                result.Cards.Add(new DashboardKpiCardDto { Key = "joiners", Label = "New Joiners", Value = joined, TrendPercent = Pct(joined, joinedPrev), TrendLabel = "vs last month", Note = "this month", Url = url });
                result.Cards.Add(new DashboardKpiCardDto { Key = "resigned", Label = "Resigned Employees", Value = resigned, TrendPercent = Pct(resigned, resignedPrev), TrendLabel = "vs last month", Note = "this month", Url = url });

                if (await Can(userId, AppFeatureConstants.ATTENDANCE))
                {
                    var counts = await _db.Attendances.AsNoTracking()
                        .Where(a => a.TenantId == tenantId && !a.IsDeleted && a.Date == today)
                        .GroupBy(a => a.Status)
                        .Select(g => new { Status = g.Key, Count = g.Count() })
                        .ToListAsync();
                    int present = counts.Where(c => c.Status == AttendanceStatus.Present).Sum(c => c.Count);
                    int absent = counts.Where(c => c.Status == AttendanceStatus.Absent).Sum(c => c.Count);
                    var aurl = Route(AppFeatureConstants.ATTENDANCE_CONTROLLER);
                    result.Cards.Add(new DashboardKpiCardDto { Key = "present", Label = "Present Today", Value = present, Note = active > 0 ? $"{Math.Round(present * 100m / active, 0)}% of active employees" : null, Url = aurl });
                    result.Cards.Add(new DashboardKpiCardDto { Key = "absent", Label = "Absent Today", Value = absent, Note = active > 0 ? $"{Math.Round(absent * 100m / active, 0)}% of active employees" : null, Url = aurl });
                }

                if (await Can(userId, AppFeatureConstants.LEAVE_APPLICATION))
                {
                    var onLeave = await _db.LeaveApplications.AsNoTracking()
                        .Where(l => l.TenantId == tenantId && !l.IsDeleted && l.Status == ApprovalStatus.Approved && l.FromDate <= today && l.ToDate >= today)
                        .Select(l => l.EmployeeId).Distinct().CountAsync();
                    result.Cards.Add(new DashboardKpiCardDto { Key = "onleave", Label = "On Leave", Value = onLeave, Note = active > 0 ? $"{Math.Round(onLeave * 100m / active, 0)}% of active employees" : null, Url = Route(AppFeatureConstants.LEAVE_APPLICATION_CONTROLLER) });
                }
            }
            else if (await Can(userId, AppFeatureConstants.LEAVE_APPLICATION))
            {
                var onLeave = await _db.LeaveApplications.AsNoTracking()
                    .Where(l => l.TenantId == tenantId && !l.IsDeleted && l.Status == ApprovalStatus.Approved && l.FromDate <= today && l.ToDate >= today)
                    .Select(l => l.EmployeeId).Distinct().CountAsync();
                result.Cards.Add(new DashboardKpiCardDto { Key = "onleave", Label = "On Leave", Value = onLeave, Url = Route(AppFeatureConstants.LEAVE_APPLICATION_CONTROLLER) });
            }

            var approvals = await GetPendingApprovalsAsync(tenantId, userId);
            if (approvals.Items.Count > 0)
            {
                result.Cards.Add(new DashboardKpiCardDto
                {
                    Key = "pending", Label = "Pending Approvals", Value = approvals.Items.Sum(i => i.Count),
                    Note = "Action required", Url = approvals.Items.OrderByDescending(i => i.Count).First().Url
                });
            }

            return result;
        }

        // ==================================================================
        // Employee trend (monthly, one year) - 4 grouped queries.
        // Total(m)  = employees who had joined by month end
        // Active(m) = Total(m) - employees relieved by month end (on roll)
        // ==================================================================
        public async Task<EmployeeTrendDto?> GetEmployeeTrendAsync(string tenantId, string userId, int? year)
        {
            if (!await Can(userId, AppFeatureConstants.EMPLOYEE)) return null;

            var today = DateTime.Today;
            var y = year is >= 2000 and <= 2100 ? year.Value : today.Year;

            return await Cached($"dash:trend:{tenantId}:{y}", async () =>
            {
                var yearStart = new DateTime(y, 1, 1);
                var yearEnd = yearStart.AddYears(1);
                var emp = Employees(tenantId);

                var baseJoined = await emp.CountAsync(e => e.JoiningDate < yearStart);
                var baseRelieved = await emp.CountAsync(e => e.RelievingDate != null && e.RelievingDate < yearStart);

                var joinedBy = (await emp.Where(e => e.JoiningDate >= yearStart && e.JoiningDate < yearEnd)
                        .GroupBy(e => e.JoiningDate.Month).Select(g => new { M = g.Key, C = g.Count() }).ToListAsync())
                    .ToDictionary(x => x.M, x => x.C);
                var relievedBy = (await emp.Where(e => e.RelievingDate != null && e.RelievingDate >= yearStart && e.RelievingDate < yearEnd)
                        .GroupBy(e => e.RelievingDate!.Value.Month).Select(g => new { M = g.Key, C = g.Count() }).ToListAsync())
                    .ToDictionary(x => x.M, x => x.C);

                var years = await emp.Select(e => e.JoiningDate.Year).Distinct().OrderByDescending(v => v).ToListAsync();
                if (!years.Contains(today.Year)) years.Insert(0, today.Year);
                if (!years.Contains(y)) years.Add(y);

                var dto = new EmployeeTrendDto { Year = y, AvailableYears = years.Distinct().OrderByDescending(v => v).ToList() };
                int cumJoined = baseJoined, cumRelieved = baseRelieved;
                for (int m = 1; m <= 12; m++)
                {
                    var future = y > today.Year || (y == today.Year && m > today.Month);
                    var j = joinedBy.TryGetValue(m, out var jv) ? jv : 0;
                    var r = relievedBy.TryGetValue(m, out var rv) ? rv : 0;
                    cumJoined += j; cumRelieved += r;
                    dto.Points.Add(new EmployeeTrendPointDto
                    {
                        Month = m,
                        Label = new DateTime(y, m, 1).ToString("MMM"),
                        Total = future ? null : cumJoined,
                        Active = future ? null : cumJoined - cumRelieved,
                        NewJoiners = future ? null : j,
                        Resigned = future ? null : r
                    });
                }
                return dto;
            });
        }

        // ==================================================================
        // Department distribution (employees on roll; unassigned grouped)
        // ==================================================================
        public async Task<DepartmentDistributionDto?> GetDepartmentDistributionAsync(string tenantId, string userId)
        {
            if (!await Can(userId, AppFeatureConstants.EMPLOYEE)) return null;

            return await Cached($"dash:dept:{tenantId}", async () =>
            {
                var groups = await Employees(tenantId).Where(e => e.IsActive)
                    .GroupBy(e => e.DepartmentId).Select(g => new { Id = g.Key, Count = g.Count() }).ToListAsync();

                var ids = groups.Where(g => g.Id != null).Select(g => g.Id!).ToList();
                var names = await _db.Departments.AsNoTracking()
                    .Where(d => ids.Contains(d.Id)).Select(d => new { d.Id, d.Name }).ToDictionaryAsync(d => d.Id, d => d.Name);

                var total = groups.Sum(g => g.Count);
                var slices = groups.Select(g => new DepartmentSliceDto
                {
                    DepartmentId = g.Id,
                    Name = g.Id == null ? "Unassigned" : (names.TryGetValue(g.Id, out var n) ? n : "Unassigned"),
                    Count = g.Count,
                    Percent = total > 0 ? Math.Round(g.Count * 100m / total, 0) : 0
                })
                .GroupBy(s => s.Name).Select(g => new DepartmentSliceDto { DepartmentId = g.First().DepartmentId, Name = g.Key, Count = g.Sum(x => x.Count), Percent = g.Sum(x => x.Percent) })
                .OrderByDescending(s => s.Count).ToList();

                return new DepartmentDistributionDto { Total = total, Slices = slices };
            });
        }

        // ==================================================================
        // Attendance overview (day-wise; same status rules as the KPI cards:
        // Present / Absent from Attendance.Status, On Leave from approved
        // leave applications - distinct employees per day).
        // ==================================================================
        public async Task<AttendanceOverviewDto?> GetAttendanceOverviewAsync(string tenantId, string userId, DateTime? fromDate, DateTime? toDate)
        {
            if (!await Can(userId, AppFeatureConstants.ATTENDANCE)) return null;

            var today = DateTime.Today;
            var start = (fromDate ?? today.AddDays(-(((int)today.DayOfWeek + 6) % 7))).Date;   // default: this week (Mon)
            var end = (toDate ?? start.AddDays(6)).Date;
            if (end < start) (start, end) = (end, start);
            if ((end - start).TotalDays > 30) end = start.AddDays(30);                      // keep the chart readable

            var rows = await _db.Attendances.AsNoTracking()
                .Where(a => a.TenantId == tenantId && !a.IsDeleted && a.Date >= start && a.Date <= end
                            && (a.Status == AttendanceStatus.Present || a.Status == AttendanceStatus.Absent))
                .GroupBy(a => new { a.Date, a.Status })
                .Select(g => new { g.Key.Date, g.Key.Status, Count = g.Count() })
                .ToListAsync();

            var leaves = new List<(DateTime From, DateTime To, string EmployeeId)>();
            if (await Can(userId, AppFeatureConstants.LEAVE_APPLICATION))
            {
                var l = await _db.LeaveApplications.AsNoTracking()
                    .Where(x => x.TenantId == tenantId && !x.IsDeleted && x.Status == ApprovalStatus.Approved && x.FromDate <= end && x.ToDate >= start)
                    .Select(x => new { x.FromDate, x.ToDate, x.EmployeeId }).ToListAsync();   // bounded by the selected window
                leaves = l.Select(x => (x.FromDate.Date, x.ToDate.Date, x.EmployeeId)).ToList();
            }

            var dto = new AttendanceOverviewDto { From = start, To = end };
            for (var d = start; d <= end; d = d.AddDays(1))
            {
                dto.Days.Add(new AttendanceDayDto
                {
                    Date = d,
                    Label = (end - start).TotalDays <= 7 ? d.ToString("ddd") : d.ToString("dd MMM"),
                    Present = rows.Where(r => r.Date.Date == d && r.Status == AttendanceStatus.Present).Sum(r => r.Count),
                    Absent = rows.Where(r => r.Date.Date == d && r.Status == AttendanceStatus.Absent).Sum(r => r.Count),
                    OnLeave = leaves.Where(l => l.From <= d && l.To >= d).Select(l => l.EmployeeId).Distinct().Count()
                });
            }
            return dto;
        }

        // ==================================================================
        // Recent activities - merged from existing records only. Each source
        // is permission-gated and capped at page*pageSize+1 rows, so paging
        // never scans a whole table. No old/new values are exposed.
        // ==================================================================
        public async Task<DashboardActivityPageDto> GetRecentActivitiesAsync(string tenantId, string userId, int page, int pageSize)
        {
            page = Math.Max(1, page);
            pageSize = Math.Clamp(pageSize, 1, 20);
            var fetch = page * pageSize + 1;
            var items = new List<DashboardActivityDto>();

            if (await Can(userId, AppFeatureConstants.EMPLOYEE))
            {
                var rows = await Employees(tenantId).OrderByDescending(e => e.CreatedOn).Take(fetch)
                    .Select(e => new { e.FirstName, e.LastName, e.CreatedOn }).ToListAsync();
                items.AddRange(rows.Select(r => new DashboardActivityDto
                {
                    Type = "employee", Module = "Employee Management", OccurredOn = r.CreatedOn,
                    Title = $"New employee {($"{r.FirstName} {r.LastName}").Trim()} added",
                    Url = Route(AppFeatureConstants.EMPLOYEE_CONTROLLER)
                }));
            }

            if (await Can(userId, AppFeatureConstants.LEAVE_APPLICATION))
            {
                var rows = await _db.LeaveApplications.AsNoTracking()
                    .Where(l => l.TenantId == tenantId && !l.IsDeleted)
                    .OrderByDescending(l => l.CreatedOn).Take(fetch)
                    .Select(l => new { l.Employee.FirstName, l.Employee.LastName, l.CreatedOn }).ToListAsync();
                items.AddRange(rows.Select(r => new DashboardActivityDto
                {
                    Type = "leave", Module = "Leave Management", OccurredOn = r.CreatedOn,
                    Title = $"Leave application submitted by {($"{r.FirstName} {r.LastName}").Trim()}",
                    Url = Route(AppFeatureConstants.LEAVE_APPLICATION_CONTROLLER)
                }));
            }

            if (await Can(userId, AppFeatureConstants.EMPLOYEE_DOCUMENT))
            {
                var rows = await _db.EmployeeDocuments.AsNoTracking()
                    .Where(d => d.TenantId == tenantId && !d.IsDeleted)
                    .OrderByDescending(d => d.CreatedOn).Take(fetch)
                    .Select(d => new { d.CreatedOn }).ToListAsync();
                items.AddRange(rows.Select(r => new DashboardActivityDto
                {
                    Type = "document", Module = "Employee Management", OccurredOn = r.CreatedOn,
                    Title = "Employee document uploaded",
                    Url = Route(AppFeatureConstants.EMPLOYEE_DOCUMENT_CONTROLLER)
                }));
            }

            if (await Can(userId, AppFeatureConstants.PERMISSION) || await Can(userId, AppFeatureConstants.ROLE))
            {
                var rows = await _db.RbacAuditLogs.AsNoTracking()
                    .Where(a => a.TenantId == tenantId && !a.IsDeleted)
                    .OrderByDescending(a => a.CreatedOn).Take(fetch)
                    .Select(a => new { a.EntityType, a.Action, a.CreatedOn }).ToListAsync();
                items.AddRange(rows.Select(r => new DashboardActivityDto
                {
                    Type = "rbac", Module = "Security", OccurredOn = r.CreatedOn,
                    Title = $"{r.EntityType} {r.Action?.ToLowerInvariant()}",
                    Url = Route(AppFeatureConstants.ROLE_CONTROLLER)
                }));
            }

            if (await Can(userId, AppFeatureConstants.PAYROLL))
            {
                var rows = await _db.PayrollAuditLogs.AsNoTracking()
                    .Where(a => a.TenantId == tenantId && !a.IsDeleted)
                    .OrderByDescending(a => a.PerformedOn).Take(fetch)
                    .Select(a => new { a.Action, a.PerformedOn }).ToListAsync();
                items.AddRange(rows.Select(r => new DashboardActivityDto
                {
                    Type = "payroll", Module = "Payroll", OccurredOn = r.PerformedOn,
                    Title = $"Payroll {r.Action?.ToLowerInvariant()}",
                    Url = Route(AppFeatureConstants.PAYROLL_CONTROLLER)
                }));
            }

            if (await Can(userId, AppFeatureConstants.ATTENDANCE))
            {
                var s = await _db.EsslAttendanceSyncStates.AsNoTracking()
                    .Where(x => x.TenantId == tenantId && x.LastSyncCompletedAt != null)
                    .Select(x => new { x.LastSyncCompletedAt, x.RecordsImported }).FirstOrDefaultAsync();
                if (s?.LastSyncCompletedAt != null)
                    items.Add(new DashboardActivityDto
                    {
                        Type = "attendance", Module = "Attendance", OccurredOn = s.LastSyncCompletedAt.Value.ToUniversalTime(),   // stored as server-local time
                        Title = "Attendance synchronized from biometric device",
                        Url = Route(AppFeatureConstants.ESSL_SYNC_CONTROLLER)
                    });
            }

            var ordered = items.OrderByDescending(i => i.OccurredOn).ToList();
            return new DashboardActivityPageDto
            {
                Page = page, PageSize = pageSize,
                HasMore = ordered.Count > page * pageSize,
                Items = ordered.Skip((page - 1) * pageSize).Take(pageSize).ToList()
            };
        }

        // ==================================================================
        // Pending approvals - only queues the user may view.
        // (Expense claims / overtime / HR-document approvals have no
        // backing module in this codebase, so they are not listed.)
        // ==================================================================
        public async Task<PendingApprovalsDto> GetPendingApprovalsAsync(string tenantId, string userId)
        {
            var dto = new PendingApprovalsDto();

            if (await Can(userId, AppFeatureConstants.LEAVE_APPROVAL))
                dto.Items.Add(new PendingApprovalItemDto
                {
                    Key = "leave", Label = "Leave Applications", Url = Route(AppFeatureConstants.LEAVE_APPROVAL_CONTROLLER),
                    Count = await _db.LeaveApplications.AsNoTracking().CountAsync(x => x.TenantId == tenantId && !x.IsDeleted && x.Status == ApprovalStatus.Pending)
                });

            if (await Can(userId, AppFeatureConstants.ON_DUTY_REQUEST))
                dto.Items.Add(new PendingApprovalItemDto
                {
                    Key = "onduty", Label = "On-Duty Requests", Url = Route(AppFeatureConstants.ON_DUTY_REQUEST_CONTROLLER),
                    Count = await _db.OnDutyRequests.AsNoTracking().CountAsync(x => x.TenantId == tenantId && !x.IsDeleted && x.Status == OnDutyRequestStatus.Pending)
                });

            if (await Can(userId, AppFeatureConstants.SHORT_LEAVE_REQUEST))
                dto.Items.Add(new PendingApprovalItemDto
                {
                    Key = "shortleave", Label = "Short Leave Requests", Url = Route(AppFeatureConstants.SHORT_LEAVE_REQUEST_CONTROLLER),
                    Count = await _db.ShortLeaveRequests.AsNoTracking().CountAsync(x => x.TenantId == tenantId && !x.IsDeleted && x.Status == ShortLeaveRequestStatus.Pending)
                });

            if (await Can(userId, AppFeatureConstants.ATTENDANCE_REGULARIZATION))
                dto.Items.Add(new PendingApprovalItemDto
                {
                    Key = "regularization", Label = "Attendance Regularization", Url = Route(AppFeatureConstants.ATTENDANCE_REGULARIZATION_CONTROLLER),
                    Count = await _db.AttendanceRegularizations.AsNoTracking().CountAsync(x => x.TenantId == tenantId && !x.IsDeleted && x.Status == ApprovalStatus.Pending)
                });

            return dto;
        }

        // ==================================================================
        // Today's leave (approved applications covering today)
        // ==================================================================
        public async Task<LeaveTodayDto?> GetLeaveTodayAsync(string tenantId, string userId)
        {
            if (!await Can(userId, AppFeatureConstants.LEAVE_APPLICATION)) return null;

            var today = DateTime.Today;
            var q = _db.LeaveApplications.AsNoTracking()
                .Where(l => l.TenantId == tenantId && !l.IsDeleted && l.Status == ApprovalStatus.Approved && l.FromDate <= today && l.ToDate >= today);

            var total = await q.Select(l => l.EmployeeId).Distinct().CountAsync();
            var rows = await q.OrderBy(l => l.Employee.FirstName).Take(8)
                .Select(l => new
                {
                    l.EmployeeId, l.Employee.FirstName, l.Employee.LastName, l.Employee.FilePath,
                    l.Employee.DepartmentId, LeaveType = l.LeaveType.Name, l.IsHalfDay
                }).ToListAsync();

            var deptIds = rows.Where(r => r.DepartmentId != null).Select(r => r.DepartmentId!).Distinct().ToList();
            var depts = await _db.Departments.AsNoTracking().Where(d => deptIds.Contains(d.Id)).ToDictionaryAsync(d => d.Id, d => d.Name);

            return new LeaveTodayDto
            {
                Total = total,
                Items = rows.GroupBy(r => r.EmployeeId).Select(g => g.First()).Select(r => new LeaveTodayItemDto
                {
                    EmployeeId = r.EmployeeId,
                    EmployeeName = $"{r.FirstName} {r.LastName}".Trim(),
                    Photo = r.FilePath,
                    Department = r.DepartmentId != null && depts.TryGetValue(r.DepartmentId, out var dn) ? dn : null,
                    LeaveType = r.LeaveType,
                    IsHalfDay = r.IsHalfDay
                }).ToList()
            };
        }

        // ==================================================================
        // Upcoming birthdays (employees on roll; DOB month filter in SQL,
        // exact next-occurrence math on the small remaining set)
        // ==================================================================
        public async Task<BirthdaysDto?> GetUpcomingBirthdaysAsync(string tenantId, string userId, int days)
        {
            if (!await Can(userId, AppFeatureConstants.EMPLOYEE)) return null;

            days = Math.Clamp(days, 1, 60);
            var today = DateTime.Today;
            var months = Enumerable.Range(0, days + 1).Select(i => today.AddDays(i).Month).Distinct().ToList();

            var rows = await Employees(tenantId)
                .Where(e => e.IsActive && e.DateOfBirth != null && months.Contains(e.DateOfBirth.Value.Month))
                .Select(e => new { e.Id, e.FirstName, e.LastName, e.FilePath, e.DepartmentId, DOB = e.DateOfBirth!.Value })
                .ToListAsync();

            var deptIds = rows.Where(r => r.DepartmentId != null).Select(r => r.DepartmentId!).Distinct().ToList();
            var depts = await _db.Departments.AsNoTracking().Where(d => deptIds.Contains(d.Id)).ToDictionaryAsync(d => d.Id, d => d.Name);

            DateTime Next(DateTime dob)
            {
                int Day(int y) => dob.Month == 2 && dob.Day == 29 && !DateTime.IsLeapYear(y) ? 28 : dob.Day;
                var d = new DateTime(today.Year, dob.Month, Day(today.Year));
                return d < today ? new DateTime(today.Year + 1, dob.Month, Day(today.Year + 1)) : d;
            }

            var items = rows.Select(r => { var n = Next(r.DOB); return new { r, n, left = (n - today).Days }; })
                .Where(x => x.left <= days).OrderBy(x => x.left).ThenBy(x => x.r.FirstName).Take(6)
                .Select(x => new BirthdayItemDto
                {
                    EmployeeId = x.r.Id,
                    EmployeeName = $"{x.r.FirstName} {x.r.LastName}".Trim(),
                    Photo = x.r.FilePath,
                    Department = x.r.DepartmentId != null && depts.TryGetValue(x.r.DepartmentId, out var dn) ? dn : null,
                    Date = x.n, DaysLeft = x.left
                }).ToList();

            return new BirthdaysDto { Items = items };
        }

        // ==================================================================
        // Announcements (existing Announcement module; published, unexpired)
        // ==================================================================
        public async Task<DashboardAnnouncementsDto?> GetAnnouncementsAsync(string tenantId, string userId, int take)
        {
            if (!await Can(userId, AppFeatureConstants.ANNOUNCEMENT)) return null;

            var now = DateTime.Today;
            var rows = await _db.Announcements.AsNoTracking()
                .Where(a => a.TenantId == tenantId && !a.IsDeleted && a.IsActive && a.PublishDate <= DateTime.Now
                            && (a.ExpiryDate == null || a.ExpiryDate >= now))
                .OrderByDescending(a => a.PublishDate).Take(Math.Clamp(take, 1, 10))
                .Select(a => new { a.Id, a.Title, a.Message, a.PublishDate, a.AnnouncementType }).ToListAsync();

            return new DashboardAnnouncementsDto
            {
                Items = rows.Select(r => new DashboardAnnouncementDto
                {
                    Id = r.Id, Title = r.Title,
                    Summary = r.Message != null && r.Message.Length > 120 ? r.Message.Substring(0, 117) + "..." : r.Message,
                    PublishDate = r.PublishDate, Category = r.AnnouncementType.ToString()
                }).ToList()
            };
        }
    }
}
