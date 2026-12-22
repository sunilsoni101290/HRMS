/* =====================================================================
   PROSAEC Total HRMS - Training & Development, PHASE 4 (trainee stipend)
   Run AFTER 2026-12-19_Training_Phase3.sql. Use this script OR Add-Migration TrainingPhase4, not both.
   Reuses the existing StipendSalaryStructures table (read only). Idempotent, additive, transactional. Back up first.
   Menu rows (Stipend Management > Trainee Stipend Assignment / Processing) are created by the API DbSeeder on start-up.
   ===================================================================== */
SET NOCOUNT ON;
SET XACT_ABORT ON;
BEGIN TRANSACTION;

IF OBJECT_ID(N'dbo.TraineeStipendAssignments', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.TraineeStipendAssignments (
        Id nvarchar(450) NOT NULL,
        TraineeId nvarchar(450) NOT NULL,
        StructureId nvarchar(450) NOT NULL,
        StructureCode nvarchar(30) NOT NULL,
        StructureVersion int NOT NULL,
        CalculationMethod int NOT NULL,
        Amount decimal(18,2) NOT NULL,
        PaymentFrequency nvarchar(20) NOT NULL,
        EffectiveFrom datetime2 NOT NULL,
        EffectiveTo datetime2 NULL,
        PaymentMethod nvarchar(30) NOT NULL,
        Remarks nvarchar(500) NULL,
        IsCancelled bit NOT NULL CONSTRAINT DF_TSA_Cancelled DEFAULT (0),
        CancelReason nvarchar(500) NULL,
        TenantId       nvarchar(450)  NULL,
        IsDeleted      bit            NOT NULL CONSTRAINT DF_TSA_IsDeleted DEFAULT (0),
        DeletedOn      datetime2      NULL,
        DeletedBy      nvarchar(max)  NULL,
        CreatedOn      datetime2      NOT NULL,
        CreatedBy      nvarchar(max)  NOT NULL,
        ModifiedOn     datetime2      NULL,
        ModifiedBy     nvarchar(max)  NULL,
        IsActive       bit            NOT NULL CONSTRAINT DF_TSA_IsActive DEFAULT (1),
        CONSTRAINT PK_TraineeStipendAssignments PRIMARY KEY (Id),
        CONSTRAINT FK_TSA_Trainees FOREIGN KEY (TraineeId) REFERENCES dbo.Trainees (Id),
        CONSTRAINT FK_TSA_Structures FOREIGN KEY (StructureId) REFERENCES dbo.StipendSalaryStructures (Id)
    );
    CREATE INDEX IX_TSA_Tenant_Trainee_From ON dbo.TraineeStipendAssignments (TenantId, TraineeId, EffectiveFrom);
END;

IF OBJECT_ID(N'dbo.TraineeStipendRuns', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.TraineeStipendRuns (
        Id nvarchar(450) NOT NULL,
        RunNumber nvarchar(30) NOT NULL,
        PeriodYear int NOT NULL,
        PeriodMonth int NOT NULL,
        PeriodFrom datetime2 NOT NULL,
        PeriodTo datetime2 NOT NULL,
        Status nvarchar(20) NOT NULL,
        TotalTrainees int NOT NULL,
        TotalGross decimal(18,2) NOT NULL,
        TotalDeductions decimal(18,2) NOT NULL,
        TotalNet decimal(18,2) NOT NULL,
        Remarks nvarchar(500) NULL,
        ApprovedBy nvarchar(max) NULL,
        ApprovedOn datetime2 NULL,
        ApprovalRemarks nvarchar(500) NULL,
        PaidOn datetime2 NULL,
        PaymentReference nvarchar(100) NULL,
        PaidBy nvarchar(max) NULL,
        CancelReason nvarchar(500) NULL,
        TenantId       nvarchar(450)  NULL,
        IsDeleted      bit            NOT NULL CONSTRAINT DF_TSR_IsDeleted DEFAULT (0),
        DeletedOn      datetime2      NULL,
        DeletedBy      nvarchar(max)  NULL,
        CreatedOn      datetime2      NOT NULL,
        CreatedBy      nvarchar(max)  NOT NULL,
        ModifiedOn     datetime2      NULL,
        ModifiedBy     nvarchar(max)  NULL,
        IsActive       bit            NOT NULL CONSTRAINT DF_TSR_IsActive DEFAULT (1),
        CONSTRAINT PK_TraineeStipendRuns PRIMARY KEY (Id)
    );
    CREATE UNIQUE INDEX IX_TSR_Tenant_RunNumber ON dbo.TraineeStipendRuns (TenantId, RunNumber) WHERE IsDeleted = 0;
    CREATE INDEX IX_TSR_Tenant_Period ON dbo.TraineeStipendRuns (TenantId, PeriodYear, PeriodMonth);
END;

IF OBJECT_ID(N'dbo.TraineeStipendRunLines', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.TraineeStipendRunLines (
        Id nvarchar(450) NOT NULL,
        RunId nvarchar(450) NOT NULL,
        TraineeId nvarchar(450) NOT NULL,
        AssignmentId nvarchar(450) NULL,
        StructureCode nvarchar(30) NOT NULL,
        StructureVersion int NOT NULL,
        CalculationMethod int NOT NULL,
        Rate decimal(18,2) NOT NULL,
        PeriodYear int NOT NULL,
        PeriodMonth int NOT NULL,
        Counted bit NOT NULL CONSTRAINT DF_TSL_Counted DEFAULT (1),
        PeriodDays decimal(9,2) NOT NULL,
        PayableDays decimal(9,2) NOT NULL,
        AbsentDays decimal(9,2) NOT NULL,
        Hours decimal(9,2) NOT NULL,
        GrossAmount decimal(18,2) NOT NULL,
        DeductionAmount decimal(18,2) NOT NULL,
        NetAmount decimal(18,2) NOT NULL,
        DeductionRemarks nvarchar(300) NULL,
        Breakdown nvarchar(1000) NULL,
        Remarks nvarchar(500) NULL,
        Excluded bit NOT NULL CONSTRAINT DF_TSL_Excluded DEFAULT (0),
        ExcludeReason nvarchar(300) NULL,
        PaymentMethod nvarchar(30) NOT NULL,
        PaymentStatus nvarchar(20) NOT NULL,
        TenantId       nvarchar(450)  NULL,
        IsDeleted      bit            NOT NULL CONSTRAINT DF_TSL_IsDeleted DEFAULT (0),
        DeletedOn      datetime2      NULL,
        DeletedBy      nvarchar(max)  NULL,
        CreatedOn      datetime2      NOT NULL,
        CreatedBy      nvarchar(max)  NOT NULL,
        ModifiedOn     datetime2      NULL,
        ModifiedBy     nvarchar(max)  NULL,
        IsActive       bit            NOT NULL CONSTRAINT DF_TSL_IsActive DEFAULT (1),
        CONSTRAINT PK_TraineeStipendRunLines PRIMARY KEY (Id),
        CONSTRAINT FK_TSL_Runs FOREIGN KEY (RunId) REFERENCES dbo.TraineeStipendRuns (Id),
        CONSTRAINT FK_TSL_Trainees FOREIGN KEY (TraineeId) REFERENCES dbo.Trainees (Id)
    );
    /* one live stipend line per trainee per month (cancelled runs set Counted = 0 and free the month) */
    CREATE UNIQUE INDEX IX_TSL_Trainee_Period ON dbo.TraineeStipendRunLines (TenantId, TraineeId, PeriodYear, PeriodMonth) WHERE IsDeleted = 0 AND Counted = 1;
    CREATE INDEX IX_TSL_RunId ON dbo.TraineeStipendRunLines (RunId);
    CREATE INDEX IX_TSL_AssignmentId ON dbo.TraineeStipendRunLines (AssignmentId);
END;

COMMIT TRANSACTION;
PRINT 'Training & Development Phase 4 (trainee stipend) objects created / verified successfully.';
GO

/* ROLLBACK (destroys stipend data): DROP TABLE dbo.TraineeStipendRunLines; DROP TABLE dbo.TraineeStipendRuns; DROP TABLE dbo.TraineeStipendAssignments; */
