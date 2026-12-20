/* =====================================================================
   PROSAEC Total HRMS - Training & Development, PHASE 3
   (operations: Attendance, Materials, Assessments + results, Feedback)
   Database script for SQL Server. Run AFTER 2026-12-19_Training_Phase2.sql.

   Use ONE of: (a) Add-Migration TrainingPhase3 / Update-Database on developer machines, or
               (b) this script on production, then generate the same migration and mark it applied.
   Idempotent, additive only, transactional. Take a database backup first.
   Menu rows (Training Operations > Attendance / Materials / Feedback, Assessment & Evaluation > Assessments)
   are created by the API DbSeeder on start-up; grant them to roles from Roles & Permissions.
   ===================================================================== */
SET NOCOUNT ON;
SET XACT_ABORT ON;
BEGIN TRANSACTION;

IF OBJECT_ID(N'dbo.TrainingAttendances', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.TrainingAttendances (
        Id nvarchar(450) NOT NULL,
        TrainingSessionId nvarchar(450) NOT NULL,
        TraineeId nvarchar(450) NOT NULL,
        Status nvarchar(20) NOT NULL,
        Remarks nvarchar(300) NULL,
        TenantId       nvarchar(450)  NULL,
        IsDeleted      bit            NOT NULL CONSTRAINT DF_TAtt_IsDeleted DEFAULT (0),
        DeletedOn      datetime2      NULL,
        DeletedBy      nvarchar(max)  NULL,
        CreatedOn      datetime2      NOT NULL,
        CreatedBy      nvarchar(max)  NOT NULL,
        ModifiedOn     datetime2      NULL,
        ModifiedBy     nvarchar(max)  NULL,
        IsActive       bit            NOT NULL CONSTRAINT DF_TAtt_IsActive DEFAULT (1),
        CONSTRAINT PK_TrainingAttendances PRIMARY KEY (Id),
        CONSTRAINT FK_TrainingAttendances_Sessions FOREIGN KEY (TrainingSessionId) REFERENCES dbo.TrainingSessions (Id),
        CONSTRAINT FK_TrainingAttendances_Trainees FOREIGN KEY (TraineeId) REFERENCES dbo.Trainees (Id)
    );
    CREATE UNIQUE INDEX IX_TrainingAttendances_Session_Trainee ON dbo.TrainingAttendances (TrainingSessionId, TraineeId) WHERE IsDeleted = 0;
    CREATE INDEX IX_TrainingAttendances_TraineeId ON dbo.TrainingAttendances (TraineeId);
END;

IF OBJECT_ID(N'dbo.TrainingMaterials', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.TrainingMaterials (
        Id nvarchar(450) NOT NULL,
        TrainingProgramId nvarchar(450) NOT NULL,
        TrainingBatchId nvarchar(450) NULL,
        Title nvarchar(200) NOT NULL,
        MaterialType nvarchar(30) NOT NULL,
        Description nvarchar(500) NULL,
        ExternalUrl nvarchar(500) NULL,
        FileName nvarchar(250) NULL,
        StoredPath nvarchar(500) NULL,
        Extension nvarchar(10) NULL,
        FileSize bigint NOT NULL CONSTRAINT DF_TMat_Size DEFAULT (0),
        TenantId       nvarchar(450)  NULL,
        IsDeleted      bit            NOT NULL CONSTRAINT DF_TMat_IsDeleted DEFAULT (0),
        DeletedOn      datetime2      NULL,
        DeletedBy      nvarchar(max)  NULL,
        CreatedOn      datetime2      NOT NULL,
        CreatedBy      nvarchar(max)  NOT NULL,
        ModifiedOn     datetime2      NULL,
        ModifiedBy     nvarchar(max)  NULL,
        IsActive       bit            NOT NULL CONSTRAINT DF_TMat_IsActive DEFAULT (1),
        CONSTRAINT PK_TrainingMaterials PRIMARY KEY (Id),
        CONSTRAINT FK_TrainingMaterials_Programs FOREIGN KEY (TrainingProgramId) REFERENCES dbo.TrainingPrograms (Id),
        CONSTRAINT FK_TrainingMaterials_Batches FOREIGN KEY (TrainingBatchId) REFERENCES dbo.TrainingBatches (Id)
    );
    CREATE INDEX IX_TrainingMaterials_Tenant_Program ON dbo.TrainingMaterials (TenantId, TrainingProgramId);
    CREATE INDEX IX_TrainingMaterials_BatchId ON dbo.TrainingMaterials (TrainingBatchId);
END;

IF OBJECT_ID(N'dbo.TrainingAssessments', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.TrainingAssessments (
        Id nvarchar(450) NOT NULL,
        Code nvarchar(30) NOT NULL,
        TrainingBatchId nvarchar(450) NOT NULL,
        Title nvarchar(200) NOT NULL,
        AssessmentType nvarchar(30) NOT NULL,
        AssessmentDate datetime2 NOT NULL,
        MaxMarks decimal(9,2) NOT NULL,
        PassMarks decimal(9,2) NOT NULL,
        Status nvarchar(20) NOT NULL CONSTRAINT DF_TAsm_Status DEFAULT (N'Scheduled'),
        Remarks nvarchar(500) NULL,
        TenantId       nvarchar(450)  NULL,
        IsDeleted      bit            NOT NULL CONSTRAINT DF_TAsm_IsDeleted DEFAULT (0),
        DeletedOn      datetime2      NULL,
        DeletedBy      nvarchar(max)  NULL,
        CreatedOn      datetime2      NOT NULL,
        CreatedBy      nvarchar(max)  NOT NULL,
        ModifiedOn     datetime2      NULL,
        ModifiedBy     nvarchar(max)  NULL,
        IsActive       bit            NOT NULL CONSTRAINT DF_TAsm_IsActive DEFAULT (1),
        CONSTRAINT PK_TrainingAssessments PRIMARY KEY (Id),
        CONSTRAINT FK_TrainingAssessments_Batches FOREIGN KEY (TrainingBatchId) REFERENCES dbo.TrainingBatches (Id)
    );
    CREATE UNIQUE INDEX IX_TrainingAssessments_TenantId_Code ON dbo.TrainingAssessments (TenantId, Code) WHERE IsDeleted = 0;
    CREATE INDEX IX_TrainingAssessments_Batch_Date ON dbo.TrainingAssessments (TrainingBatchId, AssessmentDate);
END;

IF OBJECT_ID(N'dbo.TrainingAssessmentResults', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.TrainingAssessmentResults (
        Id nvarchar(450) NOT NULL,
        TrainingAssessmentId nvarchar(450) NOT NULL,
        TraineeId nvarchar(450) NOT NULL,
        MarksObtained decimal(9,2) NULL,
        IsAbsent bit NOT NULL CONSTRAINT DF_TAR_Absent DEFAULT (0),
        Remarks nvarchar(300) NULL,
        TenantId       nvarchar(450)  NULL,
        IsDeleted      bit            NOT NULL CONSTRAINT DF_TAR_IsDeleted DEFAULT (0),
        DeletedOn      datetime2      NULL,
        DeletedBy      nvarchar(max)  NULL,
        CreatedOn      datetime2      NOT NULL,
        CreatedBy      nvarchar(max)  NOT NULL,
        ModifiedOn     datetime2      NULL,
        ModifiedBy     nvarchar(max)  NULL,
        IsActive       bit            NOT NULL CONSTRAINT DF_TAR_IsActive DEFAULT (1),
        CONSTRAINT PK_TrainingAssessmentResults PRIMARY KEY (Id),
        CONSTRAINT FK_TAR_Assessments FOREIGN KEY (TrainingAssessmentId) REFERENCES dbo.TrainingAssessments (Id),
        CONSTRAINT FK_TAR_Trainees FOREIGN KEY (TraineeId) REFERENCES dbo.Trainees (Id)
    );
    CREATE UNIQUE INDEX IX_TAR_Assessment_Trainee ON dbo.TrainingAssessmentResults (TrainingAssessmentId, TraineeId) WHERE IsDeleted = 0;
    CREATE INDEX IX_TAR_TraineeId ON dbo.TrainingAssessmentResults (TraineeId);
END;

IF OBJECT_ID(N'dbo.TrainingFeedbacks', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.TrainingFeedbacks (
        Id nvarchar(450) NOT NULL,
        TrainingBatchId nvarchar(450) NOT NULL,
        TraineeId nvarchar(450) NOT NULL,
        ContentRating int NOT NULL,
        TrainerRating int NOT NULL,
        FacilityRating int NOT NULL,
        OverallRating int NOT NULL,
        WouldRecommend bit NULL,
        Comments nvarchar(1000) NULL,
        TenantId       nvarchar(450)  NULL,
        IsDeleted      bit            NOT NULL CONSTRAINT DF_TFbk_IsDeleted DEFAULT (0),
        DeletedOn      datetime2      NULL,
        DeletedBy      nvarchar(max)  NULL,
        CreatedOn      datetime2      NOT NULL,
        CreatedBy      nvarchar(max)  NOT NULL,
        ModifiedOn     datetime2      NULL,
        ModifiedBy     nvarchar(max)  NULL,
        IsActive       bit            NOT NULL CONSTRAINT DF_TFbk_IsActive DEFAULT (1),
        CONSTRAINT PK_TrainingFeedbacks PRIMARY KEY (Id),
        CONSTRAINT FK_TrainingFeedbacks_Batches FOREIGN KEY (TrainingBatchId) REFERENCES dbo.TrainingBatches (Id),
        CONSTRAINT FK_TrainingFeedbacks_Trainees FOREIGN KEY (TraineeId) REFERENCES dbo.Trainees (Id)
    );
    CREATE UNIQUE INDEX IX_TrainingFeedbacks_Batch_Trainee ON dbo.TrainingFeedbacks (TrainingBatchId, TraineeId) WHERE IsDeleted = 0;
    CREATE INDEX IX_TrainingFeedbacks_TraineeId ON dbo.TrainingFeedbacks (TraineeId);
END;

COMMIT TRANSACTION;
PRINT 'Training & Development Phase 3 objects created / verified successfully.';
GO

/* ROLLBACK (destroys operations data):
   DROP TABLE dbo.TrainingFeedbacks; DROP TABLE dbo.TrainingAssessmentResults; DROP TABLE dbo.TrainingAssessments;
   DROP TABLE dbo.TrainingMaterials; DROP TABLE dbo.TrainingAttendances; */
