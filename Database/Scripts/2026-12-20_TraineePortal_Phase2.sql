/* Trainee Self Service Portal - Phase 2: enrollment requests. Idempotent. */
IF OBJECT_ID(N'dbo.TraineeEnrollmentRequests', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.TraineeEnrollmentRequests
    (
        Id               NVARCHAR(450) NOT NULL PRIMARY KEY,
        TenantId         NVARCHAR(450) NULL,
        TraineeId        NVARCHAR(450) NOT NULL,
        TrainingBatchId  NVARCHAR(450) NOT NULL,
        RequestedOn      DATETIME2     NOT NULL,
        Status           NVARCHAR(20)  NOT NULL,
        Remarks          NVARCHAR(500) NULL,
        DecidedBy        NVARCHAR(450) NULL,
        DecidedOn        DATETIME2     NULL,
        DecisionRemarks  NVARCHAR(500) NULL,
        IsDeleted        BIT           NOT NULL DEFAULT 0,
        IsActive         BIT           NOT NULL DEFAULT 1,
        CreatedOn        DATETIME2     NULL,
        CreatedBy        NVARCHAR(450) NULL,
        ModifiedOn       DATETIME2     NULL,
        ModifiedBy       NVARCHAR(450) NULL,
        CONSTRAINT FK_TER_Trainee FOREIGN KEY (TraineeId) REFERENCES dbo.Trainees(Id),
        CONSTRAINT FK_TER_Batch   FOREIGN KEY (TrainingBatchId) REFERENCES dbo.TrainingBatches(Id)
    );
    CREATE INDEX IX_TER_Tenant_Trainee_Batch ON dbo.TraineeEnrollmentRequests (TenantId, TraineeId, TrainingBatchId);
    CREATE INDEX IX_TER_Tenant_Status ON dbo.TraineeEnrollmentRequests (TenantId, Status);
END
