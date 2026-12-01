/* ============================================================================
   PROSAEC HRMS - Attendance Regularization enhancements
   Target : SQL Server (the ERP database)
   Safe to re-run: every change is guarded by an existence check (idempotent).
   Data   : additive only - no column or row is dropped, no data is rewritten.

   BEFORE RUNNING IN PRODUCTION
     1. Take a full backup (or a database snapshot).
     2. Select the correct database in the USE line below.
     3. Run first on a restored copy / staging and test the screen.
     4. Run in a maintenance window: ALTER COLUMN on AttendanceRegularizations
        briefly locks that table.
   NOTE: This script was written by hand from the entity model and has NOT been
   executed. Review it before use.
   ============================================================================ */

USE [YourERPDatabase];   -- <<< CHANGE THIS
GO

SET NOCOUNT ON;
SET XACT_ABORT ON;
GO

BEGIN TRANSACTION;

/* ---------------------------------------------------------------------------
   1. AttendancePolicies : configurable regularization rules
   --------------------------------------------------------------------------- */
IF COL_LENGTH('dbo.AttendancePolicies', 'RegularizationWindowDays') IS NULL
    ALTER TABLE dbo.AttendancePolicies
        ADD RegularizationWindowDays int NOT NULL
            CONSTRAINT DF_AttendancePolicies_RegWindowDays DEFAULT (0);   -- 0 = no limit

IF COL_LENGTH('dbo.AttendancePolicies', 'RegularizationAttachmentRequired') IS NULL
    ALTER TABLE dbo.AttendancePolicies
        ADD RegularizationAttachmentRequired bit NOT NULL
            CONSTRAINT DF_AttendancePolicies_RegAttachReq DEFAULT (0);
GO

/* ---------------------------------------------------------------------------
   2. AttendanceRegularizations : new columns
   --------------------------------------------------------------------------- */
IF COL_LENGTH('dbo.AttendanceRegularizations', 'RequestNumber') IS NULL
    ALTER TABLE dbo.AttendanceRegularizations ADD RequestNumber nvarchar(450) NULL;

IF COL_LENGTH('dbo.AttendanceRegularizations', 'RegularizationType') IS NULL
    ALTER TABLE dbo.AttendanceRegularizations ADD RegularizationType int NULL;

IF COL_LENGTH('dbo.AttendanceRegularizations', 'ShiftId') IS NULL
    ALTER TABLE dbo.AttendanceRegularizations ADD ShiftId nvarchar(max) NULL;

IF COL_LENGTH('dbo.AttendanceRegularizations', 'SupportingDocument') IS NULL
    ALTER TABLE dbo.AttendanceRegularizations ADD SupportingDocument nvarchar(max) NULL;

IF COL_LENGTH('dbo.AttendanceRegularizations', 'ApprovedFirstIn') IS NULL
    ALTER TABLE dbo.AttendanceRegularizations ADD ApprovedFirstIn datetime2 NULL;

IF COL_LENGTH('dbo.AttendanceRegularizations', 'ApprovedLastOut') IS NULL
    ALTER TABLE dbo.AttendanceRegularizations ADD ApprovedLastOut datetime2 NULL;

IF COL_LENGTH('dbo.AttendanceRegularizations', 'FinalApprovalRemarks') IS NULL
    ALTER TABLE dbo.AttendanceRegularizations ADD FinalApprovalRemarks nvarchar(max) NULL;

IF COL_LENGTH('dbo.AttendanceRegularizations', 'AppliedDate') IS NULL
    ALTER TABLE dbo.AttendanceRegularizations ADD AppliedDate datetime2 NULL;
GO

/* TenantId must be indexable (max 450 chars). Only altered if it is still
   nvarchar(max); fails loudly if any existing value is longer than 450. */
IF EXISTS (SELECT 1 FROM sys.columns
           WHERE object_id = OBJECT_ID('dbo.AttendanceRegularizations')
             AND name = 'TenantId' AND max_length = -1)
BEGIN
    IF EXISTS (SELECT 1 FROM dbo.AttendanceRegularizations WHERE LEN(TenantId) > 450)
        THROW 50001, 'AttendanceRegularizations.TenantId has values longer than 450 characters.', 1;

    ALTER TABLE dbo.AttendanceRegularizations ALTER COLUMN TenantId nvarchar(450) NULL;
END
GO

/* ---------------------------------------------------------------------------
   3. AttendanceRegularizationAudits : new table (original vs corrected values)
   --------------------------------------------------------------------------- */
IF OBJECT_ID('dbo.AttendanceRegularizationAudits', 'U') IS NULL
BEGIN
    CREATE TABLE dbo.AttendanceRegularizationAudits
    (
        Id                          nvarchar(450)  NOT NULL,
        TenantId                    nvarchar(450)  NULL,
        IsDeleted                   bit            NOT NULL,
        CreatedOn                   datetime2      NOT NULL,
        CreatedBy                   nvarchar(max)  NOT NULL,
        ModifiedOn                  datetime2      NULL,
        ModifiedBy                  nvarchar(max)  NULL,
        IsActive                    bit            NOT NULL,

        AttendanceRegularizationId  nvarchar(450)  NOT NULL,
        AttendanceId                nvarchar(450)  NOT NULL,
        EmployeeId                  nvarchar(450)  NOT NULL,
        AttendanceDate              datetime2      NOT NULL,

        OriginalFirstIn             datetime2      NULL,
        OriginalLastOut             datetime2      NULL,
        CorrectedFirstIn            datetime2      NULL,
        CorrectedLastOut            datetime2      NULL,

        OriginalStatus              int            NOT NULL,
        CorrectedStatus             int            NOT NULL,
        OriginalWorkingHours        decimal(18,2)  NOT NULL,
        CorrectedWorkingHours       decimal(18,2)  NOT NULL,

        AttendanceCreated           bit            NOT NULL,
        PayrollAdjustmentRequired   bit            NOT NULL,
        Source                      nvarchar(max)  NOT NULL,
        AppliedBy                   nvarchar(max)  NOT NULL,
        AppliedDate                 datetime2      NOT NULL,
        ChangeReason                nvarchar(max)  NULL,

        CONSTRAINT PK_AttendanceRegularizationAudits PRIMARY KEY (Id),
        CONSTRAINT FK_AttendanceRegularizationAudits_AttendanceRegularizations_AttendanceRegularizationId
            FOREIGN KEY (AttendanceRegularizationId) REFERENCES dbo.AttendanceRegularizations (Id),
        CONSTRAINT FK_AttendanceRegularizationAudits_Attendances_AttendanceId
            FOREIGN KEY (AttendanceId) REFERENCES dbo.Attendances (Id)
    );
END
GO

/* ---------------------------------------------------------------------------
   4. Indexes
   --------------------------------------------------------------------------- */
IF NOT EXISTS (SELECT 1 FROM sys.indexes
               WHERE name = 'IX_AttendanceRegularizations_RequestNumber'
                 AND object_id = OBJECT_ID('dbo.AttendanceRegularizations'))
    EXEC('CREATE UNIQUE INDEX IX_AttendanceRegularizations_RequestNumber
          ON dbo.AttendanceRegularizations (RequestNumber)
          WHERE [RequestNumber] IS NOT NULL');

IF NOT EXISTS (SELECT 1 FROM sys.indexes
               WHERE name = 'IX_AttendanceRegularizations_TenantId_Status'
                 AND object_id = OBJECT_ID('dbo.AttendanceRegularizations'))
    CREATE INDEX IX_AttendanceRegularizations_TenantId_Status
        ON dbo.AttendanceRegularizations (TenantId, Status);

IF NOT EXISTS (SELECT 1 FROM sys.indexes
               WHERE name = 'IX_AttendanceRegularizationAudits_AttendanceRegularizationId'
                 AND object_id = OBJECT_ID('dbo.AttendanceRegularizationAudits'))
    CREATE INDEX IX_AttendanceRegularizationAudits_AttendanceRegularizationId
        ON dbo.AttendanceRegularizationAudits (AttendanceRegularizationId);

IF NOT EXISTS (SELECT 1 FROM sys.indexes
               WHERE name = 'IX_AttendanceRegularizationAudits_AttendanceId'
                 AND object_id = OBJECT_ID('dbo.AttendanceRegularizationAudits'))
    CREATE INDEX IX_AttendanceRegularizationAudits_AttendanceId
        ON dbo.AttendanceRegularizationAudits (AttendanceId);

IF NOT EXISTS (SELECT 1 FROM sys.indexes
               WHERE name = 'IX_AttendanceRegularizationAudits_EmployeeId_AttendanceDate'
                 AND object_id = OBJECT_ID('dbo.AttendanceRegularizationAudits'))
    CREATE INDEX IX_AttendanceRegularizationAudits_EmployeeId_AttendanceDate
        ON dbo.AttendanceRegularizationAudits (EmployeeId, AttendanceDate);
GO

COMMIT TRANSACTION;
GO

/* ---------------------------------------------------------------------------
   5. Verification (read-only)
   --------------------------------------------------------------------------- */
SELECT 'AttendancePolicies' AS TableName, name FROM sys.columns
 WHERE object_id = OBJECT_ID('dbo.AttendancePolicies')
   AND name IN ('RegularizationWindowDays','RegularizationAttachmentRequired')
UNION ALL
SELECT 'AttendanceRegularizations', name FROM sys.columns
 WHERE object_id = OBJECT_ID('dbo.AttendanceRegularizations')
   AND name IN ('RequestNumber','RegularizationType','ShiftId','SupportingDocument',
                'ApprovedFirstIn','ApprovedLastOut','FinalApprovalRemarks','AppliedDate');

SELECT COUNT(*) AS AuditTableExists FROM sys.tables WHERE name = 'AttendanceRegularizationAudits';
GO

/* ---------------------------------------------------------------------------
   6. OPTIONAL - keep EF Core migrations in sync
   If you later generate the EF migration (AddAttendanceRegularizationEnhancements)
   and this script has already been applied, do NOT also run that migration.
   Instead record it as applied (use the exact MigrationId EF generated):

   -- INSERT INTO dbo.__EFMigrationsHistory (MigrationId, ProductVersion)
   -- VALUES ('<yyyyMMddHHmmss>_AddAttendanceRegularizationEnhancements', '9.0.0');
   --------------------------------------------------------------------------- */

/* ---------------------------------------------------------------------------
   ROLLBACK (only if required; destroys regularization audit data)
   ---------------------------------------------------------------------------
   DROP TABLE dbo.AttendanceRegularizationAudits;
   DROP INDEX IX_AttendanceRegularizations_RequestNumber ON dbo.AttendanceRegularizations;
   DROP INDEX IX_AttendanceRegularizations_TenantId_Status ON dbo.AttendanceRegularizations;
   ALTER TABLE dbo.AttendanceRegularizations DROP COLUMN RequestNumber, RegularizationType,
        ShiftId, SupportingDocument, ApprovedFirstIn, ApprovedLastOut, FinalApprovalRemarks, AppliedDate;
   ALTER TABLE dbo.AttendancePolicies DROP CONSTRAINT DF_AttendancePolicies_RegWindowDays,
        DF_AttendancePolicies_RegAttachReq;
   ALTER TABLE dbo.AttendancePolicies DROP COLUMN RegularizationWindowDays, RegularizationAttachmentRequired;
   --------------------------------------------------------------------------- */
