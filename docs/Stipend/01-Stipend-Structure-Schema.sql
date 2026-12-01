/* Stipend Salary Management - Phase 1 schema (Stipend Salary Structure + shared approval history). Idempotent.
   Separate from regular payroll: no foreign key to SalaryStructure / CtcSalaryPolicies / Payroll tables.
   Nothing is dropped or altered in existing tables. Default is a dry run (ROLLBACK); set @Commit = 1 to apply.
   The "Stipend Salary Structure" menu row (STIPEND_STRUCTURE) is created under Payroll by DbSeeder on the next app start;
   grant roles from Roles & Permissions. */
DECLARE @Commit bit = 0;
SET XACT_ABORT ON;
BEGIN TRAN;

IF OBJECT_ID(N'dbo.StipendSalaryStructures') IS NULL
CREATE TABLE dbo.StipendSalaryStructures (
    Id nvarchar(450) NOT NULL PRIMARY KEY,
    TenantId nvarchar(450) NULL, IsDeleted bit NOT NULL DEFAULT 0, DeletedOn datetime2 NULL, DeletedBy nvarchar(max) NULL,
    CreatedOn datetime2 NOT NULL, CreatedBy nvarchar(max) NOT NULL, ModifiedOn datetime2 NULL, ModifiedBy nvarchar(max) NULL,
    IsActive bit NOT NULL DEFAULT 1,
    CompanyId nvarchar(450) NULL,
    StructureCode nvarchar(30) NOT NULL, Version int NOT NULL DEFAULT 1,
    Name nvarchar(150) NOT NULL, Description nvarchar(500) NULL, StipendType nvarchar(30) NOT NULL,
    RevisionOfId nvarchar(max) NULL,
    Status int NOT NULL DEFAULT 1, EffectiveFrom datetime2 NOT NULL, EffectiveTo datetime2 NULL,
    CalculationMethod int NOT NULL DEFAULT 1,
    MonthlyAmount decimal(18,2) NOT NULL DEFAULT 0, DailyRate decimal(18,2) NOT NULL DEFAULT 0, HourlyRate decimal(18,2) NOT NULL DEFAULT 0,
    PaymentFrequency nvarchar(20) NOT NULL DEFAULT 'Monthly', Currency nvarchar(3) NOT NULL DEFAULT 'INR',
    MinAmount decimal(18,2) NULL, MaxAmount decimal(18,2) NULL,
    RoundingRule nvarchar(20) NOT NULL DEFAULT 'Nearest', RoundingPrecision int NOT NULL DEFAULT 1,
    PaymentCycle nvarchar(20) NOT NULL DEFAULT 'Monthly', PaymentDay int NOT NULL DEFAULT 0,
    ProrationApplicable bit NOT NULL DEFAULT 0, ProrationBasis nvarchar(20) NOT NULL DEFAULT 'CalendarDays',
    AttendanceBased bit NOT NULL DEFAULT 0, UnpaidAbsenceDeduction bit NOT NULL DEFAULT 0,
    JoiningDateProration bit NOT NULL DEFAULT 0, ExitDateProration bit NOT NULL DEFAULT 0,
    HolidayTreatment nvarchar(40) NOT NULL DEFAULT 'PaidHolidaysAndWeeklyOff',
    PtApplicable bit NOT NULL DEFAULT 0, TdsApplicable bit NOT NULL DEFAULT 0, OtherDeductionsApplicable bit NOT NULL DEFAULT 0,
    RecoveryApplicable bit NOT NULL DEFAULT 0, AdvanceAdjustmentApplicable bit NOT NULL DEFAULT 0,
    ApprovalRequired bit NOT NULL DEFAULT 1, ApprovalAuthority nvarchar(60) NULL, ApprovalLevel int NOT NULL DEFAULT 1,
    SubmittedBy nvarchar(max) NULL, SubmittedOn datetime2 NULL, ApprovedBy nvarchar(max) NULL, ApprovedOn datetime2 NULL,
    RejectedBy nvarchar(max) NULL, RejectedOn datetime2 NULL, ApprovalRemarks nvarchar(500) NULL
);

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_StipendSalaryStructures_TenantId_StructureCode_Version')
    CREATE UNIQUE INDEX IX_StipendSalaryStructures_TenantId_StructureCode_Version ON dbo.StipendSalaryStructures(TenantId, StructureCode, Version);
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_StipendSalaryStructures_TenantId_Status_EffectiveFrom')
    CREATE INDEX IX_StipendSalaryStructures_TenantId_Status_EffectiveFrom ON dbo.StipendSalaryStructures(TenantId, Status, EffectiveFrom);

IF OBJECT_ID(N'dbo.StipendApprovalHistories') IS NULL
CREATE TABLE dbo.StipendApprovalHistories (
    Id nvarchar(450) NOT NULL PRIMARY KEY,
    TenantId nvarchar(450) NULL, IsDeleted bit NOT NULL DEFAULT 0, DeletedOn datetime2 NULL, DeletedBy nvarchar(max) NULL,
    CreatedOn datetime2 NOT NULL, CreatedBy nvarchar(max) NOT NULL, ModifiedOn datetime2 NULL, ModifiedBy nvarchar(max) NULL,
    IsActive bit NOT NULL DEFAULT 1,
    EntityType nvarchar(30) NOT NULL, EntityId nvarchar(450) NOT NULL, Version int NOT NULL DEFAULT 1,
    Action nvarchar(30) NOT NULL, PreviousStatus int NULL, NewStatus int NOT NULL,
    Remarks nvarchar(500) NULL, ActionBy nvarchar(450) NULL, ActionOn datetime2 NOT NULL
);
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_StipendApprovalHistories_TenantId_EntityType_EntityId_ActionOn')
    CREATE INDEX IX_StipendApprovalHistories_TenantId_EntityType_EntityId_ActionOn ON dbo.StipendApprovalHistories(TenantId, EntityType, EntityId, ActionOn);

IF @Commit = 1 BEGIN COMMIT; PRINT 'COMMITTED'; END
ELSE BEGIN ROLLBACK; PRINT 'DRY RUN - rolled back. Set @Commit = 1 to apply.'; END
