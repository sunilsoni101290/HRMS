/* ============================================================================
   RBAC_Integrity.sql  -  one script, safe to run more than once (idempotent)
   Target: SQL Server.   Run it against the HRMS database.

   What it does
     0. Adds PayslipRequests.RowVersion (concurrency token for payslip approvals)
     1. Creates the RbacAuditLogs table (RBAC change history)
     2. Cleans legacy duplicates (SOFT-deletes only - nothing is physically removed)
          - Permissions with the same FeatureId + Action  (mappings are merged onto the survivor)
          - RolePermissions with the same RoleId + PermissionId
          - UserRoles with the same UserId + RoleId
        (1b: bounds Permissions.FeatureId/Action and Roles.Code/TenantId, which were
            nvarchar(max) and therefore could not be indexed)
     3. Creates the integrity / lookup indexes (only if missing)
          unique, filtered on IsDeleted = 0:
            UX_UserRoles_User_Role, UX_RolePermissions_Role_Permission, UX_Permissions_Feature_Action
          unique only when the data allows it, otherwise a normal index + a warning:
            Permissions(Code), Roles(TenantId, Code), AppFeatures(Code)
          lookup: IX_AppFeatures_ParentFeatureId, IX_RbacAuditLogs_CreatedOn

   Notes
     - Mirrors the index configuration in ApplicationDbContext (names match).
     - Does NOT touch __EFMigrationsHistory. When you later run
       "dotnet ef migrations add ...", edit the generated Up() to skip objects
       that already exist (or drop them first), then apply it.
     - Take a backup before running on production.
   ============================================================================ */

SET NOCOUNT ON;
SET QUOTED_IDENTIFIER ON;
SET ANSI_NULLS ON;
GO

BEGIN TRANSACTION;
BEGIN TRY

/* ---- 0. PayslipRequests.RowVersion ------------------------------------- */
IF OBJECT_ID(N'[dbo].[PayslipRequests]', N'U') IS NOT NULL
   AND NOT EXISTS (SELECT 1 FROM sys.columns
                   WHERE object_id = OBJECT_ID(N'[dbo].[PayslipRequests]') AND name = N'RowVersion')
BEGIN
    ALTER TABLE [dbo].[PayslipRequests] ADD [RowVersion] rowversion NULL;
    PRINT 'Added PayslipRequests.RowVersion';
END

/* ---- 1. RbacAuditLogs --------------------------------------------------- */
IF OBJECT_ID(N'[dbo].[RbacAuditLogs]', N'U') IS NULL
BEGIN
    CREATE TABLE [dbo].[RbacAuditLogs]
    (
        [Id]          nvarchar(450)  NOT NULL,
        [TenantId]    nvarchar(max)  NULL,
        [IsDeleted]   bit            NOT NULL CONSTRAINT [DF_RbacAuditLogs_IsDeleted] DEFAULT (0),
        [CreatedOn]   datetime2      NOT NULL CONSTRAINT [DF_RbacAuditLogs_CreatedOn] DEFAULT (SYSUTCDATETIME()),
        [CreatedBy]   nvarchar(max)  NOT NULL CONSTRAINT [DF_RbacAuditLogs_CreatedBy] DEFAULT (N'System'),
        [ModifiedOn]  datetime2      NULL,
        [ModifiedBy]  nvarchar(max)  NULL,
        [IsActive]    bit            NOT NULL CONSTRAINT [DF_RbacAuditLogs_IsActive] DEFAULT (1),
        [EntityType]  nvarchar(50)   NOT NULL,
        [EntityId]    nvarchar(max)  NULL,
        [Action]      nvarchar(50)   NOT NULL,
        [OldValue]    nvarchar(max)  NULL,
        [NewValue]    nvarchar(max)  NULL,
        [PerformedBy] nvarchar(max)  NULL,
        [IpAddress]   nvarchar(64)   NULL,
        [UserAgent]   nvarchar(300)  NULL,
        CONSTRAINT [PK_RbacAuditLogs] PRIMARY KEY CLUSTERED ([Id])
    );
    PRINT 'Created RbacAuditLogs';
END

/* ---- 1a. Drop the unique indexes from an earlier (partial) run ----------
   The cleanup below repoints / soft-deletes rows and can briefly collide with
   them. Section 3 recreates every one of these once the data is clean.      */
IF EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'UX_RolePermissions_Role_Permission' AND object_id = OBJECT_ID(N'[dbo].[RolePermissions]'))
    DROP INDEX [UX_RolePermissions_Role_Permission] ON [dbo].[RolePermissions];
IF EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'UX_UserRoles_User_Role' AND object_id = OBJECT_ID(N'[dbo].[UserRoles]'))
    DROP INDEX [UX_UserRoles_User_Role] ON [dbo].[UserRoles];
IF EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'UX_Permissions_Feature_Action' AND object_id = OBJECT_ID(N'[dbo].[Permissions]'))
    DROP INDEX [UX_Permissions_Feature_Action] ON [dbo].[Permissions];

/* ---- 1b. Give the key columns a bounded length ------------------------
   Permissions.FeatureId / Action and Roles.Code / TenantId were nvarchar(max),
   which SQL Server cannot use as index keys. Each column is only altered when it
   is still nvarchar(max) AND every existing value fits - otherwise the script
   stops (rolled back) with a clear message. Nullability is preserved.        */
DECLARE @cols TABLE (TableName sysname, ColumnName sysname, NewLen int);
INSERT INTO @cols VALUES (N'Permissions', N'FeatureId', 100), (N'Permissions', N'Action', 50),
                         (N'Roles', N'Code', 100), (N'Roles', N'TenantId', 450);

DECLARE @t sysname, @c sysname, @len int, @nullable bit, @maxlen int, @sql nvarchar(max);
DECLARE col_cur CURSOR LOCAL FAST_FORWARD FOR SELECT TableName, ColumnName, NewLen FROM @cols;
OPEN col_cur;
FETCH NEXT FROM col_cur INTO @t, @c, @len;
WHILE @@FETCH_STATUS = 0
BEGIN
    SET @maxlen = NULL; SET @nullable = NULL;
    SELECT @maxlen = max_length, @nullable = is_nullable
    FROM sys.columns WHERE object_id = OBJECT_ID(N'[dbo].[' + @t + N']') AND name = @c;

    IF @maxlen = -1   -- still nvarchar(max)
    BEGIN
        DECLARE @tooLong int;
        SET @sql = N'SELECT @n = COUNT(*) FROM [dbo].[' + @t + N'] WHERE LEN([' + @c + N']) > ' + CAST(@len AS nvarchar(10));
        EXEC sp_executesql @sql, N'@n int OUTPUT', @n = @tooLong OUTPUT;
        IF @tooLong > 0
        BEGIN
            DECLARE @m nvarchar(400) = N'Cannot shorten ' + @t + N'.' + @c + N' to ' + CAST(@len AS nvarchar(10)) + N' characters: ' + CAST(@tooLong AS nvarchar(10)) + N' value(s) are longer.';
            RAISERROR(@m, 16, 1);
        END

        SET @sql = N'ALTER TABLE [dbo].[' + @t + N'] ALTER COLUMN [' + @c + N'] nvarchar(' + CAST(@len AS nvarchar(10)) + N') '
                 + CASE WHEN @nullable = 1 THEN N'NULL' ELSE N'NOT NULL' END;
        EXEC sp_executesql @sql;
        PRINT 'Altered ' + @t + '.' + @c + ' to nvarchar(' + CAST(@len AS varchar(10)) + ')';
    END
    FETCH NEXT FROM col_cur INTO @t, @c, @len;
END
CLOSE col_cur; DEALLOCATE col_cur;

/* ---- 2a. Permissions: merge duplicates of (FeatureId, Action) ----------- */
IF OBJECT_ID(N'tempdb..#PermMap') IS NOT NULL DROP TABLE #PermMap;

;WITH ranked AS (
    SELECT Id, FeatureId, [Action],
           ROW_NUMBER() OVER (PARTITION BY FeatureId, [Action] ORDER BY CreatedOn, Id) AS rn
    FROM [dbo].[Permissions]
    WHERE IsDeleted = 0
)
SELECT d.Id AS DupId, k.Id AS KeepId
INTO #PermMap
FROM ranked d
JOIN ranked k ON k.rn = 1
             AND ((k.FeatureId = d.FeatureId) OR (k.FeatureId IS NULL AND d.FeatureId IS NULL))
             AND ((k.[Action]  = d.[Action])  OR (k.[Action]  IS NULL AND d.[Action]  IS NULL))
WHERE d.rn > 1;

IF EXISTS (SELECT 1 FROM #PermMap)
BEGIN
    -- role mappings follow the surviving permission (collisions are cleaned in 2b)
    UPDATE rp SET PermissionId = m.KeepId
    FROM [dbo].[RolePermissions] rp
    JOIN #PermMap m ON rp.PermissionId = m.DupId
    WHERE rp.IsDeleted = 0;

    UPDATE p SET IsDeleted = 1, IsActive = 0, ModifiedOn = SYSUTCDATETIME(), ModifiedBy = N'RBAC_Integrity.sql'
    FROM [dbo].[Permissions] p
    JOIN #PermMap m ON p.Id = m.DupId;

    DECLARE @merged int = (SELECT COUNT(*) FROM #PermMap);
    PRINT 'Merged duplicate permissions: ' + CAST(@merged AS varchar(20));
END
DROP TABLE #PermMap;

/* ---- 2b. RolePermissions: duplicates of (RoleId, PermissionId) ---------- */
;WITH ranked AS (
    SELECT Id, IsDeleted,
           ROW_NUMBER() OVER (PARTITION BY RoleId, PermissionId
                              ORDER BY CASE WHEN IsAllowed = 1 THEN 0 ELSE 1 END, CreatedOn, Id) AS rn
    FROM [dbo].[RolePermissions]
    WHERE IsDeleted = 0
)
UPDATE rp SET IsDeleted = 1, ModifiedOn = SYSUTCDATETIME(), ModifiedBy = N'RBAC_Integrity.sql'
FROM [dbo].[RolePermissions] rp
JOIN ranked r ON r.Id = rp.Id
WHERE r.rn > 1;
DECLARE @rpDup int = @@ROWCOUNT;
PRINT 'Duplicate RolePermissions soft-deleted: ' + CAST(@rpDup AS varchar(20));

/* ---- 2c. UserRoles: duplicates of (UserId, RoleId) ---------------------- */
;WITH ranked AS (
    SELECT Id, ROW_NUMBER() OVER (PARTITION BY UserId, RoleId ORDER BY CreatedOn, Id) AS rn
    FROM [dbo].[UserRoles]
    WHERE IsDeleted = 0
)
UPDATE ur SET IsDeleted = 1, ModifiedOn = SYSUTCDATETIME(), ModifiedBy = N'RBAC_Integrity.sql'
FROM [dbo].[UserRoles] ur
JOIN ranked r ON r.Id = ur.Id
WHERE r.rn > 1;
DECLARE @urDup int = @@ROWCOUNT;
PRINT 'Duplicate UserRoles soft-deleted: ' + CAST(@urDup AS varchar(20));

COMMIT TRANSACTION;
END TRY
BEGIN CATCH
    IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION;
    DECLARE @msg nvarchar(4000) = ERROR_MESSAGE();
    RAISERROR(N'RBAC_Integrity.sql failed and was rolled back: %s', 16, 1, @msg);
    RETURN;
END CATCH
GO

/* ---- 3. Indexes (each one only if missing) ------------------------------ */
SET QUOTED_IDENTIFIER ON;
SET ANSI_NULLS ON;
GO

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'UX_UserRoles_User_Role' AND object_id = OBJECT_ID(N'[dbo].[UserRoles]'))
    CREATE UNIQUE NONCLUSTERED INDEX [UX_UserRoles_User_Role]
        ON [dbo].[UserRoles] ([UserId], [RoleId]) WHERE [IsDeleted] = 0;

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'UX_RolePermissions_Role_Permission' AND object_id = OBJECT_ID(N'[dbo].[RolePermissions]'))
    CREATE UNIQUE NONCLUSTERED INDEX [UX_RolePermissions_Role_Permission]
        ON [dbo].[RolePermissions] ([RoleId], [PermissionId]) INCLUDE ([IsAllowed]) WHERE [IsDeleted] = 0;

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'UX_Permissions_Feature_Action' AND object_id = OBJECT_ID(N'[dbo].[Permissions]'))
    CREATE UNIQUE NONCLUSTERED INDEX [UX_Permissions_Feature_Action]
        ON [dbo].[Permissions] ([FeatureId], [Action]) WHERE [IsDeleted] = 0;

-- Permissions(Code): unique when the data allows it
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name IN (N'UX_Permissions_Code', N'IX_Permissions_Code') AND object_id = OBJECT_ID(N'[dbo].[Permissions]'))
BEGIN
    IF EXISTS (SELECT Code FROM [dbo].[Permissions] WHERE IsDeleted = 0 GROUP BY Code HAVING COUNT(*) > 1)
    BEGIN
        CREATE NONCLUSTERED INDEX [IX_Permissions_Code] ON [dbo].[Permissions] ([Code]);
        PRINT 'WARNING: duplicate Permissions.Code values exist - created a NON-unique index. Fix the duplicates, then drop IX_Permissions_Code and create UX_Permissions_Code.';
    END
    ELSE
        CREATE UNIQUE NONCLUSTERED INDEX [UX_Permissions_Code] ON [dbo].[Permissions] ([Code]) WHERE [IsDeleted] = 0;
END

-- Roles(TenantId, Code): unique per tenant when the data allows it
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name IN (N'UX_Roles_Tenant_Code', N'IX_Roles_Tenant_Code') AND object_id = OBJECT_ID(N'[dbo].[Roles]'))
BEGIN
    IF EXISTS (SELECT 1 FROM [dbo].[Roles] WHERE IsDeleted = 0 GROUP BY TenantId, Code HAVING COUNT(*) > 1)
    BEGIN
        CREATE NONCLUSTERED INDEX [IX_Roles_Tenant_Code] ON [dbo].[Roles] ([TenantId], [Code]);
        PRINT 'WARNING: duplicate Roles.Code values within a tenant exist - created a NON-unique index.';
    END
    ELSE
        CREATE UNIQUE NONCLUSTERED INDEX [UX_Roles_Tenant_Code] ON [dbo].[Roles] ([TenantId], [Code]) WHERE [IsDeleted] = 0;
END

-- AppFeatures(Code): unique when the data allows it (known to contain duplicates in some databases)
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name IN (N'UX_AppFeatures_Code', N'IX_AppFeatures_Code') AND object_id = OBJECT_ID(N'[dbo].[AppFeatures]'))
BEGIN
    IF EXISTS (SELECT Code FROM [dbo].[AppFeatures] WHERE IsDeleted = 0 GROUP BY Code HAVING COUNT(*) > 1)
    BEGIN
        CREATE NONCLUSTERED INDEX [IX_AppFeatures_Code] ON [dbo].[AppFeatures] ([Code]);
        PRINT 'WARNING: duplicate AppFeatures.Code values exist - created a NON-unique index.';
    END
    ELSE
        CREATE UNIQUE NONCLUSTERED INDEX [UX_AppFeatures_Code] ON [dbo].[AppFeatures] ([Code]) WHERE [IsDeleted] = 0;
END

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_AppFeatures_ParentFeatureId' AND object_id = OBJECT_ID(N'[dbo].[AppFeatures]'))
    CREATE NONCLUSTERED INDEX [IX_AppFeatures_ParentFeatureId] ON [dbo].[AppFeatures] ([ParentFeatureId]);

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_RbacAuditLogs_CreatedOn' AND object_id = OBJECT_ID(N'[dbo].[RbacAuditLogs]'))
    CREATE NONCLUSTERED INDEX [IX_RbacAuditLogs_CreatedOn] ON [dbo].[RbacAuditLogs] ([CreatedOn] DESC);

PRINT 'RBAC_Integrity.sql completed.';
GO
