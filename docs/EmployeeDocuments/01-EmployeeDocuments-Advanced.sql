/* Employee Documents - advanced management (status, verification, reminders, audit, bulk workflows)
   ADDITIVE ONLY: five new columns on dbo.EmployeeDocuments, one new audit table, indexes and permission rows.
   No row is deleted, no column dropped, no file touched. Idempotent - safe to run again.

   Existing documents keep working: DocumentStatus defaults to 'Active'; VerificationStatus is back-filled from IsVerified
   (Verified when IsVerified = 1, otherwise Pending).

   Default is a dry run (ROLLBACK); set @Commit = 1 to apply. */
DECLARE @Commit bit = 0;
DECLARE @ExtraRoleNames nvarchar(max) = N'';      -- roles that get Delete + Export too (View/Create/Edit are kept as they are)  e.g. N'HR Admin,HR Manager'
DECLARE @ApproverRoleNames nvarchar(max) = N'';   -- roles that also get Approve (verify / reject documents)

SET XACT_ABORT ON;
BEGIN TRAN;

---------------------------------------------------------------------------------------------------
-- 1. Columns on EmployeeDocuments
---------------------------------------------------------------------------------------------------
IF COL_LENGTH('dbo.EmployeeDocuments', 'DocumentStatus') IS NULL
    ALTER TABLE dbo.EmployeeDocuments ADD DocumentStatus nvarchar(20) NOT NULL CONSTRAINT DF_EmployeeDocuments_DocumentStatus DEFAULT N'Active';
IF COL_LENGTH('dbo.EmployeeDocuments', 'VerificationStatus') IS NULL
    ALTER TABLE dbo.EmployeeDocuments ADD VerificationStatus nvarchar(20) NOT NULL CONSTRAINT DF_EmployeeDocuments_VerificationStatus DEFAULT N'Pending';
IF COL_LENGTH('dbo.EmployeeDocuments', 'ExpiryReminderEnabled') IS NULL
    ALTER TABLE dbo.EmployeeDocuments ADD ExpiryReminderEnabled bit NOT NULL CONSTRAINT DF_EmployeeDocuments_ExpiryReminder DEFAULT 0;
IF COL_LENGTH('dbo.EmployeeDocuments', 'LastReminderSentOn') IS NULL
    ALTER TABLE dbo.EmployeeDocuments ADD LastReminderSentOn datetime2 NULL;
IF COL_LENGTH('dbo.EmployeeDocuments', 'ApplyToCompliance') IS NULL
    ALTER TABLE dbo.EmployeeDocuments ADD ApplyToCompliance bit NOT NULL CONSTRAINT DF_EmployeeDocuments_ApplyCompliance DEFAULT 0;

-- back-fill (dynamic SQL: the columns above do not exist at compile time of this batch on a first run)
EXEC(N'UPDATE dbo.EmployeeDocuments SET VerificationStatus = N''Verified'' WHERE IsVerified = 1 AND VerificationStatus = N''Pending''');

---------------------------------------------------------------------------------------------------
-- 2. Audit table (no FK on purpose: history must outlive a soft-deleted document)
---------------------------------------------------------------------------------------------------
IF OBJECT_ID(N'dbo.EmployeeDocumentAuditLogs') IS NULL
CREATE TABLE dbo.EmployeeDocumentAuditLogs (
    Id nvarchar(450) NOT NULL CONSTRAINT PK_EmployeeDocumentAuditLogs PRIMARY KEY,
    TenantId nvarchar(450) NULL,
    IsDeleted bit NOT NULL CONSTRAINT DF_EmpDocAudit_IsDeleted DEFAULT 0,
    DeletedOn datetime2 NULL, DeletedBy nvarchar(max) NULL,
    CreatedOn datetime2 NOT NULL, CreatedBy nvarchar(max) NOT NULL,
    ModifiedOn datetime2 NULL, ModifiedBy nvarchar(max) NULL,
    IsActive bit NOT NULL CONSTRAINT DF_EmpDocAudit_IsActive DEFAULT 1,

    DocumentId nvarchar(450) NOT NULL,
    EmployeeId nvarchar(450) NULL,
    Action nvarchar(40) NOT NULL,
    OldValue nvarchar(500) NULL,
    NewValue nvarchar(500) NULL,
    Details nvarchar(1000) NULL,
    BatchId nvarchar(50) NULL,
    PerformedBy nvarchar(450) NULL,
    PerformedOn datetime2 NOT NULL
);

---------------------------------------------------------------------------------------------------
-- 3. Indexes (server-side filtering / paging). TenantId on EmployeeDocuments is nvarchar(max) and cannot be indexed, so it is left out.
---------------------------------------------------------------------------------------------------
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name='IX_EmployeeDocuments_Employee_Type' AND object_id=OBJECT_ID('dbo.EmployeeDocuments'))
    EXEC(N'CREATE INDEX IX_EmployeeDocuments_Employee_Type ON dbo.EmployeeDocuments(EmployeeId, DocumentType)');
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name='IX_EmployeeDocuments_ExpiryDate' AND object_id=OBJECT_ID('dbo.EmployeeDocuments'))
    EXEC(N'CREATE INDEX IX_EmployeeDocuments_ExpiryDate ON dbo.EmployeeDocuments(ExpiryDate)');
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name='IX_EmployeeDocuments_Status' AND object_id=OBJECT_ID('dbo.EmployeeDocuments'))
    EXEC(N'CREATE INDEX IX_EmployeeDocuments_Status ON dbo.EmployeeDocuments(DocumentStatus, VerificationStatus)');
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name='IX_EmpDocAudit_Document' AND object_id=OBJECT_ID('dbo.EmployeeDocumentAuditLogs'))
    CREATE INDEX IX_EmpDocAudit_Document ON dbo.EmployeeDocumentAuditLogs(DocumentId);
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name='IX_EmpDocAudit_Employee' AND object_id=OBJECT_ID('dbo.EmployeeDocumentAuditLogs'))
    CREATE INDEX IX_EmpDocAudit_Employee ON dbo.EmployeeDocumentAuditLogs(EmployeeId);

---------------------------------------------------------------------------------------------------
-- 4. Pre-flight report (read-only): documents whose expiry is before issue (they will be flagged when next edited)
---------------------------------------------------------------------------------------------------
SELECT 'Expiry before issue date (existing data)' AS Check_, COUNT(*) AS Documents
FROM dbo.EmployeeDocuments WHERE IsDeleted = 0 AND IssueDate IS NOT NULL AND ExpiryDate IS NOT NULL AND ExpiryDate < IssueDate;

---------------------------------------------------------------------------------------------------
-- 5. Permissions for EMPLOYEE_DOCUMENT: View, Create, Edit (already used), plus Delete, Approve (verify/reject), Export (ZIP / Excel).
--    Nothing is granted automatically; System Configurator already receives every action. Name the roles in the lists at the top.
--    (Restart the API once first so DbSeeder switches on Delete / Approve / Export for the feature.)
---------------------------------------------------------------------------------------------------
DECLARE @actions TABLE (Action nvarchar(50), Ord int);
INSERT INTO @actions VALUES (N'View',1),(N'Create',2),(N'Edit',3),(N'Delete',4),(N'Approve',5),(N'Export',6);

DECLARE @featureTenant nvarchar(450), @featureModule nvarchar(100);
SELECT TOP 1 @featureTenant = TenantId, @featureModule = Module FROM dbo.AppFeatures WHERE Code = 'EMPLOYEE_DOCUMENT' AND IsDeleted = 0;

IF @featureModule IS NULL
    PRINT 'NOTE: AppFeatures has no EMPLOYEE_DOCUMENT row - start the API once (DbSeeder creates it), then run this script again for the permission part.';
ELSE
BEGIN
    INSERT INTO dbo.Permissions (Id, TenantId, IsDeleted, CreatedOn, CreatedBy, IsActive, Name, Code, Module, FeatureId, Action, Description, DisplayOrder)
    SELECT 'P' + REPLACE(CONVERT(nvarchar(36), NEWID()), '-', ''), @featureTenant, 0, SYSUTCDATETIME(), N'system', 1,
           N'Employee Document - ' + a.Action, UPPER('EMPLOYEE_DOCUMENT_' + a.Action), @featureModule, 'EMPLOYEE_DOCUMENT', a.Action, NULL, 700 + a.Ord
    FROM @actions a
    WHERE NOT EXISTS (SELECT 1 FROM dbo.Permissions p WHERE p.IsDeleted = 0 AND p.FeatureId = 'EMPLOYEE_DOCUMENT' AND p.Action = a.Action)
      AND NOT EXISTS (SELECT 1 FROM dbo.Permissions p WHERE p.IsDeleted = 0 AND p.Code = UPPER('EMPLOYEE_DOCUMENT_' + a.Action));

    IF LEN(@ExtraRoleNames) > 0
    INSERT INTO dbo.RolePermissions (Id, TenantId, IsDeleted, CreatedOn, CreatedBy, IsActive, RoleId, PermissionId, IsAllowed)
    SELECT 'RP' + REPLACE(CONVERT(nvarchar(36), NEWID()), '-', ''), r.TenantId, 0, SYSUTCDATETIME(), N'system', 1, r.Id, p.Id, 1
    FROM dbo.Roles r
    JOIN STRING_SPLIT(@ExtraRoleNames, ',') s ON LTRIM(RTRIM(s.value)) = r.Name
    JOIN dbo.Permissions p ON p.FeatureId = 'EMPLOYEE_DOCUMENT' AND p.IsDeleted = 0 AND p.Action IN ('Delete','Export')
    WHERE r.IsDeleted = 0
      AND NOT EXISTS (SELECT 1 FROM dbo.RolePermissions x WHERE x.RoleId = r.Id AND x.PermissionId = p.Id AND x.IsDeleted = 0);

    IF LEN(@ApproverRoleNames) > 0
    INSERT INTO dbo.RolePermissions (Id, TenantId, IsDeleted, CreatedOn, CreatedBy, IsActive, RoleId, PermissionId, IsAllowed)
    SELECT 'RP' + REPLACE(CONVERT(nvarchar(36), NEWID()), '-', ''), r.TenantId, 0, SYSUTCDATETIME(), N'system', 1, r.Id, p.Id, 1
    FROM dbo.Roles r
    JOIN STRING_SPLIT(@ApproverRoleNames, ',') s ON LTRIM(RTRIM(s.value)) = r.Name
    JOIN dbo.Permissions p ON p.FeatureId = 'EMPLOYEE_DOCUMENT' AND p.IsDeleted = 0 AND p.Action = 'Approve'
    WHERE r.IsDeleted = 0
      AND NOT EXISTS (SELECT 1 FROM dbo.RolePermissions x WHERE x.RoleId = r.Id AND x.PermissionId = p.Id AND x.IsDeleted = 0);
END

---------------------------------------------------------------------------------------------------
-- Report
---------------------------------------------------------------------------------------------------
SELECT 'EmployeeDocuments' AS TableName, COUNT(*) AS Rows_ FROM dbo.EmployeeDocuments
UNION ALL SELECT 'EmployeeDocumentAuditLogs', COUNT(*) FROM dbo.EmployeeDocumentAuditLogs;

IF @Commit = 1 BEGIN COMMIT; PRINT 'COMMITTED'; END
ELSE BEGIN ROLLBACK; PRINT 'DRY RUN - rolled back. Set @Commit = 1 to apply.'; END
