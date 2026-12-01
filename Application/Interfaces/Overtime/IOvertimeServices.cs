using Application.DTOs.Overtime;

namespace Application.Interfaces.Overtime
{
    public interface IOvertimePolicyService
    {
        // Active policy for the date (company-specific wins over tenant-wide);
        // falls back to the confirmed company defaults when none is configured.
        Task<OvertimePolicyDto> GetEffectiveAsync(string tenantId, string? companyId, DateTime? asOf = null);
        Task<OvertimePolicyDto> SaveAsync(OvertimePolicyDto dto, string tenantId, string actingUserId);
    }

    // The ONE place daily OT, weekly hours, reconciliation and payable OT are
    // calculated (all callers - requests, dashboard, reports, payroll feed).
    public interface IOvertimeCalculationService
    {
        Task<OvertimeWeeklyDto> CalculateWeekAsync(string employeeId, DateTime anyDateInWeek, string tenantId);

        // Employee-wise weekly summary (Mon..Sun). persist=true also stores the
        // summary rows and refreshes request Actual/Payable hours (idempotent,
        // finalised weeks and payroll-included requests are never touched).
        Task<List<OvertimeWeeklyDto>> GetWeeklySummaryAsync(string tenantId, DateTime anyDateInWeek,
            string? departmentId, string? search, string? employeeId, bool persist, string? actingUserId);

        Task<List<OvertimeDailyDto>> GetDailyReportAsync(string tenantId, DateTime fromDate, DateTime toDate,
            string? departmentId, string? search, string? employeeId);

        // Recalculate one employee-week and write back request hours/summary.
        Task<OvertimeWeeklyDto> RefreshWeekAsync(string employeeId, DateTime anyDateInWeek, string tenantId, string? actingUserId);
    }

    public interface IOvertimeRequestService
    {
        Task<OvertimeRequestDto> CreateAsync(CreateOvertimeRequestDto dto, string tenantId, string actingUserId);
        Task<OvertimeContextDto> GetContextAsync(string employeeId, DateTime date, string tenantId, string actingUserId);
        Task<OvertimeRequestDto> GetByIdAsync(string id, string tenantId, string actingUserId);
        Task<OvertimeRequestListDto> GetAllAsync(string tenantId, string actingUserId, OvertimeRequestFilterDto filter);
        Task<OvertimeRequestListDto> GetMyRequestsAsync(string actingUserId, string tenantId, OvertimeRequestFilterDto filter);
        Task<List<OvertimeRequestDto>> GetPendingForApproverAsync(string actingUserId, string tenantId);
        Task<OvertimeRequestDto> ApproveAsync(string id, OvertimeApproveDto dto, string actingUserId, string tenantId);
        Task<OvertimeRequestDto> RejectAsync(string id, string? reason, string actingUserId, string tenantId);
        Task<OvertimeRequestDto> CancelAsync(string id, string actingUserId, string tenantId);
        // HR only - authorise hours beyond the original approval.
        Task<OvertimeRequestDto> AdditionalApprovalAsync(string id, OvertimeAdditionalApprovalDto dto, string actingUserId, string tenantId);
        // Verify actual OT against attendance and compute payable (idempotent).
        Task<OvertimeRequestDto> VerifyAsync(string id, string actingUserId, string tenantId);
        // HR only - lock a week's verified payable OT for payroll.
        Task<int> FinalizeWeekAsync(OvertimeFinalizeDto dto, string actingUserId, string tenantId);
        // Payroll feed - verified, finalised, not yet paid in any payroll.
        Task<List<OvertimePayrollEntryDto>> GetPayrollEntriesAsync(string tenantId, DateTime fromDate, DateTime toDate, string? employeeId);
        Task<int> MarkIncludedInPayrollAsync(OvertimePayrollMarkDto dto, string actingUserId, string tenantId);

        // Access helpers for controllers (same HR/Admin + employee-link rules as the workflow).
        Task<bool> IsHrOrAdminAsync(string actingUserId);
        Task<string?> GetActingEmployeeIdAsync(string actingUserId);
    }
}
