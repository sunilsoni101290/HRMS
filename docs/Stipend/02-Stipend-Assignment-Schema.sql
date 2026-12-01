/* Stipend Salary Management - Phase 2 schema (Stipend Assignment + revisions). Idempotent; adds tables only.
   Requires 01-Stipend-Structure-Schema.sql. Default is a dry run (ROLLBACK); set @Commit = 1 to apply.
   The "Stipend Assignment" menu row (STIPEND_ASSIGNMENT) is created under Payroll by DbSeeder on the next app start. */
DECLARE @Commit bit = 0;
SET XACT_ABORT ON;
BEGIN TRAN;

IF OBJECT_ID(N'dbo.StipendSalaryStructures') IS NULL
BEGIN ROLLBACK; THROW 50000, 'dbo.StipendSalaryStructures not found - run 01-Stipend-Structure-Schema.sql first.', 1; END

IF OBJECT_ID(N'dbo.StipendSalaryAssignments') IS NULL
CREATE TABLE dbo.StipendSalaryAssignments (
    Id nvarchar(450) NOT NULL PRIMARY KEY,
    TenantId nvarchar(450) NULL, IsDeleted bit NOT NULL DEFAULT 0, DeletedOn datetime2 NULL, DeletedBy nvarchar(max) NULL,
    CreatedOn datetime2 NOT NULL, CreatedBy nvarchar(max) NOT NULL, ModifiedOn datetime2 NULL, ModifiedBy nvarchar(max) NULL,
    IsActive bit NOT NULL DEFAULT 1,
    EmployeeId nvarchar(450) NOT NULL, CompanyId nvarchar(450) NULL,
    StructureId nvarchar(450) NOT NULL, StructureCode nvarchar(30) NOT NULL, StructureVersion int NOT NULL,
    CalculationMethod int NOT NULL DEFAULT 1, Amount decimal(18,2) NOT NULL DEFAULT 0, PaymentFrequency nvarchar(20) NOT NULL DEFAULT 'Monthly',
    EffectiveFrom datetime2 NOT NULL, EffectiveTo datetime2 NULL,
    PaymentMethod nvarchar(30) NOT NULL DEFAULT 'BankTransfer', BankAccountId nvarchar(450) NULL, BankAccountReference nvarchar(120) NULL,
    Remarks nvarchar(500) NULL, Status int NOT NULL DEFAULT 1, RevisionOfId nvarchar(max) NULL,
    OverrideReason nvarchar(500) NULL, OverrideBy nvarchar(max) NULL,
    CONSTRAINT FK_StipendSalaryAssignments_Employees FOREIGN KEY (EmployeeId) REFERENCES dbo.Employees(Id),
    CONSTRAINT FK_StipendSalaryAssignments_Structures FOREIGN KEY (StructureId) REFERENCES dbo.StipendSalaryStructures(Id)
);
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_StipendSalaryAssignments_TenantId_EmployeeId_EffectiveFrom')
    CREATE INDEX IX_StipendSalaryAssignments_TenantId_EmployeeId_EffectiveFrom ON dbo.StipendSalaryAssignments(TenantId, EmployeeId, EffectiveFrom);
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_StipendSalaryAssignments_TenantId_StructureId')
    CREATE INDEX IX_StipendSalaryAssignments_TenantId_StructureId ON dbo.StipendSalaryAssignments(TenantId, StructureId);

IF OBJECT_ID(N'dbo.StipendSalaryRevisions') IS NULL
CREATE TABLE dbo.StipendSalaryRevisions (
    Id nvarchar(450) NOT NULL PRIMARY KEY,
    TenantId nvarchar(450) NULL, IsDeleted bit NOT NULL DEFAULT 0, DeletedOn datetime2 NULL, DeletedBy nvarchar(max) NULL,
    CreatedOn datetime2 NOT NULL, CreatedBy nvarchar(max) NOT NULL, ModifiedOn datetime2 NULL, ModifiedBy nvarchar(max) NULL,
    IsActive bit NOT NULL DEFAULT 1,
    EmployeeId nvarchar(450) NOT NULL, OldAssignmentId nvarchar(450) NOT NULL, NewAssignmentId nvarchar(450) NOT NULL,
    OldStructureCode nvarchar(30) NULL, NewStructureCode nvarchar(30) NULL,
    OldAmount decimal(18,2) NOT NULL DEFAULT 0, NewAmount decimal(18,2) NOT NULL DEFAULT 0,
    EffectiveFrom datetime2 NOT NULL, Reason nvarchar(500) NULL, RevisedBy nvarchar(450) NULL, RevisedOn datetime2 NOT NULL
);
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_StipendSalaryRevisions_TenantId_EmployeeId_EffectiveFrom')
    CREATE INDEX IX_StipendSalaryRevisions_TenantId_EmployeeId_EffectiveFrom ON dbo.StipendSalaryRevisions(TenantId, EmployeeId, EffectiveFrom);

IF @Commit = 1 BEGIN COMMIT; PRINT 'COMMITTED'; END
ELSE BEGIN ROLLBACK; PRINT 'DRY RUN - rolled back. Set @Commit = 1 to apply.'; END
