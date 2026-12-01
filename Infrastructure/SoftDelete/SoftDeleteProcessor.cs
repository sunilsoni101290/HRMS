using System.Collections.Concurrent;
using Domain.Attributes;
using Domain.Entities;
using Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Metadata;

namespace Infrastructure.SoftDelete
{
    /// <summary>
    /// Single place where a physical delete becomes a soft delete.
    /// ApplicationDbContext.SaveChanges[Async] calls this first, so EVERY existing
    /// DbSet.Remove / RemoveRange / repository.Remove on a BaseEntity is converted to:
    ///   IsDeleted = true, DeletedOn = now (UTC), DeletedBy = current user
    /// plus a SoftDeleteAuditLog row. The existing global query filter (!IsDeleted) then hides it
    /// from lists, dropdowns, searches and reports.
    ///
    /// Parent/child safety: a row still referenced by ACTIVE child rows (FK metadata, same rule as the
    /// old FK Restrict) is refused with SoftDeleteBlockedException. Children deleted in the same
    /// SaveChanges (e.g. header + lines) do not block.
    /// </summary>
    public static class SoftDeleteProcessor
    {
        private sealed record DependentRef(string Schema, string Table, string Column, string EntityName, string PrincipalProperty);

        private static readonly ConcurrentDictionary<IEntityType, List<DependentRef>> DependentCache = new();

        public static bool IsExempt(Type clrType) =>
            clrType.IsDefined(typeof(HardDeleteAllowedAttribute), true)
            || clrType == typeof(SoftDeleteAuditLog);

        public static void Process(DbContext ctx, string? userId)
        {
            var now = DateTime.UtcNow;
            StampManualSoftDeletes(ctx, userId, now);

            var deleted = Collect(ctx);
            if (deleted.Count == 0) return;

            var batch = BatchKeys(deleted);
            bool relational = ctx.Database.IsRelational();

            foreach (var entry in deleted)
            {
                if (IsExempt(entry.Entity.GetType())) continue;

                if (relational)
                    foreach (var dep in GetDependents(entry.Metadata))
                    {
                        var key = entry.Property(dep.PrincipalProperty).CurrentValue;
                        if (key == null) continue;
                        var ids = ctx.Database.SqlQueryRaw<string>(DependentSql(dep), key).ToList();
                        EnsureNoActiveChildren(entry, dep, ids, batch);
                    }

                Convert(ctx, entry, userId, now);
            }
        }

        public static async Task ProcessAsync(DbContext ctx, string? userId, CancellationToken ct = default)
        {
            var now = DateTime.UtcNow;
            StampManualSoftDeletes(ctx, userId, now);

            var deleted = Collect(ctx);
            if (deleted.Count == 0) return;

            var batch = BatchKeys(deleted);
            bool relational = ctx.Database.IsRelational();

            foreach (var entry in deleted)
            {
                if (IsExempt(entry.Entity.GetType())) continue;

                if (relational)
                    foreach (var dep in GetDependents(entry.Metadata))
                    {
                        var key = entry.Property(dep.PrincipalProperty).CurrentValue;
                        if (key == null) continue;
                        var ids = await ctx.Database.SqlQueryRaw<string>(DependentSql(dep), key).ToListAsync(ct);
                        EnsureNoActiveChildren(entry, dep, ids, batch);
                    }

                Convert(ctx, entry, userId, now);
            }
        }

        // ---------------------------------------------------------------- helpers

        /// <summary>
        /// Standardises modules that already "soft delete" by hand (entity.IsDeleted = true): they get
        /// DeletedOn / DeletedBy and an audit row too, without touching each service. No child guard here -
        /// those services keep their existing behaviour.
        /// </summary>
        private static void StampManualSoftDeletes(DbContext ctx, string? userId, DateTime now)
        {
            var modified = ctx.ChangeTracker.Entries<BaseEntity>()
                .Where(e => e.State == EntityState.Modified).ToList();

            foreach (var entry in modified)
            {
                if (IsExempt(entry.Entity.GetType())) continue;
                if (!entry.Entity.IsDeleted || entry.Entity.DeletedOn != null) continue;
                if (!entry.Property(nameof(BaseEntity.IsDeleted)).IsModified) continue;

                entry.Entity.DeletedOn = now;
                entry.Entity.DeletedBy = userId;
                AddAudit(ctx, entry, "Deleted", userId, now);
            }
        }

        private static void AddAudit(DbContext ctx, EntityEntry<BaseEntity> entry, string action, string? userId, DateTime now)
        {
            var log = new SoftDeleteAuditLog
            {
                EntityType = entry.Metadata.ClrType.Name,
                EntityId = entry.Entity.Id,
                Action = action,
                PerformedBy = userId,
                PerformedOn = now,
                TenantId = entry.Property("TenantId").CurrentValue as string,
                CreatedBy = userId ?? "system"
            };
            log.Id = log.GetNewId();
            ctx.Add(log);
        }

        private static List<EntityEntry<BaseEntity>> Collect(DbContext ctx)
        {
            if (SoftDeleteBypass.IsActive) return new();
            return ctx.ChangeTracker.Entries<BaseEntity>().Where(e => e.State == EntityState.Deleted).ToList();
        }

        private static HashSet<(string Table, string Id)> BatchKeys(List<EntityEntry<BaseEntity>> deleted) =>
            deleted.Select(e => (e.Metadata.GetTableName() ?? "", e.Entity.Id)).ToHashSet();

        private static string DependentSql(DependentRef d) =>
            $"SELECT CAST([Id] AS nvarchar(450)) AS [Value] FROM [{d.Schema}].[{d.Table}] WHERE [{d.Column}] = {{0}} AND [IsDeleted] = 0";

        private static void EnsureNoActiveChildren(EntityEntry<BaseEntity> entry, DependentRef dep,
            List<string> ids, HashSet<(string Table, string Id)> batch)
        {
            var remaining = ids.Where(id => !batch.Contains((dep.Table, id))).ToList();
            if (remaining.Count == 0) return;

            throw new SoftDeleteBlockedException(
                $"Cannot delete this {entry.Metadata.ClrType.Name}: it is still used by {remaining.Count} active {dep.EntityName} record(s). " +
                "Delete or reassign those records first.");
        }

        private static void Convert(DbContext ctx, EntityEntry<BaseEntity> entry, string? userId, DateTime now)
        {
            // Deleted -> Unchanged, then touch only the soft-delete columns so UPDATE (not DELETE) is issued.
            entry.State = EntityState.Unchanged;
            entry.Property(nameof(BaseEntity.IsDeleted)).CurrentValue = true;
            entry.Property(nameof(BaseEntity.DeletedOn)).CurrentValue = now;
            entry.Property(nameof(BaseEntity.DeletedBy)).CurrentValue = userId;
            entry.Property(nameof(BaseEntity.ModifiedBy)).CurrentValue = userId;

            AddAudit(ctx, entry, "Deleted", userId, now);
        }

        private static List<DependentRef> GetDependents(IEntityType principal) =>
            DependentCache.GetOrAdd(principal, p =>
            {
                var list = new List<DependentRef>();
                foreach (var dep in p.Model.GetEntityTypes())
                {
                    if (!typeof(BaseEntity).IsAssignableFrom(dep.ClrType)) continue;
                    if (IsExempt(dep.ClrType)) continue;

                    var table = dep.GetTableName();
                    if (table == null) continue;
                    var schema = dep.GetSchema() ?? "dbo";
                    var store = StoreObjectIdentifier.Table(table, schema);

                    foreach (var fk in dep.GetForeignKeys())
                    {
                        if (fk.Properties.Count != 1 || fk.PrincipalKey.Properties.Count != 1) continue;
                        if (!fk.PrincipalEntityType.IsAssignableFrom(p)) continue;
                        var col = fk.Properties[0].GetColumnName(store);
                        if (col == null) continue;
                        list.Add(new DependentRef(schema, table, col, dep.ClrType.Name, fk.PrincipalKey.Properties[0].Name));
                    }
                }
                return list;
            });
    }
}
