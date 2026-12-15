/* Employee Statutory Information (UAN / PF Member ID / ESIC IP Number)
   ADDITIVE ONLY: three new tables, their indexes and permission rows. No existing table is altered, no data is changed or dropped.
   Idempotent - safe to run again.

   Existing numbers (EmployeePFDetails / EmployeeESICDetails) are NOT copied here: the new columns are encrypted by the application, which SQL
   cannot do. After this script, open Employee Management > Statutory Register and use "Preview / Import legacy PF/ESIC" (the application encrypts
   and de-duplicates them; PF / ESIC applicability is left "Not determined" - never assumed from a number being present).

   Default is a dry run (ROLLBACK); set @Commit = 1 to apply. */
DECLARE @Commit bit = 0;
DECLARE @ExtraRoleNames nvarchar(max) = N'';      -- roles that get View/Create/Edit/Export  e.g. N'HR Admin,HR Manager'
DECLARE @VerifierRoleNames nvarchar(max) = N'';   -- roles that also get Approve (verify numbers + legacy import)

SET XACT_ABORT ON;
BEGIN TRAN;

---------------------------------------------------------------------------------------------------
-- 0. Pre-flight: duplicates in the legacy tables (the importer will skip these - fix them first if you want them imported)
---------------------------------------------------------------------------------------------------
IF OBJECT_ID(N'dbo.EmployeePFDetails') IS NOT NULL
BEGIN
    SELECT 'Legacy UAN used by more than one employee' AS Check_, UANNumber, COUNT(DISTINCT EmployeeId) AS Employees
    FROM dbo.EmployeePFDetails WHERE IsDeleted = 0 AND UANNumber IS NOT NULL AND UANNumber <> ''
    GROUP BY UANNumber HAVING COUNT(DISTINCT EmployeeId) > 1;

    SELECT 'Legacy UAN that is not 12 digits' AS Check_, EmployeeId, UANNumber
    FROM dbo.EmployeePFDetails WHERE IsDeleted = 0 AND UANNumber IS NOT NULL AND UANNumber <> ''
      AND (LEN(REPLACE(REPLACE(UANNumber,' ',''),'-','')) <> 12 OR REPLACE(REPLACE(UANNumber,' ',''),'-','') LIKE '%[^0-9]%');
END
IF OBJECT_ID(N'dbo.EmployeeESICDetails') IS NOT NULL
BEGIN
    SELECT 'Legacy ESIC number that is not 17 digits' AS Check_, EmployeeId, ESICNumber
    FROM dbo.EmployeeESICDetails WHERE IsDeleted = 0 AND ESICNumber IS NOT NULL AND ESICNumber <> ''
      AND (LEN(REPLACE(REPLACE(ESICNumber,' ',''),'-','')) <> 17 OR REPLACE(REPLACE(ESICNumber,' ',''),'-','') LIKE '%[^0-9]%');
END

---------------------------------------------------------------------------------------------------
-- 1. Tables
---------------------------------------------------------------------------------------------------
IF OBJECT_ID(N'dbo.EmployeeStatutoryDetails') IS NULL
CREATE TABLE dbo.EmployeeStatutoryDetails (
    Id nvarchar(450) NOT NULL CONSTRAINT PK_EmployeeStatutoryDetails PRIMARY KEY,
    TenantId nvarchar(450) NULL,
    IsDeleted bit NOT NULL CONSTRAINT DF_EmpStat_IsDeleted DEFAULT 0,
    DeletedOn datetime2 NULL, DeletedBy nvarchar(max) NULL,
    CreatedOn datetime2 NOT NULL, CreatedBy nvarchar(max) NOT NULL,
    ModifiedOn datetime2 NULL, ModifiedBy nvarchar(max) NULL,
    IsActive bit NOT NULL CONSTRAINT DF_EmpStat_IsActive DEFAULT 1,

    EmployeeId nvarchar(450) NOT NULL,

    UANEncrypted nvarchar(600) NULL, UANHash nvarchar(64) NULL, UANMasked nvarchar(20) NULL,
    UANVerificationStatus nvarchar(20) NOT NULL CONSTRAINT DF_EmpStat_UANVer DEFAULT 'Pending',
    UANVerifiedOn datetime2 NULL, UANVerifiedBy nvarchar(450) NULL,

    IsPFApplicable bit NULL, PFEffectiveFrom datetime2 NULL, PFEffectiveTo datetime2 NULL,
    PFMemberIdEncrypted nvarchar(600) NULL, PFMemberIdHash nvarchar(64) NULL, PFMemberIdMasked nvarchar(40) NULL,
    PFEstablishmentCode nvarchar(50) NULL, PFEstablishmentName nvarchar(150) NULL,

    IsESICApplicable bit NULL, ESICEffectiveFrom datetime2 NULL, ESICEffectiveTo datetime2 NULL,
    ESICIPEncrypted nvarchar(600) NULL, ESICIPHash nvarchar(64) NULL, ESICIPMasked nvarchar(20) NULL,
    ESICVerificationStatus nvarchar(20) NOT NULL CONSTRAINT DF_EmpStat_ESICVer DEFAULT 'Pending',
    ESICVerifiedOn datetime2 NULL, ESICVerifiedBy nvarchar(450) NULL,

    Remarks nvarchar(500) NULL,
    CONSTRAINT FK_EmployeeStatutoryDetails_Employees FOREIGN KEY (EmployeeId) REFERENCES dbo.Employees(Id)
);

IF OBJECT_ID(N'dbo.EmployeePFMemberships') IS NULL
CREATE TABLE dbo.EmployeePFMemberships (
    Id nvarchar(450) NOT NULL CONSTRAINT PK_EmployeePFMemberships PRIMARY KEY,
    TenantId nvarchar(450) NULL,
    IsDeleted bit NOT NULL CONSTRAINT DF_EmpPFM_IsDeleted DEFAULT 0,
    DeletedOn datetime2 NULL, DeletedBy nvarchar(max) NULL,
    CreatedOn datetime2 NOT NULL, CreatedBy nvarchar(max) NOT NULL,
    ModifiedOn datetime2 NULL, ModifiedBy nvarchar(max) NULL,
    IsActive bit NOT NULL CONSTRAINT DF_EmpPFM_IsActive DEFAULT 1,

    StatutoryDetailId nvarchar(450) NOT NULL,
    EmployeeId nvarchar(450) NOT NULL,
    PFMemberIdEncrypted nvarchar(600) NULL, PFMemberIdHash nvarchar(64) NULL, PFMemberIdMasked nvarchar(40) NULL,
    EstablishmentCode nvarchar(50) NULL, EstablishmentName nvarchar(150) NULL,
    EffectiveFrom datetime2 NOT NULL, EffectiveTo datetime2 NULL,
    ChangeReason nvarchar(30) NOT NULL CONSTRAINT DF_EmpPFM_Reason DEFAULT 'Initial',
    Remarks nvarchar(500) NULL,
    CONSTRAINT FK_EmployeePFMemberships_StatutoryDetails FOREIGN KEY (StatutoryDetailId) REFERENCES dbo.EmployeeStatutoryDetails(Id)
);

IF OBJECT_ID(N'dbo.EmployeeStatutoryAuditLogs') IS NULL
CREATE TABLE dbo.EmployeeStatutoryAuditLogs (
    Id nvarchar(450) NOT NULL CONSTRAINT PK_EmployeeStatutoryAuditLogs PRIMARY KEY,
    TenantId nvarchar(450) NULL,
    IsDeleted bit NOT NULL CONSTRAINT DF_EmpStatAudit_IsDeleted DEFAULT 0,
    DeletedOn datetime2 NULL, DeletedBy nvarchar(max) NULL,
    CreatedOn datetime2 NOT NULL, CreatedBy nvarchar(max) NOT NULL,
    ModifiedOn datetime2 NULL, ModifiedBy nvarchar(max) NULL,
    IsActive bit NOT NULL CONSTRAINT DF_EmpStatAudit_IsActive DEFAULT 1,

    EmployeeId nvarchar(450) NOT NULL,
    Action nvarchar(40) NOT NULL,
    Details nvarchar(1000) NULL,
    PerformedBy nvarchar(450) NULL,
    PerformedOn datetime2 NOT NULL
);

---------------------------------------------------------------------------------------------------
-- 2. Indexes. Uniqueness is on the keyed HASH of each identifier (ciphertext is not comparable), live rows only.
---------------------------------------------------------------------------------------------------
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name='UX_EmpStatutory_Employee' AND object_id=OBJECT_ID('dbo.EmployeeStatutoryDetails'))
    CREATE UNIQUE INDEX UX_EmpStatutory_Employee ON dbo.EmployeeStatutoryDetails(EmployeeId) WHERE IsDeleted = 0;
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name='UX_EmpStatutory_Tenant_UAN' AND object_id=OBJECT_ID('dbo.EmployeeStatutoryDetails'))
    CREATE UNIQUE INDEX UX_EmpStatutory_Tenant_UAN ON dbo.EmployeeStatutoryDetails(TenantId, UANHash) WHERE IsDeleted = 0 AND UANHash IS NOT NULL;
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name='UX_EmpStatutory_Tenant_ESIC' AND object_id=OBJECT_ID('dbo.EmployeeStatutoryDetails'))
    CREATE UNIQUE INDEX UX_EmpStatutory_Tenant_ESIC ON dbo.EmployeeStatutoryDetails(TenantId, ESICIPHash) WHERE IsDeleted = 0 AND ESICIPHash IS NOT NULL;
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name='UX_EmpStatutory_Tenant_PFMember' AND object_id=OBJECT_ID('dbo.EmployeeStatutoryDetails'))
    CREATE UNIQUE INDEX UX_EmpStatutory_Tenant_PFMember ON dbo.EmployeeStatutoryDetails(TenantId, PFMemberIdHash) WHERE IsDeleted = 0 AND PFMemberIdHash IS NOT NULL;

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name='IX_EmployeePFMemberships_StatutoryDetailId' AND object_id=OBJECT_ID('dbo.EmployeePFMemberships'))
    CREATE INDEX IX_EmployeePFMemberships_StatutoryDetailId ON dbo.EmployeePFMemberships(StatutoryDetailId);
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name='IX_EmpPFMembership_Employee_From' AND object_id=OBJECT_ID('dbo.EmployeePFMemberships'))
    CREATE INDEX IX_EmpPFMembership_Employee_From ON dbo.EmployeePFMemberships(EmployeeId, EffectiveFrom);
-- two employees can never hold the same CURRENT PF Member ID (history rows are closed, so a reused ID after someone leaves is fine)
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name='UX_EmpPFMembership_Tenant_OpenMember' AND object_id=OBJECT_ID('dbo.EmployeePFMemberships'))
    CREATE UNIQUE INDEX UX_EmpPFMembership_Tenant_OpenMember ON dbo.EmployeePFMemberships(TenantId, PFMemberIdHash)
        WHERE IsDeleted = 0 AND EffectiveTo IS NULL AND PFMemberIdHash IS NOT NULL;
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name='IX_EmpStatutoryAudit_Employee' AND object_id=OBJECT_ID('dbo.EmployeeStatutoryAuditLogs'))
    CREATE INDEX IX_EmpStatutoryAudit_Employee ON dbo.EmployeeStatutoryAuditLogs(EmployeeId);

---------------------------------------------------------------------------------------------------
-- 3. Permissions for feature EMPLOYEE_STATUTORY: View (masked), Create, Edit (reveal + change), Approve (verify + legacy import), Export.
--    Nothing is granted automatically except to the roles named above; System Configurator already receives every action.
--    (The feature row itself is created by DbSeeder when the API starts - restart the API, then re-run this part if it says it is missing.)
---------------------------------------------------------------------------------------------------
DECLARE @actions TABLE (Action nvarchar(50), Ord int);
INSERT INTO @actions VALUES (N'View',1),(N'Create',2),(N'Edit',3),(N'Approve',4),(N'Export',5);

DECLARE @featureTenant nvarchar(450), @featureModule nvarchar(100);
SELECT TOP 1 @featureTenant = TenantId, @featureModule = Module FROM dbo.AppFeatures WHERE Code = 'EMPLOYEE_STATUTORY' AND IsDeleted = 0;

IF @featureModule IS NULL
    PRINT 'NOTE: AppFeatures has no EMPLOYEE_STATUTORY row yet - start the API once (DbSeeder creates it), then run this script again for the permission part.';
ELSE
BEGIN
    INSERT INTO dbo.Permissions (Id, TenantId, IsDeleted, CreatedOn, CreatedBy, IsActive, Name, Code, Module, FeatureId, Action, Description, DisplayOrder)
    SELECT 'P' + REPLACE(CONVERT(nvarchar(36), NEWID()), '-', ''), @featureTenant, 0, SYSUTCDATETIME(), N'system', 1,
           N'Statutory Register - ' + a.Action, UPPER('EMPLOYEE_STATUTORY_' + a.Action), @featureModule, 'EMPLOYEE_STATUTORY', a.Action, NULL, 800 + a.Ord
    FROM @actions a
    WHERE NOT EXISTS (SELECT 1 FROM dbo.Permissions p WHERE p.IsDeleted = 0 AND p.FeatureId = 'EMPLOYEE_STATUTORY' AND p.Action = a.Action)
      AND NOT EXISTS (SELECT 1 FROM dbo.Permissions p WHERE p.IsDeleted = 0 AND p.Code = UPPER('EMPLOYEE_STATUTORY_' + a.Action));

    IF LEN(@ExtraRoleNames) > 0
    INSERT INTO dbo.RolePermissions (Id, TenantId, IsDeleted, CreatedOn, CreatedBy, IsActive, RoleId, PermissionId, IsAllowed)
    SELECT 'RP' + REPLACE(CONVERT(nvarchar(36), NEWID()), '-', ''), r.TenantId, 0, SYSUTCDATETIME(), N'system', 1, r.Id, p.Id, 1
    FROM dbo.Roles r
    JOIN STRING_SPLIT(@ExtraRoleNames, ',') s ON LTRIM(RTRIM(s.value)) = r.Name
    JOIN dbo.Permissions p ON p.FeatureId = 'EMPLOYEE_STATUTORY' AND p.IsDeleted = 0 AND p.Action IN ('View','Create','Edit','Export')
    WHERE r.IsDeleted = 0
      AND NOT EXISTS (SELECT 1 FROM dbo.RolePermissions x WHERE x.RoleId = r.Id AND x.PermissionId = p.Id AND x.IsDeleted = 0);

    IF LEN(@VerifierRoleNames) > 0
    INSERT INTO dbo.RolePermissions (Id, TenantId, IsDeleted, CreatedOn, CreatedBy, IsActive, RoleId, PermissionId, IsAllowed)
    SELECT 'RP' + REPLACE(CONVERT(nvarchar(36), NEWID()), '-', ''), r.TenantId, 0, SYSUTCDATETIME(), N'system', 1, r.Id, p.Id, 1
    FROM dbo.Roles r
    JOIN STRING_SPLIT(@VerifierRoleNames, ',') s ON LTRIM(RTRIM(s.value)) = r.Name
    JOIN dbo.Permissions p ON p.FeatureId = 'EMPLOYEE_STATUTORY' AND p.IsDeleted = 0 AND p.Action = 'Approve'
    WHERE r.IsDeleted = 0
      AND NOT EXISTS (SELECT 1 FROM dbo.RolePermissions x WHERE x.RoleId = r.Id AND x.PermissionId = p.Id AND x.IsDeleted = 0);
END

---------------------------------------------------------------------------------------------------
-- Report
---------------------------------------------------------------------------------------------------
SELECT 'EmployeeStatutoryDetails' AS TableName, COUNT(*) AS Rows_ FROM dbo.EmployeeStatutoryDetails
UNION ALL SELECT 'EmployeePFMemberships', COUNT(*) FROM dbo.EmployeePFMemberships
UNION ALL SELECT 'EmployeeStatutoryAuditLogs', COUNT(*) FROM dbo.EmployeeStatutoryAuditLogs;

IF @Commit = 1 BEGIN COMMIT; PRINT 'COMMITTED'; END
ELSE BEGIN ROLLBACK; PRINT 'DRY RUN - rolled back. Set @Commit = 1 to apply.'; END
