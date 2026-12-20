/* =====================================================================
   PROSAEC Total HRMS - Training & Development, PHASE 1
   (masters: Category / Type / Skill / Location / Trainer + Trainee registration)
   Database script for SQL Server.

   Two ways to create these tables - use ONE of them on a given database, not both:
     (a) Developer machines: Package Manager Console ->  Add-Migration TrainingPhase1  /  Update-Database
         (the entities and ApplicationDbContext mapping are already in the solution), or
     (b) Production: run THIS script once before publishing the new build, then generate the same
         migration on a developer machine and mark it as applied (so the EF snapshot stays in sync).

   - Idempotent: every object is guarded, safe to re-run.
   - Additive only: no existing table / column / index / data is altered.
   - Wrapped in a transaction - any error rolls everything back.  Take a database backup first.

   Menu / permission rows (Training & Development > Masters, Trainee Management ...) are NOT inserted here:
   the API's DbSeeder creates them on first start-up. Afterwards grant them to roles from Roles & Permissions.
   Default Training Categories / Types are created per tenant by the application on first use.
   ===================================================================== */
SET NOCOUNT ON;
SET XACT_ABORT ON;
BEGIN TRANSACTION;

/* 1. Masters */
IF OBJECT_ID(N'dbo.TrainingCategories', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.TrainingCategories (
        Id             nvarchar(450)  NOT NULL,
        Code           nvarchar(30)   NOT NULL,
        Name           nvarchar(150)  NOT NULL,
        Description    nvarchar(500)  NULL,
        SortOrder      int            NOT NULL CONSTRAINT DF_TCat_Sort DEFAULT (0),
        TenantId       nvarchar(450)  NULL,
        IsDeleted      bit            NOT NULL CONSTRAINT DF_TCat_IsDeleted DEFAULT (0),
        DeletedOn      datetime2      NULL,
        DeletedBy      nvarchar(max)  NULL,
        CreatedOn      datetime2      NOT NULL,
        CreatedBy      nvarchar(max)  NOT NULL,
        ModifiedOn     datetime2      NULL,
        ModifiedBy     nvarchar(max)  NULL,
        IsActive       bit            NOT NULL CONSTRAINT DF_TCat_IsActive DEFAULT (1),
        CONSTRAINT PK_TrainingCategories PRIMARY KEY (Id)
    );
    CREATE UNIQUE INDEX IX_TrainingCategories_TenantId_Code ON dbo.TrainingCategories (TenantId, Code) WHERE IsDeleted = 0;
END;

IF OBJECT_ID(N'dbo.TrainingTypes', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.TrainingTypes (
        Id             nvarchar(450)  NOT NULL,
        Code           nvarchar(30)   NOT NULL,
        Name           nvarchar(150)  NOT NULL,
        Description    nvarchar(500)  NULL,
        SortOrder      int            NOT NULL CONSTRAINT DF_TType_Sort DEFAULT (0),
        TenantId       nvarchar(450)  NULL,
        IsDeleted      bit            NOT NULL CONSTRAINT DF_TType_IsDeleted DEFAULT (0),
        DeletedOn      datetime2      NULL,
        DeletedBy      nvarchar(max)  NULL,
        CreatedOn      datetime2      NOT NULL,
        CreatedBy      nvarchar(max)  NOT NULL,
        ModifiedOn     datetime2      NULL,
        ModifiedBy     nvarchar(max)  NULL,
        IsActive       bit            NOT NULL CONSTRAINT DF_TType_IsActive DEFAULT (1),
        CONSTRAINT PK_TrainingTypes PRIMARY KEY (Id)
    );
    CREATE UNIQUE INDEX IX_TrainingTypes_TenantId_Code ON dbo.TrainingTypes (TenantId, Code) WHERE IsDeleted = 0;
END;

IF OBJECT_ID(N'dbo.TrainingSkills', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.TrainingSkills (
        Id             nvarchar(450)  NOT NULL,
        Code           nvarchar(30)   NOT NULL,
        Name           nvarchar(150)  NOT NULL,
        Description    nvarchar(500)  NULL,
        SortOrder      int            NOT NULL CONSTRAINT DF_TSkill_Sort DEFAULT (0),
        SkillGroup     nvarchar(100)  NULL,
        TenantId       nvarchar(450)  NULL,
        IsDeleted      bit            NOT NULL CONSTRAINT DF_TSkill_IsDeleted DEFAULT (0),
        DeletedOn      datetime2      NULL,
        DeletedBy      nvarchar(max)  NULL,
        CreatedOn      datetime2      NOT NULL,
        CreatedBy      nvarchar(max)  NOT NULL,
        ModifiedOn     datetime2      NULL,
        ModifiedBy     nvarchar(max)  NULL,
        IsActive       bit            NOT NULL CONSTRAINT DF_TSkill_IsActive DEFAULT (1),
        CONSTRAINT PK_TrainingSkills PRIMARY KEY (Id)
    );
    CREATE UNIQUE INDEX IX_TrainingSkills_TenantId_Code ON dbo.TrainingSkills (TenantId, Code) WHERE IsDeleted = 0;
END;

IF OBJECT_ID(N'dbo.TrainingLocations', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.TrainingLocations (
        Id             nvarchar(450)  NOT NULL,
        Code           nvarchar(30)   NOT NULL,
        Name           nvarchar(150)  NOT NULL,
        LocationType   nvarchar(30)   NOT NULL,
        BranchId       nvarchar(450)  NULL,
        Address        nvarchar(500)  NULL,
        Capacity       int            NULL,
        Facilities     nvarchar(500)  NULL,
        TenantId       nvarchar(450)  NULL,
        IsDeleted      bit            NOT NULL CONSTRAINT DF_TLoc_IsDeleted DEFAULT (0),
        DeletedOn      datetime2      NULL,
        DeletedBy      nvarchar(max)  NULL,
        CreatedOn      datetime2      NOT NULL,
        CreatedBy      nvarchar(max)  NOT NULL,
        ModifiedOn     datetime2      NULL,
        ModifiedBy     nvarchar(max)  NULL,
        IsActive       bit            NOT NULL CONSTRAINT DF_TLoc_IsActive DEFAULT (1),
        CONSTRAINT PK_TrainingLocations PRIMARY KEY (Id),
        CONSTRAINT FK_TrainingLocations_Branches_BranchId FOREIGN KEY (BranchId) REFERENCES dbo.Branches (Id)
    );
    CREATE UNIQUE INDEX IX_TrainingLocations_TenantId_Code ON dbo.TrainingLocations (TenantId, Code) WHERE IsDeleted = 0;
    CREATE INDEX IX_TrainingLocations_BranchId ON dbo.TrainingLocations (BranchId);
END;

IF OBJECT_ID(N'dbo.TrainingTrainers', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.TrainingTrainers (
        Id             nvarchar(450)  NOT NULL,
        Code           nvarchar(30)   NOT NULL,
        TrainerType    nvarchar(20)   NOT NULL,
        EmployeeId     nvarchar(450)  NULL,
        Name           nvarchar(150)  NOT NULL,
        Email          nvarchar(150)  NULL,
        Phone          nvarchar(20)   NULL,
        Organization   nvarchar(150)  NULL,
        Expertise      nvarchar(300)  NULL,
        Qualification  nvarchar(150)  NULL,
        ExperienceYears decimal(5,2)  NULL,
        HourlyRate     decimal(18,2)  NULL,
        TenantId       nvarchar(450)  NULL,
        IsDeleted      bit            NOT NULL CONSTRAINT DF_TTrainer_IsDeleted DEFAULT (0),
        DeletedOn      datetime2      NULL,
        DeletedBy      nvarchar(max)  NULL,
        CreatedOn      datetime2      NOT NULL,
        CreatedBy      nvarchar(max)  NOT NULL,
        ModifiedOn     datetime2      NULL,
        ModifiedBy     nvarchar(max)  NULL,
        IsActive       bit            NOT NULL CONSTRAINT DF_TTrainer_IsActive DEFAULT (1),
        CONSTRAINT PK_TrainingTrainers PRIMARY KEY (Id),
        CONSTRAINT FK_TrainingTrainers_Employees_EmployeeId FOREIGN KEY (EmployeeId) REFERENCES dbo.Employees (Id)
    );
    CREATE UNIQUE INDEX IX_TrainingTrainers_TenantId_Code ON dbo.TrainingTrainers (TenantId, Code) WHERE IsDeleted = 0;
    CREATE INDEX IX_TrainingTrainers_EmployeeId ON dbo.TrainingTrainers (EmployeeId);
END;

IF OBJECT_ID(N'dbo.TrainingAuditLogs', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.TrainingAuditLogs (
        Id             nvarchar(450)  NOT NULL,
        EntityType     nvarchar(50)   NOT NULL,
        EntityId       nvarchar(450)  NOT NULL,
        Action         nvarchar(50)   NOT NULL,
        Summary        nvarchar(1000) NULL,
        ActionBy       nvarchar(max)  NULL,
        ActionOn       datetime2      NOT NULL,
        TenantId       nvarchar(450)  NULL,
        IsDeleted      bit            NOT NULL CONSTRAINT DF_TAudit_IsDeleted DEFAULT (0),
        DeletedOn      datetime2      NULL,
        DeletedBy      nvarchar(max)  NULL,
        CreatedOn      datetime2      NOT NULL,
        CreatedBy      nvarchar(max)  NOT NULL,
        ModifiedOn     datetime2      NULL,
        ModifiedBy     nvarchar(max)  NULL,
        IsActive       bit            NOT NULL CONSTRAINT DF_TAudit_IsActive DEFAULT (1),
        CONSTRAINT PK_TrainingAuditLogs PRIMARY KEY (Id)
    );
    CREATE INDEX IX_TrainingAuditLogs_Tenant_Entity ON dbo.TrainingAuditLogs (TenantId, EntityType, EntityId, ActionOn);
END;

/* 2. Trainee */
IF OBJECT_ID(N'dbo.Trainees', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.Trainees (
        Id                       nvarchar(450)  NOT NULL,
        TraineeCode              nvarchar(50)   NOT NULL,
        CompanyId                nvarchar(max)  NULL,
        BranchId                 nvarchar(450)  NULL,
        FullName                 nvarchar(150)  NOT NULL,
        Gender                   nvarchar(20)   NOT NULL,
        DateOfBirth              datetime2      NULL,
        Mobile                   nvarchar(20)   NULL,
        Email                    nvarchar(150)  NULL,
        Address                  nvarchar(500)  NULL,
        EmergencyContactName     nvarchar(150)  NULL,
        EmergencyContactPhone    nvarchar(20)   NULL,
        EmergencyContactRelation nvarchar(50)   NULL,
        TrainingCategoryId       nvarchar(450)  NOT NULL,
        TrainingTypeId           nvarchar(450)  NULL,
        LegalClassification      nvarchar(50)   NOT NULL,
        DepartmentId             nvarchar(450)  NULL,
        DesignationId            nvarchar(450)  NULL,
        ReportingManagerId       nvarchar(450)  NULL,
        AssignedTrainerId        nvarchar(450)  NULL,
        JoiningDate              datetime2      NOT NULL,
        TrainingStartDate        datetime2      NULL,
        ExpectedEndDate          datetime2      NULL,
        ActualEndDate            datetime2      NULL,
        DurationDays             int            NULL,
        Status                   nvarchar(30)   NOT NULL,
        Remarks                  nvarchar(1000) NULL,
        TenantId       nvarchar(450)  NULL,
        IsDeleted      bit            NOT NULL CONSTRAINT DF_Trainee_IsDeleted DEFAULT (0),
        DeletedOn      datetime2      NULL,
        DeletedBy      nvarchar(max)  NULL,
        CreatedOn      datetime2      NOT NULL,
        CreatedBy      nvarchar(max)  NOT NULL,
        ModifiedOn     datetime2      NULL,
        ModifiedBy     nvarchar(max)  NULL,
        IsActive       bit            NOT NULL CONSTRAINT DF_Trainee_IsActive DEFAULT (1),
        CONSTRAINT PK_Trainees PRIMARY KEY (Id),
        CONSTRAINT FK_Trainees_Branches_BranchId FOREIGN KEY (BranchId) REFERENCES dbo.Branches (Id),
        CONSTRAINT FK_Trainees_TrainingCategories FOREIGN KEY (TrainingCategoryId) REFERENCES dbo.TrainingCategories (Id),
        CONSTRAINT FK_Trainees_TrainingTypes FOREIGN KEY (TrainingTypeId) REFERENCES dbo.TrainingTypes (Id),
        CONSTRAINT FK_Trainees_Departments FOREIGN KEY (DepartmentId) REFERENCES dbo.Departments (Id),
        CONSTRAINT FK_Trainees_Designations FOREIGN KEY (DesignationId) REFERENCES dbo.Designations (Id),
        CONSTRAINT FK_Trainees_Employees_ReportingManagerId FOREIGN KEY (ReportingManagerId) REFERENCES dbo.Employees (Id),
        CONSTRAINT FK_Trainees_TrainingTrainers FOREIGN KEY (AssignedTrainerId) REFERENCES dbo.TrainingTrainers (Id)
    );
    CREATE UNIQUE INDEX IX_Trainees_TenantId_TraineeCode ON dbo.Trainees (TenantId, TraineeCode) WHERE IsDeleted = 0;
    CREATE INDEX IX_Trainees_TenantId_Status ON dbo.Trainees (TenantId, Status);
    CREATE INDEX IX_Trainees_TenantId_BranchId_Status ON dbo.Trainees (TenantId, BranchId, Status);
    CREATE INDEX IX_Trainees_TrainingCategoryId ON dbo.Trainees (TrainingCategoryId);
    CREATE INDEX IX_Trainees_AssignedTrainerId ON dbo.Trainees (AssignedTrainerId);
    CREATE INDEX IX_Trainees_BranchId ON dbo.Trainees (BranchId);
    CREATE INDEX IX_Trainees_DepartmentId ON dbo.Trainees (DepartmentId);
    CREATE INDEX IX_Trainees_DesignationId ON dbo.Trainees (DesignationId);
    CREATE INDEX IX_Trainees_ReportingManagerId ON dbo.Trainees (ReportingManagerId);
    CREATE INDEX IX_Trainees_TrainingTypeId ON dbo.Trainees (TrainingTypeId);
END;

IF OBJECT_ID(N'dbo.TraineeEducations', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.TraineeEducations (
        Id             nvarchar(450)  NOT NULL,
        TraineeId      nvarchar(450)  NOT NULL,
        Qualification  nvarchar(100)  NOT NULL,
        Institute      nvarchar(200)  NULL,
        UniversityBoard nvarchar(200) NULL,
        PassingYear    int            NULL,
        Percentage     decimal(5,2)   NULL,
        Specialization nvarchar(150)  NULL,
        TenantId       nvarchar(450)  NULL,
        IsDeleted      bit            NOT NULL CONSTRAINT DF_TEdu_IsDeleted DEFAULT (0),
        DeletedOn      datetime2      NULL,
        DeletedBy      nvarchar(max)  NULL,
        CreatedOn      datetime2      NOT NULL,
        CreatedBy      nvarchar(max)  NOT NULL,
        ModifiedOn     datetime2      NULL,
        ModifiedBy     nvarchar(max)  NULL,
        IsActive       bit            NOT NULL CONSTRAINT DF_TEdu_IsActive DEFAULT (1),
        CONSTRAINT PK_TraineeEducations PRIMARY KEY (Id),
        CONSTRAINT FK_TraineeEducations_Trainees FOREIGN KEY (TraineeId) REFERENCES dbo.Trainees (Id)
    );
    CREATE INDEX IX_TraineeEducations_TraineeId ON dbo.TraineeEducations (TraineeId);
END;

IF OBJECT_ID(N'dbo.TraineeDocuments', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.TraineeDocuments (
        Id             nvarchar(450)  NOT NULL,
        TraineeId      nvarchar(450)  NOT NULL,
        DocumentType   nvarchar(50)   NOT NULL,
        FileName       nvarchar(250)  NOT NULL,
        StoredPath     nvarchar(500)  NOT NULL,
        Extension      nvarchar(10)   NULL,
        FileSize       bigint         NOT NULL,
        Remarks        nvarchar(300)  NULL,
        TenantId       nvarchar(450)  NULL,
        IsDeleted      bit            NOT NULL CONSTRAINT DF_TDoc_IsDeleted DEFAULT (0),
        DeletedOn      datetime2      NULL,
        DeletedBy      nvarchar(max)  NULL,
        CreatedOn      datetime2      NOT NULL,
        CreatedBy      nvarchar(max)  NOT NULL,
        ModifiedOn     datetime2      NULL,
        ModifiedBy     nvarchar(max)  NULL,
        IsActive       bit            NOT NULL CONSTRAINT DF_TDoc_IsActive DEFAULT (1),
        CONSTRAINT PK_TraineeDocuments PRIMARY KEY (Id),
        CONSTRAINT FK_TraineeDocuments_Trainees FOREIGN KEY (TraineeId) REFERENCES dbo.Trainees (Id)
    );
    CREATE INDEX IX_TraineeDocuments_TraineeId ON dbo.TraineeDocuments (TraineeId);
END;

IF OBJECT_ID(N'dbo.TraineeStatusHistories', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.TraineeStatusHistories (
        Id             nvarchar(450)  NOT NULL,
        TraineeId      nvarchar(450)  NOT NULL,
        FromStatus     nvarchar(30)   NULL,
        ToStatus       nvarchar(30)   NOT NULL,
        EffectiveDate  datetime2      NOT NULL,
        Remarks        nvarchar(500)  NULL,
        ChangedBy      nvarchar(max)  NULL,
        ChangedOn      datetime2      NOT NULL,
        TenantId       nvarchar(450)  NULL,
        IsDeleted      bit            NOT NULL CONSTRAINT DF_TSHist_IsDeleted DEFAULT (0),
        DeletedOn      datetime2      NULL,
        DeletedBy      nvarchar(max)  NULL,
        CreatedOn      datetime2      NOT NULL,
        CreatedBy      nvarchar(max)  NOT NULL,
        ModifiedOn     datetime2      NULL,
        ModifiedBy     nvarchar(max)  NULL,
        IsActive       bit            NOT NULL CONSTRAINT DF_TSHist_IsActive DEFAULT (1),
        CONSTRAINT PK_TraineeStatusHistories PRIMARY KEY (Id),
        CONSTRAINT FK_TraineeStatusHistories_Trainees FOREIGN KEY (TraineeId) REFERENCES dbo.Trainees (Id)
    );
    CREATE INDEX IX_TraineeStatusHistories_Trainee_ChangedOn ON dbo.TraineeStatusHistories (TraineeId, ChangedOn);
END;

COMMIT TRANSACTION;
PRINT 'Training & Development Phase 1 objects created / verified successfully.';
GO

/* =====================================================================
   ROLLBACK (only if the feature must be removed; destroys trainee data):
   DROP TABLE dbo.TraineeStatusHistories;  DROP TABLE dbo.TraineeDocuments;  DROP TABLE dbo.TraineeEducations;
   DROP TABLE dbo.Trainees;  DROP TABLE dbo.TrainingAuditLogs;  DROP TABLE dbo.TrainingTrainers;
   DROP TABLE dbo.TrainingLocations;  DROP TABLE dbo.TrainingSkills;  DROP TABLE dbo.TrainingTypes;  DROP TABLE dbo.TrainingCategories;
   ===================================================================== */
