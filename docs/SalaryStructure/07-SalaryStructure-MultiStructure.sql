/* Salary Structure - multiple structures, lifecycle, versioning, assignment effective-to, delete safety, permissions.
   Idempotent. Nothing is dropped; existing structures keep working:
     - every existing structure gets a generated Structure Code (SS-0001...), Status = Active/Inactive from IsActive, SalaryType = Custom, Version 1
     - existing employee assignments (SalaryStructures) are untouched (only new nullable columns are added)
   Does NOT add any unique constraint on Status / IsActive: any number of structures may be Active together.
   Default is a dry run (ROLLBACK); set @Commit = 1 to apply.
   After applying: restart the API (permission cache) and, if you want specific roles to manage structures, set @ExtraRoleNames. */
DECLARE @Commit bit = 0;
DECLARE @ExtraRoleNames nvarchar(max) = N'';   -- e.g. N'HR Admin,Admin' : these roles get ALL 8 Salary Structure permissions

SET XACT_ABORT ON;
BEGIN TRAN;

DECLARE @sql nvarchar(max);
DECLARE @statusAdded bit = 0, @versionAdded bit = 0;

---------------------------------------------------------------------------------------------------
-- 1. SalaryTemplates: new columns
---------------------------------------------------------------------------------------------------
IF COL_LENGTH('dbo.SalaryTemplates', 'Code') IS NULL ALTER TABLE dbo.SalaryTemplates ADD Code nvarchar(50) NULL;
IF COL_LENGTH('dbo.SalaryTemplates', 'SalaryType') IS NULL ALTER TABLE dbo.SalaryTemplates ADD SalaryType nvarchar(30) NOT NULL CONSTRAINT DF_SalaryTemplates_SalaryType DEFAULT 'Custom';
IF COL_LENGTH('dbo.SalaryTemplates', 'DepartmentId') IS NULL ALTER TABLE dbo.SalaryTemplates ADD DepartmentId nvarchar(450) NULL;
IF COL_LENGTH('dbo.SalaryTemplates', 'CtcSalaryPolicyId') IS NULL ALTER TABLE dbo.SalaryTemplates ADD CtcSalaryPolicyId nvarchar(450) NULL;
IF COL_LENGTH('dbo.SalaryTemplates', 'EffectiveTo') IS NULL ALTER TABLE dbo.SalaryTemplates ADD EffectiveTo datetime2 NULL;
IF COL_LENGTH('dbo.SalaryTemplates', 'Status') IS NULL
BEGIN
    ALTER TABLE dbo.SalaryTemplates ADD Status nvarchar(20) NOT NULL CONSTRAINT DF_SalaryTemplates_Status DEFAULT 'Draft';
    SET @statusAdded = 1;
END
IF COL_LENGTH('dbo.SalaryTemplates', 'Version') IS NULL ALTER TABLE dbo.SalaryTemplates ADD Version int NOT NULL CONSTRAINT DF_SalaryTemplates_Version DEFAULT 1;
IF COL_LENGTH('dbo.SalaryTemplates', 'AllowEmployeeOverride') IS NULL ALTER TABLE dbo.SalaryTemplates ADD AllowEmployeeOverride bit NOT NULL CONSTRAINT DF_SalaryTemplates_AllowEmployeeOverride DEFAULT 1;
IF COL_LENGTH('dbo.SalaryTemplates', 'ApprovedBy') IS NULL ALTER TABLE dbo.SalaryTemplates ADD ApprovedBy nvarchar(max) NULL;
IF COL_LENGTH('dbo.SalaryTemplates', 'ApprovedOn') IS NULL ALTER TABLE dbo.SalaryTemplates ADD ApprovedOn datetime2 NULL;

-- Existing structures: status follows the old Active flag (only the first time, so later edits are never overwritten).
IF @statusAdded = 1
    EXEC(N'UPDATE dbo.SalaryTemplates SET Status = CASE WHEN IsActive = 1 THEN ''Active'' ELSE ''Inactive'' END;');

-- Existing structures without a code: SS-0001.. per tenant, oldest first (only rows still NULL, so re-runs are safe).
EXEC(N'
;WITH numbered AS (
    SELECT Id,
           ROW_NUMBER() OVER (PARTITION BY TenantId ORDER BY CreatedOn, Id)
         + ISNULL((SELECT MAX(TRY_CAST(SUBSTRING(t2.Code, 4, 20) AS int))
                   FROM dbo.SalaryTemplates t2
                   WHERE ISNULL(t2.TenantId, N'''') = ISNULL(t.TenantId, N'''') AND t2.Code LIKE ''SS-%''), 0) AS n
    FROM dbo.SalaryTemplates t
    WHERE Code IS NULL
)
UPDATE t SET Code = ''SS-'' + RIGHT(''0000'' + CAST(numbered.n AS nvarchar(10)), 4)
FROM dbo.SalaryTemplates t JOIN numbered ON numbered.Id = t.Id;');

---------------------------------------------------------------------------------------------------
-- 2. Foreign keys (Restrict) + indexes. NO unique index on Status/IsActive.
---------------------------------------------------------------------------------------------------
IF OBJECT_ID(N'dbo.Departments') IS NOT NULL
   AND NOT EXISTS (SELECT 1 FROM sys.foreign_keys WHERE name = 'FK_SalaryTemplates_Departments_DepartmentId')
    ALTER TABLE dbo.SalaryTemplates ADD CONSTRAINT FK_SalaryTemplates_Departments_DepartmentId
        FOREIGN KEY (DepartmentId) REFERENCES dbo.Departments(Id);

IF OBJECT_ID(N'dbo.CtcSalaryPolicies') IS NOT NULL
   AND NOT EXISTS (SELECT 1 FROM sys.foreign_keys WHERE name = 'FK_SalaryTemplates_CtcSalaryPolicies_CtcSalaryPolicyId')
    ALTER TABLE dbo.SalaryTemplates ADD CONSTRAINT FK_SalaryTemplates_CtcSalaryPolicies_CtcSalaryPolicyId
        FOREIGN KEY (CtcSalaryPolicyId) REFERENCES dbo.CtcSalaryPolicies(Id);

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_SalaryTemplates_Code' AND object_id = OBJECT_ID('dbo.SalaryTemplates'))
    CREATE INDEX IX_SalaryTemplates_Code ON dbo.SalaryTemplates(Code);
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_SalaryTemplates_Status_SalaryType' AND object_id = OBJECT_ID('dbo.SalaryTemplates'))
    CREATE INDEX IX_SalaryTemplates_Status_SalaryType ON dbo.SalaryTemplates(Status, SalaryType);

-- Structure Code unique per tenant (live rows only, so a deleted structure's code can be reused).
-- Only possible when TenantId is an indexable type (nvarchar(max) cannot be an index key - Msg 1919).
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'UX_SalaryTemplates_Tenant_Code' AND object_id = OBJECT_ID('dbo.SalaryTemplates'))
BEGIN
    IF (SELECT max_length FROM sys.columns WHERE object_id = OBJECT_ID('dbo.SalaryTemplates') AND name = 'TenantId') <> -1
        EXEC(N'CREATE UNIQUE INDEX UX_SalaryTemplates_Tenant_Code ON dbo.SalaryTemplates(TenantId, Code) WHERE IsDeleted = 0 AND Code IS NOT NULL;');
    ELSE
        PRINT 'NOTE: SalaryTemplates.TenantId is nvarchar(max), so the DB-level unique index was skipped. Uniqueness is still enforced per tenant by the application.';
END

---------------------------------------------------------------------------------------------------
-- 3. SalaryStructures (employee assignments): effective-to + traceability. Existing rows untouched.
---------------------------------------------------------------------------------------------------
IF COL_LENGTH('dbo.SalaryStructures', 'EffectiveTo') IS NULL ALTER TABLE dbo.SalaryStructures ADD EffectiveTo datetime2 NULL;
IF COL_LENGTH('dbo.SalaryStructures', 'SourceTemplateVersion') IS NULL
BEGIN
    ALTER TABLE dbo.SalaryStructures ADD SourceTemplateVersion int NULL;
    SET @versionAdded = 1;
END
IF COL_LENGTH('dbo.SalaryStructures', 'AssignmentRemarks') IS NULL ALTER TABLE dbo.SalaryStructures ADD AssignmentRemarks nvarchar(500) NULL;

IF @versionAdded = 1
    EXEC(N'UPDATE dbo.SalaryStructures SET SourceTemplateVersion = 1 WHERE SourceTemplateId IS NOT NULL;');

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_SalaryStructures_SourceTemplateId' AND object_id = OBJECT_ID('dbo.SalaryStructures'))
    CREATE INDEX IX_SalaryStructures_SourceTemplateId ON dbo.SalaryStructures(SourceTemplateId);

---------------------------------------------------------------------------------------------------
-- 4. Version history + audit tables (no foreign keys on purpose: history must survive a delete)
---------------------------------------------------------------------------------------------------
IF OBJECT_ID(N'dbo.SalaryTemplateVersions') IS NULL
CREATE TABLE dbo.SalaryTemplateVersions (
    Id nvarchar(450) NOT NULL PRIMARY KEY,
    TenantId nvarchar(450) NULL, IsDeleted bit NOT NULL DEFAULT 0, DeletedOn datetime2 NULL, DeletedBy nvarchar(max) NULL,
    CreatedOn datetime2 NOT NULL, CreatedBy nvarchar(max) NOT NULL, ModifiedOn datetime2 NULL, ModifiedBy nvarchar(max) NULL,
    IsActive bit NOT NULL DEFAULT 1,
    SalaryTemplateId nvarchar(450) NOT NULL, Version int NOT NULL,
    SnapshotJson nvarchar(max) NOT NULL, ChangeRemarks nvarchar(500) NULL
);
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_SalaryTemplateVersions_Template_Version' AND object_id = OBJECT_ID('dbo.SalaryTemplateVersions'))
    CREATE INDEX IX_SalaryTemplateVersions_Template_Version ON dbo.SalaryTemplateVersions(SalaryTemplateId, Version);

IF OBJECT_ID(N'dbo.SalaryTemplateAuditLogs') IS NULL
CREATE TABLE dbo.SalaryTemplateAuditLogs (
    Id nvarchar(450) NOT NULL PRIMARY KEY,
    TenantId nvarchar(450) NULL, IsDeleted bit NOT NULL DEFAULT 0, DeletedOn datetime2 NULL, DeletedBy nvarchar(max) NULL,
    CreatedOn datetime2 NOT NULL, CreatedBy nvarchar(max) NOT NULL, ModifiedOn datetime2 NULL, ModifiedBy nvarchar(max) NULL,
    IsActive bit NOT NULL DEFAULT 1,
    SalaryTemplateId nvarchar(450) NOT NULL, Action nvarchar(40) NOT NULL, Details nvarchar(1000) NULL,
    PerformedBy nvarchar(450) NULL, PerformedOn datetime2 NOT NULL
);
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_SalaryTemplateAuditLogs_Template' AND object_id = OBJECT_ID('dbo.SalaryTemplateAuditLogs'))
    CREATE INDEX IX_SalaryTemplateAuditLogs_Template ON dbo.SalaryTemplateAuditLogs(SalaryTemplateId);

---------------------------------------------------------------------------------------------------
-- 5. Permissions: SALARY_TEMPLATE x {View, Create, Edit, Delete, Duplicate, Assign, Approve, Deactivate}
--    Existing roles keep what they could do before: roles holding Edit also get Duplicate / Assign / Approve
--    (activate) / Deactivate. Nothing is granted to roles that had no Salary Structure access.
---------------------------------------------------------------------------------------------------
DECLARE @actions TABLE (Action nvarchar(50), Ord int);
INSERT INTO @actions VALUES (N'View',1),(N'Create',2),(N'Edit',3),(N'Delete',4),(N'Duplicate',5),(N'Assign',6),(N'Approve',7),(N'Deactivate',8);

DECLARE @featureTenant nvarchar(450), @featureModule nvarchar(100);
SELECT TOP 1 @featureTenant = TenantId, @featureModule = Module FROM dbo.AppFeatures WHERE Code = 'SALARY_TEMPLATE' AND IsDeleted = 0;

IF @featureModule IS NULL
    PRINT 'NOTE: AppFeatures has no SALARY_TEMPLATE row yet - start the API once (DbSeeder creates it) and re-run this script for the permission part.';
ELSE
BEGIN
    INSERT INTO dbo.Permissions (Id, TenantId, IsDeleted, CreatedOn, CreatedBy, IsActive, Name, Code, Module, FeatureId, Action, Description, DisplayOrder)
    SELECT 'P' + REPLACE(CONVERT(nvarchar(36), NEWID()), '-', ''), @featureTenant, 0, SYSUTCDATETIME(), N'system', 1,
           N'Salary Structure - ' + a.Action, UPPER('SALARY_TEMPLATE_' + a.Action), @featureModule, 'SALARY_TEMPLATE', a.Action, NULL, 700 + a.Ord
    FROM @actions a
    WHERE NOT EXISTS (SELECT 1 FROM dbo.Permissions p WHERE p.IsDeleted = 0 AND p.FeatureId = 'SALARY_TEMPLATE' AND p.Action = a.Action)
      AND NOT EXISTS (SELECT 1 FROM dbo.Permissions p WHERE p.IsDeleted = 0 AND p.Code = UPPER('SALARY_TEMPLATE_' + a.Action));

    -- roles that already hold Edit  -> Duplicate, Assign, Approve, Deactivate
    -- roles that already hold View  -> View (no-op) ; roles holding Delete keep Delete
    INSERT INTO dbo.RolePermissions (Id, TenantId, IsDeleted, CreatedOn, CreatedBy, IsActive, RoleId, PermissionId, IsAllowed)
    SELECT 'RP' + REPLACE(CONVERT(nvarchar(36), NEWID()), '-', ''), r.TenantId, 0, SYSUTCDATETIME(), N'system', 1, r.Id, np.Id, 1
    FROM dbo.Roles r
    JOIN dbo.RolePermissions ep ON ep.RoleId = r.Id AND ep.IsAllowed = 1 AND ep.IsDeleted = 0
    JOIN dbo.Permissions epp ON epp.Id = ep.PermissionId AND epp.FeatureId = 'SALARY_TEMPLATE' AND epp.Action = 'Edit' AND epp.IsDeleted = 0
    JOIN dbo.Permissions np ON np.FeatureId = 'SALARY_TEMPLATE' AND np.IsDeleted = 0 AND np.Action IN ('Duplicate','Assign','Approve','Deactivate')
    WHERE r.IsDeleted = 0
      AND NOT EXISTS (SELECT 1 FROM dbo.RolePermissions x WHERE x.RoleId = r.Id AND x.PermissionId = np.Id AND x.IsDeleted = 0);

    -- optional: named roles get everything
    IF LEN(@ExtraRoleNames) > 0
    INSERT INTO dbo.RolePermissions (Id, TenantId, IsDeleted, CreatedOn, CreatedBy, IsActive, RoleId, PermissionId, IsAllowed)
    SELECT 'RP' + REPLACE(CONVERT(nvarchar(36), NEWID()), '-', ''), r.TenantId, 0, SYSUTCDATETIME(), N'system', 1, r.Id, p.Id, 1
    FROM dbo.Roles r
    JOIN STRING_SPLIT(@ExtraRoleNames, ',') s ON LTRIM(RTRIM(s.value)) = r.Name
    JOIN dbo.Permissions p ON p.FeatureId = 'SALARY_TEMPLATE' AND p.IsDeleted = 0
    WHERE r.IsDeleted = 0
      AND NOT EXISTS (SELECT 1 FROM dbo.RolePermissions x WHERE x.RoleId = r.Id AND x.PermissionId = p.Id AND x.IsDeleted = 0);
END

---------------------------------------------------------------------------------------------------
-- Report
---------------------------------------------------------------------------------------------------
EXEC(N'SELECT Status, COUNT(*) AS Structures FROM dbo.SalaryTemplates WHERE IsDeleted = 0 GROUP BY Status;');
EXEC(N'SELECT Code, Name, Status, SalaryType, Version FROM dbo.SalaryTemplates WHERE IsDeleted = 0 ORDER BY Code;');
SELECT Action, COUNT(*) AS RolesGranted
FROM dbo.Permissions p JOIN dbo.RolePermissions rp ON rp.PermissionId = p.Id AND rp.IsAllowed = 1 AND rp.IsDeleted = 0
WHERE p.FeatureId = 'SALARY_TEMPLATE' AND p.IsDeleted = 0 GROUP BY Action;

IF @Commit = 1 BEGIN COMMIT; PRINT 'COMMITTED'; END
ELSE BEGIN ROLLBACK; PRINT 'DRY RUN - rolled back. Set @Commit = 1 to apply.'; END
