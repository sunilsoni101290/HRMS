/* =====================================================================
   PROSAEC Total HRMS - Training & Development, PHASE 2
   (planning: Programs, Program skills, Batches, Batch trainees, Sessions)
   Database script for SQL Server. Run AFTER 2026-12-19_Training_Phase1.sql.

   Use ONE of: (a) Add-Migration TrainingPhase2 / Update-Database on developer machines, or
               (b) this script on production, then generate the same migration and mark it applied.
   Idempotent, additive only, transactional. Take a database backup first.
   Menu rows (Training Planning > Programs / Batches / Schedule) are created by the API DbSeeder on start-up;
   grant them to roles from Roles & Permissions.
   ===================================================================== */
SET NOCOUNT ON;
SET XACT_ABORT ON;
BEGIN TRANSACTION;

IF OBJECT_ID(N'dbo.TrainingPrograms', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.TrainingPrograms (
        Id             nvarchar(450)  NOT NULL,
        Code           nvarchar(30)   NOT NULL,
        Name           nvarchar(200)  NOT NULL,
        TrainingCategoryId nvarchar(450) NOT NULL,
        TrainingTypeId nvarchar(450) NULL,
        Description    nvarchar(1000) NULL,
        Objectives     nvarchar(1000) NULL,
        DurationDays   int            NOT NULL CONSTRAINT DF_TPrg_Dur DEFAULT (0),
        TotalHours     decimal(9,2)   NOT NULL CONSTRAINT DF_TPrg_Hrs DEFAULT (0),
        PassPercentage decimal(5,2)   NULL,
        Status         nvarchar(20)   NOT NULL CONSTRAINT DF_TPrg_Status DEFAULT (N'Active'),
        TenantId       nvarchar(450)  NULL,
        IsDeleted      bit            NOT NULL CONSTRAINT DF_TPrg_IsDeleted DEFAULT (0),
        DeletedOn      datetime2      NULL,
        DeletedBy      nvarchar(max)  NULL,
        CreatedOn      datetime2      NOT NULL,
        CreatedBy      nvarchar(max)  NOT NULL,
        ModifiedOn     datetime2      NULL,
        ModifiedBy     nvarchar(max)  NULL,
        IsActive       bit            NOT NULL CONSTRAINT DF_TPrg_IsActive DEFAULT (1),
        CONSTRAINT PK_TrainingPrograms PRIMARY KEY (Id),
        CONSTRAINT FK_TrainingPrograms_Categories FOREIGN KEY (TrainingCategoryId) REFERENCES dbo.TrainingCategories (Id),
        CONSTRAINT FK_TrainingPrograms_Types FOREIGN KEY (TrainingTypeId) REFERENCES dbo.TrainingTypes (Id)
    );
    CREATE UNIQUE INDEX IX_TrainingPrograms_TenantId_Code ON dbo.TrainingPrograms (TenantId, Code) WHERE IsDeleted = 0;
    CREATE INDEX IX_TrainingPrograms_TrainingCategoryId ON dbo.TrainingPrograms (TrainingCategoryId);
END;

IF OBJECT_ID(N'dbo.TrainingProgramSkills', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.TrainingProgramSkills (
        Id             nvarchar(450)  NOT NULL,
        TrainingProgramId nvarchar(450) NOT NULL,
        TrainingSkillId nvarchar(450) NOT NULL,
        TenantId       nvarchar(450)  NULL,
        IsDeleted      bit            NOT NULL CONSTRAINT DF_TPS_IsDeleted DEFAULT (0),
        DeletedOn      datetime2      NULL,
        DeletedBy      nvarchar(max)  NULL,
        CreatedOn      datetime2      NOT NULL,
        CreatedBy      nvarchar(max)  NOT NULL,
        ModifiedOn     datetime2      NULL,
        ModifiedBy     nvarchar(max)  NULL,
        IsActive       bit            NOT NULL CONSTRAINT DF_TPS_IsActive DEFAULT (1),
        CONSTRAINT PK_TrainingProgramSkills PRIMARY KEY (Id),
        CONSTRAINT FK_TrainingProgramSkills_Programs FOREIGN KEY (TrainingProgramId) REFERENCES dbo.TrainingPrograms (Id),
        CONSTRAINT FK_TrainingProgramSkills_Skills FOREIGN KEY (TrainingSkillId) REFERENCES dbo.TrainingSkills (Id)
    );
    CREATE INDEX IX_TrainingProgramSkills_Program_Skill ON dbo.TrainingProgramSkills (TrainingProgramId, TrainingSkillId);
END;

IF OBJECT_ID(N'dbo.TrainingBatches', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.TrainingBatches (
        Id             nvarchar(450)  NOT NULL,
        Code           nvarchar(30)   NOT NULL,
        Name           nvarchar(200)  NOT NULL,
        TrainingProgramId nvarchar(450) NOT NULL,
        BranchId       nvarchar(450)  NOT NULL,
        TrainingLocationId nvarchar(450) NULL,
        TrainerId      nvarchar(450)  NULL,
        StartDate      datetime2      NOT NULL,
        EndDate        datetime2      NOT NULL,
        Capacity       int            NOT NULL,
        Status         nvarchar(20)   NOT NULL CONSTRAINT DF_TBat_Status DEFAULT (N'Planned'),
        Remarks        nvarchar(500)  NULL,
        TenantId       nvarchar(450)  NULL,
        IsDeleted      bit            NOT NULL CONSTRAINT DF_TBat_IsDeleted DEFAULT (0),
        DeletedOn      datetime2      NULL,
        DeletedBy      nvarchar(max)  NULL,
        CreatedOn      datetime2      NOT NULL,
        CreatedBy      nvarchar(max)  NOT NULL,
        ModifiedOn     datetime2      NULL,
        ModifiedBy     nvarchar(max)  NULL,
        IsActive       bit            NOT NULL CONSTRAINT DF_TBat_IsActive DEFAULT (1),
        CONSTRAINT PK_TrainingBatches PRIMARY KEY (Id),
        CONSTRAINT FK_TrainingBatches_Programs FOREIGN KEY (TrainingProgramId) REFERENCES dbo.TrainingPrograms (Id),
        CONSTRAINT FK_TrainingBatches_Branches FOREIGN KEY (BranchId) REFERENCES dbo.Branches (Id),
        CONSTRAINT FK_TrainingBatches_Locations FOREIGN KEY (TrainingLocationId) REFERENCES dbo.TrainingLocations (Id),
        CONSTRAINT FK_TrainingBatches_Trainers FOREIGN KEY (TrainerId) REFERENCES dbo.TrainingTrainers (Id)
    );
    CREATE UNIQUE INDEX IX_TrainingBatches_TenantId_Code ON dbo.TrainingBatches (TenantId, Code) WHERE IsDeleted = 0;
    CREATE INDEX IX_TrainingBatches_Tenant_Branch_Status ON dbo.TrainingBatches (TenantId, BranchId, Status);
    CREATE INDEX IX_TrainingBatches_TrainingProgramId ON dbo.TrainingBatches (TrainingProgramId);
END;

IF OBJECT_ID(N'dbo.TrainingBatchTrainees', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.TrainingBatchTrainees (
        Id             nvarchar(450)  NOT NULL,
        TrainingBatchId nvarchar(450) NOT NULL,
        TraineeId nvarchar(450) NOT NULL,
        EnrolledOn datetime2 NOT NULL,
        Status nvarchar(20) NOT NULL CONSTRAINT DF_TBT_Status DEFAULT (N'Enrolled'),
        RemovedOn datetime2 NULL,
        Remarks nvarchar(500) NULL,
        TenantId       nvarchar(450)  NULL,
        IsDeleted      bit            NOT NULL CONSTRAINT DF_TBT_IsDeleted DEFAULT (0),
        DeletedOn      datetime2      NULL,
        DeletedBy      nvarchar(max)  NULL,
        CreatedOn      datetime2      NOT NULL,
        CreatedBy      nvarchar(max)  NOT NULL,
        ModifiedOn     datetime2      NULL,
        ModifiedBy     nvarchar(max)  NULL,
        IsActive       bit            NOT NULL CONSTRAINT DF_TBT_IsActive DEFAULT (1),
        CONSTRAINT PK_TrainingBatchTrainees PRIMARY KEY (Id),
        CONSTRAINT FK_TrainingBatchTrainees_Batches FOREIGN KEY (TrainingBatchId) REFERENCES dbo.TrainingBatches (Id),
        CONSTRAINT FK_TrainingBatchTrainees_Trainees FOREIGN KEY (TraineeId) REFERENCES dbo.Trainees (Id)
    );
    CREATE UNIQUE INDEX IX_TrainingBatchTrainees_Batch_Trainee ON dbo.TrainingBatchTrainees (TrainingBatchId, TraineeId) WHERE IsDeleted = 0;
    CREATE INDEX IX_TrainingBatchTrainees_TraineeId ON dbo.TrainingBatchTrainees (TraineeId);
END;

IF OBJECT_ID(N'dbo.TrainingSessions', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.TrainingSessions (
        Id             nvarchar(450)  NOT NULL,
        Code nvarchar(30) NOT NULL,
        TrainingBatchId nvarchar(450) NOT NULL,
        Title nvarchar(200) NOT NULL,
        Topic nvarchar(500) NULL,
        SessionDate datetime2 NOT NULL,
        StartTime time NOT NULL,
        EndTime time NOT NULL,
        TrainerId nvarchar(450) NULL,
        TrainingLocationId nvarchar(450) NULL,
        Status nvarchar(20) NOT NULL CONSTRAINT DF_TSes_Status DEFAULT (N'Scheduled'),
        Remarks nvarchar(500) NULL,
        TenantId       nvarchar(450)  NULL,
        IsDeleted      bit            NOT NULL CONSTRAINT DF_TSes_IsDeleted DEFAULT (0),
        DeletedOn      datetime2      NULL,
        DeletedBy      nvarchar(max)  NULL,
        CreatedOn      datetime2      NOT NULL,
        CreatedBy      nvarchar(max)  NOT NULL,
        ModifiedOn     datetime2      NULL,
        ModifiedBy     nvarchar(max)  NULL,
        IsActive       bit            NOT NULL CONSTRAINT DF_TSes_IsActive DEFAULT (1),
        CONSTRAINT PK_TrainingSessions PRIMARY KEY (Id),
        CONSTRAINT FK_TrainingSessions_Batches FOREIGN KEY (TrainingBatchId) REFERENCES dbo.TrainingBatches (Id),
        CONSTRAINT FK_TrainingSessions_Trainers FOREIGN KEY (TrainerId) REFERENCES dbo.TrainingTrainers (Id),
        CONSTRAINT FK_TrainingSessions_Locations FOREIGN KEY (TrainingLocationId) REFERENCES dbo.TrainingLocations (Id)
    );
    CREATE UNIQUE INDEX IX_TrainingSessions_TenantId_Code ON dbo.TrainingSessions (TenantId, Code) WHERE IsDeleted = 0;
    CREATE INDEX IX_TrainingSessions_Tenant_Date ON dbo.TrainingSessions (TenantId, SessionDate);
    CREATE INDEX IX_TrainingSessions_Trainer_Date ON dbo.TrainingSessions (TrainerId, SessionDate);
    CREATE INDEX IX_TrainingSessions_Location_Date ON dbo.TrainingSessions (TrainingLocationId, SessionDate);
END;

COMMIT TRANSACTION;
PRINT 'Training & Development Phase 2 objects created / verified successfully.';
GO

/* ROLLBACK (destroys planning data):
   DROP TABLE dbo.TrainingSessions; DROP TABLE dbo.TrainingBatchTrainees; DROP TABLE dbo.TrainingBatches;
   DROP TABLE dbo.TrainingProgramSkills; DROP TABLE dbo.TrainingPrograms; */
