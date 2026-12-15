using Application.DTOs.EmployeeProfile;

namespace Application.Interfaces.EmployeeInterface
{
    public interface IEmployeeProfileService
    {
        Task<ProfileSummaryDto?> GetSummaryAsync(string employeeId, string? tenantId, CancellationToken ct = default);

        /// <param name="mask">When true, alternate mobile and personal e-mail come back masked (caller may not edit the profile).</param>
        Task<ProfileExtrasDto?> GetExtrasAsync(string employeeId, string? tenantId, bool mask, CancellationToken ct = default);

        /// <summary>Throws InvalidOperationException (user-facing message) for invalid input or an unknown employee.</summary>
        Task SavePersonalAsync(string employeeId, ProfilePersonalDto dto, string? tenantId, string? userId, CancellationToken ct = default);
        Task SaveContactAsync(string employeeId, ProfileContactDto dto, string? tenantId, string? userId, CancellationToken ct = default);

        Task ChangeStatusAsync(string employeeId, ChangeStatusRequest request, string? tenantId, string? userId, CancellationToken ct = default);

        Task<List<KycItemDto>> GetKycAsync(string employeeId, string? tenantId, CancellationToken ct = default);
        /// <summary>Full Aadhaar / PAN. Writes an audit row. Returns null when the employee or value does not exist.</summary>
        Task<string?> RevealKycAsync(string employeeId, string key, string? tenantId, string? userId, CancellationToken ct = default);

        Task<AttendanceSummaryDto> GetAttendanceAsync(string employeeId, string? tenantId, int year, int month, CancellationToken ct = default);
        Task<PayrollSummaryDto> GetPayrollAsync(string employeeId, string? tenantId, CancellationToken ct = default);
        Task<List<ProfileHistoryItemDto>> GetHistoryAsync(string employeeId, string? tenantId, int take = 100, CancellationToken ct = default);
    }
}
