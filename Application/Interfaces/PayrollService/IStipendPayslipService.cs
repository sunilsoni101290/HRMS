using Application.DTOs.Payroll;

namespace Application.Interfaces.Payroll
{
    public interface IStipendPayslipService
    {
        /// <summary>Payslip for a processed / paid stipend line, or null when none exists (e.g. run not processed or reversed).</summary>
        Task<StipendPayslipDto?> GetByDetailAsync(string tenantId, string? userId, string detailId);
        Task<StipendPayslipDto?> FindAsync(string tenantId, string? userId, string employeeId, int year, int month);
        Task<StipendPayslipEmailResult> EmailAsync(string tenantId, string? userId, string detailId);
    }
}
