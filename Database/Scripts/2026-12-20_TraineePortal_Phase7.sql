/* Trainee Self Service Portal - Phase 7: notifications. Stipend screens read the existing stipend tables. Idempotent. */
IF OBJECT_ID(N'dbo.TraineeNotifications', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.TraineeNotifications
    (
        Id NVARCHAR(450) NOT NULL PRIMARY KEY, TenantId NVARCHAR(450) NULL,
        TraineeId NVARCHAR(450) NOT NULL, Category NVARCHAR(30) NOT NULL, Title NVARCHAR(150) NOT NULL, Message NVARCHAR(500) NULL,
        LinkUrl NVARCHAR(300) NULL, SourceKey NVARCHAR(150) NOT NULL, EventOn DATETIME2 NOT NULL, IsRead BIT NOT NULL DEFAULT 0, ReadOn DATETIME2 NULL,
        IsDeleted BIT NOT NULL DEFAULT 0, IsActive BIT NOT NULL DEFAULT 1,
        CreatedOn DATETIME2 NULL, CreatedBy NVARCHAR(450) NULL, ModifiedOn DATETIME2 NULL, ModifiedBy NVARCHAR(450) NULL,
        CONSTRAINT FK_TNF_Trainee FOREIGN KEY (TraineeId) REFERENCES dbo.Trainees(Id)
    );
    CREATE UNIQUE INDEX UX_TNF_Source ON dbo.TraineeNotifications (TenantId, TraineeId, SourceKey) WHERE IsDeleted = 0;
    CREATE INDEX IX_TNF_Trainee_Read ON dbo.TraineeNotifications (TenantId, TraineeId, IsRead, EventOn DESC);
END
