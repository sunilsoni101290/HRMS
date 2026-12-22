/* Trainee Self Service Portal - Phase 4: assignments and submissions. Idempotent. */
IF OBJECT_ID(N'dbo.TrainingAssignments', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.TrainingAssignments
    (
        Id                  NVARCHAR(450)  NOT NULL PRIMARY KEY,
        TenantId            NVARCHAR(450)  NULL,
        Code                NVARCHAR(30)   NOT NULL,
        TrainingBatchId     NVARCHAR(450)  NOT NULL,
        Title               NVARCHAR(200)  NOT NULL,
        Instructions        NVARCHAR(2000) NULL,
        DueDate             DATETIME2      NOT NULL,
        MaxMarks            DECIMAL(18,2)  NOT NULL,
        AllowLateSubmission BIT            NOT NULL DEFAULT 0,
        Status              NVARCHAR(20)   NOT NULL,
        AttachmentName      NVARCHAR(250)  NULL,
        AttachmentPath      NVARCHAR(500)  NULL,
        AttachmentExtension NVARCHAR(10)   NULL,
        AttachmentSize      BIGINT         NOT NULL DEFAULT 0,
        IsDeleted BIT NOT NULL DEFAULT 0, IsActive BIT NOT NULL DEFAULT 1,
        CreatedOn DATETIME2 NULL, CreatedBy NVARCHAR(450) NULL, ModifiedOn DATETIME2 NULL, ModifiedBy NVARCHAR(450) NULL,
        CONSTRAINT FK_TAG_Batch FOREIGN KEY (TrainingBatchId) REFERENCES dbo.TrainingBatches(Id)
    );
    CREATE INDEX IX_TAG_Tenant_Batch ON dbo.TrainingAssignments (TenantId, TrainingBatchId, Status);
END

IF OBJECT_ID(N'dbo.TrainingAssignmentSubmissions', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.TrainingAssignmentSubmissions
    (
        Id                   NVARCHAR(450)  NOT NULL PRIMARY KEY,
        TenantId             NVARCHAR(450)  NULL,
        TrainingAssignmentId NVARCHAR(450)  NOT NULL,
        TraineeId            NVARCHAR(450)  NOT NULL,
        SubmittedOn          DATETIME2      NOT NULL,
        AnswerText           NVARCHAR(4000) NULL,
        FileName             NVARCHAR(250)  NULL,
        StoredPath           NVARCHAR(500)  NULL,
        Extension            NVARCHAR(10)   NULL,
        FileSize             BIGINT         NOT NULL DEFAULT 0,
        IsLate               BIT            NOT NULL DEFAULT 0,
        AttemptCount         INT            NOT NULL DEFAULT 1,
        Status               NVARCHAR(20)   NOT NULL,
        Marks                DECIMAL(18,2)  NULL,
        Feedback             NVARCHAR(1000) NULL,
        GradedBy             NVARCHAR(450)  NULL,
        GradedOn             DATETIME2      NULL,
        IsDeleted BIT NOT NULL DEFAULT 0, IsActive BIT NOT NULL DEFAULT 1,
        CreatedOn DATETIME2 NULL, CreatedBy NVARCHAR(450) NULL, ModifiedOn DATETIME2 NULL, ModifiedBy NVARCHAR(450) NULL,
        CONSTRAINT FK_TAB_Assignment FOREIGN KEY (TrainingAssignmentId) REFERENCES dbo.TrainingAssignments(Id),
        CONSTRAINT FK_TAB_Trainee    FOREIGN KEY (TraineeId) REFERENCES dbo.Trainees(Id)
    );
    CREATE UNIQUE INDEX UX_TAB_Assignment_Trainee ON dbo.TrainingAssignmentSubmissions (TenantId, TrainingAssignmentId, TraineeId) WHERE IsDeleted = 0;
END
