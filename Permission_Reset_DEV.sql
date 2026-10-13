/* ============================================================================
   Permission_Reset_DEV.sql  -  DEVELOPMENT / INITIAL-SETUP ONLY
   ----------------------------------------------------------------------------
   Clears the Permission master so it can be rebuilt from the UI
   (Permission Management -> Roles & Permissions).

     DELETE FROM RolePermissions;   -- child first
     DELETE FROM Permissions;       -- then parent

   It does NOT drop tables and does NOT touch AppFeatures, Roles, Users,
   UserRoles or any foreign key. Permissions are no longer seeded by the
   application, so they stay empty until created from the UI.

   SAFETY
     * Nothing runs unless @Confirm below is set to 'RESET_PERMISSIONS'.
     * Refuses to run on a database whose name matches a production pattern
       unless @AllowProduction = 1 (set it deliberately, never by default).
     * Step 1 lists every table with a foreign key to dbo.Permissions. If any
       table OTHER than dbo.RolePermissions references it AND holds rows, the
       script stops - nothing is deleted.
     * One transaction; any error rolls everything back.
     * Take a backup first.
   ============================================================================ */
SET NOCOUNT ON;
SET XACT_ABORT ON;

DECLARE @Confirm         varchar(30) = '';      -- <-- set to 'RESET_PERMISSIONS' to run
DECLARE @AllowProduction bit         = 0;
DECLARE @db              sysname     = DB_NAME();

----------------------------------------------------------------------------
-- 0. Guards
----------------------------------------------------------------------------
IF @Confirm <> 'RESET_PERMISSIONS'
BEGIN
    PRINT 'Nothing done. Set @Confirm = ''RESET_PERMISSIONS'' to run the reset.';
    RETURN;
END

IF @AllowProduction = 0 AND (@db LIKE '%prod%' OR @db LIKE '%live%')
BEGIN
    RAISERROR('Database [%s] looks like production. Reset refused (this is a development/setup script).', 16, 1, @db);
    RETURN;
END

IF OBJECT_ID(N'dbo.Permissions') IS NULL OR OBJECT_ID(N'dbo.RolePermissions') IS NULL
BEGIN
    RAISERROR('Permissions / RolePermissions tables not found in [%s].', 16, 1, @db);
    RETURN;
END

----------------------------------------------------------------------------
-- 1. Verify every table that references dbo.Permissions
----------------------------------------------------------------------------
DECLARE @refs TABLE (ReferencingTable sysname, FkName sysname, RowsInTable bigint);

INSERT INTO @refs (ReferencingTable, FkName, RowsInTable)
SELECT OBJECT_SCHEMA_NAME(fk.parent_object_id) + N'.' + OBJECT_NAME(fk.parent_object_id),
       fk.name,
       (SELECT SUM(ps.row_count) FROM sys.dm_db_partition_stats ps
         WHERE ps.object_id = fk.parent_object_id AND ps.index_id IN (0,1))
FROM sys.foreign_keys fk
WHERE fk.referenced_object_id = OBJECT_ID(N'dbo.Permissions');

SELECT ReferencingTable, FkName, RowsInTable FROM @refs;   -- review this output

IF EXISTS (SELECT 1 FROM @refs WHERE ReferencingTable <> N'dbo.RolePermissions' AND RowsInTable > 0)
BEGIN
    RAISERROR('Another table with data references dbo.Permissions (see result above). Nothing was deleted.', 16, 1);
    RETURN;
END

----------------------------------------------------------------------------
-- 2. Delete (dependency order) and verify
----------------------------------------------------------------------------
BEGIN TRY
    BEGIN TRAN;

    DECLARE @rp int, @p int;

    DELETE FROM dbo.RolePermissions;  SET @rp = @@ROWCOUNT;
    DELETE FROM dbo.Permissions;      SET @p  = @@ROWCOUNT;

    COMMIT TRAN;

    PRINT 'RolePermissions deleted: ' + CAST(@rp AS varchar(20));
    PRINT 'Permissions deleted    : ' + CAST(@p  AS varchar(20));
END TRY
BEGIN CATCH
    IF @@TRANCOUNT > 0 ROLLBACK TRAN;
    DECLARE @m nvarchar(2000) = ERROR_MESSAGE();
    RAISERROR('Permission reset failed and was rolled back: %s', 16, 1, @m);
    RETURN;
END CATCH

----------------------------------------------------------------------------
-- 3. Duplicate protection (idempotent; the app already creates this index)
----------------------------------------------------------------------------
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'UX_Permissions_Feature_Action'
               AND object_id = OBJECT_ID(N'dbo.Permissions'))
    CREATE UNIQUE NONCLUSTERED INDEX UX_Permissions_Feature_Action
        ON dbo.Permissions (FeatureId, Action) WHERE IsDeleted = 0;

----------------------------------------------------------------------------
-- 4. Verification
----------------------------------------------------------------------------
SELECT COUNT(*) AS PermissionCount     FROM dbo.Permissions;      -- expected 0
SELECT COUNT(*) AS RolePermissionCount FROM dbo.RolePermissions;  -- expected 0
SELECT (SELECT COUNT(*) FROM dbo.AppFeatures) AS AppFeatures,
       (SELECT COUNT(*) FROM dbo.Roles)       AS Roles,
       (SELECT COUNT(*) FROM dbo.Users)       AS Users;            -- unchanged
