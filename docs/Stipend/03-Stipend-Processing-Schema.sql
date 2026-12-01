/* Stipend Salary Management - Phase 3 schema (Stipend Processing). Idempotent; adds tables only.
   Requires 01 and 02 scripts. Default is a dry run (ROLLBACK); set @Commit = 1 to apply.
   The "Stipend Processing" menu row (STIPEND_PROCESSING) is created under Payroll by DbSeeder on the next app start. */
DECLARE @Commit bit = 0;
SET XACT_ABORT ON;
BEGIN TRAN;

IF OBJECT_ID(N'dbo.StipendSalaryAssignments') IS NULL
BEGIN ROLLBACK; THROW 50000, 'dbo.StipendSalaryAssignments not found - run 02-Stipend-Assignment-Schema.sql first.', 1; END

IF OBJECT_ID(N'dbo.StipendProcessings') IS NULL
CREATE TABLE dbo.StipendProcessings (
    Id nvarchar(450) NOT NULL PRIMARY KEY,
    TenantId nvarchar(450) NULL, IsDeleted bit NOT NULL DEFAULT 0, DeletedOn datetime2 NULL, DeletedBy nvarchar(max) NULL,
    CreatedOn datetime2 NOT NULL, CreatedBy nvarchar(max) NOT NULL, ModifiedOn datetime2 NULL, ModifiedBy nvarchar(max) NULL,
    IsActive bit NOT NULL DEFAULT 1,
    CompanyId nvarchar(450) NULL, RunNumber nvarchar(30) NOT NULL,
    PeriodYear int NOT NULL, PeriodMonth int NOT NULL, PeriodFrom datetime2 NOT NULL, PeriodTo datetime2 NOT NULL,
    Status int NOT NULL DEFAULT 1,
    TotalEmployees int NOT NULL DEFAULT 0, TotalGross decimal(18,2) NOT NULL DEFAULT 0, TotalDeductions decimal(18,2) NOT NULL DEFAULT 0, TotalNet decimal(18,2) NOT NULL DEFAULT 0,
    Remarks nvarchar(500) NULL,
    SubmittedBy nvarchar(max) NULL, SubmittedOn datetime2 NULL, ApprovedBy nvarchar(max) NULL, ApprovedOn datetime2 NULL,
    ProcessedBy nvarchar(max) NULL, ProcessedOn datetime2 NULL, PaidOn datetime2 NULL, PaymentReference nvarchar(100) NULL, ApprovalRemarks nvarchar(500) NULL
);
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_StipendProcessings_TenantId_PeriodYear_PeriodMonth')
    CREATE INDEX IX_StipendProcessings_TenantId_PeriodYear_PeriodMonth ON dbo.StipendProcessings(TenantId, PeriodYear, PeriodMonth);
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_StipendProcessings_TenantId_RunNumber')
    CREATE INDEX IX_StipendProcessings_TenantId_RunNumber ON dbo.StipendProcessings(TenantId, RunNumber);

IF OBJECT_ID(N'dbo.StipendProcessingDetails') IS NULL
CREATE TABLE dbo.StipendProcessingDetails (
    Id nvarchar(450) NOT NULL PRIMARY KEY,
    TenantId nvarchar(450) NULL, IsDeleted bit NOT NULL DEFAULT 0, DeletedOn datetime2 NULL, DeletedBy nvarchar(max) NULL,
    CreatedOn datetime2 NOT NULL, CreatedBy nvarchar(max) NOT NULL, ModifiedOn datetime2 NULL, ModifiedBy nvarchar(max) NULL,
    IsActive bit NOT NULL DEFAULT 1,
    ProcessingId nvarchar(450) NOT NULL, EmployeeId nvarchar(450) NOT NULL, AssignmentId nvarchar(450) NULL,
    StructureCode nvarchar(30) NOT NULL, StructureVersion int NOT NULL, CalculationMethod int NOT NULL DEFAULT 1,
    Rate decimal(18,2) NOT NULL DEFAULT 0, ProrationBasis nvarchar(20) NOT NULL DEFAULT 'CalendarDays',
    PeriodYear int NOT NULL, PeriodMonth int NOT NULL, Counted bit NOT NULL DEFAULT 1,
    PeriodDays decimal(18,2) NOT NULL DEFAULT 0, PayableDays decimal(18,2) NOT NULL DEFAULT 0, AbsentDays decimal(18,2) NOT NULL DEFAULT 0, Hours decimal(18,2) NOT NULL DEFAULT 0,
    GrossAmount decimal(18,2) NOT NULL DEFAULT 0, TotalDeductions decimal(18,2) NOT NULL DEFAULT 0, NetAmount decimal(18,2) NOT NULL DEFAULT 0,
    Breakdown nvarchar(1000) NULL, Remarks nvarchar(500) NULL, Excluded bit NOT NULL DEFAULT 0, ExcludeReason nvarchar(300) NULL,
    PaymentMethod nvarchar(30) NOT NULL DEFAULT 'BankTransfer', BankAccountReference nvarchar(120) NULL, PaymentStatus nvarchar(20) NOT NULL DEFAULT 'Unpaid',
    CONSTRAINT FK_StipendProcessingDetails_Processings FOREIGN KEY (ProcessingId) REFERENCES dbo.StipendProcessings(Id),
    CONSTRAINT FK_StipendProcessingDetails_Employees FOREIGN KEY (EmployeeId) REFERENCES dbo.Employees(Id)
);
/* Duplicate guard: one live line per employee per month. */
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_StipendProcessingDetails_TenantId_EmployeeId_PeriodYear_PeriodMonth')
    CREATE UNIQUE INDEX IX_StipendProcessingDetails_TenantId_EmployeeId_PeriodYear_PeriodMonth
        ON dbo.StipendProcessingDetails(TenantId, EmployeeId, PeriodYear, PeriodMonth) WHERE Counted = 1 AND IsDeleted = 0;
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_StipendProcessingDetails_TenantId_AssignmentId')
    CREATE INDEX IX_StipendProcessingDetails_TenantId_AssignmentId ON dbo.StipendProcessingDetails(TenantId, AssignmentId);
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_StipendProcessingDetails_ProcessingId')
    CREATE INDEX IX_StipendProcessingDetails_ProcessingId ON dbo.StipendProcessingDetails(ProcessingId);

IF OBJECT_ID(N'dbo.StipendDeductions') IS NULL
CREATE TABLE dbo.StipendDeductions (
    Id nvarchar(450) NOT NULL PRIMARY KEY,
    TenantId nvarchar(450) NULL, IsDeleted bit NOT NULL DEFAULT 0, DeletedOn datetime2 NULL, DeletedBy nvarchar(max) NULL,
    CreatedOn datetime2 NOT NULL, CreatedBy nvarchar(max) NOT NULL, ModifiedOn datetime2 NULL, ModifiedBy nvarchar(max) NULL,
    IsActive bit NOT NULL DEFAULT 1,
    DetailId nvarchar(450) NOT NULL, DeductionType nvarchar(20) NOT NULL, Amount decimal(18,2) NOT NULL DEFAULT 0, Remarks nvarchar(300) NULL,
    CONSTRAINT FK_StipendDeductions_Details FOREIGN KEY (DetailId) REFERENCES dbo.StipendProcessingDetails(Id)
);
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_StipendDeductions_DetailId')
    CREATE INDEX IX_StipendDeductions_DetailId ON dbo.StipendDeductions(DetailId);

IF OBJECT_ID(N'dbo.StipendPaymentHistories') IS NULL
CREATE TABLE dbo.StipendPaymentHistories (
    Id nvarchar(450) NOT NULL PRIMARY KEY,
    TenantId nvarchar(450) NULL, IsDeleted bit NOT NULL DEFAULT 0, DeletedOn datetime2 NULL, DeletedBy nvarchar(max) NULL,
    CreatedOn datetime2 NOT NULL, CreatedBy nvarchar(max) NOT NULL, ModifiedOn datetime2 NULL, ModifiedBy nvarchar(max) NULL,
    IsActive bit NOT NULL DEFAULT 1,
    ProcessingId nvarchar(450) NOT NULL, DetailId nvarchar(450) NOT NULL, EmployeeId nvarchar(450) NOT NULL,
    Amount decimal(18,2) NOT NULL DEFAULT 0, PaymentMethod nvarchar(30) NOT NULL DEFAULT 'BankTransfer', Reference nvarchar(100) NULL,
    PaidOn datetime2 NOT NULL, Status nvarchar(20) NOT NULL DEFAULT 'Paid', RecordedBy nvarchar(450) NULL, Remarks nvarchar(500) NULL
);
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_StipendPaymentHistories_TenantId_ProcessingId')
    CREATE INDEX IX_StipendPaymentHistories_TenantId_ProcessingId ON dbo.StipendPaymentHistories(TenantId, ProcessingId);

IF @Commit = 1 BEGIN COMMIT; PRINT 'Committed.'; END ELSE BEGIN ROLLBACK; PRINT 'Dry run - rolled back. Set @Commit = 1 to apply.'; END
