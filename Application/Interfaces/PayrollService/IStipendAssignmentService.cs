using Application.DTOs.Payroll;

namespace Application.Interfaces.Payroll
{
    public interface IStipendAssignmentService
    {
        Task<StipendAssignmentListResult> ListAsync(string tenantId, StipendAssignmentQuery q);
        Task<StipendAssignmentDetailDto?> GetAsync(string tenantId, string id);
        Task<EmployeeStipendInfoDto?> GetEmployeeInfoAsync(string tenantId, string employeeId);
        Task<List<StipendStructureOptionDto>> GetAvailableStructuresAsync(string tenantId, DateTime? asOf);
        Task<StipendAssignmentSaveResult> CreateAsync(string tenantId, string? userId, StipendAssignmentDto d, bool canOverride);
        Task<StipendAssignmentSaveResult> ReviseAsync(string tenantId, string? userId, string id, StipendReviseRequest r, bool canOverride);
        Task UpdateDetailsAsync(string tenantId, string? userId, string id, StipendDetailsUpdate u);
        Task EndAsync(string tenantId, string? userId, string id, StipendEndRequest r);
        Task CancelAsync(string tenantId, string? userId, string id, string? remarks);
    }
}
