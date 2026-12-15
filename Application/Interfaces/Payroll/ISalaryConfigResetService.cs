using Application.DTOs.Payroll;

namespace Application.Interfaces.Payroll
{
    public interface ISalaryConfigResetService
    {
        Task<SalaryConfigResetPreviewDto> GetPreviewAsync(string tenantId);

        /// <summary>
        /// Soft-deletes salary configuration (never employees, attendance, payroll, payslips or contribution history) in ONE transaction.
        /// scope: structures | ctc | statutory | all. confirmation must be "RESET SALARY".
        /// </summary>
        Task<SalaryConfigResetResultDto> ResetAsync(string scope, string confirmation, string tenantId, string userId);
    }
}
