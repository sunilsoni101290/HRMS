using System.Reflection;
using Application.DTOs.SoftDelete;
using Application.Interfaces.SoftDelete;
using Domain.Entities;
using Infrastructure;
using Infrastructure.Data;
using Infrastructure.SoftDelete;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;

namespace Application.Services.SoftDelete
{
    /// <summary>
    /// Generic recycle bin over every BaseEntity table. Soft deleting itself is NOT here - it happens
    /// centrally in SoftDeleteProcessor (ApplicationDbContext.SaveChanges); this service only lists
    /// deleted rows and restores them (parent must be active; audited; tenant scoped).
    /// </summary>
    public class SoftDeleteService : ISoftDeleteService
    {
        private readonly ApplicationDbContext _context;
        public SoftDeleteService(ApplicationDbContext context) => _context = context;

        private static readonly string[] DisplayProps =
            { "Name", "Title", "FullName", "Code", "EmployeeCode", "RequestNumber", "RequestNo", "Description" };

        private static readonly MethodInfo ListMethod =
            typeof(SoftDeleteService).GetMethod(nameof(ListGeneric), BindingFlags.NonPublic | BindingFlags.Instance)!;
        private static readonly MethodInfo RestoreMethod =
            typeof(SoftDeleteService).GetMethod(nameof(RestoreGeneric), BindingFlags.NonPublic | BindingFlags.Instance)!;

        #region Entity catalogue

        private Dictionary<string, IEntityType> Catalogue() =>
            _context.Model.GetEntityTypes()
                .Where(t => typeof(BaseEntity).IsAssignableFrom(t.ClrType)
                            && !t.ClrType.IsAbstract
                            && !SoftDeleteProcessor.IsExempt(t.ClrType)
                            && !t.ClrType.Name.EndsWith("AuditLog")
                            && !t.ClrType.Name.EndsWith("Audit"))
                .ToDictionary(t => t.ClrType.Name, t => t, StringComparer.OrdinalIgnoreCase);

        public List<string> GetRecoverableEntityTypes() => Catalogue().Keys.OrderBy(x => x).ToList();

        private IEntityType Resolve(string entityType)
        {
            if (!Catalogue().TryGetValue(entityType ?? "", out var et))
                throw new InvalidOperationException($"'{entityType}' is not a recoverable record type.");
            return et;
        }

        #endregion

        #region List

        public async Task<DeletedRecordPageDto> GetDeletedAsync(string entityType, string? tenantId, int page, int pageSize)
        {
            var et = Resolve(entityType);
            page = Math.Max(1, page);
            pageSize = Math.Clamp(pageSize, 1, 200);

            var task = (Task<DeletedRecordPageDto>)ListMethod.MakeGenericMethod(et.ClrType)
                .Invoke(this, new object?[] { tenantId, page, pageSize })!;
            return await task;
        }

        private async Task<DeletedRecordPageDto> ListGeneric<T>(string? tenantId, int page, int pageSize) where T : BaseEntity
        {
            var q = _context.Set<T>().IgnoreQueryFilters().AsNoTracking().Where(e => e.IsDeleted);
            // EF.Property: some entities (e.g. Department) redeclare TenantId, so resolve by mapped name
            if (!string.IsNullOrEmpty(tenantId)) q = q.Where(e => EF.Property<string>(e, "TenantId") == tenantId);

            var total = await q.CountAsync();
            var rows = await q.OrderByDescending(e => e.DeletedOn).ThenBy(e => e.Id)
                .Skip((page - 1) * pageSize).Take(pageSize).ToListAsync();

            return new DeletedRecordPageDto
            {
                EntityType = typeof(T).Name,
                Total = total,
                Page = page,
                PageSize = pageSize,
                Items = rows.Select(e => new DeletedRecordDto
                {
                    Id = e.Id,
                    EntityType = typeof(T).Name,
                    Display = DisplayOf(e),
                    DeletedOn = e.DeletedOn,
                    DeletedBy = e.DeletedBy
                }).ToList()
            };
        }

        private static string DisplayOf(BaseEntity e)
        {
            var t = e.GetType();
            var first = t.GetProperty("FirstName")?.GetValue(e) as string;
            var last = t.GetProperty("LastName")?.GetValue(e) as string;
            if (!string.IsNullOrWhiteSpace(first) || !string.IsNullOrWhiteSpace(last))
                return $"{first} {last}".Trim();

            foreach (var name in DisplayProps)
            {
                var v = t.GetProperty(name)?.GetValue(e)?.ToString();
                if (!string.IsNullOrWhiteSpace(v)) return v!;
            }
            return e.Id;
        }

        #endregion

        #region Restore

        public async Task RestoreAsync(string entityType, string id, string? tenantId, string? userId)
        {
            var et = Resolve(entityType);
            var task = (Task)RestoreMethod.MakeGenericMethod(et.ClrType)
                .Invoke(this, new object?[] { id, tenantId, userId })!;
            await task;
        }

        private async Task RestoreGeneric<T>(string id, string? tenantId, string? userId) where T : BaseEntity
        {
            var entity = await _context.Set<T>().IgnoreQueryFilters().FirstOrDefaultAsync(e => e.Id == id)
                         ?? throw new InvalidOperationException("Record not found.");

            var rowTenant = _context.Entry(entity).Property("TenantId").CurrentValue as string;
            if (!string.IsNullOrEmpty(tenantId) && rowTenant != tenantId)
                throw new InvalidOperationException("Record not found.");
            if (!entity.IsDeleted)
                throw new InvalidOperationException("This record is already active.");

            await EnsureParentsActive(entity);

            entity.IsDeleted = false;
            entity.DeletedOn = null;
            entity.DeletedBy = null;
            entity.ModifiedBy = userId;

            var log = new SoftDeleteAuditLog
            {
                EntityType = typeof(T).Name,
                EntityId = id,
                Action = "Restored",
                PerformedBy = userId,
                PerformedOn = DateTime.UtcNow,
                TenantId = rowTenant,
                CreatedBy = userId ?? "system"
            };
            log.Id = log.GetNewId();
            _context.SoftDeleteAuditLogs.Add(log);

            try
            {
                await _context.SaveChangesAsync();
            }
            catch (DbUpdateException)
            {
                throw new InvalidOperationException(
                    "Cannot restore: an active record with the same unique value (code / name / number) already exists.");
            }
        }

        /// <summary>A child can only come back if every parent it points to is itself active.</summary>
        private async Task EnsureParentsActive(BaseEntity entity)
        {
            if (!_context.Database.IsRelational()) return;

            var entry = _context.Entry(entity);
            foreach (var fk in entry.Metadata.GetForeignKeys())
            {
                if (fk.Properties.Count != 1 || fk.PrincipalKey.Properties.Count != 1) continue;
                if (!typeof(BaseEntity).IsAssignableFrom(fk.PrincipalEntityType.ClrType)) continue;

                var value = entry.Property(fk.Properties[0].Name).CurrentValue;
                if (value == null) continue;

                var table = fk.PrincipalEntityType.GetTableName();
                if (table == null) continue;
                var schema = fk.PrincipalEntityType.GetSchema() ?? "dbo";
                var col = fk.PrincipalKey.Properties[0].GetColumnName(StoreObjectIdentifier.Table(table, schema));
                if (col == null) continue;

                var sql = $"SELECT CAST([Id] AS nvarchar(450)) AS [Value] FROM [{schema}].[{table}] WHERE [{col}] = {{0}} AND [IsDeleted] = 1";
                var deletedParents = await _context.Database.SqlQueryRaw<string>(sql, value).ToListAsync();
                if (deletedParents.Count > 0)
                    throw new InvalidOperationException(
                        $"Cannot restore: the related {fk.PrincipalEntityType.ClrType.Name} is deleted. Restore that record first.");
            }
        }

        #endregion

        #region Audit

        public async Task<List<SoftDeleteAuditDto>> GetAuditAsync(string? entityType, string? entityId, string? tenantId, int take)
        {
            var q = _context.SoftDeleteAuditLogs.AsNoTracking().AsQueryable();
            if (!string.IsNullOrEmpty(tenantId)) q = q.Where(x => x.TenantId == tenantId);
            if (!string.IsNullOrEmpty(entityType)) q = q.Where(x => x.EntityType == entityType);
            if (!string.IsNullOrEmpty(entityId)) q = q.Where(x => x.EntityId == entityId);

            return await q.OrderByDescending(x => x.PerformedOn).Take(Math.Clamp(take, 1, 500))
                .Select(x => new SoftDeleteAuditDto
                {
                    EntityType = x.EntityType, EntityId = x.EntityId, Action = x.Action,
                    PerformedBy = x.PerformedBy, PerformedOn = x.PerformedOn
                }).ToListAsync();
        }

        #endregion
    }
}
