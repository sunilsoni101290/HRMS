/* Employee Profile dashboard - additive tables only (Employee table is NOT changed). Idempotent.
   Run in SSMS on the HRMS database. Dry run first (@Commit = 0 rolls back), then @Commit = 1. */
SET NOCOUNT ON;
DECLARE @Commit bit = 0;   -- <<< set to 1 to keep the changes

BEGIN TRAN;

IF OBJECT_ID('dbo.EmployeeProfileExtras') IS NULL
CREATE TABLE dbo.EmployeeProfileExtras (
    Id nvarchar(450) NOT NULL CONSTRAINT PK_EmployeeProfileExtras PRIMARY KEY,
    TenantId nvarchar(450) NULL,
    IsDeleted bit NOT NULL CONSTRAINT DF_EmpProfExtra_IsDeleted DEFAULT 0,
    DeletedOn datetime2 NULL, DeletedBy nvarchar(max) NULL,
    CreatedOn datetime2 NOT NULL, CreatedBy nvarchar(max) NOT NULL,
    ModifiedOn datetime2 NULL, ModifiedBy nvarchar(max) NULL,
    IsActive bit NOT NULL CONSTRAINT DF_EmpProfExtra_IsActive DEFAULT 1,

    EmployeeId nvarchar(450) NOT NULL,
    FatherName nvarchar(100) NULL, MotherName nvarchar(100) NULL,
    Category nvarchar(30) NULL, BloodGroup nvarchar(10) NULL,
    Religion nvarchar(50) NULL, Languages nvarchar(200) NULL,
    AlternateMobile nvarchar(20) NULL, PersonalEmail nvarchar(150) NULL,
    CurrentAddress nvarchar(500) NULL, PermanentAddress nvarchar(500) NULL,
    City nvarchar(100) NULL, State nvarchar(100) NULL,
    OnHold bit NOT NULL CONSTRAINT DF_EmpProfExtra_OnHold DEFAULT 0,
    HoldReason nvarchar(300) NULL, HoldSince datetime2 NULL
);

IF OBJECT_ID('dbo.EmployeeProfileAuditLogs') IS NULL
CREATE TABLE dbo.EmployeeProfileAuditLogs (
    Id nvarchar(450) NOT NULL CONSTRAINT PK_EmployeeProfileAuditLogs PRIMARY KEY,
    TenantId nvarchar(450) NULL,
    IsDeleted bit NOT NULL CONSTRAINT DF_EmpProfAudit_IsDeleted DEFAULT 0,
    DeletedOn datetime2 NULL, DeletedBy nvarchar(max) NULL,
    CreatedOn datetime2 NOT NULL, CreatedBy nvarchar(max) NOT NULL,
    ModifiedOn datetime2 NULL, ModifiedBy nvarchar(max) NULL,
    IsActive bit NOT NULL CONSTRAINT DF_EmpProfAudit_IsActive DEFAULT 1,

    EmployeeId nvarchar(450) NOT NULL,
    Action nvarchar(40) NOT NULL,
    Field nvarchar(60) NULL,
    OldValue nvarchar(500) NULL, NewValue nvarchar(500) NULL,
    PerformedBy nvarchar(450) NULL,
    PerformedOn datetime2 NOT NULL
);

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name='UX_EmployeeProfileExtras_Employee' AND object_id=OBJECT_ID('dbo.EmployeeProfileExtras'))
    EXEC(N'CREATE UNIQUE INDEX UX_EmployeeProfileExtras_Employee ON dbo.EmployeeProfileExtras(EmployeeId) WHERE IsDeleted = 0');
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name='IX_EmpProfileAudit_Employee' AND object_id=OBJECT_ID('dbo.EmployeeProfileAuditLogs'))
    CREATE INDEX IX_EmpProfileAudit_Employee ON dbo.EmployeeProfileAuditLogs(EmployeeId);

SELECT 'EmployeeProfileExtras' AS [Table], COUNT(*) AS Rows FROM dbo.EmployeeProfileExtras
UNION ALL SELECT 'EmployeeProfileAuditLogs', COUNT(*) FROM dbo.EmployeeProfileAuditLogs;

IF @Commit = 1 BEGIN COMMIT; PRINT 'Committed.'; END
ELSE BEGIN ROLLBACK; PRINT 'Dry run only - rolled back. Set @Commit = 1 to apply.'; END
