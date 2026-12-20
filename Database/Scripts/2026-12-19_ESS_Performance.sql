/* =====================================================================
   PROSAEC Total HRMS - ESS Performance & Development
   (goals/KRA, appraisal cycles, skills, 360 feedback, training nominations)
   Use this script OR Add-Migration EssPerformance, not both. Idempotent, additive, transactional. Back up first.
   The menu row (Employee Management > Performance Admin) is created by the API DbSeeder on start-up; afterwards grant the
   PERFORMANCE_ADMIN feature (View + Approve) to the HR role. Managers need no permission - their rights come from the reporting line.
   ===================================================================== */
SET NOCOUNT ON;
SET XACT_ABORT ON;
BEGIN TRANSACTION;

IF OBJECT_ID(N'dbo.PerfGoals', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.PerfGoals (
        Id nvarchar(450) NOT NULL,
        EmployeeId nvarchar(450) NOT NULL,
        AppraisalCycleId nvarchar(max) NULL,
        Type nvarchar(20) NOT NULL,
        Title nvarchar(200) NOT NULL,
        Description nvarchar(1000) NULL,
        Weightage decimal(5,2) NOT NULL,
        Target nvarchar(100) NULL,
        StartDate datetime2 NOT NULL,
        DueDate datetime2 NOT NULL,
        Progress int NOT NULL,
        Status nvarchar(30) NOT NULL,
        DecidedByUserId nvarchar(max) NULL,
        DecidedOn datetime2 NULL,
        DecisionRemarks nvarchar(500) NULL,
        TenantId       nvarchar(450)  NULL,
        IsDeleted      bit            NOT NULL CONSTRAINT DF_PG_IsDeleted DEFAULT (0),
        DeletedOn      datetime2      NULL,
        DeletedBy      nvarchar(max)  NULL,
        CreatedOn      datetime2      NOT NULL,
        CreatedBy      nvarchar(max)  NOT NULL,
        ModifiedOn     datetime2      NULL,
        ModifiedBy     nvarchar(max)  NULL,
        IsActive       bit            NOT NULL CONSTRAINT DF_PG_IsActive DEFAULT (1),
        CONSTRAINT PK_PerfGoals PRIMARY KEY (Id),
        CONSTRAINT FK_PG_0 FOREIGN KEY (EmployeeId) REFERENCES dbo.Employees (Id)
    );
    CREATE INDEX IX_PerfGoals_EmployeeId_Status ON dbo.PerfGoals (EmployeeId, Status);
END;

IF OBJECT_ID(N'dbo.PerfGoalUpdates', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.PerfGoalUpdates (
        Id nvarchar(450) NOT NULL,
        GoalId nvarchar(450) NOT NULL,
        Progress int NOT NULL,
        Note nvarchar(500) NULL,
        TenantId       nvarchar(450)  NULL,
        IsDeleted      bit            NOT NULL CONSTRAINT DF_PGU_IsDeleted DEFAULT (0),
        DeletedOn      datetime2      NULL,
        DeletedBy      nvarchar(max)  NULL,
        CreatedOn      datetime2      NOT NULL,
        CreatedBy      nvarchar(max)  NOT NULL,
        ModifiedOn     datetime2      NULL,
        ModifiedBy     nvarchar(max)  NULL,
        IsActive       bit            NOT NULL CONSTRAINT DF_PGU_IsActive DEFAULT (1),
        CONSTRAINT PK_PerfGoalUpdates PRIMARY KEY (Id),
        CONSTRAINT FK_PGU_0 FOREIGN KEY (GoalId) REFERENCES dbo.PerfGoals (Id)
    );
    CREATE INDEX IX_PerfGoalUpdates_GoalId ON dbo.PerfGoalUpdates (GoalId);
END;

IF OBJECT_ID(N'dbo.AppraisalCycles', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.AppraisalCycles (
        Id nvarchar(450) NOT NULL,
        Name nvarchar(120) NOT NULL,
        PeriodStart datetime2 NOT NULL,
        PeriodEnd datetime2 NOT NULL,
        SelfReviewDue datetime2 NOT NULL,
        ManagerReviewDue datetime2 NOT NULL,
        Status nvarchar(20) NOT NULL,
        TenantId       nvarchar(450)  NULL,
        IsDeleted      bit            NOT NULL CONSTRAINT DF_AC_IsDeleted DEFAULT (0),
        DeletedOn      datetime2      NULL,
        DeletedBy      nvarchar(max)  NULL,
        CreatedOn      datetime2      NOT NULL,
        CreatedBy      nvarchar(max)  NOT NULL,
        ModifiedOn     datetime2      NULL,
        ModifiedBy     nvarchar(max)  NULL,
        IsActive       bit            NOT NULL CONSTRAINT DF_AC_IsActive DEFAULT (1),
        CONSTRAINT PK_AppraisalCycles PRIMARY KEY (Id)
    );
    CREATE UNIQUE INDEX IX_AppraisalCycles_TenantId_Name ON dbo.AppraisalCycles (TenantId, Name) WHERE IsDeleted = 0;
END;

IF OBJECT_ID(N'dbo.PerfAppraisals', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.PerfAppraisals (
        Id nvarchar(450) NOT NULL,
        CycleId nvarchar(450) NOT NULL,
        EmployeeId nvarchar(450) NOT NULL,
        ManagerEmployeeId nvarchar(450) NULL,
        Status nvarchar(30) NOT NULL,
        SelfRating int NULL,
        SelfComments nvarchar(2000) NULL,
        SelfSubmittedOn datetime2 NULL,
        ManagerRating int NULL,
        ManagerComments nvarchar(2000) NULL,
        ManagerSubmittedOn datetime2 NULL,
        FinalRating int NULL,
        HrRemarks nvarchar(2000) NULL,
        FinalizedOn datetime2 NULL,
        FinalizedByUserId nvarchar(max) NULL,
        TenantId       nvarchar(450)  NULL,
        IsDeleted      bit            NOT NULL CONSTRAINT DF_PA_IsDeleted DEFAULT (0),
        DeletedOn      datetime2      NULL,
        DeletedBy      nvarchar(max)  NULL,
        CreatedOn      datetime2      NOT NULL,
        CreatedBy      nvarchar(max)  NOT NULL,
        ModifiedOn     datetime2      NULL,
        ModifiedBy     nvarchar(max)  NULL,
        IsActive       bit            NOT NULL CONSTRAINT DF_PA_IsActive DEFAULT (1),
        CONSTRAINT PK_PerfAppraisals PRIMARY KEY (Id),
        CONSTRAINT FK_PA_0 FOREIGN KEY (CycleId) REFERENCES dbo.AppraisalCycles (Id),
        CONSTRAINT FK_PA_1 FOREIGN KEY (EmployeeId) REFERENCES dbo.Employees (Id)
    );
    CREATE UNIQUE INDEX IX_PerfAppraisals_CycleId_EmployeeId ON dbo.PerfAppraisals (CycleId, EmployeeId) WHERE IsDeleted = 0;
    CREATE INDEX IX_PerfAppraisals_ManagerEmployeeId_Status ON dbo.PerfAppraisals (ManagerEmployeeId, Status);
END;

IF OBJECT_ID(N'dbo.PerfSkills', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.PerfSkills (
        Id nvarchar(450) NOT NULL,
        Name nvarchar(120) NOT NULL,
        Category nvarchar(80) NULL,
        TenantId       nvarchar(450)  NULL,
        IsDeleted      bit            NOT NULL CONSTRAINT DF_PS_IsDeleted DEFAULT (0),
        DeletedOn      datetime2      NULL,
        DeletedBy      nvarchar(max)  NULL,
        CreatedOn      datetime2      NOT NULL,
        CreatedBy      nvarchar(max)  NOT NULL,
        ModifiedOn     datetime2      NULL,
        ModifiedBy     nvarchar(max)  NULL,
        IsActive       bit            NOT NULL CONSTRAINT DF_PS_IsActive DEFAULT (1),
        CONSTRAINT PK_PerfSkills PRIMARY KEY (Id)
    );
    CREATE UNIQUE INDEX IX_PerfSkills_TenantId_Name ON dbo.PerfSkills (TenantId, Name) WHERE IsDeleted = 0;
END;

IF OBJECT_ID(N'dbo.PerfEmployeeSkills', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.PerfEmployeeSkills (
        Id nvarchar(450) NOT NULL,
        EmployeeId nvarchar(450) NOT NULL,
        SkillId nvarchar(450) NOT NULL,
        CurrentLevel int NOT NULL,
        TargetLevel int NULL,
        Source nvarchar(10) NOT NULL,
        AssessedByUserId nvarchar(max) NULL,
        AssessedOn datetime2 NOT NULL,
        TenantId       nvarchar(450)  NULL,
        IsDeleted      bit            NOT NULL CONSTRAINT DF_PES_IsDeleted DEFAULT (0),
        DeletedOn      datetime2      NULL,
        DeletedBy      nvarchar(max)  NULL,
        CreatedOn      datetime2      NOT NULL,
        CreatedBy      nvarchar(max)  NOT NULL,
        ModifiedOn     datetime2      NULL,
        ModifiedBy     nvarchar(max)  NULL,
        IsActive       bit            NOT NULL CONSTRAINT DF_PES_IsActive DEFAULT (1),
        CONSTRAINT PK_PerfEmployeeSkills PRIMARY KEY (Id),
        CONSTRAINT FK_PES_0 FOREIGN KEY (EmployeeId) REFERENCES dbo.Employees (Id),
        CONSTRAINT FK_PES_1 FOREIGN KEY (SkillId) REFERENCES dbo.PerfSkills (Id)
    );
    CREATE UNIQUE INDEX IX_PerfEmployeeSkills_EmployeeId_SkillId ON dbo.PerfEmployeeSkills (EmployeeId, SkillId) WHERE IsDeleted = 0;
END;

IF OBJECT_ID(N'dbo.PerfFeedback360s', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.PerfFeedback360s (
        Id nvarchar(450) NOT NULL,
        CycleId nvarchar(max) NULL,
        SubjectEmployeeId nvarchar(450) NOT NULL,
        ReviewerEmployeeId nvarchar(450) NOT NULL,
        Relationship nvarchar(20) NOT NULL,
        Rating int NULL,
        Strengths nvarchar(1500) NULL,
        Improvements nvarchar(1500) NULL,
        IsSubmitted bit NOT NULL,
        SubmittedOn datetime2 NULL,
        TenantId       nvarchar(450)  NULL,
        IsDeleted      bit            NOT NULL CONSTRAINT DF_PF_IsDeleted DEFAULT (0),
        DeletedOn      datetime2      NULL,
        DeletedBy      nvarchar(max)  NULL,
        CreatedOn      datetime2      NOT NULL,
        CreatedBy      nvarchar(max)  NOT NULL,
        ModifiedOn     datetime2      NULL,
        ModifiedBy     nvarchar(max)  NULL,
        IsActive       bit            NOT NULL CONSTRAINT DF_PF_IsActive DEFAULT (1),
        CONSTRAINT PK_PerfFeedback360s PRIMARY KEY (Id),
        CONSTRAINT FK_PF_0 FOREIGN KEY (SubjectEmployeeId) REFERENCES dbo.Employees (Id),
        CONSTRAINT FK_PF_1 FOREIGN KEY (ReviewerEmployeeId) REFERENCES dbo.Employees (Id)
    );
    CREATE INDEX IX_PerfFeedback360s_ReviewerEmployeeId_IsSubmitted ON dbo.PerfFeedback360s (ReviewerEmployeeId, IsSubmitted);
    CREATE INDEX IX_PerfFeedback360s_SubjectEmployeeId_IsSubmitted ON dbo.PerfFeedback360s (SubjectEmployeeId, IsSubmitted);
END;

IF OBJECT_ID(N'dbo.TrainingNominations', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.TrainingNominations (
        Id nvarchar(450) NOT NULL,
        TrainingBatchId nvarchar(450) NOT NULL,
        EmployeeId nvarchar(450) NOT NULL,
        Status nvarchar(20) NOT NULL,
        RaisedBy nvarchar(10) NOT NULL,
        Remarks nvarchar(500) NULL,
        DecidedByUserId nvarchar(max) NULL,
        DecidedOn datetime2 NULL,
        DecisionRemarks nvarchar(500) NULL,
        TenantId       nvarchar(450)  NULL,
        IsDeleted      bit            NOT NULL CONSTRAINT DF_TN_IsDeleted DEFAULT (0),
        DeletedOn      datetime2      NULL,
        DeletedBy      nvarchar(max)  NULL,
        CreatedOn      datetime2      NOT NULL,
        CreatedBy      nvarchar(max)  NOT NULL,
        ModifiedOn     datetime2      NULL,
        ModifiedBy     nvarchar(max)  NULL,
        IsActive       bit            NOT NULL CONSTRAINT DF_TN_IsActive DEFAULT (1),
        CONSTRAINT PK_TrainingNominations PRIMARY KEY (Id),
        CONSTRAINT FK_TN_0 FOREIGN KEY (TrainingBatchId) REFERENCES dbo.TrainingBatches (Id),
        CONSTRAINT FK_TN_1 FOREIGN KEY (EmployeeId) REFERENCES dbo.Employees (Id)
    );
    CREATE INDEX IX_TrainingNominations_Batch_Emp_Status ON dbo.TrainingNominations (TrainingBatchId, EmployeeId, Status);
END;

COMMIT TRANSACTION;
PRINT 'ESS performance tables are ready.';
