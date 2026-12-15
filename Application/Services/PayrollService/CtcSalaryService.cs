using System.Text.Json;
using Application.DTOs.Payroll;
using Application.Interfaces.Payroll;
using Domain.Entities;
using Application.Interfaces.Taxation;
using Infrastructure;
using Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using static Domain.Enums.EnumExtensions;

namespace Application.Services.PayrollService
{
    /// <summary>
    /// Orchestrates CtcSalaryCalculationEngine: resolves the policy and state
    /// PT rule, recalculates on the server (browser amounts are never trusted)
    /// and saves into the existing SalaryStructure/SalaryDetail tables plus a
    /// CtcSalaryStructure snapshot (employer benefits + policy version).
    /// </summary>
    public class CtcSalaryService : ICtcSalaryService
    {
        private readonly ApplicationDbContext _context;

        private readonly ProfessionalTaxCalculationService _pt;

        // Optional so hand-built instances (tests) still work. With it, an employee's TDS from the Taxation module fills TdsMonthly.
        private readonly ITaxComputationService? _tax;

        public CtcSalaryService(ApplicationDbContext context, ITaxComputationService? tax = null)
        {
            _context = context;
            _tax = tax;
            _pt = new ProfessionalTaxCalculationService(context);
        }

        #region Calculate

        public async Task<CtcCalculationResult> CalculateAsync(CtcCalculateRequest request, string? tenantId)
        {
            if (request == null) throw new InvalidOperationException("Request is required.");
            var asOf = (request.EffectiveFrom ?? DateTime.Today).Date;
            // No TDS typed in: use the employee's monthly TDS from Tax Computation (computed on the fly if missing).
            if (request.TdsMonthly <= 0 && _tax != null && !string.IsNullOrWhiteSpace(request.EmployeeId) && !string.IsNullOrWhiteSpace(tenantId))
                request.TdsMonthly = await _tax.GetMonthlyTdsAsync(request.EmployeeId, asOf, tenantId);
            var policy = await ResolvePolicyAsync(asOf, tenantId, request.PolicyId);

            if (policy == null)
            {
                var r = new CtcCalculationResult { AnnualCtc = request.AnnualCtc };
                r.Errors.Add("No CTC salary policy is configured. Create a policy and enter the Basic and HRA rules.");
                return r;
            }

            var settings = ToSettings(policy);
            CtcCalculationResult result;
            CtcPtDetail? ptDetail = null;

            if (request.ProfessionalTaxMonthly.HasValue)
            {
                // explicit override (policy preview screens); no state lookup
                result = CtcSalaryCalculationEngine.Calculate(request.AnnualCtc, settings, request.ProfessionalTaxMonthly.Value, request.TdsMonthly);
            }
            else
            {
                // PT depends on the salary slab, and Gross depends on PT when the employer bears it inside CTC,
                // so iterate until the PT amount stops changing (a few passes at most).
                decimal salary = request.AnnualCtc / 12m;
                decimal pt = 0m;
                result = new CtcCalculationResult();
                for (int pass = 0; pass < 5; pass++)
                {
                    ptDetail = await _pt.CalculateAsync(request.EmployeeId, salary, asOf, policy.PtMethod, policy.FixedPtMonthly, tenantId);
                    pt = ptDetail.MonthlyAmount;
                    result = CtcSalaryCalculationEngine.Calculate(request.AnnualCtc, settings, pt, request.TdsMonthly);
                    var basisSalary = string.Equals(ptDetail.SalaryBasis, "Basic", StringComparison.OrdinalIgnoreCase)
                        ? (result.Earnings.FirstOrDefault(e => e.Code == "BASIC")?.Monthly ?? 0m)
                        : result.MonthlyGross;
                    if (Math.Round(basisSalary, 2) == Math.Round(salary, 2) || ptDetail.Method != PtMethods.StateWise) break;
                    salary = basisSalary;
                    // slab lookup for the new salary; stop when it gives the same PT
                    var again = await _pt.CalculateAsync(request.EmployeeId, salary, asOf, policy.PtMethod, policy.FixedPtMonthly, tenantId);
                    if (again.MonthlyAmount == pt) { ptDetail = again; break; }
                }

                foreach (var e in ptDetail!.Errors) result.Errors.Add(e);
                foreach (var w in ptDetail.Warnings) result.Warnings.Add(w);
                result.ProfessionalTax = ptDetail;
                var ptLine = result.Deductions.FirstOrDefault(x => x.Code == "PT");
                if (ptLine != null) ptLine.Rule = ptDetail.Method == PtMethods.StateWise
                    ? (ptDetail.StateName != null ? ptDetail.StateName + " state rule" : "State rule") : (ptDetail.Method == PtMethods.Fixed ? "Fixed (policy)" : "Not applicable");
            }

            if (result.Errors.Count > 0) result.IsValid = false;
            result.PolicyApproved = policy.PolicyStatus == CtcPolicyStatus.Approved;
            if (!result.PolicyApproved)
                result.Warnings.Add("Policy is not approved by HR yet - this preview cannot be saved.");

            return result;
        }

        public async Task<List<CtcPolicyOptionDto>> GetApprovedPolicyOptionsAsync(string? tenantId)
        {
            var q = _context.CtcSalaryPolicies.Where(x => !x.IsDeleted && x.PolicyStatus == CtcPolicyStatus.Approved);
            if (!string.IsNullOrEmpty(tenantId)) q = q.Where(x => x.TenantId == tenantId);
            var list = await q.OrderByDescending(x => x.EffectiveFrom).ThenByDescending(x => x.Version).ToListAsync();
            return list.Select(p => new CtcPolicyOptionDto
            {
                Id = p.Id, Text = $"{p.Name} (v{p.Version}, from {p.EffectiveFrom:dd-MMM-yyyy})", EffectiveFrom = p.EffectiveFrom, EffectiveTo = p.EffectiveTo
            }).ToList();
        }

        private async Task<CtcSalaryPolicy?> ResolvePolicyAsync(DateTime asOf, string? tenantId, string? policyId = null)
        {
            var q = _context.CtcSalaryPolicies.Where(x => !x.IsDeleted);
            if (!string.IsNullOrEmpty(tenantId)) q = q.Where(x => x.TenantId == tenantId);

            if (!string.IsNullOrWhiteSpace(policyId))
            {
                var chosen = await q.FirstOrDefaultAsync(x => x.Id == policyId && x.PolicyStatus == CtcPolicyStatus.Approved);
                if (chosen == null) throw new InvalidOperationException("The selected CTC salary policy is not available or not approved.");
                return chosen;
            }

            var approved = await q
                .Where(x => x.PolicyStatus == CtcPolicyStatus.Approved && x.EffectiveFrom <= asOf
                            && (x.EffectiveTo == null || x.EffectiveTo >= asOf))
                .OrderByDescending(x => x.EffectiveFrom).ThenByDescending(x => x.Version)
                .FirstOrDefaultAsync();

            return approved ?? await q.Where(x => x.PolicyStatus == CtcPolicyStatus.Draft)
                .OrderByDescending(x => x.Version).FirstOrDefaultAsync();
        }

        private async Task<decimal> ResolvePtAsync(string? employeeId, DateTime asOf, string? tenantId)
        {
            if (string.IsNullOrEmpty(employeeId)) return 0m;

            var branchId = await _context.Employees
                .Where(e => e.Id == employeeId).Select(e => e.BranchId).FirstOrDefaultAsync();
            if (string.IsNullOrEmpty(branchId)) return 0m;

            var stateId = await _context.Branches
                .Where(b => b.Id == branchId).Select(b => b.StateId).FirstOrDefaultAsync();
            if (string.IsNullOrEmpty(stateId)) return 0m;

            var q = _context.CtcProfessionalTaxRules
                .Where(x => !x.IsDeleted && x.StateId == stateId && x.EffectiveFrom <= asOf);
            if (!string.IsNullOrEmpty(tenantId)) q = q.Where(x => x.TenantId == tenantId);

            var rule = await q.OrderByDescending(x => x.EffectiveFrom).FirstOrDefaultAsync();
            return rule?.MonthlyAmount ?? 0m;
        }

        #endregion

        #region Save

        public async Task<CtcSaveResult> SaveAsync(CtcSaveRequest request)
        {
            if (string.IsNullOrWhiteSpace(request.EmployeeId))
                throw new InvalidOperationException("Employee is required.");
            if (!request.EffectiveFrom.HasValue)
                throw new InvalidOperationException("Effective date is required.");

            var effective = request.EffectiveFrom.Value.Date;

            var employeeExists = await _context.Employees.AnyAsync(e => e.Id == request.EmployeeId);
            if (!employeeExists) throw new InvalidOperationException("Employee not found.");

            // never overwrite history: one structure per employee per effective date
            var duplicate = await _context.SalaryStructures.AnyAsync(s =>
                !s.IsDeleted && s.EmployeeId == request.EmployeeId && s.EffectiveFrom.Date == effective);
            if (duplicate)
                throw new InvalidOperationException(
                    "A salary structure already exists for this employee with the same effective date. Use a later effective date for a revision.");

            // server-side recalculation - client numbers are ignored
            var calc = await CalculateAsync(request, request.TenantId);

            if (!calc.PolicyApproved)
                throw new InvalidOperationException("The salary policy is not approved by HR. Approve it before saving structures.");
            if (!calc.IsValid)
                throw new InvalidOperationException(string.Join(" ", calc.Errors));
            if (!calc.Reconciled)
                throw new InvalidOperationException("The salary structure does not reconcile with the entered CTC (difference " + calc.Difference.ToString("N2") + "). Adjust the CTC or the fixed components before saving.");

            var comps = await EnsureComponentsAsync(request.TenantId, request.CreatedBy);

            var structure = new SalaryStructure
            {
                Id = IDManager.GetNewId(new SalaryStructure()),
                EmployeeId = request.EmployeeId,
                EffectiveFrom = effective,
                TenantId = request.TenantId,
                CreatedBy = request.CreatedBy
            };
            await _context.SalaryStructures.AddAsync(structure);

            // payroll reads Earning + Deduction lines only; employer benefits are NOT lines
            foreach (var l in calc.Earnings.Where(x => x.Monthly != 0m)
                         .Concat(calc.Deductions.Where(x => x.Monthly != 0m)))
            {
                await _context.SalaryDetails.AddAsync(new SalaryDetail
                {
                    Id = IDManager.GetNewId(new SalaryDetail()),
                    SalaryStructureId = structure.Id,
                    SalaryComponentId = comps[l.Code].Id,
                    Amount = l.Monthly,
                    TenantId = request.TenantId,
                    CreatedBy = request.CreatedBy
                });
            }

            if (calc.ProfessionalTax != null)
            {
                var pd = calc.ProfessionalTax;
                var empCode = await _context.Employees.Where(e => e.Id == request.EmployeeId).Select(e => e.EmployeeCode).FirstOrDefaultAsync();
                await _context.ProfessionalTaxCalculationAudits.AddAsync(new ProfessionalTaxCalculationAudit
                {
                    Id = IDManager.GetNewId(new ProfessionalTaxCalculationAudit()),
                    EmployeeId = request.EmployeeId, EmployeeCode = empCode, SalaryStructureId = structure.Id,
                    Method = pd.Method, StateId = pd.StateId, StateName = pd.StateName, RuleId = pd.RuleId, RuleVersion = pd.RuleVersion,
                    ApplicableSalary = pd.ApplicableSalary, ApplicableSlab = pd.ApplicableSlab, PeriodStart = pd.PeriodStart,
                    CalculatedMonthlyPt = pd.MonthlyAmount, CalculatedAnnualPt = pd.AnnualAmount, CalculatedOn = DateTime.UtcNow,
                    CtcPolicyId = calc.PolicyId, CtcPolicyVersion = calc.PolicyVersion,
                    DetailsJson = JsonSerializer.Serialize(pd),
                    TenantId = request.TenantId, CreatedBy = request.CreatedBy
                });
            }

            await _context.CtcSalaryStructures.AddAsync(new CtcSalaryStructure
            {
                Id = IDManager.GetNewId(new CtcSalaryStructure()),
                SalaryStructureId = structure.Id,
                EmployeeId = request.EmployeeId,
                StructureName = request.StructureName,
                PolicyId = calc.PolicyId,
                PolicyVersion = calc.PolicyVersion,
                AnnualCtc = calc.AnnualCtc,
                MonthlyCtc = calc.MonthlyCtc,
                MonthlyGross = calc.MonthlyGross,
                MonthlyEmployeeDeductions = calc.MonthlyEmployeeDeductions,
                MonthlyNet = calc.MonthlyNet,
                MonthlyEmployerBenefits = calc.MonthlyEmployerBenefits,
                ProfessionalTaxMonthly = calc.Deductions.First(d => d.Code == "PT").Monthly,
                TdsMonthly = calc.Deductions.First(d => d.Code == "TDS").Monthly,
                CalculationJson = JsonSerializer.Serialize(calc),
                TenantId = request.TenantId,
                CreatedBy = request.CreatedBy
            });

            await _context.SaveChangesAsync();
            return new CtcSaveResult { SalaryStructureId = structure.Id, Calculation = calc };
        }

        public async Task<CtcCalculationResult?> GetSavedAsync(string salaryStructureId)
        {
            var json = await _context.CtcSalaryStructures
                .Where(x => x.SalaryStructureId == salaryStructureId && !x.IsDeleted)
                .Select(x => x.CalculationJson).FirstOrDefaultAsync();
            return string.IsNullOrEmpty(json) ? null : JsonSerializer.Deserialize<CtcCalculationResult>(json);
        }

        // engine code -> salary component code(s) already used in the master
        private static readonly Dictionary<string, (string Name, SalaryComponentType Type, string[] Aliases, bool Pf, bool Esi)> ComponentMap = new()
        {
            ["BASIC"] = ("Basic Salary", SalaryComponentType.Earning, new[] { "BASIC" }, false, true),
            ["HRA"] = ("HRA", SalaryComponentType.Earning, new[] { "HRA" }, false, true),
            ["TRANSPORT"] = ("Transport Allowance", SalaryComponentType.Earning, new[] { "TRANSPORT", "CONVEYANCE" }, false, true),
            ["MEDICAL"] = ("Medical Allowance", SalaryComponentType.Earning, new[] { "MEDICAL" }, false, true),
            ["SPECIAL"] = ("Special Allowance", SalaryComponentType.Earning, new[] { "SPECIAL" }, false, true),
            ["OTHER"] = ("Other Allowance", SalaryComponentType.Earning, new[] { "OTHER" }, false, true),
            ["EPF"] = ("Provident Fund (Employee)", SalaryComponentType.Deduction, new[] { "EPF", "PF" }, false, false),
            ["ESI"] = ("ESI (Employee)", SalaryComponentType.Deduction, new[] { "ESI", "ESIC" }, false, false),
            ["PT"] = ("Professional Tax", SalaryComponentType.Deduction, new[] { "PT" }, false, false),
            ["TDS"] = ("TDS", SalaryComponentType.Deduction, new[] { "TDS" }, false, false),
        };

        private async Task<Dictionary<string, SalaryComponent>> EnsureComponentsAsync(string? tenantId, string? userId)
        {
            var existing = await _context.SalaryComponents.Where(c => !c.IsDeleted).ToListAsync();
            var map = new Dictionary<string, SalaryComponent>();

            foreach (var (code, def) in ComponentMap)
            {
                var found = existing.FirstOrDefault(c =>
                    def.Aliases.Contains(c.Code, StringComparer.OrdinalIgnoreCase) && c.ComponentType == def.Type);

                if (found == null)
                {
                    found = new SalaryComponent
                    {
                        Id = IDManager.GetNewId(new SalaryComponent()),
                        Name = def.Name,
                        Code = code,
                        ComponentType = def.Type,
                        IsESICApplicable = def.Esi,
                        TenantId = tenantId,
                        CreatedBy = userId
                    };
                    await _context.SalaryComponents.AddAsync(found);
                    existing.Add(found);
                }
                map[code] = found;
            }
            return map;
        }

        #endregion

        #region Policies

        private static string StatusText(CtcSalaryPolicy p)
        {
            switch (p.PolicyStatus)
            {
                case CtcPolicyStatus.Draft: return "Draft";
                case CtcPolicyStatus.Pending: return "Pending";
                case CtcPolicyStatus.Rejected: return "Rejected";
                case CtcPolicyStatus.Retired: return "Inactive";
                case CtcPolicyStatus.Approved:
                    var today = DateTime.Today;
                    if (p.EffectiveFrom.Date > today) return "Approved";
                    if (p.EffectiveTo.HasValue && p.EffectiveTo.Value.Date < today) return "Inactive";
                    return "Active";
                default: return "Draft";
            }
        }

        // User id -> employee name (else username). Non-user values such as "System" pass through.
        private async Task<Dictionary<string, string>> NamesAsync(IEnumerable<string?> ids)
        {
            var set = ids.Where(x => !string.IsNullOrWhiteSpace(x)).Select(x => x!).Distinct().ToList();
            var map = new Dictionary<string, string>();
            if (set.Count == 0) return map;

            var users = await _context.Users.Where(u => set.Contains(u.Id))
                .Select(u => new
                {
                    u.Id, u.Username,
                    First = u.Employee != null ? u.Employee.FirstName : null,
                    Last = u.Employee != null ? u.Employee.LastName : null
                }).ToListAsync();

            foreach (var u in users)
            {
                var full = $"{u.First} {u.Last}".Trim();
                map[u.Id] = string.IsNullOrEmpty(full) ? u.Username : full;
            }
            return map;
        }

        private static string? Nm(Dictionary<string, string> names, string? id)
            => string.IsNullOrWhiteSpace(id) ? null : (names.TryGetValue(id, out var n) ? n : id);

        public async Task<List<CtcSalaryPolicyDto>> GetPoliciesAsync()
        {
            var list = await _context.CtcSalaryPolicies.Where(x => !x.IsDeleted)
                .OrderByDescending(x => x.EffectiveFrom).ThenByDescending(x => x.Version).ToListAsync();
            var names = await NamesAsync(list.SelectMany(p => new[] { p.CreatedBy, p.ModifiedBy, p.ApprovedBy, p.SubmittedBy, p.RejectedBy }));
            return list.Select(p => ToDto(p, names)).ToList();
        }

        public async Task<CtcPolicyDetailDto?> GetPolicyDetailAsync(string id)
        {
            var p = await _context.CtcSalaryPolicies.FirstOrDefaultAsync(x => x.Id == id && !x.IsDeleted);
            if (p == null) return null;

            var versions = string.IsNullOrEmpty(p.PolicyCode)
                ? new List<CtcSalaryPolicy> { p }
                : await _context.CtcSalaryPolicies
                    .Where(x => !x.IsDeleted && x.TenantId == p.TenantId && x.PolicyCode == p.PolicyCode)
                    .OrderByDescending(x => x.Version).ToListAsync();

            // events of this version only: the timeline describes this version's life
            var events = await _context.CtcSalaryPolicyEvents
                .Where(x => !x.IsDeleted && x.PolicyId == id).OrderBy(x => x.CreatedOn).ToListAsync();

            var ptRules = await GetPtRulesAsync();

            var names = await NamesAsync(versions.SelectMany(v => new[] { v.CreatedBy, v.ModifiedBy, v.ApprovedBy, v.SubmittedBy, v.RejectedBy })
                .Concat(events.Select(e => e.CreatedBy)));

            return new CtcPolicyDetailDto
            {
                Policy = ToDto(p, names),
                Versions = versions.Select(v => ToDto(v, names)).ToList(),
                Events = events.Select(e => new CtcPolicyEventDto
                {
                    Action = e.Action, Version = e.Version, Remarks = e.Remarks,
                    By = Nm(names, e.CreatedBy), On = e.CreatedOn
                }).ToList(),
                PtRules = ptRules,
                InUse = await _context.CtcSalaryStructures.AnyAsync(s => !s.IsDeleted && s.PolicyId == id)
            };
        }

        private static List<string> ValidateDto(CtcSalaryPolicyDto d)
        {
            var errors = new List<string>();
            if (string.IsNullOrWhiteSpace(d.Name)) errors.Add("Policy name is required.");
            else if (d.Name.Trim().Length > 150) errors.Add("Policy name cannot exceed 150 characters.");
            if (d.EffectiveFrom.Year < 2000 || d.EffectiveFrom.Year > 2100) errors.Add("Effective From date is invalid.");
            if (!string.IsNullOrEmpty(d.Description) && d.Description.Length > 500) errors.Add("Description cannot exceed 500 characters.");
            errors.AddRange(CtcSalaryCalculationEngine.ValidatePolicy(ToSettings(d)));
            return errors;
        }

        public Task<List<string>> ValidatePolicyAsync(CtcSalaryPolicyDto dto) => Task.FromResult(ValidateDto(dto));

        /// <summary>
        /// Runs the existing CtcSalaryCalculationEngine on UNSAVED policy values -
        /// no formula exists in the browser; the preview is always server-calculated.
        /// </summary>
        public Task<CtcCalculationResult> PreviewPolicyAsync(CtcPolicyPreviewRequest request)
        {
            if (request?.Policy == null) throw new InvalidOperationException("Policy values are required.");
            var settings = ToSettings(request.Policy);
            settings.PolicyId = request.Policy.Id;
            settings.Version = request.Policy.Version;
            var r = CtcSalaryCalculationEngine.Calculate(request.AnnualCtc, settings, request.ProfessionalTaxMonthly, 0m);
            return Task.FromResult(r);
        }

        private void AddEvent(CtcSalaryPolicy p, string action, string? userId, string? remarks = null)
        {
            _context.CtcSalaryPolicyEvents.Add(new CtcSalaryPolicyEvent
            {
                Id = IDManager.GetNewId(new CtcSalaryPolicyEvent()),
                PolicyId = p.Id, Version = p.Version, Action = action, Remarks = remarks,
                TenantId = p.TenantId, CreatedBy = userId ?? "System", CreatedOn = DateTime.UtcNow
            });
        }

        private async Task<string> NextPolicyCodeAsync(string? tenantId)
        {
            var codes = await _context.CtcSalaryPolicies.IgnoreQueryFilters()
                .Where(x => x.TenantId == tenantId && x.PolicyCode != null)
                .Select(x => x.PolicyCode!).Distinct().ToListAsync();
            int n = codes.Count + 1;
            string code;
            do { code = $"CTC-{n:000}"; n++; } while (codes.Contains(code));
            return code;
        }

        private static void CopyValues(CtcSalaryPolicy e, CtcSalaryPolicyDto d)
        {
            e.Name = d.Name!.Trim(); e.Description = string.IsNullOrWhiteSpace(d.Description) ? null : d.Description.Trim();
            e.EffectiveFrom = d.EffectiveFrom.Date; e.TdsMethod = d.TdsMethod;
            e.BasicMethod = d.BasicMethod; e.BasicPercent = d.BasicPercent; e.BasicFixedMonthly = d.BasicFixedMonthly;
            e.HraMethod = d.HraMethod; e.HraPercent = d.HraPercent; e.HraFixedMonthly = d.HraFixedMonthly;
            e.TransportMonthly = d.TransportMonthly; e.MedicalMonthly = d.MedicalMonthly; e.SpecialMonthly = d.SpecialMonthly;
            e.PfEnabled = d.PfEnabled; e.PfBasicCeiling = d.PfBasicCeiling;
            e.EmployeePfRate = d.EmployeePfRate; e.EmployerPfRate = d.EmployerPfRate;
            e.EmployeePfMax = d.EmployeePfMax; e.EmployerPfMax = d.EmployerPfMax;
            e.EsiEnabled = d.EsiEnabled; e.EmployeeEsiRate = d.EmployeeEsiRate; e.EmployerEsiRate = d.EmployerEsiRate;
            e.EsiGrossLimit = d.EsiGrossLimit; e.PreferEsiAtBoundary = d.PreferEsiAtBoundary; e.EmployerPtInCtc = d.EmployerPtInCtc;
            e.PtMethod = d.PtMethod; e.FixedPtMonthly = d.FixedPtMonthly;
            e.GratuityRate = d.GratuityRate; e.OtherEmployerBenefitsMonthly = d.OtherEmployerBenefitsMonthly;
            e.AllowNegativeOtherAllowance = d.AllowNegativeOtherAllowance; e.RoundingTolerance = d.RoundingTolerance;
        }

        /// <summary>
        /// Create (no Id) -> new policy, v1, Draft.
        /// Draft / Rejected -> edited in place.
        /// Approved / Inactive -> NEVER overwritten: a new Draft revision (version + 1, same code) is created.
        /// Pending -> locked until approved or rejected.
        /// A Draft may be saved with incomplete Basic/HRA rules (validated again on submit).
        /// </summary>
        public async Task<CtcPolicySaveResult> SavePolicyAsync(CtcSalaryPolicyDto d)
        {
            if (string.IsNullOrWhiteSpace(d.Name)) throw new InvalidOperationException("Policy name is required.");
            if (d.PtMethod != PtMethods.Fixed && d.PtMethod != PtMethods.StateWise && d.PtMethod != PtMethods.NotApplicable)
                throw new InvalidOperationException("Professional Tax method must be Fixed, State Wise or Not Applicable.");
            if (d.FixedPtMonthly < 0) throw new InvalidOperationException("Fixed Professional Tax cannot be negative.");
            if (d.EffectiveFrom.Year < 2000 || d.EffectiveFrom.Year > 2100) throw new InvalidOperationException("Effective From date is invalid.");

            CtcSalaryPolicy e;
            bool revision = false;

            if (string.IsNullOrEmpty(d.Id))
            {
                e = new CtcSalaryPolicy
                {
                    Id = IDManager.GetNewId(new CtcSalaryPolicy()),
                    PolicyCode = await NextPolicyCodeAsync(d.TenantId),
                    Version = 1, PolicyStatus = CtcPolicyStatus.Draft,
                    TenantId = d.TenantId, CreatedBy = d.CreatedBy ?? "System"
                };
                CopyValues(e, d);
                await _context.CtcSalaryPolicies.AddAsync(e);
                AddEvent(e, "Created", d.CreatedBy);
            }
            else
            {
                var src = await _context.CtcSalaryPolicies.FirstOrDefaultAsync(x => x.Id == d.Id && !x.IsDeleted)
                    ?? throw new InvalidOperationException("Policy not found.");

                if (src.PolicyStatus == CtcPolicyStatus.Pending)
                    throw new InvalidOperationException("This policy is awaiting approval and cannot be modified. Ask the approver to reject it first.");

                if (src.PolicyStatus == CtcPolicyStatus.Draft || src.PolicyStatus == CtcPolicyStatus.Rejected)
                {
                    e = src;
                    CopyValues(e, d);
                    e.ModifiedBy = d.ModifiedBy; e.ModifiedOn = DateTime.UtcNow;
                    if (e.PolicyStatus == CtcPolicyStatus.Rejected) e.PolicyStatus = CtcPolicyStatus.Draft;
                    AddEvent(e, "Updated", d.ModifiedBy);
                }
                else
                {
                    // Approved / Retired: create a new effective-dated revision, keep the old row untouched
                    if (string.IsNullOrEmpty(src.PolicyCode))
                    {
                        src.PolicyCode = await NextPolicyCodeAsync(src.TenantId);
                    }
                    var maxVer = await _context.CtcSalaryPolicies.IgnoreQueryFilters()
                        .Where(x => x.TenantId == src.TenantId && x.PolicyCode == src.PolicyCode)
                        .MaxAsync(x => x.Version);

                    e = new CtcSalaryPolicy
                    {
                        Id = IDManager.GetNewId(new CtcSalaryPolicy()),
                        PolicyCode = src.PolicyCode, Version = maxVer + 1,
                        PolicyStatus = CtcPolicyStatus.Draft, RevisionOfId = src.Id,
                        TenantId = src.TenantId, CreatedBy = d.ModifiedBy ?? d.CreatedBy ?? "System"
                    };
                    CopyValues(e, d);
                    await _context.CtcSalaryPolicies.AddAsync(e);
                    AddEvent(e, "Revision", d.ModifiedBy ?? d.CreatedBy, $"Revision of v{src.Version}");
                    revision = true;
                }
            }

            await _context.SaveChangesAsync();
            return new CtcPolicySaveResult { Id = e.Id, Version = e.Version, PolicyCode = e.PolicyCode ?? "", IsRevision = revision };
        }

        public async Task SubmitPolicyAsync(string id, string? userId)
        {
            var e = await GetPolicyAsync(id);
            if (e.PolicyStatus != CtcPolicyStatus.Draft && e.PolicyStatus != CtcPolicyStatus.Rejected)
                throw new InvalidOperationException("Only a Draft or Rejected policy can be submitted for approval.");

            var errors = CtcSalaryCalculationEngine.ValidatePolicy(ToSettings(e));
            if (errors.Count > 0) throw new InvalidOperationException(string.Join(" ", errors));

            e.PolicyStatus = CtcPolicyStatus.Pending;
            e.SubmittedBy = userId; e.SubmittedOn = DateTime.UtcNow;
            e.RejectedBy = null; e.RejectedOn = null;
            e.ModifiedBy = userId; e.ModifiedOn = DateTime.UtcNow;
            AddEvent(e, "Submitted", userId);
            await _context.SaveChangesAsync();
        }

        public async Task ApprovePolicyAsync(string id, string approvedBy, string? remarks = null)
        {
            var e = await GetPolicyAsync(id);
            if (e.PolicyStatus != CtcPolicyStatus.Pending)
                throw new InvalidOperationException("Only a policy submitted for approval can be approved.");

            var errors = CtcSalaryCalculationEngine.ValidatePolicy(ToSettings(e));
            if (errors.Count > 0) throw new InvalidOperationException(string.Join(" ", errors));

            // one approved policy per effective date within the tenant (the engine resolves one policy per date)
            var others = await _context.CtcSalaryPolicies
                .Where(x => !x.IsDeleted && x.TenantId == e.TenantId && x.Id != e.Id && x.PolicyStatus == CtcPolicyStatus.Approved)
                .ToListAsync();

            // an earlier version of THIS policy with the same Effective From is replaced outright by this revision
            var replaced = others.Where(o => !string.IsNullOrEmpty(e.PolicyCode) && o.PolicyCode == e.PolicyCode
                                             && o.Version < e.Version && o.EffectiveFrom.Date == e.EffectiveFrom.Date).ToList();
            foreach (var o in replaced)
            {
                o.PolicyStatus = CtcPolicyStatus.Retired;
                o.EffectiveTo = o.EffectiveFrom.Date;
                AddEvent(o, "Superseded", approvedBy, $"Replaced by v{e.Version} with the same Effective From date");
            }
            others = others.Except(replaced).ToList();

            if (others.Any(o => o.EffectiveFrom.Date == e.EffectiveFrom.Date))
                throw new InvalidOperationException("Another approved policy already has the same Effective From date. Choose a different date.");
            if (others.Any(o => o.EffectiveFrom.Date > e.EffectiveFrom.Date && (!o.EffectiveTo.HasValue || o.EffectiveTo.Value.Date >= o.EffectiveFrom.Date)))
                throw new InvalidOperationException("A later-dated approved policy exists. Choose an Effective From date after it, so policies do not overlap.");

            // close the period of the policy this one supersedes; its values are untouched
            foreach (var o in others.Where(o => o.EffectiveFrom.Date < e.EffectiveFrom.Date
                                                && (!o.EffectiveTo.HasValue || o.EffectiveTo.Value.Date >= e.EffectiveFrom.Date)))
            {
                o.EffectiveTo = e.EffectiveFrom.Date.AddDays(-1);
                AddEvent(o, "Superseded", approvedBy, $"Replaced by v{e.Version} ({e.Name}) from {e.EffectiveFrom:dd-MMM-yyyy}");
            }

            e.PolicyStatus = CtcPolicyStatus.Approved;
            e.EffectiveTo = null;
            e.ApprovedBy = approvedBy; e.ApprovedOn = DateTime.UtcNow;
            e.ApprovalRemarks = string.IsNullOrWhiteSpace(remarks) ? null : remarks.Trim();
            AddEvent(e, "Approved", approvedBy, e.ApprovalRemarks);
            await _context.SaveChangesAsync();
        }

        public async Task RejectPolicyAsync(string id, string? userId, string? remarks)
        {
            var e = await GetPolicyAsync(id);
            if (e.PolicyStatus != CtcPolicyStatus.Pending)
                throw new InvalidOperationException("Only a policy submitted for approval can be rejected.");
            if (string.IsNullOrWhiteSpace(remarks))
                throw new InvalidOperationException("Rejection remarks are required.");

            e.PolicyStatus = CtcPolicyStatus.Rejected;
            e.RejectedBy = userId; e.RejectedOn = DateTime.UtcNow;
            e.ApprovalRemarks = remarks.Trim();
            AddEvent(e, "Rejected", userId, e.ApprovalRemarks);
            await _context.SaveChangesAsync();
        }

        public async Task DeactivatePolicyAsync(string id, string? userId, string? remarks)
        {
            var e = await GetPolicyAsync(id);
            if (e.PolicyStatus != CtcPolicyStatus.Approved)
                throw new InvalidOperationException("Only an approved policy can be deactivated.");

            var today = DateTime.Today;
            e.PolicyStatus = CtcPolicyStatus.Retired;
            if (!e.EffectiveTo.HasValue || e.EffectiveTo.Value.Date > today) e.EffectiveTo = today;
            e.ModifiedBy = userId; e.ModifiedOn = DateTime.UtcNow;
            AddEvent(e, "Deactivated", userId, string.IsNullOrWhiteSpace(remarks) ? null : remarks.Trim());
            await _context.SaveChangesAsync();
        }

        /// <summary>Soft delete. Any policy (any status) that no salary structure was saved with can be deleted.</summary>
        public async Task DeletePolicyAsync(string id, string? userId, string? remarks)
        {
            var e = await GetPolicyAsync(id);
            if (await _context.CtcSalaryStructures.AnyAsync(s => !s.IsDeleted && s.PolicyId == id))
                throw new InvalidOperationException("This policy is used by saved salary structures and cannot be deleted. Deactivate it instead.");
            if (string.IsNullOrWhiteSpace(remarks))
                throw new InvalidOperationException("Remarks are required to delete a policy.");

            AddEvent(e, "Deleted", userId, remarks.Trim());
            _context.CtcSalaryPolicies.Remove(e);   // soft delete (global filter + SoftDeleteProcessor)
            await _context.SaveChangesAsync();
        }

        public async Task<CtcPolicySaveResult> DuplicatePolicyAsync(string id, string? userId)
        {
            var src = await GetPolicyAsync(id);
            var copy = ToDto(src, new Dictionary<string, string>());
            copy.Id = null;
            copy.Name = ((src.Name ?? "").Length > 135 ? src.Name![..135] : (src.Name ?? "")) + " (Copy)";
            copy.EffectiveFrom = DateTime.Today;
            copy.TenantId = src.TenantId; copy.CreatedBy = userId;

            var r = await SavePolicyAsync(copy);
            var created = await _context.CtcSalaryPolicies.FirstAsync(x => x.Id == r.Id);
            created.RevisionOfId = src.Id;
            await _context.SaveChangesAsync();
            return r;
        }

        private async Task<CtcSalaryPolicy> GetPolicyAsync(string id)
            => await _context.CtcSalaryPolicies.FirstOrDefaultAsync(x => x.Id == id && !x.IsDeleted)
               ?? throw new InvalidOperationException("Policy not found.");

        #endregion

        #region PT rules

        public async Task<List<CtcStateOption>> GetStatesAsync()
            => await _context.States.OrderBy(s => s.Name)
                .Select(s => new CtcStateOption { Value = s.Id, Text = s.Name }).ToListAsync();

        /// <summary>Lists the state-wise PT master (one row per slab). The legacy flat table is no longer read.</summary>
        public async Task<List<CtcProfessionalTaxRuleDto>> GetPtRulesAsync()
        {
            var rules = await _context.ProfessionalTaxStateRules.AsNoTracking().Include(r => r.Slabs)
                .Where(x => !x.IsDeleted).OrderBy(x => x.StateId).ThenByDescending(x => x.EffectiveFrom).ToListAsync();
            var states = await _context.States.ToDictionaryAsync(s => s.Id, s => s.Name);
            var list = new List<CtcProfessionalTaxRuleDto>();
            foreach (var r in rules)
                foreach (var sl in r.Slabs.Where(x => !x.IsDeleted).OrderBy(x => x.MinimumSalary))
                    list.Add(new CtcProfessionalTaxRuleDto
                    {
                        Id = sl.Id, StateId = r.StateId,
                        StateName = states.TryGetValue(r.StateId, out var n) ? n : r.StateId,
                        MonthlyAmount = sl.TaxAmount, EffectiveFrom = r.EffectiveFrom,
                        Remarks = $"{r.RuleName} v{r.Version}{(r.EffectiveTo.HasValue ? " (to " + r.EffectiveTo.Value.ToString("dd-MMM-yyyy") + ")" : "")} - {ProfessionalTaxEvaluator.Describe(sl)}"
                    });
            return list;
        }

        /// <summary>Quick add: a flat, all-salary monthly rule for a state (new version; the previous one is closed the day before).
        /// Slab / gender / half-yearly rules are maintained in ProfessionalTaxSlabs (see docs/CtcSalary/06-ProfessionalTax-StateWise.sql).</summary>
        public async Task<string> SavePtRuleAsync(CtcProfessionalTaxRuleDto d)
        {
            if (string.IsNullOrWhiteSpace(d.StateId)) throw new InvalidOperationException("State is required.");
            if (d.MonthlyAmount < 0) throw new InvalidOperationException("Professional Tax cannot be negative.");
            var from = d.EffectiveFrom.Date;
            var existing = await _context.ProfessionalTaxStateRules
                .Where(x => !x.IsDeleted && x.StateId == d.StateId && x.TenantId == d.TenantId).ToListAsync();
            if (existing.Any(x => x.EffectiveFrom.Date == from))
                throw new InvalidOperationException("A Professional Tax rule already exists for this state with the same effective date.");
            foreach (var prev in existing.Where(x => x.IsActive && x.EffectiveFrom.Date < from && (x.EffectiveTo == null || x.EffectiveTo >= from)))
                prev.EffectiveTo = from.AddDays(-1);

            var stateInfo = await _context.States.Where(s => s.Id == d.StateId).Select(s => new { s.Name, s.Code }).FirstOrDefaultAsync();
            var rule = new ProfessionalTaxStateRule
            {
                Id = IDManager.GetNewId(new ProfessionalTaxStateRule()),
                StateId = d.StateId, StateCode = stateInfo?.Code,
                RuleName = (stateInfo?.Name ?? "State") + " flat PT",
                EffectiveFrom = from, Version = existing.Count == 0 ? 1 : existing.Max(x => x.Version) + 1,
                SalaryBasis = "Gross", Source = d.Remarks,
                TenantId = d.TenantId, CreatedBy = d.CreatedBy
            };
            await _context.ProfessionalTaxStateRules.AddAsync(rule);
            await _context.ProfessionalTaxSlabs.AddAsync(new ProfessionalTaxSlab
            {
                Id = IDManager.GetNewId(new ProfessionalTaxSlab()), RuleId = rule.Id,
                MinimumSalary = 0m, MaximumSalary = null, ApplicableGender = null, TaxAmount = d.MonthlyAmount,
                CollectionFrequency = PtFrequencies.Monthly, TenantId = d.TenantId, CreatedBy = d.CreatedBy
            });
            await _context.SaveChangesAsync();
            return rule.Id;
        }

        #endregion

        #region Mapping

        private static CtcPolicySettings ToSettings(CtcSalaryPolicy p) => new()
        {
            PolicyId = p.Id, Version = p.Version,
            BasicMethod = p.BasicMethod, BasicPercent = p.BasicPercent, BasicFixedMonthly = p.BasicFixedMonthly,
            HraMethod = p.HraMethod, HraPercent = p.HraPercent, HraFixedMonthly = p.HraFixedMonthly,
            TransportMonthly = p.TransportMonthly, MedicalMonthly = p.MedicalMonthly, SpecialMonthly = p.SpecialMonthly,
            PfEnabled = p.PfEnabled, PfBasicCeiling = p.PfBasicCeiling,
            EmployeePfRate = p.EmployeePfRate, EmployerPfRate = p.EmployerPfRate,
            EmployeePfMax = p.EmployeePfMax, EmployerPfMax = p.EmployerPfMax,
            EsiEnabled = p.EsiEnabled, EmployeeEsiRate = p.EmployeeEsiRate, EmployerEsiRate = p.EmployerEsiRate,
            EsiGrossLimit = p.EsiGrossLimit, PreferEsiAtBoundary = p.PreferEsiAtBoundary, EmployerPtInCtc = p.EmployerPtInCtc,
            GratuityRate = p.GratuityRate, OtherEmployerBenefitsMonthly = p.OtherEmployerBenefitsMonthly,
            AllowNegativeOtherAllowance = p.AllowNegativeOtherAllowance, RoundingTolerance = p.RoundingTolerance
        };

        private static CtcPolicySettings ToSettings(CtcSalaryPolicyDto p) => new()
        {
            PolicyId = p.Id, Version = p.Version,
            BasicMethod = p.BasicMethod, BasicPercent = p.BasicPercent, BasicFixedMonthly = p.BasicFixedMonthly,
            HraMethod = p.HraMethod, HraPercent = p.HraPercent, HraFixedMonthly = p.HraFixedMonthly,
            TransportMonthly = p.TransportMonthly, MedicalMonthly = p.MedicalMonthly, SpecialMonthly = p.SpecialMonthly,
            PfEnabled = p.PfEnabled, PfBasicCeiling = p.PfBasicCeiling,
            EmployeePfRate = p.EmployeePfRate, EmployerPfRate = p.EmployerPfRate,
            EmployeePfMax = p.EmployeePfMax, EmployerPfMax = p.EmployerPfMax,
            EsiEnabled = p.EsiEnabled, EmployeeEsiRate = p.EmployeeEsiRate, EmployerEsiRate = p.EmployerEsiRate,
            EsiGrossLimit = p.EsiGrossLimit, PreferEsiAtBoundary = p.PreferEsiAtBoundary, EmployerPtInCtc = p.EmployerPtInCtc,
            GratuityRate = p.GratuityRate, OtherEmployerBenefitsMonthly = p.OtherEmployerBenefitsMonthly,
            AllowNegativeOtherAllowance = p.AllowNegativeOtherAllowance, RoundingTolerance = p.RoundingTolerance
        };

        private static CtcSalaryPolicyDto ToDto(CtcSalaryPolicy p, Dictionary<string, string> names) => new()
        {
            Id = p.Id, Name = p.Name, Version = p.Version, PolicyStatus = p.PolicyStatus,
            PolicyCode = p.PolicyCode, Description = p.Description, RevisionOfId = p.RevisionOfId,
            EffectiveFrom = p.EffectiveFrom, EffectiveTo = p.EffectiveTo,
            SubmittedBy = p.SubmittedBy, SubmittedOn = p.SubmittedOn,
            ApprovedBy = p.ApprovedBy, ApprovedOn = p.ApprovedOn,
            RejectedBy = p.RejectedBy, RejectedOn = p.RejectedOn,
            ApprovalRemarks = p.ApprovalRemarks, TdsMethod = p.TdsMethod,
            CreatedBy = p.CreatedBy, CreatedOn = p.CreatedOn, ModifiedBy = p.ModifiedBy, ModifiedOn = p.ModifiedOn,
            CreatedByName = Nm(names, p.CreatedBy), ModifiedByName = Nm(names, p.ModifiedBy),
            SubmittedByName = Nm(names, p.SubmittedBy), ApprovedByName = Nm(names, p.ApprovedBy),
            RejectedByName = Nm(names, p.RejectedBy),
            StatusText = StatusText(p),
            BasicMethod = p.BasicMethod, BasicPercent = p.BasicPercent, BasicFixedMonthly = p.BasicFixedMonthly,
            HraMethod = p.HraMethod, HraPercent = p.HraPercent, HraFixedMonthly = p.HraFixedMonthly,
            TransportMonthly = p.TransportMonthly, MedicalMonthly = p.MedicalMonthly, SpecialMonthly = p.SpecialMonthly,
            PfEnabled = p.PfEnabled, PfBasicCeiling = p.PfBasicCeiling,
            EmployeePfRate = p.EmployeePfRate, EmployerPfRate = p.EmployerPfRate,
            EmployeePfMax = p.EmployeePfMax, EmployerPfMax = p.EmployerPfMax,
            EsiEnabled = p.EsiEnabled, EmployeeEsiRate = p.EmployeeEsiRate, EmployerEsiRate = p.EmployerEsiRate,
            EsiGrossLimit = p.EsiGrossLimit, PreferEsiAtBoundary = p.PreferEsiAtBoundary, EmployerPtInCtc = p.EmployerPtInCtc,
            PtMethod = p.PtMethod, FixedPtMonthly = p.FixedPtMonthly,
            GratuityRate = p.GratuityRate, OtherEmployerBenefitsMonthly = p.OtherEmployerBenefitsMonthly,
            AllowNegativeOtherAllowance = p.AllowNegativeOtherAllowance, RoundingTolerance = p.RoundingTolerance
        };

        #endregion
    }
}
