using Application.DTOs.Payroll;

namespace Application.Interfaces.Payroll
{
    public interface IComponentMasterService
    {
        Task<List<ComponentMasterDto>> GetAllAsync();
        Task<ComponentMasterDto?> GetAsync(string id);
        Task<string> SaveAsync(ComponentMasterDto dto);
        Task<List<string>> ValidateAsync(ComponentMasterDto dto);
        /// <summary>Soft delete; refused while a salary structure or template uses the component (deactivate instead).</summary>
        Task DeleteAsync(string id, string? userId);
        Task SetActiveAsync(string id, bool active, string? userId);
        /// <summary>Names usable inside formulas: component codes plus built-ins (CTC, GROSS, BASIC, WAGES).</summary>
        Task<List<string>> FormulaNamesAsync(string? tenantId);
        Task<decimal> TestFormulaAsync(string formula, Dictionary<string, decimal> values);
    }
}
