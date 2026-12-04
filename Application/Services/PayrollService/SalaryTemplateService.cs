using System.Text.Json;
using System.Text.RegularExpressions;
using Application.DTOs.Payroll;
using Application.Interfaces.Payroll;
using Domain.Entities;
using Infrastructure;
using Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using static Domain.Enums.EnumExtensions;

namespace Application.Services.PayrollService
{
    // Reusable salary "master" (a.k.a. Salary Structure) - multiple
    // structures, lifecycle (Draft/Active/Inactive/Archived), versioning,
    // duplicate, payroll-safe delete, and bulk employee assignment.
    //
    // Relationship to SalaryStructure (the per-employee assignment record):
    // applying a structure COPIES its lines into a new dated SalaryStructure
    // (see Domain/Entities/SalaryTemplate.cs). Editing/deactivating/deleting
    // a structure therefore never changes any existing assignment, payroll
    // or payslip.
    public class SalaryTemplateService : ISalaryTemplateService
    {
        private readonly ApplicationDbContext _context;

        private static readonly Regex CodePattern = new(@"^[A-Z0-9][A-Z0-9_\-]{1,49}$", RegexOptions.Compiled);

        public SalaryTemplateService(ApplicationDbContext context)
        {
            _context = context;
        }

        #region Helpers

        private IQueryable<SalaryTemplate> TenantScope(string? tenantId) =>
            string.IsNullOrEmpty(tenantId)
                ? _context.SalaryTemplates
                : _context.SalaryTemplates.Where(x => x.TenantId == tenantId);

        private static string? Clean(string? v) => string.IsNullOrWhiteSpace(v) ? null : v.Trim();

        private void AddAudit(string templateId, string action, string? details, string? userId, string? tenantId)
        {
            if (details != null && details.Length > 1000) details = details.Substring(0, 1000);

            _context.SalaryTemplateAuditLogs.Add(new SalaryTemplateAuditLog
            {
                Id = IDManager.GetNewId(new SalaryTemplateAuditLog()),
                SalaryTemplateId = templateId,
                Action = action,
                Details = details,
                PerformedBy = userId,
                PerformedOn = DateTime.UtcNow,
                TenantId = tenantId,
                CreatedBy = userId ?? "system"
            });
        }

        private static string Snapshot(SalaryTemplate t) => JsonSerializer.Serialize(new
        {
            t.Code,
            t.Name,
            t.Description,
            t.SalaryType,
            t.DepartmentId,
            t.CtcSalaryPolicyId,
            t.EffectiveFrom,
            t.EffectiveTo,
            t.Status,
            t.Version,
            t.AllowEmployeeOverride,
            Lines = (t.Details ?? new List<SalaryTemplateDetail>())
                .Where(d => !d.IsDeleted)
                .Select(d => new { d.SalaryComponentId, d.Amount, d.CalculationType })
                .ToList()
        });

        private void AddVersionSnapshot(SalaryTemplate t, string? remarks, string? userId)
        {
            _context.SalaryTemplateVersions.Add(new SalaryTemplateVersion
            {
                Id = IDManager.GetNewId(new SalaryTemplateVersion()),
                SalaryTemplateId = t.Id,
                Version = t.Version,
                SnapshotJson = Snapshot(t),
                ChangeRemarks = remarks,
                TenantId = t.TenantId,
                CreatedBy = userId ?? "system"
            });
        }

        private async Task<string> NextCodeAsync(string? tenantId)
        {
            var codes = await TenantScope(tenantId)
                .Where(x => !x.IsDeleted && x.Code != null && x.Code.StartsWith("SS-"))
                .Select(x => x.Code!)
                .ToListAsync();

            int max = 0;
            foreach (var c in codes)
                if (int.TryParse(c.Substring(3), out var n) && n > max) max = n;

            return $"SS-{max + 1:D4}";
        }

        private static string FriendlyDbError(Exception ex)
        {
            var msg = ex.InnerException?.Message ?? ex.Message;
            if (msg.Contains("UX_SalaryTemplates", StringComparison.OrdinalIgnoreCase)
                || msg.Contains("duplicate key", StringComparison.OrdinalIgnoreCase))
                return "A salary structure with this Structure Code already exists.";
            if (msg.Contains("Invalid column name", StringComparison.OrdinalIgnoreCase))
                return "The database has not been upgraded yet. Run docs/SalaryStructure/07-SalaryStructure-MultiStructure.sql first.";
            return msg;
        }

        #endregion

        #region Get All / Summary

        public async Task<List<SalaryTemplateListDto>> GetAllAsync()
        {
            var templates = await _context.SalaryTemplates
                .AsNoTracking()
                .Where(x => !x.IsDeleted)
                .OrderBy(x => x.Name)
                .Select(x => new
                {
                    x.Id,
                    x.Code,
                    x.Name,
                    x.Description,
                    x.SalaryType,
                    x.DepartmentId,
                    DepartmentName = x.Department != null ? x.Department.Name : null,
                    x.Status,
                    x.Version,
                    x.EffectiveFrom,
                    x.EffectiveTo,
                    x.IsActive,
                    Lines = x.Details.Where(d => !d.IsDeleted).Select(d => new
                    {
                        d.Amount,
                        Type = (int)d.SalaryComponent.ComponentType
                    }).ToList()
                })
                .ToListAsync();

            // Distinct EMPLOYEE count (not row count) sourced from each
            // template - a template applied to the same employee twice
            // (e.g. a later raise using the same template) counts that
            // employee once here.
            var employeeCounts = await _context.SalaryStructures
                .AsNoTracking()
                .Where(x => !x.IsDeleted && x.SourceTemplateId != null)
                .Select(x => new { x.SourceTemplateId, x.EmployeeId })
                .Distinct()
                .GroupBy(x => x.SourceTemplateId)
                .Select(g => new { TemplateId = g.Key, Count = g.Count() })
                .ToDictionaryAsync(x => x.TemplateId!, x => x.Count);

            return templates.Select(x => new SalaryTemplateListDto
            {
                Id = x.Id,
                Code = x.Code,
                Name = x.Name,
                Description = x.Description,
                SalaryType = x.SalaryType,
                DepartmentId = x.DepartmentId,
                DepartmentName = x.DepartmentName,
                Status = x.Status,
                Version = x.Version,
                EffectiveFrom = x.EffectiveFrom,
                EffectiveTo = x.EffectiveTo,
                IsActive = x.IsActive,
                ComponentCount = x.Lines.Count,
                GrossSalary = x.Lines.Where(l => l.Type == (int)SalaryComponentType.Earning).Sum(l => l.Amount),
                EmployeeCount = employeeCounts.TryGetValue(x.Id, out var c) ? c : 0
            }).ToList();
        }

        public async Task<SalaryTemplateSummaryDto> GetSummaryAsync()
        {
            var statuses = await _context.SalaryTemplates
                .AsNoTracking()
                .Where(x => !x.IsDeleted)
                .Select(x => x.Status)
                .ToListAsync();

            var today = DateTime.Today;

            var assigned = await _context.SalaryStructures
                .AsNoTracking()
                .Where(x => !x.IsDeleted && x.SourceTemplateId != null
                            && (x.EffectiveTo == null || x.EffectiveTo >= today))
                .Select(x => x.EmployeeId)
                .Distinct()
                .CountAsync();

            return new SalaryTemplateSummaryDto
            {
                Total = statuses.Count,
                Active = statuses.Count(s => s == SalaryTemplateStatuses.Active),
                Draft = statuses.Count(s => s == SalaryTemplateStatuses.Draft),
                Inactive = statuses.Count(s => s == SalaryTemplateStatuses.Inactive || s == SalaryTemplateStatuses.Archived),
                AssignedEmployees = assigned
            };
        }

        #endregion

        #region Get By Id

        public async Task<SalaryTemplateDto?> GetByIdAsync(string id)
        {
            var entity = await _context.SalaryTemplates
                .AsNoTracking()
                .Include(x => x.Department)
                .Include(x => x.CtcSalaryPolicy)
                .Include(x => x.Details)
                    .ThenInclude(d => d.SalaryComponent)
                .FirstOrDefaultAsync(x => x.Id == id && !x.IsDeleted);

            if (entity == null)
                return null;

            var dto = new SalaryTemplateDto
            {
                Id = entity.Id,
                Code = entity.Code,
                Name = entity.Name,
                Description = entity.Description,
                SalaryType = entity.SalaryType,
                DepartmentId = entity.DepartmentId,
                DepartmentName = entity.Department?.Name,
                CtcSalaryPolicyId = entity.CtcSalaryPolicyId,
                CtcSalaryPolicyName = entity.CtcSalaryPolicy?.Name,
                EffectiveFrom = entity.EffectiveFrom,
                EffectiveTo = entity.EffectiveTo,
                Status = entity.Status,
                IsActive = entity.IsActive,
                Version = entity.Version,
                AllowEmployeeOverride = entity.AllowEmployeeOverride,
                TenantId = entity.TenantId,
                CreatedBy = entity.CreatedBy,
                ModifiedBy = entity.ModifiedBy,
                ModifiedOn = entity.ModifiedOn,
                Details = entity.Details.Where(d => !d.IsDeleted).Select(d => new SalaryTemplateLineDto
                {
                    Id = d.Id,
                    SalaryComponentId = d.SalaryComponentId,
                    SalaryComponentName = d.SalaryComponent != null ? d.SalaryComponent.Name : "",
                    ComponentType = d.SalaryComponent != null ? (int)d.SalaryComponent.ComponentType : 0,
                    Amount = d.Amount,
                    CalculationType = d.CalculationType
                }).ToList()
            };

            dto.TotalEarnings = dto.Details.Where(l => l.ComponentType == (int)SalaryComponentType.Earning).Sum(l => l.Amount);
            dto.TotalDeductions = dto.Details.Where(l => l.ComponentType == (int)SalaryComponentType.Deduction).Sum(l => l.Amount);
            dto.GrossSalary = dto.TotalEarnings;

            dto.EmployeeCount = await _context.SalaryStructures
                .AsNoTracking()
                .Where(x => !x.IsDeleted && x.SourceTemplateId == id)
                .Select(x => x.EmployeeId)
                .Distinct()
                .CountAsync();

            return dto;
        }

        #endregion

        #region Validation

        private async Task<string?> ValidateAsync(SalaryTemplateDto dto, string? excludeId)
        {
            if (string.IsNullOrWhiteSpace(dto.Name))
                return "Structure Name is required.";

            if (string.IsNullOrWhiteSpace(dto.Code) || !CodePattern.IsMatch(dto.Code))
                return "Structure Code may contain letters, digits, '-' and '_' (2 to 50 characters).";

            var codeExists = await TenantScope(dto.TenantId)
                .AnyAsync(x => !x.IsDeleted && x.Id != excludeId && x.Code == dto.Code);

            if (codeExists)
                return $"Structure Code '{dto.Code}' is already used by another salary structure. Structure Code must be unique.";

            if (!SalaryTemplateTypes.All.Contains(dto.SalaryType))
                return "Please select a valid Salary Type.";

            if (dto.SalaryType == SalaryTemplateTypes.Department && string.IsNullOrWhiteSpace(dto.DepartmentId))
                return "Please select a Department for a department-specific structure.";

            if (!string.IsNullOrWhiteSpace(dto.DepartmentId))
            {
                var deptOk = await _context.Departments.AnyAsync(d => d.Id == dto.DepartmentId && !d.IsDeleted);
                if (!deptOk) return "Selected Department was not found.";
            }

            if (!string.IsNullOrWhiteSpace(dto.CtcSalaryPolicyId))
            {
                var policyOk = await _context.CtcSalaryPolicies.AnyAsync(p => p.Id == dto.CtcSalaryPolicyId && !p.IsDeleted);
                if (!policyOk) return "Selected CTC Policy was not found.";
            }

            if (dto.EffectiveTo.HasValue && dto.EffectiveTo.Value.Date < dto.EffectiveFrom.Date)
                return "Effective To cannot be earlier than Effective From.";

            // Names only have to be distinct inside the same type/department
            // (several departments may each have a "Staff" structure); Code
            // is the one globally unique identifier.
            var deptId = Clean(dto.DepartmentId);
            var lowerName = dto.Name.Trim().ToLower();
            var nameExists = await TenantScope(dto.TenantId)
                .AnyAsync(x => !x.IsDeleted && x.Id != excludeId
                    && x.Name.ToLower() == lowerName
                    && x.SalaryType == dto.SalaryType
                    && x.DepartmentId == deptId);

            if (nameExists)
                return $"A salary structure named '{dto.Name.Trim()}' already exists for this Salary Type / Department. Use a different name.";

            var lines = (dto.Details ?? new List<SalaryTemplateLineDto>())
                .Where(l => !string.IsNullOrEmpty(l.SalaryComponentId))
                .ToList();

            if (!lines.Any())
                return "Please add at least one salary component.";

            if (lines.Any(l => l.Amount < 0))
                return "Amount cannot be negative.";

            if (lines.GroupBy(l => l.SalaryComponentId).Any(g => g.Count() > 1))
                return "Each salary component may only appear once in a structure.";

            return null;
        }

        #endregion

        #region Create

        public async Task<string> CreateAsync(SalaryTemplateDto dto, bool canApprove)
        {
            dto.Code = Clean(dto.Code)?.ToUpperInvariant() ?? await NextCodeAsync(dto.TenantId);
            dto.SalaryType = Clean(dto.SalaryType) ?? SalaryTemplateTypes.Custom;

            var error = await ValidateAsync(dto, excludeId: null);
            if (error != null)
                return $"ERROR:{error}";

            try
            {
                var makeActive = canApprove && string.Equals(dto.Status, SalaryTemplateStatuses.Active, StringComparison.OrdinalIgnoreCase);

                var template = new SalaryTemplate
                {
                    Id = IDManager.GetNewId(new SalaryTemplate()),
                    Code = dto.Code,
                    Name = dto.Name.Trim(),
                    Description = Clean(dto.Description),
                    SalaryType = dto.SalaryType,
                    DepartmentId = Clean(dto.DepartmentId),
                    CtcSalaryPolicyId = Clean(dto.CtcSalaryPolicyId),
                    EffectiveFrom = dto.EffectiveFrom,
                    EffectiveTo = dto.EffectiveTo,
                    Status = makeActive ? SalaryTemplateStatuses.Active : SalaryTemplateStatuses.Draft,
                    IsActive = makeActive,
                    Version = 1,
                    AllowEmployeeOverride = dto.AllowEmployeeOverride,
                    ApprovedBy = makeActive ? dto.CreatedBy : null,
                    ApprovedOn = makeActive ? DateTime.UtcNow : null,
                    TenantId = dto.TenantId,
                    CreatedBy = dto.CreatedBy
                };

                _context.SalaryTemplates.Add(template);

                foreach (var line in dto.Details.Where(l => !string.IsNullOrEmpty(l.SalaryComponentId)))
                {
                    _context.SalaryTemplateDetails.Add(new SalaryTemplateDetail
                    {
                        Id = IDManager.GetNewId(new SalaryTemplateDetail()),
                        SalaryTemplateId = template.Id,
                        SalaryComponentId = line.SalaryComponentId,
                        Amount = line.Amount,
                        CalculationType = line.CalculationType <= 0 ? 1 : line.CalculationType,
                        TenantId = dto.TenantId,
                        CreatedBy = dto.CreatedBy
                    });
                }

                AddAudit(template.Id, "Created", $"{template.Code} - {template.Name} created as {template.Status}.", dto.CreatedBy, dto.TenantId);

                await _context.SaveChangesAsync();
                return template.Id;
            }
            catch (Exception ex)
            {
                return $"ERROR:{FriendlyDbError(ex)}";
            }
        }

        #endregion

        #region Update (versioned)

        public async Task<string> UpdateAsync(string id, SalaryTemplateDto dto, bool canApprove)
        {
            try
            {
                var template = await _context.SalaryTemplates
                    .Include(x => x.Details)
                    .FirstOrDefaultAsync(x => x.Id == id && !x.IsDeleted);

                if (template == null)
                    return "ERROR:Salary Structure not found.";

                if (template.Status == SalaryTemplateStatuses.Archived)
                    return "ERROR:An archived salary structure cannot be edited. Activate it first, or duplicate it.";

                dto.TenantId ??= template.TenantId;
                dto.Code = Clean(dto.Code)?.ToUpperInvariant() ?? template.Code ?? await NextCodeAsync(dto.TenantId);
                dto.SalaryType = Clean(dto.SalaryType) ?? SalaryTemplateTypes.Custom;

                var error = await ValidateAsync(dto, excludeId: id);
                if (error != null)
                    return $"ERROR:{error}";

                // Keep the state being replaced so the edit is reversible
                // and auditable. Assignments already copied from this
                // structure are not touched.
                var oldVersion = template.Version;
                AddVersionSnapshot(template, Clean(dto.ChangeRemarks), dto.ModifiedBy);

                template.Code = dto.Code;
                template.Name = dto.Name.Trim();
                template.Description = Clean(dto.Description);
                template.SalaryType = dto.SalaryType;
                template.DepartmentId = Clean(dto.DepartmentId);
                template.CtcSalaryPolicyId = Clean(dto.CtcSalaryPolicyId);
                template.EffectiveFrom = dto.EffectiveFrom;
                template.EffectiveTo = dto.EffectiveTo;
                template.AllowEmployeeOverride = dto.AllowEmployeeOverride;
                template.Version = oldVersion + 1;
                template.ModifiedBy = dto.ModifiedBy;
                template.ModifiedOn = dto.ModifiedOn ?? DateTime.UtcNow;

                // Status can only be moved here by an approver, and never to
                // Archived (that has its own action).
                if (canApprove
                    && !string.IsNullOrWhiteSpace(dto.Status)
                    && dto.Status != template.Status
                    && (dto.Status == SalaryTemplateStatuses.Draft
                        || dto.Status == SalaryTemplateStatuses.Active
                        || dto.Status == SalaryTemplateStatuses.Inactive))
                {
                    template.Status = dto.Status;
                    if (dto.Status == SalaryTemplateStatuses.Active)
                    {
                        template.ApprovedBy = dto.ModifiedBy;
                        template.ApprovedOn = DateTime.UtcNow;
                    }
                }

                template.IsActive = template.Status == SalaryTemplateStatuses.Active;

                // Replace detail lines - this only changes the TEMPLATE.
                _context.SalaryTemplateDetails.RemoveRange(template.Details.Where(d => !d.IsDeleted).ToList());

                foreach (var line in dto.Details.Where(l => !string.IsNullOrEmpty(l.SalaryComponentId)))
                {
                    _context.SalaryTemplateDetails.Add(new SalaryTemplateDetail
                    {
                        Id = IDManager.GetNewId(new SalaryTemplateDetail()),
                        SalaryTemplateId = template.Id,
                        SalaryComponentId = line.SalaryComponentId,
                        Amount = line.Amount,
                        CalculationType = line.CalculationType <= 0 ? 1 : line.CalculationType,
                        TenantId = template.TenantId,
                        CreatedBy = dto.ModifiedBy ?? dto.CreatedBy
                    });
                }

                AddAudit(template.Id, "Edited",
                    $"v{oldVersion} -> v{template.Version}. {Clean(dto.ChangeRemarks)}".Trim(),
                    dto.ModifiedBy, template.TenantId);

                await _context.SaveChangesAsync();
                return template.Id;
            }
            catch (Exception ex)
            {
                return $"ERROR:{FriendlyDbError(ex)}";
            }
        }

        #endregion

        #region Duplicate

        public async Task<string> DuplicateAsync(string id, string? userId, string? tenantId)
        {
            try
            {
                var src = await _context.SalaryTemplates
                    .AsNoTracking()
                    .Include(x => x.Details)
                    .FirstOrDefaultAsync(x => x.Id == id && !x.IsDeleted);

                if (src == null)
                    return "ERROR:Salary Structure not found.";

                var tenant = src.TenantId ?? tenantId;

                var baseCode = ((src.Code ?? "SS") + "-COPY");
                if (baseCode.Length > 45) baseCode = baseCode.Substring(0, 45);
                var code = baseCode;
                for (int n = 2; await TenantScope(tenant).AnyAsync(x => !x.IsDeleted && x.Code == code); n++)
                    code = $"{baseCode}{n}";

                var baseName = $"{src.Name} (Copy)";
                if (baseName.Length > 140) baseName = baseName.Substring(0, 140);
                var name = baseName;
                for (int n = 2; await TenantScope(tenant).AnyAsync(x => !x.IsDeleted
                        && x.Name.ToLower() == name.ToLower()
                        && x.SalaryType == src.SalaryType && x.DepartmentId == src.DepartmentId); n++)
                    name = $"{baseName} {n}";

                var copy = new SalaryTemplate
                {
                    Id = IDManager.GetNewId(new SalaryTemplate()),
                    Code = code,
                    Name = name,
                    Description = src.Description,
                    SalaryType = src.SalaryType,
                    DepartmentId = src.DepartmentId,
                    CtcSalaryPolicyId = src.CtcSalaryPolicyId,
                    EffectiveFrom = DateTime.Today,
                    EffectiveTo = null,
                    Status = SalaryTemplateStatuses.Draft,
                    IsActive = false,
                    Version = 1,
                    AllowEmployeeOverride = src.AllowEmployeeOverride,
                    TenantId = tenant,
                    CreatedBy = userId ?? "system"
                };

                _context.SalaryTemplates.Add(copy);

                foreach (var d in src.Details.Where(d => !d.IsDeleted))
                {
                    _context.SalaryTemplateDetails.Add(new SalaryTemplateDetail
                    {
                        Id = IDManager.GetNewId(new SalaryTemplateDetail()),
                        SalaryTemplateId = copy.Id,
                        SalaryComponentId = d.SalaryComponentId,
                        Amount = d.Amount,
                        CalculationType = d.CalculationType,
                        TenantId = tenant,
                        CreatedBy = userId ?? "system"
                    });
                }

                AddAudit(copy.Id, "Duplicated", $"Duplicated from {src.Code} - {src.Name} (v{src.Version}).", userId, tenant);
                AddAudit(src.Id, "Duplicated", $"Copied to {copy.Code}.", userId, tenant);

                await _context.SaveChangesAsync();
                return copy.Id;
            }
            catch (Exception ex)
            {
                return $"ERROR:{FriendlyDbError(ex)}";
            }
        }

        #endregion

        #region Activate / Deactivate / Archive

        public async Task<string> ActivateAsync(string id, string? userId, string? remarks)
        {
            try
            {
                var t = await _context.SalaryTemplates.Include(x => x.Details)
                    .FirstOrDefaultAsync(x => x.Id == id && !x.IsDeleted);
                if (t == null) return "Salary Structure not found.";
                if (t.Status == SalaryTemplateStatuses.Active) return "This salary structure is already Active.";

                if (!t.Details.Any(d => !d.IsDeleted))
                    return "A salary structure with no salary components cannot be activated.";

                if (t.EffectiveTo.HasValue && t.EffectiveTo.Value.Date < DateTime.Today)
                    return "Effective To is in the past. Edit the structure and extend Effective To before activating it.";

                var from = t.Status;
                t.Status = SalaryTemplateStatuses.Active;
                t.IsActive = true;
                t.ApprovedBy = userId;
                t.ApprovedOn = DateTime.UtcNow;
                t.ModifiedBy = userId;
                t.ModifiedOn = DateTime.UtcNow;

                AddAudit(t.Id, "Activated", $"{from} -> Active. {Clean(remarks)}".Trim(), userId, t.TenantId);
                await _context.SaveChangesAsync();
                return "";
            }
            catch (Exception ex) { return FriendlyDbError(ex); }
        }

        public Task<string> DeactivateAsync(string id, string? userId, string? remarks) =>
            ChangeStatusAsync(id, SalaryTemplateStatuses.Inactive, "Deactivated", userId, remarks,
                SalaryTemplateStatuses.Active, SalaryTemplateStatuses.Draft);

        public Task<string> ArchiveAsync(string id, string? userId, string? remarks) =>
            ChangeStatusAsync(id, SalaryTemplateStatuses.Archived, "Archived", userId, remarks,
                SalaryTemplateStatuses.Active, SalaryTemplateStatuses.Draft, SalaryTemplateStatuses.Inactive);

        // Existing assignments, payroll and payslips are never touched: the
        // structure just stops being offered for NEW assignments.
        private async Task<string> ChangeStatusAsync(string id, string newStatus, string audit,
            string? userId, string? remarks, params string[] allowedFrom)
        {
            try
            {
                var t = await _context.SalaryTemplates.FirstOrDefaultAsync(x => x.Id == id && !x.IsDeleted);
                if (t == null) return "Salary Structure not found.";

                if (t.Status == newStatus)
                    return $"This salary structure is already {newStatus}.";
                if (!allowedFrom.Contains(t.Status))
                    return $"A {t.Status} salary structure cannot be {audit.ToLower()}.";

                var from = t.Status;
                t.Status = newStatus;
                t.IsActive = false;
                t.ModifiedBy = userId;
                t.ModifiedOn = DateTime.UtcNow;

                AddAudit(t.Id, audit, $"{from} -> {newStatus}. {Clean(remarks)}".Trim(), userId, t.TenantId);
                await _context.SaveChangesAsync();
                return "";
            }
            catch (Exception ex) { return FriendlyDbError(ex); }
        }

        #endregion

        #region Delete (dependency-checked, transactional, soft)

        // Builds the facts the delete rules need. Read-only.
        private async Task<SalaryTemplateDeleteCheckDto> BuildDeleteCheckAsync(SalaryTemplate t)
        {
            var assignments = await _context.SalaryStructures
                .AsNoTracking()
                .Where(x => !x.IsDeleted && x.SourceTemplateId == t.Id)
                .Select(x => new { x.EmployeeId, x.EffectiveFrom, x.EffectiveTo })
                .ToListAsync();

            int employees = assignments.Select(a => a.EmployeeId).Distinct().Count();
            int payrollRecords = 0, finalized = 0;

            if (assignments.Count > 0)
            {
                var empIds = assignments.Select(a => a.EmployeeId).Distinct().ToList();

                var payrolls = await _context.Payrolls
                    .AsNoTracking()
                    .Where(p => !p.IsDeleted && empIds.Contains(p.EmployeeId))
                    .Select(p => new { p.EmployeeId, p.SalaryYear, p.SalaryMonth, p.Status })
                    .ToListAsync();

                // A payroll depends on an assignment when its month overlaps
                // the assignment's effective window (conservative: may also
                // count a month a later assignment actually priced).
                var matched = payrolls.Where(p =>
                {
                    var monthStart = new DateTime(p.SalaryYear, p.SalaryMonth, 1);
                    var monthEnd = monthStart.AddMonths(1).AddDays(-1);
                    return assignments.Any(a => a.EmployeeId == p.EmployeeId
                        && monthEnd >= a.EffectiveFrom.Date
                        && (a.EffectiveTo == null || monthStart <= a.EffectiveTo.Value.Date));
                }).ToList();

                payrollRecords = matched.Count;
                finalized = matched.Count(p => !string.Equals(p.Status, "Draft", StringComparison.OrdinalIgnoreCase));
            }

            var check = new SalaryTemplateDeleteCheckDto
            {
                Id = t.Id,
                Name = t.Name,
                Status = t.Status,
                AssignedEmployees = employees,
                PayrollRecords = payrollRecords,
                FinalizedPayrollRecords = finalized,
                CanDeactivate = t.Status != SalaryTemplateStatuses.Archived
            };

            if (assignments.Count > 0 && payrollRecords > 0)
            {
                check.Mode = "PayrollProtected";
                check.CanDelete = false;
                check.Message = $"'{t.Name}' is used by {employees} employee(s) and appears in {payrollRecords} payroll record(s)" +
                    (finalized > 0 ? $" ({finalized} processed/paid)" : "") +
                    ". Its salary history and payroll must be preserved, so it cannot be deleted. Deactivate or archive it instead.";
            }
            else if (assignments.Count > 0)
            {
                check.Mode = "Assigned";
                check.CanDelete = false;
                check.Message = $"'{t.Name}' is assigned to {employees} employee(s). Their salary history is kept, so it cannot be deleted. Deactivate or archive it instead.";
            }
            else if (t.Status == SalaryTemplateStatuses.Draft)
            {
                check.Mode = "Draft";
                check.CanDelete = true;
                check.Message = $"Delete draft salary structure '{t.Name}' and its unused configuration?";
            }
            else
            {
                check.Mode = "ActiveUnassigned";
                check.CanDelete = true;
                check.Message = $"'{t.Name}' ({t.Status}) is not assigned to any employee or payroll. Delete it? The deletion is recorded in the audit history.";
            }

            return check;
        }

        public async Task<SalaryTemplateDeleteCheckDto?> GetDeleteCheckAsync(string id)
        {
            var t = await _context.SalaryTemplates.AsNoTracking()
                .FirstOrDefaultAsync(x => x.Id == id && !x.IsDeleted);
            return t == null ? null : await BuildDeleteCheckAsync(t);
        }

        // Returns "" on success, or a user-facing message when blocked/failed.
        // Dependencies are re-checked INSIDE the transaction so a concurrent
        // assignment cannot slip in between the check and the delete.
        public async Task<string> DeleteAsync(string id, string? userId)
        {
            string result = "";

            try
            {
                var strategy = _context.Database.CreateExecutionStrategy();

                await strategy.ExecuteAsync(async () =>
                {
                    result = "";
                    _context.ChangeTracker.Clear();

                    await using var tx = await _context.Database.BeginTransactionAsync();

                    var t = await _context.SalaryTemplates
                        .Include(x => x.Details)
                        .FirstOrDefaultAsync(x => x.Id == id && !x.IsDeleted);

                    if (t == null)
                    {
                        result = "Salary Structure not found.";
                        return;
                    }

                    var check = await BuildDeleteCheckAsync(t);
                    if (!check.CanDelete)
                    {
                        result = check.Message;
                        return;
                    }

                    var wasDraft = t.Status == SalaryTemplateStatuses.Draft;

                    if (wasDraft)
                    {
                        // Unused draft: its edit snapshots are configuration
                        // noise too.
                        var versions = await _context.SalaryTemplateVersions
                            .Where(v => v.SalaryTemplateId == t.Id && !v.IsDeleted)
                            .ToListAsync();
                        foreach (var v in versions) v.IsDeleted = true;
                    }
                    else
                    {
                        // Keep the final content of a once-active structure.
                        AddVersionSnapshot(t, "Deleted", userId);
                    }

                    foreach (var d in t.Details.Where(d => !d.IsDeleted))
                        d.IsDeleted = true;

                    t.IsDeleted = true;
                    t.IsActive = false;
                    t.ModifiedBy = userId;
                    t.ModifiedOn = DateTime.UtcNow;

                    AddAudit(t.Id, "Deleted", $"{t.Code} - {t.Name} ({check.Mode}) deleted.", userId, t.TenantId);

                    await _context.SaveChangesAsync();
                    await tx.CommitAsync();
                });

                return result;
            }
            catch (Exception ex)
            {
                return FriendlyDbError(ex);
            }
        }

        #endregion

        #region Assign (bulk apply to employees)

        // Applies the structure to every requested employee as of
        // EffectiveFrom, each becoming its own new SalaryStructure +
        // SalaryDetails row (never edits an existing assignment's amounts -
        // that would silently rewrite history/payroll already generated
        // from it). Per-employee outcomes:
        //  - Skipped: an assignment already starts on exactly EffectiveFrom,
        //    or the new Effective To would run into a later assignment.
        //  - Applied: a brand-new dated assignment is created. If the
        //    employee has an earlier assignment still open on EffectiveFrom,
        //    its Effective To is set to the day before (salary revision), so
        //    one employee never has two overlapping assignments.
        // All inserts happen in one transaction: a mid-batch failure rolls
        // back everything from this call.
        public async Task<SalaryTemplateAssignResultDto> AssignAsync(SalaryTemplateAssignDto dto)
        {
            var result = new SalaryTemplateAssignResultDto();

            void Fail(string message) =>
                result.Results.Add(new SalaryTemplateAssignResultLineDto { Success = false, Message = message });

            var template = await _context.SalaryTemplates
                .Include(x => x.Details)
                .FirstOrDefaultAsync(x => x.Id == dto.SalaryTemplateId && !x.IsDeleted);

            if (template == null) { Fail("Salary Structure not found."); return result; }

            if (template.Status != SalaryTemplateStatuses.Active)
            {
                Fail($"'{template.Name}' is {template.Status} and cannot be applied to employees. Activate it first.");
                return result;
            }

            var lines = template.Details.Where(d => !d.IsDeleted).ToList();
            if (!lines.Any()) { Fail($"'{template.Name}' has no salary components and cannot be applied."); return result; }

            var effectiveDate = dto.EffectiveFrom.Date;
            DateTime? effectiveTo = dto.EffectiveTo?.Date;

            if (effectiveTo.HasValue && effectiveTo.Value < effectiveDate)
            {
                Fail("Effective To cannot be earlier than Effective From.");
                return result;
            }

            if (template.EffectiveTo.HasValue && effectiveDate > template.EffectiveTo.Value.Date)
            {
                Fail($"'{template.Name}' expired on {template.EffectiveTo.Value:dd MMM yyyy} and cannot be applied from {effectiveDate:dd MMM yyyy}.");
                return result;
            }

            // Optional employee-specific amounts.
            var overrides = (dto.Overrides ?? new List<SalaryTemplateAmountOverrideDto>())
                .Where(o => !string.IsNullOrWhiteSpace(o.SalaryComponentId))
                .GroupBy(o => o.SalaryComponentId)
                .ToDictionary(g => g.Key, g => g.Last().Amount);

            if (overrides.Count > 0)
            {
                if (!template.AllowEmployeeOverride)
                {
                    Fail($"'{template.Name}' does not allow employee-specific amounts.");
                    return result;
                }
                if (overrides.Values.Any(v => v < 0))
                {
                    Fail("Amount cannot be negative.");
                    return result;
                }
                var known = lines.Select(l => l.SalaryComponentId).ToHashSet();
                if (overrides.Keys.Any(k => !known.Contains(k)))
                {
                    Fail("An amount was supplied for a component that is not part of this structure.");
                    return result;
                }
            }

            var employeeIds = (dto.EmployeeIds ?? new List<string>())
                .Where(id => !string.IsNullOrWhiteSpace(id))
                .Distinct()
                .ToList();

            result.TotalSelected = employeeIds.Count;
            if (!employeeIds.Any()) return result;

            var employees = await _context.Employees
                .AsNoTracking()
                .Where(x => employeeIds.Contains(x.Id) && !x.IsDeleted)
                .Select(x => new { x.Id, Name = x.FirstName + " " + x.LastName })
                .ToDictionaryAsync(x => x.Id, x => x.Name);

            // EnableRetryOnFailure (API/Program.cs) means EF Core requires
            // every manually-started transaction to run inside the execution
            // strategy's own retry wrapper (same pattern as
            // SequenceService.GetNextERPIdAsync).
            var strategy = _context.Database.CreateExecutionStrategy();

            await strategy.ExecuteAsync(async () =>
            {
                // A retried attempt must start from a clean slate.
                result.Results.Clear();
                result.AppliedCount = 0;
                result.SkippedCount = 0;
                _context.ChangeTracker.Clear();

                await using var transaction = await _context.Database.BeginTransactionAsync();

                try
                {
                    // Loaded tracked: the previous assignment's EffectiveTo
                    // may be closed below.
                    var existing = await _context.SalaryStructures
                        .Where(x => !x.IsDeleted && employeeIds.Contains(x.EmployeeId))
                        .ToListAsync();

                    var existingByEmployee = existing
                        .GroupBy(x => x.EmployeeId)
                        .ToDictionary(g => g.Key, g => g.OrderBy(x => x.EffectiveFrom).ToList());

                    // Heads-up only: payroll already generated on/after this date.
                    var payrollMonths = await _context.Payrolls
                        .AsNoTracking()
                        .Where(p => !p.IsDeleted && employeeIds.Contains(p.EmployeeId))
                        .Select(p => new { p.EmployeeId, p.SalaryYear, p.SalaryMonth })
                        .ToListAsync();

                    foreach (var employeeId in employeeIds)
                    {
                        var employeeName = employees.TryGetValue(employeeId, out var n) ? n : employeeId;

                        void Skip(string why)
                        {
                            result.Results.Add(new SalaryTemplateAssignResultLineDto
                            {
                                EmployeeId = employeeId, EmployeeName = employeeName, Success = false, Message = why
                            });
                            result.SkippedCount++;
                        }

                        if (!employees.ContainsKey(employeeId)) { Skip("Employee not found - skipped."); continue; }

                        existingByEmployee.TryGetValue(employeeId, out var history);
                        history ??= new List<SalaryStructure>();

                        if (history.Any(h => h.EffectiveFrom.Date == effectiveDate))
                        {
                            Skip($"Already has a salary assignment effective {effectiveDate:dd MMM yyyy} - skipped.");
                            continue;
                        }

                        var next = history.FirstOrDefault(h => h.EffectiveFrom.Date > effectiveDate);
                        var prev = history.LastOrDefault(h => h.EffectiveFrom.Date < effectiveDate);

                        var newTo = effectiveTo;
                        if (next != null)
                        {
                            if (newTo.HasValue && newTo.Value >= next.EffectiveFrom.Date)
                            {
                                Skip($"Effective To overlaps the assignment starting {next.EffectiveFrom:dd MMM yyyy} - skipped.");
                                continue;
                            }
                            newTo ??= next.EffectiveFrom.Date.AddDays(-1);
                        }

                        string closedNote = "";
                        if (prev != null && (prev.EffectiveTo == null || prev.EffectiveTo.Value.Date >= effectiveDate))
                        {
                            prev.EffectiveTo = effectiveDate.AddDays(-1);
                            prev.ModifiedBy = dto.CreatedBy;
                            prev.ModifiedOn = DateTime.UtcNow;
                            closedNote = $" Previous assignment closed on {prev.EffectiveTo:dd MMM yyyy}.";
                        }

                        var structure = new SalaryStructure
                        {
                            Id = IDManager.GetNewId(new SalaryStructure()),
                            EmployeeId = employeeId,
                            EffectiveFrom = effectiveDate,
                            EffectiveTo = newTo,
                            SourceTemplateId = template.Id,
                            SourceTemplateVersion = template.Version,
                            AssignmentRemarks = Clean(dto.Remarks),
                            TenantId = dto.TenantId,
                            CreatedBy = dto.CreatedBy
                        };

                        _context.SalaryStructures.Add(structure);

                        foreach (var line in lines)
                        {
                            _context.SalaryDetails.Add(new SalaryDetail
                            {
                                Id = IDManager.GetNewId(new SalaryDetail()),
                                SalaryStructureId = structure.Id,
                                SalaryComponentId = line.SalaryComponentId,
                                Amount = overrides.TryGetValue(line.SalaryComponentId, out var ov) ? ov : line.Amount,
                                TenantId = dto.TenantId,
                                CreatedBy = dto.CreatedBy
                            });
                        }

                        // Keep the in-memory history consistent for repeated ids.
                        history.Add(structure);
                        history.Sort((a, b) => a.EffectiveFrom.CompareTo(b.EffectiveFrom));
                        existingByEmployee[employeeId] = history;

                        var payrollNote = payrollMonths.Any(p => p.EmployeeId == employeeId
                                && new DateTime(p.SalaryYear, p.SalaryMonth, 1).AddMonths(1).AddDays(-1) >= effectiveDate)
                            ? " Payroll already exists on/after this date and is not recalculated automatically."
                            : "";

                        result.Results.Add(new SalaryTemplateAssignResultLineDto
                        {
                            EmployeeId = employeeId,
                            EmployeeName = employeeName,
                            Success = true,
                            Message = $"Applied '{template.Name}' effective {effectiveDate:dd MMM yyyy}" +
                                      (newTo.HasValue ? $" to {newTo.Value:dd MMM yyyy}" : "") + "." + closedNote + payrollNote
                        });
                        result.AppliedCount++;
                    }

                    if (result.AppliedCount > 0)
                        AddAudit(template.Id, "Assigned",
                            $"{result.AppliedCount} employee(s) from {effectiveDate:dd MMM yyyy}" +
                            (effectiveTo.HasValue ? $" to {effectiveTo.Value:dd MMM yyyy}" : "") +
                            (overrides.Count > 0 ? $" with {overrides.Count} custom amount(s)" : "") + ".",
                            dto.CreatedBy, dto.TenantId);

                    await _context.SaveChangesAsync();
                    await transaction.CommitAsync();
                }
                catch (Exception ex)
                {
                    await transaction.RollbackAsync();

                    result.Results.Clear();
                    result.AppliedCount = 0;
                    result.SkippedCount = 0;
                    Fail($"Nothing was applied - an error occurred and the whole batch was rolled back: {FriendlyDbError(ex)}");
                }
            });

            return result;
        }

        #endregion

        #region Assignment history / audit

        public async Task<List<SalaryTemplateAssignmentDto>> GetAssignmentsAsync(string? templateId, string? employeeId, string? search)
        {
            var q = _context.SalaryStructures.AsNoTracking().Where(x => !x.IsDeleted);

            if (!string.IsNullOrWhiteSpace(templateId)) q = q.Where(x => x.SourceTemplateId == templateId);
            else q = q.Where(x => x.SourceTemplateId != null);

            if (!string.IsNullOrWhiteSpace(employeeId)) q = q.Where(x => x.EmployeeId == employeeId);

            if (!string.IsNullOrWhiteSpace(search))
            {
                var s = search.Trim().ToLower();
                q = q.Where(x => x.Employee.EmployeeCode.ToLower().Contains(s)
                              || (x.Employee.FirstName + " " + x.Employee.LastName).ToLower().Contains(s));
            }

            var rows = await q
                .OrderBy(x => x.Employee.EmployeeCode).ThenByDescending(x => x.EffectiveFrom)
                .Take(1000)
                .Select(x => new
                {
                    x.Id,
                    x.EmployeeId,
                    EmployeeCode = x.Employee.EmployeeCode,
                    FirstName = x.Employee.FirstName,
                    LastName = x.Employee.LastName,
                    DepartmentName = x.Employee.Department != null ? x.Employee.Department.Name : null,
                    x.SourceTemplateId,
                    TemplateCode = x.SourceTemplate != null ? x.SourceTemplate.Code : null,
                    TemplateName = x.SourceTemplate != null ? x.SourceTemplate.Name : null,
                    x.SourceTemplateVersion,
                    x.EffectiveFrom,
                    x.EffectiveTo,
                    x.AssignmentRemarks,
                    x.CreatedOn,
                    x.CreatedBy,
                    Gross = x.SalaryDetails
                        .Where(d => !d.IsDeleted && d.SalaryComponent.ComponentType == SalaryComponentType.Earning)
                        .Sum(d => (decimal?)d.Amount) ?? 0
                })
                .ToListAsync();

            // "Superseded" legacy rows (no EffectiveTo, but a later
            // assignment already started) must read as Ended.
            var empIds = rows.Select(r => r.EmployeeId).Distinct().ToList();
            var starts = await _context.SalaryStructures.AsNoTracking()
                .Where(x => !x.IsDeleted && empIds.Contains(x.EmployeeId))
                .Select(x => new { x.EmployeeId, x.EffectiveFrom })
                .ToListAsync();

            var today = DateTime.Today;

            return rows.Select(r =>
            {
                bool superseded = r.EffectiveTo == null
                    && starts.Any(s => s.EmployeeId == r.EmployeeId && s.EffectiveFrom.Date > r.EffectiveFrom.Date && s.EffectiveFrom.Date <= today);

                string state = r.EffectiveFrom.Date > today ? "Future"
                    : (r.EffectiveTo.HasValue && r.EffectiveTo.Value.Date < today) || superseded ? "Ended"
                    : "Current";

                return new SalaryTemplateAssignmentDto
                {
                    Id = r.Id,
                    EmployeeId = r.EmployeeId,
                    EmployeeCode = r.EmployeeCode,
                    EmployeeName = $"{r.FirstName} {r.LastName}".Trim(),
                    DepartmentName = r.DepartmentName,
                    TemplateId = r.SourceTemplateId,
                    TemplateCode = r.TemplateCode,
                    TemplateName = r.TemplateName,
                    TemplateVersion = r.SourceTemplateVersion,
                    EffectiveFrom = r.EffectiveFrom,
                    EffectiveTo = r.EffectiveTo,
                    State = state,
                    Gross = r.Gross,
                    Remarks = r.AssignmentRemarks,
                    CreatedOn = r.CreatedOn,
                    CreatedBy = r.CreatedBy
                };
            }).ToList();
        }

        public async Task<List<SalaryTemplateAuditDto>> GetAuditAsync(string id)
        {
            return await _context.SalaryTemplateAuditLogs
                .AsNoTracking()
                .Where(x => x.SalaryTemplateId == id)
                .OrderByDescending(x => x.PerformedOn)
                .Take(200)
                .Select(x => new SalaryTemplateAuditDto
                {
                    Action = x.Action,
                    Details = x.Details,
                    PerformedBy = x.PerformedBy,
                    PerformedOn = x.PerformedOn
                })
                .ToListAsync();
        }

        #endregion
    }
}
