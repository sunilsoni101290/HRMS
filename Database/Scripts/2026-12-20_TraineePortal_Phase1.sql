/* =====================================================================
   Trainee Self Service Portal - Phase 1
   - TraineeUserMappings : links a login account (Users) to a Trainee
   - Role "Trainee" (code TRAINEE) for every tenant that does not have it yet
   Safe to run more than once. Run on the HRMS database, then restart the API.
   After running: Roles & Permissions -> no feature needs to be granted to Trainee;
   the portal is gated by the user->trainee mapping, not by menu permissions.
   HR / Training Manager needs TRAINEE_LIST (Edit) to create or manage trainee logins.
   ===================================================================== */
SET NOCOUNT ON;

IF OBJECT_ID(N'dbo.TraineeUserMappings', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.TraineeUserMappings (
        Id                 nvarchar(450)  NOT NULL,
        TraineeId          nvarchar(450)  NOT NULL,
        UserId             nvarchar(450)  NOT NULL,
        ActivatedOn        datetime2      NOT NULL,
        DeactivatedOn      datetime2      NULL,
        DeactivationReason nvarchar(300)  NULL,
        PasswordResetOn    datetime2      NULL,
        TenantId           nvarchar(450)  NULL,
        IsDeleted          bit            NOT NULL CONSTRAINT DF_TUM_IsDeleted DEFAULT (0),
        DeletedOn          datetime2      NULL,
        DeletedBy          nvarchar(max)  NULL,
        CreatedOn          datetime2      NOT NULL,
        CreatedBy          nvarchar(max)  NOT NULL,
        ModifiedOn         datetime2      NULL,
        ModifiedBy         nvarchar(max)  NULL,
        IsActive           bit            NOT NULL CONSTRAINT DF_TUM_IsActive DEFAULT (1),
        CONSTRAINT PK_TraineeUserMappings PRIMARY KEY (Id),
        CONSTRAINT FK_TUM_Trainee FOREIGN KEY (TraineeId) REFERENCES dbo.Trainees (Id),
        CONSTRAINT FK_TUM_User    FOREIGN KEY (UserId)    REFERENCES dbo.Users (Id)
    );
    CREATE UNIQUE INDEX UX_TraineeUserMappings_User ON dbo.TraineeUserMappings (UserId) WHERE IsDeleted = 0;
    CREATE INDEX IX_TraineeUserMappings_Tenant_Trainee ON dbo.TraineeUserMappings (TenantId, TraineeId);
END;

/* Role "Trainee" per tenant */
INSERT INTO dbo.Roles (Id, Name, Code, Description, TenantId, IsDeleted, CreatedOn, CreatedBy, IsActive)
SELECT 'R' + REPLACE(CONVERT(varchar(36), NEWID()), '-', ''), 'Trainee', 'TRAINEE',
       'Trainee Self Service Portal user', t.TenantId, 0, SYSUTCDATETIME(), 'System', 1
FROM (SELECT DISTINCT TenantId FROM dbo.Roles WHERE TenantId IS NOT NULL) t
WHERE NOT EXISTS (SELECT 1 FROM dbo.Roles r WHERE r.TenantId = t.TenantId AND r.Code = 'TRAINEE');
