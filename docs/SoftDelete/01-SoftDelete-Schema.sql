/* =====================================================================
   SOFT DELETE - schema script (idempotent, no data is deleted or changed except the optional backfill)
   1. Adds DeletedOn / DeletedBy to EVERY table that already has IsDeleted (all BaseEntity tables).
   2. Creates SoftDeleteAuditLogs (append-only delete/restore trail).
   3. Backfills DeletedOn for rows already soft-deleted before this change (approximation: ModifiedOn, else CreatedOn).
   Set @Commit = 1 to apply. Default 0 = dry run. Take a backup first.
   ===================================================================== */
DECLARE @Commit bit = 0;
SET XACT_ABORT ON;
BEGIN TRAN;

DECLARE @sql nvarchar(max) = N'';

-- 1. columns
SELECT @sql = @sql +
  CASE WHEN COL_LENGTH(QUOTENAME(s.name) + '.' + QUOTENAME(t.name), 'DeletedOn') IS NULL
       THEN N'ALTER TABLE ' + QUOTENAME(s.name) + N'.' + QUOTENAME(t.name) + N' ADD [DeletedOn] datetime2 NULL;' + CHAR(10) ELSE N'' END +
  CASE WHEN COL_LENGTH(QUOTENAME(s.name) + '.' + QUOTENAME(t.name), 'DeletedBy') IS NULL
       THEN N'ALTER TABLE ' + QUOTENAME(s.name) + N'.' + QUOTENAME(t.name) + N' ADD [DeletedBy] nvarchar(max) NULL;' + CHAR(10) ELSE N'' END
FROM sys.tables t
JOIN sys.schemas s ON s.schema_id = t.schema_id
WHERE EXISTS (SELECT 1 FROM sys.columns c WHERE c.object_id = t.object_id AND c.name = 'IsDeleted')
  AND t.name <> '__EFMigrationsHistory';

PRINT N'--- columns to add:';
PRINT @sql;
EXEC sp_executesql @sql;

-- 2. audit table
IF OBJECT_ID(N'dbo.SoftDeleteAuditLogs') IS NULL
CREATE TABLE dbo.SoftDeleteAuditLogs (
    Id nvarchar(450) NOT NULL PRIMARY KEY,
    TenantId nvarchar(450) NULL,
    IsDeleted bit NOT NULL DEFAULT 0,
    CreatedOn datetime2 NOT NULL,
    CreatedBy nvarchar(max) NOT NULL,
    ModifiedOn datetime2 NULL,
    ModifiedBy nvarchar(max) NULL,
    IsActive bit NOT NULL DEFAULT 1,
    DeletedOn datetime2 NULL,
    DeletedBy nvarchar(max) NULL,
    EntityType nvarchar(150) NOT NULL,
    EntityId nvarchar(450) NOT NULL,
    Action nvarchar(20) NOT NULL,
    PerformedBy nvarchar(max) NULL,
    PerformedOn datetime2 NOT NULL,
    Reason nvarchar(max) NULL
);

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_SoftDeleteAuditLogs_TenantId_EntityType_EntityId')
    CREATE INDEX IX_SoftDeleteAuditLogs_TenantId_EntityType_EntityId ON dbo.SoftDeleteAuditLogs(TenantId, EntityType, EntityId);

-- 3. backfill DeletedOn for already soft-deleted rows (dynamic: only tables that have ModifiedOn/CreatedOn)
DECLARE @bf nvarchar(max) = N'';
SELECT @bf = @bf + N'UPDATE ' + QUOTENAME(s.name) + N'.' + QUOTENAME(t.name) +
       N' SET [DeletedOn] = COALESCE([ModifiedOn], [CreatedOn]) WHERE [IsDeleted] = 1 AND [DeletedOn] IS NULL;' + CHAR(10)
FROM sys.tables t
JOIN sys.schemas s ON s.schema_id = t.schema_id
WHERE EXISTS (SELECT 1 FROM sys.columns c WHERE c.object_id = t.object_id AND c.name = 'IsDeleted')
  AND EXISTS (SELECT 1 FROM sys.columns c WHERE c.object_id = t.object_id AND c.name = 'DeletedOn')
  AND EXISTS (SELECT 1 FROM sys.columns c WHERE c.object_id = t.object_id AND c.name = 'ModifiedOn')
  AND EXISTS (SELECT 1 FROM sys.columns c WHERE c.object_id = t.object_id AND c.name = 'CreatedOn');
EXEC sp_executesql @bf;

SELECT COUNT(*) AS TablesWithSoftDeleteColumns
FROM sys.tables t
WHERE EXISTS (SELECT 1 FROM sys.columns c WHERE c.object_id = t.object_id AND c.name = 'DeletedOn');

IF @Commit = 1 BEGIN COMMIT; PRINT 'COMMITTED'; END
ELSE BEGIN ROLLBACK; PRINT 'DRY RUN - rolled back. Set @Commit = 1 to apply.'; END
