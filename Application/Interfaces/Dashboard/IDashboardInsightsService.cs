using Application.DTOs.Dashboard;

namespace Application.Interfaces.Dashboard
{
    // Read-only dashboard aggregation. Every method is tenant-scoped and
    // permission-aware: a widget the user may not see returns null/empty
    // (the API additionally gates each endpoint). userId always comes from
    // the JWT, never from the request.
    public interface IDashboardInsightsService
    {
        Task<DashboardKpiResultDto> GetKpisAsync(string tenantId, string userId);
        Task<EmployeeTrendDto?> GetEmployeeTrendAsync(string tenantId, string userId, int? year);
        Task<DepartmentDistributionDto?> GetDepartmentDistributionAsync(string tenantId, string userId);
        Task<AttendanceOverviewDto?> GetAttendanceOverviewAsync(string tenantId, string userId, DateTime? fromDate, DateTime? toDate);
        Task<DashboardActivityPageDto> GetRecentActivitiesAsync(string tenantId, string userId, int page, int pageSize);
        Task<PendingApprovalsDto> GetPendingApprovalsAsync(string tenantId, string userId);
        Task<LeaveTodayDto?> GetLeaveTodayAsync(string tenantId, string userId);
        Task<BirthdaysDto?> GetUpcomingBirthdaysAsync(string tenantId, string userId, int days);
        Task<DashboardAnnouncementsDto?> GetAnnouncementsAsync(string tenantId, string userId, int take);
        Task<DashboardAccessDiagnosticsDto> GetAccessDiagnosticsAsync(string userId);
    }
}
