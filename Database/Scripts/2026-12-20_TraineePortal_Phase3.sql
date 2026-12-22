/* Trainee Self Service Portal - Phase 3: attendance correction requests. Idempotent. */
IF OBJECT_ID(N'dbo.TraineeAttendanceCorrections', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.TraineeAttendanceCorrections
    (
        Id                NVARCHAR(450) NOT NULL PRIMARY KEY,
        TenantId          NVARCHAR(450) NULL,
        TraineeId         NVARCHAR(450) NOT NULL,
        TrainingSessionId NVARCHAR(450) NOT NULL,
        CurrentStatus     NVARCHAR(20)  NOT NULL,
        RequestedStatus   NVARCHAR(20)  NOT NULL,
        Reason            NVARCHAR(500) NOT NULL,
        RequestedOn       DATETIME2     NOT NULL,
        Status            NVARCHAR(20)  NOT NULL,
        DecidedBy         NVARCHAR(450) NULL,
        DecidedOn         DATETIME2     NULL,
        DecisionRemarks   NVARCHAR(500) NULL,
        IsDeleted         BIT           NOT NULL DEFAULT 0,
        IsActive          BIT           NOT NULL DEFAULT 1,
        CreatedOn         DATETIME2     NULL,
        CreatedBy         NVARCHAR(450) NULL,
        ModifiedOn        DATETIME2     NULL,
        ModifiedBy        NVARCHAR(450) NULL,
        CONSTRAINT FK_TAC_Trainee FOREIGN KEY (TraineeId) REFERENCES dbo.Trainees(Id),
        CONSTRAINT FK_TAC_Session FOREIGN KEY (TrainingSessionId) REFERENCES dbo.TrainingSessions(Id)
    );
    CREATE INDEX IX_TAC_Tenant_Trainee_Session ON dbo.TraineeAttendanceCorrections (TenantId, TraineeId, TrainingSessionId);
    CREATE INDEX IX_TAC_Tenant_Status ON dbo.TraineeAttendanceCorrections (TenantId, Status);
END
