/* =====================================================================
   PROSAEC Total HRMS - Training & Development, PHASE 5 (completion, certification, employee conversion)
   Run AFTER 2026-12-19_Training_Phase4.sql. Use this script OR Add-Migration TrainingPhase5, not both.
   Idempotent, additive, transactional. Back up first. Menu rows are created by the API DbSeeder on start-up.
   ===================================================================== */
SET NOCOUNT ON;
SET XACT_ABORT ON;
BEGIN TRANSACTION;

IF COL_LENGTH(N'dbo.TrainingPrograms', N'MinAttendancePercentage') IS NULL
    ALTER TABLE dbo.TrainingPrograms ADD MinAttendancePercentage decimal(5,2) NULL;
IF COL_LENGTH(N'dbo.TrainingPrograms', N'RequirePractical') IS NULL
    ALTER TABLE dbo.TrainingPrograms ADD RequirePractical bit NOT NULL CONSTRAINT DF_TPrg_ReqPractical DEFAULT (0);

IF OBJECT_ID(N'dbo.TrainingCompletions', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.TrainingCompletions (
        Id nvarchar(450) NOT NULL,
        TraineeId nvarchar(450) NOT NULL,
        TrainingBatchId nvarchar(450) NOT NULL,
        Status nvarchar(20) NOT NULL,
        SessionsHeld int NOT NULL, SessionsAttended int NOT NULL, PendingSessions int NOT NULL,
        AttendancePercentage decimal(5,2) NOT NULL,
        AssessmentsTotal int NOT NULL, AssessmentsPassed int NOT NULL,
        AttendanceMet bit NOT NULL, SessionsMet bit NOT NULL, AssessmentMet bit NOT NULL, PracticalMet bit NOT NULL,
        EvaluatedOn datetime2 NULL,
        TrainerApproved bit NOT NULL, TrainerApprovedBy nvarchar(max) NULL, TrainerApprovedOn datetime2 NULL, TrainerRemarks nvarchar(500) NULL,
        CompletionDate datetime2 NULL, Grade nvarchar(30) NULL, DecisionRemarks nvarchar(500) NULL, DecidedBy nvarchar(max) NULL, DecidedOn datetime2 NULL,
        TenantId       nvarchar(450)  NULL,
        IsDeleted      bit            NOT NULL CONSTRAINT DF_TCM_IsDeleted DEFAULT (0),
        DeletedOn      datetime2      NULL,
        DeletedBy      nvarchar(max)  NULL,
        CreatedOn      datetime2      NOT NULL,
        CreatedBy      nvarchar(max)  NOT NULL,
        ModifiedOn     datetime2      NULL,
        ModifiedBy     nvarchar(max)  NULL,
        IsActive       bit            NOT NULL CONSTRAINT DF_TCM_IsActive DEFAULT (1),
        CONSTRAINT PK_TrainingCompletions PRIMARY KEY (Id),
        CONSTRAINT FK_TCM_Trainees FOREIGN KEY (TraineeId) REFERENCES dbo.Trainees (Id),
        CONSTRAINT FK_TCM_Batches FOREIGN KEY (TrainingBatchId) REFERENCES dbo.TrainingBatches (Id)
    );
    CREATE UNIQUE INDEX UX_TCM_Batch_Trainee ON dbo.TrainingCompletions (TenantId, TrainingBatchId, TraineeId) WHERE IsDeleted = 0;
END;

IF OBJECT_ID(N'dbo.TrainingCertificates', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.TrainingCertificates (
        Id nvarchar(450) NOT NULL,
        CertificateNumber nvarchar(40) NOT NULL,
        VerificationCode nvarchar(20) NOT NULL,
        TraineeId nvarchar(450) NOT NULL,
        TrainingCompletionId nvarchar(450) NOT NULL,
        TrainingBatchId nvarchar(450) NULL,
        TraineeName nvarchar(150) NOT NULL, TraineeCode nvarchar(50) NOT NULL, ProgramName nvarchar(200) NOT NULL, BatchName nvarchar(200) NOT NULL,
        TrainingFrom datetime2 NOT NULL, TrainingTo datetime2 NOT NULL, CompletionDate datetime2 NOT NULL,
        Grade nvarchar(30) NULL, TrainerName nvarchar(150) NULL, AuthorizedSignatory nvarchar(150) NULL,
        Status nvarchar(20) NOT NULL,
        IssuedOn datetime2 NOT NULL, IssuedBy nvarchar(max) NULL,
        CancelReason nvarchar(500) NULL, CancelledBy nvarchar(max) NULL, CancelledOn datetime2 NULL, ReissueOfId nvarchar(max) NULL,
        TenantId       nvarchar(450)  NULL,
        IsDeleted      bit            NOT NULL CONSTRAINT DF_TCE_IsDeleted DEFAULT (0),
        DeletedOn      datetime2      NULL,
        DeletedBy      nvarchar(max)  NULL,
        CreatedOn      datetime2      NOT NULL,
        CreatedBy      nvarchar(max)  NOT NULL,
        ModifiedOn     datetime2      NULL,
        ModifiedBy     nvarchar(max)  NULL,
        IsActive       bit            NOT NULL CONSTRAINT DF_TCE_IsActive DEFAULT (1),
        CONSTRAINT PK_TrainingCertificates PRIMARY KEY (Id),
        CONSTRAINT FK_TCE_Trainees FOREIGN KEY (TraineeId) REFERENCES dbo.Trainees (Id),
        CONSTRAINT FK_TCE_Completions FOREIGN KEY (TrainingCompletionId) REFERENCES dbo.TrainingCompletions (Id)
    );
    CREATE UNIQUE INDEX UX_TCE_Number ON dbo.TrainingCertificates (TenantId, CertificateNumber) WHERE IsDeleted = 0;
    CREATE UNIQUE INDEX UX_TCE_VerifyCode ON dbo.TrainingCertificates (VerificationCode) WHERE IsDeleted = 0;
END;

IF OBJECT_ID(N'dbo.TrainingConversions', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.TrainingConversions (
        Id nvarchar(450) NOT NULL,
        TraineeId nvarchar(450) NOT NULL,
        Status nvarchar(20) NOT NULL,
        BranchId nvarchar(450) NULL, DepartmentId nvarchar(450) NULL, DesignationId nvarchar(450) NULL,
        ProposedJoiningDate datetime2 NOT NULL,
        InitiateProbation bit NOT NULL,
        Remarks nvarchar(500) NULL,
        EmployeeId nvarchar(450) NULL, ConvertedOn datetime2 NULL, ConvertedBy nvarchar(max) NULL, CancelReason nvarchar(500) NULL,
        TenantId       nvarchar(450)  NULL,
        IsDeleted      bit            NOT NULL CONSTRAINT DF_TCV_IsDeleted DEFAULT (0),
        DeletedOn      datetime2      NULL,
        DeletedBy      nvarchar(max)  NULL,
        CreatedOn      datetime2      NOT NULL,
        CreatedBy      nvarchar(max)  NOT NULL,
        ModifiedOn     datetime2      NULL,
        ModifiedBy     nvarchar(max)  NULL,
        IsActive       bit            NOT NULL CONSTRAINT DF_TCV_IsActive DEFAULT (1),
        CONSTRAINT PK_TrainingConversions PRIMARY KEY (Id),
        CONSTRAINT FK_TCV_Trainees FOREIGN KEY (TraineeId) REFERENCES dbo.Trainees (Id),
        CONSTRAINT FK_TCV_Employees FOREIGN KEY (EmployeeId) REFERENCES dbo.Employees (Id),
        CONSTRAINT FK_TCV_Branches FOREIGN KEY (BranchId) REFERENCES dbo.Branches (Id),
        CONSTRAINT FK_TCV_Departments FOREIGN KEY (DepartmentId) REFERENCES dbo.Departments (Id),
        CONSTRAINT FK_TCV_Designations FOREIGN KEY (DesignationId) REFERENCES dbo.Designations (Id)
    );
    CREATE INDEX IX_TCV_Trainee ON dbo.TrainingConversions (TraineeId);
    CREATE UNIQUE INDEX UX_TCV_Employee ON dbo.TrainingConversions (EmployeeId) WHERE IsDeleted = 0 AND EmployeeId IS NOT NULL AND Status = N'Converted';
END;

COMMIT TRANSACTION;
PRINT 'Training & Development Phase 5 (completion, certification, conversion) objects created / verified successfully.';
GO

/* ROLLBACK (destroys data): DROP TABLE dbo.TrainingConversions; DROP TABLE dbo.TrainingCertificates; DROP TABLE dbo.TrainingCompletions; ALTER TABLE dbo.TrainingPrograms DROP CONSTRAINT DF_TPrg_ReqPractical; ALTER TABLE dbo.TrainingPrograms DROP COLUMN RequirePractical, MinAttendancePercentage; */
