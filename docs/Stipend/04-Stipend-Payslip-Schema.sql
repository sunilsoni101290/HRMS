/* Stipend Salary Management - Phase 4 schema (Stipend Payslip issue records). Idempotent; adds one table.
   Requires 03-Stipend-Processing-Schema.sql. Default is a dry run (ROLLBACK); set @Commit = 1 to apply.
   The "Stipend Payslip" menu row (STIPEND_PAYSLIP) is created under Payroll by DbSeeder on the next app start. */
DECLARE @Commit bit = 0;
SET XACT_ABORT ON;
BEGIN TRAN;

IF OBJECT_ID(N'dbo.StipendProcessingDetails') IS NULL
BEGIN ROLLBACK; THROW 50000, 'dbo.StipendProcessingDetails not found - run 03-Stipend-Processing-Schema.sql first.', 1; END

IF OBJECT_ID(N'dbo.StipendPayslips') IS NULL
CREATE TABLE dbo.StipendPayslips (
    Id nvarchar(450) NOT NULL PRIMARY KEY,
    TenantId nvarchar(450) NULL, IsDeleted bit NOT NULL DEFAULT 0, DeletedOn datetime2 NULL, DeletedBy nvarchar(max) NULL,
    CreatedOn datetime2 NOT NULL, CreatedBy nvarchar(max) NOT NULL, ModifiedOn datetime2 NULL, ModifiedBy nvarchar(max) NULL,
    IsActive bit NOT NULL DEFAULT 1,
    DetailId nvarchar(450) NOT NULL, ProcessingId nvarchar(450) NOT NULL, EmployeeId nvarchar(450) NOT NULL, PayslipNumber nvarchar(60) NOT NULL,
    PeriodYear int NOT NULL, PeriodMonth int NOT NULL, NetAmount decimal(18,2) NOT NULL DEFAULT 0,
    GeneratedOn datetime2 NOT NULL, GeneratedBy nvarchar(450) NULL, LastEmailedOn datetime2 NULL, EmailCount int NOT NULL DEFAULT 0
);
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_StipendPayslips_TenantId_DetailId')
    CREATE UNIQUE INDEX IX_StipendPayslips_TenantId_DetailId ON dbo.StipendPayslips(TenantId, DetailId) WHERE IsDeleted = 0;
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_StipendPayslips_TenantId_EmployeeId_PeriodYear_PeriodMonth')
    CREATE INDEX IX_StipendPayslips_TenantId_EmployeeId_PeriodYear_PeriodMonth ON dbo.StipendPayslips(TenantId, EmployeeId, PeriodYear, PeriodMonth);

IF @Commit = 1 BEGIN COMMIT; PRINT 'COMMITTED'; END
ELSE BEGIN ROLLBACK; PRINT 'DRY RUN - rolled back. Set @Commit = 1 to apply.'; END
