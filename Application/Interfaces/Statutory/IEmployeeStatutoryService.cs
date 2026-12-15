using Application.DTOs.Statutory;

namespace Application.Interfaces.Statutory
{
    /// <summary>Encrypts, hashes and masks statutory identifiers. Plain values never reach the database.</summary>
    public interface IStatutoryDataProtector
    {
        string Protect(string plain);
        string? Unprotect(string? cipher);
        /// <summary>Keyed, deterministic hash of an already-normalized identifier (per tenant + kind) used for uniqueness.</summary>
        string Hash(string? tenantId, string kind, string normalized);
    }

    public interface IEmployeeStatutoryService
    {
        /// <summary>Masked view of one employee's statutory record. reveal=true also returns the plain identifiers (caller must be authorized).</summary>
        Task<EmployeeStatutoryDto> GetAsync(string employeeId, bool reveal);

        Task<List<PFMembershipDto>> GetPFHistoryAsync(string employeeId, bool reveal);

        Task<List<EmployeeStatutoryAuditDto>> GetAuditAsync(string employeeId);

        /// <summary>Records that a user viewed the plain identifiers (access to personal data is audited).</summary>
        Task LogRevealAsync(string employeeId, string? tenantId, string? userId);

        /// <summary>Format + uniqueness + business-rule validation. employeeId is null while an employee is still being created.</summary>
        Task<List<string>> ValidateAsync(string? employeeId, string? tenantId, EmployeeStatutoryInputDto input, bool canVerify);

        /// <summary>Creates or updates the record (transactional); throws InvalidOperationException with a user-facing message on a rule violation.</summary>
        Task<EmployeeStatutoryDto> SaveAsync(string employeeId, string? tenantId, string userId, EmployeeStatutoryInputDto input, bool canVerify);

        Task<List<EmployeeStatutoryListDto>> SearchAsync(string? tenantId, EmployeeStatutoryFilterDto filter);

        Task<EmployeeStatutorySummaryDto> GetSummaryAsync(string? tenantId);

        /// <summary>
        /// Payroll / PF / ESIC / compliance reference as at a date. includePlainIdentifiers is for in-process payslip documents only.
        /// Employees without a record are still returned (HasRecord = false, nothing applicable, warnings set).
        /// </summary>
        Task<Dictionary<string, StatutoryPayrollReferenceDto>> GetPayrollReferencesAsync(
            IEnumerable<string> employeeIds, DateTime asOf, bool includePlainIdentifiers = false);

        /// <summary>Copies UAN / PF / ESIC numbers from the older EmployeePFDetails / EmployeeESICDetails tables for employees that have no statutory record yet. Applicability is NOT assumed.</summary>
        Task<StatutoryBackfillResultDto> BackfillFromLegacyAsync(string? tenantId, string userId, bool commit);
    }
}
