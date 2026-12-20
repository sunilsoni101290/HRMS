/* =====================================================================
   PROSAEC Total HRMS - Employee Self Service, PHASE 2 (profile change requests)
   Use this script OR Add-Migration EssPhase2, not both. Idempotent, additive, transactional. Back up first.
   Menu row (Employee Management > Profile Change Requests) is created by the API DbSeeder on start-up;
   afterwards grant the PROFILE_CHANGE_REQUESTS feature (View + Approve) to the HR role in Roles & Permissions.
   ===================================================================== */
SET NOCOUNT ON;
SET XACT_ABORT ON;
BEGIN TRANSACTION;

IF OBJECT_ID(N'dbo.EmployeeProfileChangeRequests', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.EmployeeProfileChangeRequests (
        Id nvarchar(450) NOT NULL,
        RequestNo nvarchar(40) NOT NULL,
        EmployeeId nvarchar(450) NOT NULL,
        Category nvarchar(20) NOT NULL,
        Reason nvarchar(500) NULL,
        Status nvarchar(20) NOT NULL,
        SubmittedOn datetime2 NOT NULL,
        ReviewedByUserId nvarchar(max) NULL,
        ReviewedOn datetime2 NULL,
        ReviewRemarks nvarchar(500) NULL,
        TenantId       nvarchar(450)  NULL,
        IsDeleted      bit            NOT NULL CONSTRAINT DF_EPCR_IsDeleted DEFAULT (0),
        DeletedOn      datetime2      NULL,
        DeletedBy      nvarchar(max)  NULL,
        CreatedOn      datetime2      NOT NULL,
        CreatedBy      nvarchar(max)  NOT NULL,
        ModifiedOn     datetime2      NULL,
        ModifiedBy     nvarchar(max)  NULL,
        IsActive       bit            NOT NULL CONSTRAINT DF_EPCR_IsActive DEFAULT (1),
        CONSTRAINT PK_EmployeeProfileChangeRequests PRIMARY KEY (Id),
        CONSTRAINT FK_EPCR_Employees FOREIGN KEY (EmployeeId) REFERENCES dbo.Employees (Id)
    );
    CREATE UNIQUE INDEX IX_EmployeeProfileChangeRequests_TenantId_RequestNo ON dbo.EmployeeProfileChangeRequests (TenantId, RequestNo) WHERE IsDeleted = 0;
    CREATE INDEX IX_EmployeeProfileChangeRequests_EmployeeId_Status ON dbo.EmployeeProfileChangeRequests (EmployeeId, Status);
END;

IF OBJECT_ID(N'dbo.EmployeeProfileChangeItems', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.EmployeeProfileChangeItems (
        Id nvarchar(450) NOT NULL,
        RequestId nvarchar(450) NOT NULL,
        FieldKey nvarchar(40) NOT NULL,
        FieldLabel nvarchar(80) NOT NULL,
        OldValue nvarchar(600) NULL,
        NewValue nvarchar(600) NULL,
        TenantId       nvarchar(450)  NULL,
        IsDeleted      bit            NOT NULL CONSTRAINT DF_EPCI_IsDeleted DEFAULT (0),
        DeletedOn      datetime2      NULL,
        DeletedBy      nvarchar(max)  NULL,
        CreatedOn      datetime2      NOT NULL,
        CreatedBy      nvarchar(max)  NOT NULL,
        ModifiedOn     datetime2      NULL,
        ModifiedBy     nvarchar(max)  NULL,
        IsActive       bit            NOT NULL CONSTRAINT DF_EPCI_IsActive DEFAULT (1),
        CONSTRAINT PK_EmployeeProfileChangeItems PRIMARY KEY (Id),
        CONSTRAINT FK_EPCI_Requests FOREIGN KEY (RequestId) REFERENCES dbo.EmployeeProfileChangeRequests (Id)
    );
    CREATE INDEX IX_EmployeeProfileChangeItems_RequestId ON dbo.EmployeeProfileChangeItems (RequestId);
END;

COMMIT TRANSACTION;
