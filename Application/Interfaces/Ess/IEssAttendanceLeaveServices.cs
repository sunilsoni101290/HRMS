using Application.DTOs.Ess;

namespace Application.Interfaces.Ess
{
    /// <summary>Own attendance only - the employee comes from the signed-in user, never from a parameter.</summary>
    public interface IEssAttendanceService
    {
        Task<EssAttendanceCalendarDto> CalendarAsync(string userId, string tenantId, int year, int month, CancellationToken ct = default);
        Task<List<EssTrendPoint>> TrendAsync(string userId, string tenantId, int months, CancellationToken ct = default);
        // HR portal: same calendar for an explicit employee. The caller must be authorised for that employee before calling.
        Task<EssAttendanceCalendarDto> CalendarForEmployeeAsync(string? employeeId, string tenantId, int year, int month, CancellationToken ct = default);
        Task<List<EssTrendPoint>> TrendForEmployeeAsync(string? employeeId, string tenantId, int months, CancellationToken ct = default);
    }

    public interface IEssLeaveService
    {
        Task<EssLeaveDto> MyLeaveAsync(string userId, string tenantId, int year, CancellationToken ct = default);
        Task<EssResult> CancelAsync(string userId, string tenantId, string leaveApplicationId, CancellationToken ct = default);
    }
}
