using Application.DTOs.Payroll;

namespace Application.Interfaces.Payroll
{
    public interface IPayrollMatrixReportService
    {
        /// <param name="employeeIds">Employees already narrowed by branch / department / employee / status (and authorised for the caller); null = no restriction.</param>
        Task<PayrollMatrixResult> GetAsync(string tenantId, PayrollMatrixFilter filter, ISet<string>? employeeIds);
        Task<PayrollMatrixLookups> GetLookupsAsync(string tenantId);
    }
}
