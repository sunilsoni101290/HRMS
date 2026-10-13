namespace Application.DTOs.Dashboard
{
    // DTOs for the HRMS dashboard widgets (api/dashboard-insights). Every
    // widget is a separate payload so one failing/denied widget never
    // blocks the others.

    public class DashboardKpiCardDto
    {
        public string Key { get; set; } = "";
        public string Label { get; set; } = "";
        public int Value { get; set; }
        // Real comparison only (null when no comparable data exists).
        public decimal? TrendPercent { get; set; }
        public string? TrendLabel { get; set; }
        public string? Note { get; set; }               // e.g. "of total employees"
        public string? Url { get; set; }                // navigation target (controller route)
    }

    public class DashboardKpiResultDto
    {
        public List<DashboardKpiCardDto> Cards { get; set; } = new();
    }

    public class EmployeeTrendPointDto
    {
        public int Month { get; set; }                  // 1..12
        public string Label { get; set; } = "";
        public int? Total { get; set; }                 // null for months in the future
        public int? Active { get; set; }
        public int? NewJoiners { get; set; }
        public int? Resigned { get; set; }
    }

    public class EmployeeTrendDto
    {
        public int Year { get; set; }
        public List<int> AvailableYears { get; set; } = new();
        public List<EmployeeTrendPointDto> Points { get; set; } = new();
    }

    public class DepartmentSliceDto
    {
        public string? DepartmentId { get; set; }
        public string Name { get; set; } = "";
        public int Count { get; set; }
        public decimal Percent { get; set; }
    }

    public class DepartmentDistributionDto
    {
        public int Total { get; set; }
        public List<DepartmentSliceDto> Slices { get; set; } = new();
    }

    public class AttendanceDayDto
    {
        public DateTime Date { get; set; }
        public string Label { get; set; } = "";
        public int Present { get; set; }
        public int Absent { get; set; }
        public int OnLeave { get; set; }
    }

    public class AttendanceOverviewDto
    {
        public DateTime From { get; set; }
        public DateTime To { get; set; }
        public List<AttendanceDayDto> Days { get; set; } = new();
    }

    public class DashboardActivityDto
    {
        public string Type { get; set; } = "";          // employee | leave | document | rbac | payroll | attendance
        public string Title { get; set; } = "";
        public string Module { get; set; } = "";
        public DateTime OccurredOn { get; set; }        // UTC
        public string? Url { get; set; }
    }

    public class DashboardActivityPageDto
    {
        public int Page { get; set; }
        public int PageSize { get; set; }
        public bool HasMore { get; set; }
        public List<DashboardActivityDto> Items { get; set; } = new();
    }

    public class PendingApprovalItemDto
    {
        public string Key { get; set; } = "";
        public string Label { get; set; } = "";
        public int Count { get; set; }
        public string Url { get; set; } = "";
    }

    public class PendingApprovalsDto
    {
        public List<PendingApprovalItemDto> Items { get; set; } = new();
    }

    public class LeaveTodayItemDto
    {
        public string EmployeeId { get; set; } = "";
        public string EmployeeName { get; set; } = "";
        public string? Photo { get; set; }
        public string? Department { get; set; }
        public string? LeaveType { get; set; }
        public bool IsHalfDay { get; set; }
    }

    public class LeaveTodayDto
    {
        public int Total { get; set; }
        public List<LeaveTodayItemDto> Items { get; set; } = new();
    }

    public class BirthdayItemDto
    {
        public string EmployeeId { get; set; } = "";
        public string EmployeeName { get; set; } = "";
        public string? Photo { get; set; }
        public string? Department { get; set; }
        public DateTime Date { get; set; }              // next occurrence
        public int DaysLeft { get; set; }               // 0 = today, 1 = tomorrow
    }

    public class BirthdaysDto
    {
        public List<BirthdayItemDto> Items { get; set; } = new();
    }

    public class DashboardAnnouncementDto
    {
        public string Id { get; set; } = "";
        public string Title { get; set; } = "";
        public string? Summary { get; set; }
        public DateTime PublishDate { get; set; }
        public string Category { get; set; } = "";
    }

    public class DashboardAnnouncementsDto
    {
        public List<DashboardAnnouncementDto> Items { get; set; } = new();
    }

    // Why a dashboard feature check passes or fails for the signed-in user.
    // Contains feature codes only - no tokens, ids of other users or data.
    public class DashboardAccessDiagnosticDto
    {
        public string Feature { get; set; } = "";
        public bool PermissionRowExists { get; set; }     // an active "<feature>:View" Permission exists
        public bool AssignedToUserRoles { get; set; }     // one of the user's active roles is allowed it
        public bool BlockedByParentModule { get; set; }   // hierarchical menu gate
        public bool Allowed { get; set; }                 // final decision of the engine
        public string Reason { get; set; } = "";
    }

    public class DashboardAccessDiagnosticsDto
    {
        public int ActiveRoleCount { get; set; }
        public List<string> ActiveRoles { get; set; } = new();
        public List<DashboardAccessDiagnosticDto> Features { get; set; } = new();
    }
}
