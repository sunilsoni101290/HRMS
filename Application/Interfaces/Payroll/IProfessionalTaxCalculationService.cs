using Application.DTOs.Payroll;

namespace Application.Interfaces.Payroll
{
    public interface IProfessionalTaxCalculationService
    {
        /// <summary>Loads the CTC policy (for the PT method) and calculates PT for the employee.</summary>
        Task<CtcPtDetail> CalculateProfessionalTaxAsync(string employeeId, decimal applicableSalary, DateTime payrollPeriod, string? ctcSalaryPolicyId, string? tenantId = null);

        /// <summary>Same calculation when the caller already holds the policy's PT settings.</summary>
        Task<CtcPtDetail> CalculateAsync(string? employeeId, decimal applicableSalary, DateTime payrollPeriod, string method, decimal fixedMonthly, string? tenantId);
    }
}
