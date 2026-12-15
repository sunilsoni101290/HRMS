using Application.DTOs.Payroll;
using Application.Interfaces.Payroll;
using Domain.Entities;
using Infrastructure;
using Infrastructure.Data;
using Infrastructure.SoftDelete;
using Microsoft.EntityFrameworkCore;

namespace Application.Services.PayrollService
{
    /// <summary>
    /// "Start fresh" for Salary Structure / CTC / Statutory configuration.
    ///  * Uses the existing soft-delete pattern (Remove() becomes IsDeleted + SoftDeleteAuditLog), so deleted rows are
    ///    recoverable and codes/names can be reused (unique indexes are filtered on IsDeleted = 0).
    ///  * Never touches Employee, Attendance, Payroll, PayrollDetail, payslips, PF/ESIC contribution history, bank details.
    ///  * A SalaryComponent that any PayrollDetail references is only DEACTIVATED (hiding it would break old payslips).
    ///  * One transaction: any failure (including SoftDeleteBlockedException for a row still referenced elsewhere) rolls everything back.
    /// </summary>
    public class SalaryConfigResetService : ISalaryConfigResetService
    {
        public const string ConfirmPhrase = "RESET SALARY";
        private readonly ApplicationDbContext _ctx;
        public SalaryConfigResetService(ApplicationDbContext ctx) => _ctx = ctx;

        public async Task<SalaryConfigResetPreviewDto> GetPreviewAsync(string tenantId)
        {
            var usedComponentIds = (await _ctx.PayrollDetails.AsNoTracking().Select(d => d.SalaryComponentId).Distinct().ToListAsync()).ToHashSet();
            var comps = await _ctx.SalaryComponents.AsNoTracking().Where(c => c.TenantId == tenantId).Select(c => c.Id).ToListAsync();

            return new SalaryConfigResetPreviewDto
            {
                SalaryAssignments = await _ctx.SalaryStructures.CountAsync(x => x.TenantId == tenantId),
                EmployeesAssigned = await _ctx.SalaryStructures.Where(x => x.TenantId == tenantId).Select(x => x.EmployeeId).Distinct().CountAsync(),
                SalaryTemplates = await _ctx.SalaryTemplates.CountAsync(x => x.TenantId == tenantId),
                SalaryComponents = comps.Count,
                ComponentsUsedByPayroll = comps.Count(usedComponentIds.Contains),
                CtcPolicies = await _ctx.CtcSalaryPolicies.CountAsync(x => x.TenantId == tenantId),
                CtcStructureLinks = await _ctx.CtcSalaryStructures.CountAsync(x => x.TenantId == tenantId),
                StatutoryConfigs = await _ctx.CtcStatutoryConfigs.CountAsync(x => x.TenantId == tenantId),
                ProfessionalTaxStateRules = await _ctx.ProfessionalTaxStateRules.CountAsync(x => x.TenantId == tenantId),
                CtcProfessionalTaxRules = await _ctx.CtcProfessionalTaxRules.CountAsync(x => x.TenantId == tenantId),
                ProcessedPayrolls = await _ctx.Payrolls.CountAsync(x => x.TenantId == tenantId)
            };
        }

        public async Task<SalaryConfigResetResultDto> ResetAsync(string scope, string confirmation, string tenantId, string userId)
        {
            scope = (scope ?? "").Trim().ToLowerInvariant();
            if (scope is not ("structures" or "ctc" or "statutory" or "all"))
                throw new InvalidOperationException("Unknown reset scope.");
            if (!string.Equals(confirmation?.Trim(), ConfirmPhrase, StringComparison.Ordinal))
                throw new InvalidOperationException($"Type {ConfirmPhrase} exactly to confirm.");

            var result = new SalaryConfigResetResultDto { Scope = scope };

            // EnableRetryOnFailure is on, so a manual transaction must run inside the execution strategy.
            var strategy = _ctx.Database.CreateExecutionStrategy();
            await strategy.ExecuteAsync(async () =>
            {
                result = new SalaryConfigResetResultDto { Scope = scope };
                _ctx.ChangeTracker.Clear();
                await using var tx = await _ctx.Database.BeginTransactionAsync();
                try
                {
                    await StageAsync(scope, tenantId, result);

                    var log = new SoftDeleteAuditLog
                    {
                        EntityType = "SalaryConfigReset", EntityId = scope, Action = "Reset", PerformedBy = userId, PerformedOn = DateTime.UtcNow,
                        TenantId = tenantId, CreatedBy = userId,
                        Reason = $"scope={scope}; assignments={result.SalaryAssignmentsDeleted}; templates={result.SalaryTemplatesDeleted}; components deleted={result.ComponentsDeleted}, deactivated={result.ComponentsDeactivated}; " +
                                 $"ctcPolicies={result.CtcPoliciesDeleted}; ctcLinks={result.CtcStructureLinksDeleted}; statutory={result.StatutoryConfigsDeleted}; ptRules={result.ProfessionalTaxRulesDeleted}"
                    };
                    log.Id = log.GetNewId();
                    _ctx.Add(log);

                    await _ctx.SaveChangesAsync();
                    await tx.CommitAsync();
                }
                catch (SoftDeleteBlockedException ex)
                {
                    await tx.RollbackAsync();
                    _ctx.ChangeTracker.Clear();
                    throw new InvalidOperationException("Reset cancelled - nothing was changed. " + ex.Message);
                }
                catch
                {
                    await tx.RollbackAsync();
                    _ctx.ChangeTracker.Clear();
                    throw;
                }
            });

            result.Message = "Salary configuration reset completed. Employees, attendance, processed payroll and payslips were not touched.";
            return result;
        }

        // Everything is staged first and saved once, so the soft-delete processor sees header + lines in the same batch
        // (a parent is only refused when an ACTIVE child outside the batch still references it).
        private async Task StageAsync(string scope, string tenantId, SalaryConfigResetResultDto r)
        {
            bool structures = scope is "structures" or "all";
            bool ctc = scope is "ctc" or "all";
            bool statutory = scope is "statutory" or "all";

            if (structures || ctc)
            {
                var links = await _ctx.CtcSalaryStructures.Where(x => x.TenantId == tenantId).ToListAsync();
                _ctx.RemoveRange(links);
                r.CtcStructureLinksDeleted = links.Count;
            }

            if (structures)
            {
                var assignments = await _ctx.SalaryStructures.Where(x => x.TenantId == tenantId).ToListAsync();
                var aIds = assignments.Select(x => x.Id).ToList();
                _ctx.RemoveRange(await _ctx.SalaryDetails.Where(d => aIds.Contains(d.SalaryStructureId)).ToListAsync());
                _ctx.RemoveRange(assignments);
                r.SalaryAssignmentsDeleted = assignments.Count;

                var templates = await _ctx.SalaryTemplates.Where(x => x.TenantId == tenantId).ToListAsync();
                var tIds = templates.Select(x => x.Id).ToList();
                _ctx.RemoveRange(await _ctx.SalaryTemplateDetails.Where(d => tIds.Contains(d.SalaryTemplateId)).ToListAsync());
                _ctx.RemoveRange(templates);
                r.SalaryTemplatesDeleted = templates.Count;

                var used = (await _ctx.PayrollDetails.AsNoTracking().Select(d => d.SalaryComponentId).Distinct().ToListAsync()).ToHashSet();
                foreach (var c in await _ctx.SalaryComponents.Where(x => x.TenantId == tenantId).ToListAsync())
                {
                    if (used.Contains(c.Id)) { c.IsActive = false; r.ComponentsDeactivated++; }
                    else { _ctx.Remove(c); r.ComponentsDeleted++; }
                }
            }

            if (ctc)
            {
                if (!structures)
                {
                    // Templates that stay must not keep pointing at a policy that is going away.
                    foreach (var t in await _ctx.SalaryTemplates.Where(x => x.TenantId == tenantId && x.CtcSalaryPolicyId != null).ToListAsync())
                        t.CtcSalaryPolicyId = null;
                }
                var policies = await _ctx.CtcSalaryPolicies.Where(x => x.TenantId == tenantId).ToListAsync();
                var pIds = policies.Select(x => x.Id).ToList();
                _ctx.RemoveRange(await _ctx.CtcSalaryPolicyEvents.Where(e => pIds.Contains(e.PolicyId)).ToListAsync());
                _ctx.RemoveRange(policies);
                r.CtcPoliciesDeleted = policies.Count;
            }

            if (statutory)
            {
                var cfgs = await _ctx.CtcStatutoryConfigs.Where(x => x.TenantId == tenantId).ToListAsync();
                _ctx.RemoveRange(cfgs);
                r.StatutoryConfigsDeleted = cfgs.Count;

                var ctcPt = await _ctx.CtcProfessionalTaxRules.Where(x => x.TenantId == tenantId).ToListAsync();
                _ctx.RemoveRange(ctcPt);
                var ptRules = await _ctx.ProfessionalTaxStateRules.Where(x => x.TenantId == tenantId).ToListAsync();
                var ruleIds = ptRules.Select(x => x.Id).ToList();
                _ctx.RemoveRange(await _ctx.ProfessionalTaxSlabs.Where(s => ruleIds.Contains(s.RuleId)).ToListAsync());
                _ctx.RemoveRange(ptRules);
                r.ProfessionalTaxRulesDeleted = ctcPt.Count + ptRules.Count;
            }
        }
    }
}
