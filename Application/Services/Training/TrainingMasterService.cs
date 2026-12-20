using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Application.DTOs.Training;
using Application.Interfaces.Training;
using Domain.Entities;
using Infrastructure;
using Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace Application.Services.Training
{
    /// <summary>Single service for the five Training masters. Tenant scoped, soft delete, dependency-checked delete, audited.</summary>
    public class TrainingMasterService : ITrainingMasterService
    {
        private static readonly Regex CodeRx = new(@"^[A-Za-z0-9][A-Za-z0-9\-_/ ]{0,29}$", RegexOptions.Compiled);

        // Starter data, created once per tenant when the master is empty. Fully editable afterwards.
        private static readonly string[] DefaultCategories =
        {
            "Industrial Trainee", "Apprentice", "ITI Trainee", "Diploma Trainee", "Graduate Trainee", "Intern",
            "Technical Trainee", "Employee Training", "Safety Training", "Soft Skills Training", "Induction Training"
        };
        private static readonly string[] DefaultTypes =
            { "Classroom", "On-the-Job Training", "Workshop", "Practical / Lab", "E-Learning", "Seminar" };

        private readonly ApplicationDbContext _db;
        public TrainingMasterService(ApplicationDbContext db) => _db = db;

        private static string K(string? kind) => (kind ?? "").Trim().ToLowerInvariant();
        private static InvalidOperationException Err(string m) => new(m);

        // ------------------------------------------------------------------ list / get

        public async Task<TrainingPagedResult<TrainingMasterDto>> ListAsync(string tenantId, string kind, TrainingMasterQuery q, CancellationToken ct = default)
        {
            kind = K(kind);
            q ??= new TrainingMasterQuery();
            int page = q.Page < 1 ? 1 : q.Page, size = Math.Clamp(q.PageSize, 1, 200);
            var s = q.Search?.Trim();
            var st = (q.Status ?? "").Trim().ToLowerInvariant();

            switch (kind)
            {
                case TrainingMasterKinds.Categories:
                    await EnsureDefaultsAsync(tenantId, ct);
                    return await ListLookup(_db.TrainingCategories, tenantId, s, st, page, size, ct);
                case TrainingMasterKinds.Types:
                    await EnsureDefaultsAsync(tenantId, ct);
                    return await ListLookup(_db.TrainingTypes, tenantId, s, st, page, size, ct);
                case TrainingMasterKinds.Skills:
                    return await ListLookup(_db.TrainingSkills, tenantId, s, st, page, size, ct);
                case TrainingMasterKinds.Locations:
                {
                    var qy = _db.TrainingLocations.AsNoTracking().Include(x => x.Branch).Where(x => x.TenantId == tenantId);
                    if (!string.IsNullOrEmpty(s)) qy = qy.Where(x => x.Code.Contains(s) || x.Name.Contains(s) || (x.Address != null && x.Address.Contains(s)));
                    qy = ApplyStatus(qy, st);
                    var total = await qy.CountAsync(ct);
                    var rows = await qy.OrderBy(x => x.Name).Skip((page - 1) * size).Take(size).ToListAsync(ct);
                    return Paged(rows.Select(MapLocation).ToList(), total, page, size);
                }
                case TrainingMasterKinds.Trainers:
                {
                    var qy = _db.TrainingTrainers.AsNoTracking().Include(x => x.Employee).Where(x => x.TenantId == tenantId);
                    if (!string.IsNullOrEmpty(s)) qy = qy.Where(x => x.Code.Contains(s) || x.Name.Contains(s) || (x.Expertise != null && x.Expertise.Contains(s)) || (x.Organization != null && x.Organization.Contains(s)));
                    qy = ApplyStatus(qy, st);
                    var total = await qy.CountAsync(ct);
                    var rows = await qy.OrderBy(x => x.Name).Skip((page - 1) * size).Take(size).ToListAsync(ct);
                    var ids = rows.Select(x => x.Id).ToList();
                    var used = await _db.Trainees.AsNoTracking().Where(t => t.AssignedTrainerId != null && ids.Contains(t.AssignedTrainerId))
                        .GroupBy(t => t.AssignedTrainerId!).Select(g => new { g.Key, C = g.Count() }).ToDictionaryAsync(x => x.Key, x => x.C, ct);
                    var list = rows.Select(MapTrainer).ToList();
                    foreach (var d in list) d.UsageCount = used.TryGetValue(d.Id!, out var c) ? c : 0;
                    return Paged(list, total, page, size);
                }
                default: throw Err("Unknown master.");
            }
        }

        public async Task<TrainingMasterDto?> GetAsync(string tenantId, string kind, string id, CancellationToken ct = default)
        {
            switch (K(kind))
            {
                case TrainingMasterKinds.Categories:
                    return (await _db.TrainingCategories.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id && x.TenantId == tenantId, ct)) is { } c ? MapLookup(c) : null;
                case TrainingMasterKinds.Types:
                    return (await _db.TrainingTypes.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id && x.TenantId == tenantId, ct)) is { } t ? MapLookup(t) : null;
                case TrainingMasterKinds.Skills:
                    return (await _db.TrainingSkills.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id && x.TenantId == tenantId, ct)) is { } s ? MapLookup(s) : null;
                case TrainingMasterKinds.Locations:
                    return (await _db.TrainingLocations.AsNoTracking().Include(x => x.Branch).FirstOrDefaultAsync(x => x.Id == id && x.TenantId == tenantId, ct)) is { } l ? MapLocation(l) : null;
                case TrainingMasterKinds.Trainers:
                    return (await _db.TrainingTrainers.AsNoTracking().Include(x => x.Employee).FirstOrDefaultAsync(x => x.Id == id && x.TenantId == tenantId, ct)) is { } r ? MapTrainer(r) : null;
                default: throw Err("Unknown master.");
            }
        }

        // ------------------------------------------------------------------ save

        public async Task<TrainingMasterDto> SaveAsync(string tenantId, string? userId, string kind, TrainingMasterDto dto, CancellationToken ct = default)
        {
            kind = K(kind);
            if (dto == null) throw Err("Nothing to save.");
            dto.Name = dto.Name?.Trim();
            dto.Code = dto.Code?.Trim();
            if (string.IsNullOrWhiteSpace(dto.Name)) throw Err("Name is required.");
            if (dto.Name!.Length > 150) throw Err("Name can be at most 150 characters.");
            if (!string.IsNullOrEmpty(dto.Description) && dto.Description.Length > 500) throw Err("Description can be at most 500 characters.");
            if (!string.IsNullOrEmpty(dto.Code) && !CodeRx.IsMatch(dto.Code)) throw Err("Code may contain letters, digits, space, - _ / only (max 30 characters).");
            var by = userId ?? "System";

            switch (kind)
            {
                case TrainingMasterKinds.Categories:
                    return await SaveLookup(_db.TrainingCategories, tenantId, by, "CAT", "Training Category", dto, _ => { }, ct);
                case TrainingMasterKinds.Types:
                    return await SaveLookup(_db.TrainingTypes, tenantId, by, "TYP", "Training Type", dto, _ => { }, ct);
                case TrainingMasterKinds.Skills:
                    return await SaveLookup(_db.TrainingSkills, tenantId, by, "SKL", "Training Skill", dto,
                        e => e.SkillGroup = Clean(dto.SkillGroup, 100), ct);
                case TrainingMasterKinds.Locations: return await SaveLocation(tenantId, by, dto, ct);
                case TrainingMasterKinds.Trainers: return await SaveTrainer(tenantId, by, dto, ct);
                default: throw Err("Unknown master.");
            }
        }

        private async Task<TrainingMasterDto> SaveLookup<T>(DbSet<T> set, string tenantId, string by, string prefix, string label,
            TrainingMasterDto dto, Action<T> extra, CancellationToken ct) where T : TrainingLookupBase, new()
        {
            T? e = null;
            bool isNew = string.IsNullOrEmpty(dto.Id);
            if (!isNew)
            {
                e = await set.FirstOrDefaultAsync(x => x.Id == dto.Id && x.TenantId == tenantId, ct);
                if (e == null) throw Err($"{label} not found.");
            }
            var id = e?.Id;
            var code = dto.Code;
            if (string.IsNullOrEmpty(code))
                code = isNew ? await NextCodeAsync(set, tenantId, prefix, ct) : e!.Code;

            if (await set.AnyAsync(x => x.TenantId == tenantId && x.Id != id && x.Code == code, ct)) throw Err($"{label} code '{code}' already exists.");
            if (await set.AnyAsync(x => x.TenantId == tenantId && x.Id != id && x.Name == dto.Name, ct)) throw Err($"{label} '{dto.Name}' already exists.");

            string action;
            if (isNew)
            {
                e = new T { TenantId = tenantId, CreatedBy = by, CreatedOn = DateTime.UtcNow };
                e.Id = e.GetNewId();
                set.Add(e);
                action = "Created";
            }
            else action = "Updated";

            e!.Code = code!;
            e.Name = dto.Name!;
            e.Description = Clean(dto.Description, 500);
            e.SortOrder = dto.SortOrder;
            e.IsActive = dto.IsActive;
            extra(e);
            if (!isNew) { e.ModifiedBy = by; e.ModifiedOn = DateTime.UtcNow; }

            Audit(tenantId, by, label, e.Id, action, $"{label} {e.Code} - {e.Name}");
            await _db.SaveChangesAsync(ct);
            return MapLookup(e);
        }

        private async Task<TrainingMasterDto> SaveLocation(string tenantId, string by, TrainingMasterDto dto, CancellationToken ct)
        {
            if (dto.Capacity is < 0) throw Err("Capacity cannot be negative.");
            TrainingLocation? e = null;
            bool isNew = string.IsNullOrEmpty(dto.Id);
            if (!isNew)
            {
                e = await _db.TrainingLocations.FirstOrDefaultAsync(x => x.Id == dto.Id && x.TenantId == tenantId, ct);
                if (e == null) throw Err("Training location not found.");
            }
            var id = e?.Id;
            var code = dto.Code;
            if (string.IsNullOrEmpty(code)) code = isNew ? await NextCodeAsync(_db.TrainingLocations, tenantId, "LOC", ct) : e!.Code;
            if (await _db.TrainingLocations.AnyAsync(x => x.TenantId == tenantId && x.Id != id && x.Code == code, ct)) throw Err($"Location code '{code}' already exists.");
            if (await _db.TrainingLocations.AnyAsync(x => x.TenantId == tenantId && x.Id != id && x.Name == dto.Name, ct)) throw Err($"Location '{dto.Name}' already exists.");
            if (!string.IsNullOrEmpty(dto.BranchId) && !await _db.Branches.AnyAsync(b => b.Id == dto.BranchId && b.TenantId == tenantId, ct))
                throw Err("Selected branch was not found.");

            if (isNew)
            {
                e = new TrainingLocation { Id = new TrainingLocation().GetNewId(), TenantId = tenantId, CreatedBy = by, CreatedOn = DateTime.UtcNow };
                e.Id = e.GetNewId();
                _db.TrainingLocations.Add(e);
            }
            e!.Code = code!;
            e.Name = dto.Name!;
            e.LocationType = TrainingOptions.LocationTypes.Contains(dto.LocationType ?? "") ? dto.LocationType! : "Classroom";
            e.BranchId = string.IsNullOrEmpty(dto.BranchId) ? null : dto.BranchId;
            e.Address = Clean(dto.Address, 500);
            e.Capacity = dto.Capacity;
            e.Facilities = Clean(dto.Facilities, 500);
            e.IsActive = dto.IsActive;
            if (!isNew) { e.ModifiedBy = by; e.ModifiedOn = DateTime.UtcNow; }
            Audit(tenantId, by, "Training Location", e.Id, isNew ? "Created" : "Updated", $"Location {e.Code} - {e.Name}");
            await _db.SaveChangesAsync(ct);
            return (await GetAsync(tenantId, TrainingMasterKinds.Locations, e.Id, ct))!;
        }

        private async Task<TrainingMasterDto> SaveTrainer(string tenantId, string by, TrainingMasterDto dto, CancellationToken ct)
        {
            var type = TrainingOptions.TrainerTypes.Contains(dto.TrainerType ?? "") ? dto.TrainerType! : "Internal";
            if (!string.IsNullOrEmpty(dto.Email) && !Regex.IsMatch(dto.Email, @"^[^@\s]+@[^@\s]+\.[^@\s]+$")) throw Err("Enter a valid email address.");
            if (dto.ExperienceYears is < 0 or > 70) throw Err("Experience must be between 0 and 70 years.");
            if (dto.HourlyRate is < 0) throw Err("Hourly rate cannot be negative.");
            if (type == "Internal" && string.IsNullOrEmpty(dto.EmployeeId)) throw Err("Select the employee for an internal trainer.");

            Employee? emp = null;
            if (type == "Internal")
            {
                emp = await _db.Employees.AsNoTracking().FirstOrDefaultAsync(x => x.Id == dto.EmployeeId && x.TenantId == tenantId, ct);
                if (emp == null) throw Err("Selected employee was not found.");
            }

            TrainingTrainer? e = null;
            bool isNew = string.IsNullOrEmpty(dto.Id);
            if (!isNew)
            {
                e = await _db.TrainingTrainers.FirstOrDefaultAsync(x => x.Id == dto.Id && x.TenantId == tenantId, ct);
                if (e == null) throw Err("Trainer not found.");
            }
            var id = e?.Id;
            var code = dto.Code;
            if (string.IsNullOrEmpty(code)) code = isNew ? await NextCodeAsync(_db.TrainingTrainers, tenantId, "TRN", ct) : e!.Code;
            if (await _db.TrainingTrainers.AnyAsync(x => x.TenantId == tenantId && x.Id != id && x.Code == code, ct)) throw Err($"Trainer code '{code}' already exists.");
            if (emp != null && await _db.TrainingTrainers.AnyAsync(x => x.TenantId == tenantId && x.Id != id && x.EmployeeId == emp.Id, ct))
                throw Err("This employee is already registered as a trainer.");

            if (isNew)
            {
                e = new TrainingTrainer { Id = new TrainingTrainer().GetNewId(), TenantId = tenantId, CreatedBy = by, CreatedOn = DateTime.UtcNow };
                e.Id = e.GetNewId();
                _db.TrainingTrainers.Add(e);
            }
            e!.Code = code!;
            e.TrainerType = type;
            e.EmployeeId = emp?.Id;
            e.Name = emp != null ? (emp.FirstName + " " + (emp.LastName ?? "")).Trim() : dto.Name!;
            e.Email = Clean(dto.Email, 150);
            e.Phone = Clean(dto.Phone, 20);
            e.Organization = type == "External" ? Clean(dto.Organization, 150) : null;
            e.Expertise = Clean(dto.Expertise, 300);
            e.Qualification = Clean(dto.Qualification, 150);
            e.ExperienceYears = dto.ExperienceYears;
            e.HourlyRate = dto.HourlyRate;
            e.IsActive = dto.IsActive;
            if (!isNew) { e.ModifiedBy = by; e.ModifiedOn = DateTime.UtcNow; }
            Audit(tenantId, by, "Trainer", e.Id, isNew ? "Created" : "Updated", $"Trainer {e.Code} - {e.Name} ({e.TrainerType})");
            await _db.SaveChangesAsync(ct);
            return (await GetAsync(tenantId, TrainingMasterKinds.Trainers, e.Id, ct))!;
        }

        // ------------------------------------------------------------------ delete

        public async Task DeleteAsync(string tenantId, string? userId, string kind, string id, CancellationToken ct = default)
        {
            var by = userId ?? "System";
            BaseEntity? e; string label; int used = 0;
            switch (K(kind))
            {
                case TrainingMasterKinds.Categories:
                    e = await _db.TrainingCategories.FirstOrDefaultAsync(x => x.Id == id && x.TenantId == tenantId, ct); label = "Training Category";
                    used = await _db.Trainees.CountAsync(t => t.TrainingCategoryId == id, ct); break;
                case TrainingMasterKinds.Types:
                    e = await _db.TrainingTypes.FirstOrDefaultAsync(x => x.Id == id && x.TenantId == tenantId, ct); label = "Training Type";
                    used = await _db.Trainees.CountAsync(t => t.TrainingTypeId == id, ct); break;
                case TrainingMasterKinds.Skills:
                    e = await _db.TrainingSkills.FirstOrDefaultAsync(x => x.Id == id && x.TenantId == tenantId, ct); label = "Training Skill"; break;
                case TrainingMasterKinds.Locations:
                    e = await _db.TrainingLocations.FirstOrDefaultAsync(x => x.Id == id && x.TenantId == tenantId, ct); label = "Training Location"; break;
                case TrainingMasterKinds.Trainers:
                    e = await _db.TrainingTrainers.FirstOrDefaultAsync(x => x.Id == id && x.TenantId == tenantId, ct); label = "Trainer";
                    used = await _db.Trainees.CountAsync(t => t.AssignedTrainerId == id, ct); break;
                default: throw Err("Unknown master.");
            }
            if (e == null) throw Err($"{label} not found.");
            if (used > 0) throw Err($"This {label.ToLowerInvariant()} is used by {used} trainee record(s). Mark it Inactive instead of deleting.");

            e.IsDeleted = true;   // stamped (DeletedOn / DeletedBy) centrally by the soft-delete processor
            Audit(tenantId, by, label, e.Id, "Deleted", $"{label} deleted");
            await _db.SaveChangesAsync(ct);
        }

        // ------------------------------------------------------------------ lookups

        public async Task<TrainingLookups> GetLookupsAsync(string tenantId, CancellationToken ct = default)
        {
            await EnsureDefaultsAsync(tenantId, ct);
            var r = new TrainingLookups();
            r.Categories = await _db.TrainingCategories.AsNoTracking().Where(x => x.TenantId == tenantId && x.IsActive)
                .OrderBy(x => x.SortOrder).ThenBy(x => x.Name).Select(x => new TrainingLookupItem { Id = x.Id, Code = x.Code, Name = x.Name }).ToListAsync(ct);
            r.Types = await _db.TrainingTypes.AsNoTracking().Where(x => x.TenantId == tenantId && x.IsActive)
                .OrderBy(x => x.SortOrder).ThenBy(x => x.Name).Select(x => new TrainingLookupItem { Id = x.Id, Code = x.Code, Name = x.Name }).ToListAsync(ct);
            r.Trainers = await _db.TrainingTrainers.AsNoTracking().Where(x => x.TenantId == tenantId && x.IsActive)
                .OrderBy(x => x.Name).Select(x => new TrainingLookupItem { Id = x.Id, Code = x.Code, Name = x.Name }).ToListAsync(ct);
            r.Locations = await _db.TrainingLocations.AsNoTracking().Where(x => x.TenantId == tenantId && x.IsActive)
                .OrderBy(x => x.Name).Select(x => new TrainingLookupItem { Id = x.Id, Code = x.Code, Name = x.Name }).ToListAsync(ct);
            return r;
        }

        // ------------------------------------------------------------------ helpers

        private async Task<TrainingPagedResult<TrainingMasterDto>> ListLookup<T>(DbSet<T> set, string tenantId, string? s, string st, int page, int size, CancellationToken ct)
            where T : TrainingLookupBase
        {
            var qy = set.AsNoTracking().Where(x => x.TenantId == tenantId);
            if (!string.IsNullOrEmpty(s)) qy = qy.Where(x => x.Code.Contains(s) || x.Name.Contains(s));
            qy = ApplyStatus(qy, st);
            var total = await qy.CountAsync(ct);
            var rows = await qy.OrderBy(x => x.SortOrder).ThenBy(x => x.Name).Skip((page - 1) * size).Take(size).ToListAsync(ct);
            var list = rows.Select(r => MapLookup(r)).ToList();

            // usage counts (only the masters that are already referenced by a transaction table)
            var ids = rows.Select(r => r.Id).ToList();
            Dictionary<string, int>? used = null;
            if (typeof(T) == typeof(TrainingCategory))
                used = await _db.Trainees.AsNoTracking().Where(t => ids.Contains(t.TrainingCategoryId)).GroupBy(t => t.TrainingCategoryId)
                    .Select(g => new { g.Key, C = g.Count() }).ToDictionaryAsync(x => x.Key, x => x.C, ct);
            else if (typeof(T) == typeof(TrainingType))
                used = await _db.Trainees.AsNoTracking().Where(t => t.TrainingTypeId != null && ids.Contains(t.TrainingTypeId)).GroupBy(t => t.TrainingTypeId!)
                    .Select(g => new { g.Key, C = g.Count() }).ToDictionaryAsync(x => x.Key, x => x.C, ct);
            if (used != null) foreach (var d in list) d.UsageCount = used.TryGetValue(d.Id!, out var c) ? c : 0;
            return Paged(list, total, page, size);
        }

        private static IQueryable<T> ApplyStatus<T>(IQueryable<T> q, string st) where T : BaseEntity =>
            st == "active" ? q.Where(x => x.IsActive) : st == "inactive" ? q.Where(x => !x.IsActive) : q;

        private static TrainingPagedResult<TrainingMasterDto> Paged(List<TrainingMasterDto> items, int total, int page, int size) =>
            new() { Items = items, TotalCount = total, Page = page, PageSize = size };

        private static string? Clean(string? v, int max)
        {
            v = v?.Trim();
            if (string.IsNullOrEmpty(v)) return null;
            return v.Length > max ? v[..max] : v;
        }

        private static async Task<string> NextCodeAsync<T>(DbSet<T> set, string tenantId, string prefix, CancellationToken ct) where T : BaseEntity
        {
            // count includes soft-deleted rows so a code is never reused
            int n = await set.IgnoreQueryFilters().CountAsync(x => x.TenantId == tenantId, ct) + 1;
            while (true)
            {
                var code = $"{prefix}-{n:D3}";
                bool taken = await CodeTakenAsync(set, tenantId, code, ct);
                if (!taken) return code;
                n++;
            }
        }

        private static Task<bool> CodeTakenAsync<T>(DbSet<T> set, string tenantId, string code, CancellationToken ct) where T : BaseEntity
        {
            if (set is DbSet<TrainingCategory> c) return c.IgnoreQueryFilters().AnyAsync(x => x.TenantId == tenantId && x.Code == code, ct);
            if (set is DbSet<TrainingType> t) return t.IgnoreQueryFilters().AnyAsync(x => x.TenantId == tenantId && x.Code == code, ct);
            if (set is DbSet<TrainingSkill> s) return s.IgnoreQueryFilters().AnyAsync(x => x.TenantId == tenantId && x.Code == code, ct);
            if (set is DbSet<TrainingLocation> l) return l.IgnoreQueryFilters().AnyAsync(x => x.TenantId == tenantId && x.Code == code, ct);
            if (set is DbSet<TrainingTrainer> r) return r.IgnoreQueryFilters().AnyAsync(x => x.TenantId == tenantId && x.Code == code, ct);
            return Task.FromResult(false);
        }

        private async Task EnsureDefaultsAsync(string tenantId, CancellationToken ct)
        {
            bool any = false;
            if (!await _db.TrainingCategories.IgnoreQueryFilters().AnyAsync(x => x.TenantId == tenantId, ct))
            {
                int i = 0;
                foreach (var n in DefaultCategories)
                {
                    var e = new TrainingCategory { Id = new TrainingCategory().GetNewId(), TenantId = tenantId, Code = $"CAT-{++i:D3}", Name = n, SortOrder = i, CreatedBy = "System", CreatedOn = DateTime.UtcNow };
                    e.Id = e.GetNewId();
                    _db.TrainingCategories.Add(e);
                }
                any = true;
            }
            if (!await _db.TrainingTypes.IgnoreQueryFilters().AnyAsync(x => x.TenantId == tenantId, ct))
            {
                int i = 0;
                foreach (var n in DefaultTypes)
                {
                    var e = new TrainingType { Id = new TrainingType().GetNewId(), TenantId = tenantId, Code = $"TYP-{++i:D3}", Name = n, SortOrder = i, CreatedBy = "System", CreatedOn = DateTime.UtcNow };
                    e.Id = e.GetNewId();
                    _db.TrainingTypes.Add(e);
                }
                any = true;
            }
            if (!any) return;
            try { await _db.SaveChangesAsync(ct); }
            catch (DbUpdateException) { _db.ChangeTracker.Clear(); }   // another request seeded at the same moment - the unique index kept it clean
        }

        private void Audit(string tenantId, string by, string entityType, string entityId, string action, string summary) =>
            _db.TrainingAuditLogs.Add(new TrainingAuditLog
            { Id = new TrainingAuditLog().GetNewId(),
                TenantId = tenantId, EntityType = entityType, EntityId = entityId, Action = action, Summary = summary,
                ActionBy = by, ActionOn = DateTime.UtcNow, CreatedBy = by, CreatedOn = DateTime.UtcNow
            });

        private static TrainingMasterDto MapLookup(TrainingLookupBase x) => new()
        {
            Id = x.Id, Code = x.Code, Name = x.Name, Description = x.Description, SortOrder = x.SortOrder, IsActive = x.IsActive,
            SkillGroup = (x as TrainingSkill)?.SkillGroup
        };

        private static TrainingMasterDto MapLocation(TrainingLocation x) => new()
        {
            Id = x.Id, Code = x.Code, Name = x.Name, IsActive = x.IsActive, LocationType = x.LocationType, BranchId = x.BranchId,
            BranchName = x.Branch?.Name, Address = x.Address, Capacity = x.Capacity, Facilities = x.Facilities
        };

        private static TrainingMasterDto MapTrainer(TrainingTrainer x) => new()
        {
            Id = x.Id, Code = x.Code, Name = x.Name, IsActive = x.IsActive, TrainerType = x.TrainerType, EmployeeId = x.EmployeeId,
            EmployeeName = x.Employee == null ? null : ((x.Employee.EmployeeCode ?? "") + " - " + x.Employee.FirstName + " " + (x.Employee.LastName ?? "")).Trim(),
            Email = x.Email, Phone = x.Phone, Organization = x.Organization, Expertise = x.Expertise, Qualification = x.Qualification,
            ExperienceYears = x.ExperienceYears, HourlyRate = x.HourlyRate
        };
    }
}
