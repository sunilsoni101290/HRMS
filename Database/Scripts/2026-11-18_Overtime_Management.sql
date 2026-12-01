/* =====================================================================
   PROSAEC Total HRMS - Overtime (OT) Management
   Database script for the PRODUCTION server  (SQL Server)

   Run ONCE, BEFORE publishing the new application build.
   - Idempotent: every object is guarded, safe to re-run.
   - Additive only: no existing table, column, index or data is altered
     (Attendance, Shift, Payroll, Leave ... are untouched).
   - Wrapped in a transaction - any error rolls everything back.
   - Take a database backup first.

   Creates
     dbo.OvertimePolicies           company OT policy (+ default row per tenant)
     dbo.OvertimeRequests           employee OT pre-approval requests
     dbo.OvertimeApprovalHistories  append-only approval / audit trail
     dbo.OvertimeWeeklySummaries    Monday-Sunday weekly working-hours summary

   Menu / permission rows (Overtime (OT), OT Apply Request, OT Approval,
   Weekly Working Hours, OT Reports, OT Policy) are NOT inserted here: the
   API's DbSeeder creates them automatically on first start-up. Afterwards
   grant them to roles from  Roles & Permissions  (Employee: OT Apply Request,
   OT Approval, Weekly Working Hours; HR: all).

   Column types/lengths match the EF Core model and the existing migration
   conventions (nvarchar(450) keys, datetime2, decimal(9,2) hours).
   ===================================================================== */
SET NOCOUNT ON;
SET XACT_ABORT ON;
BEGIN TRANSACTION;

/* ---------------------------------------------------------------- 1. OvertimePolicies */
IF OBJECT_ID(N'dbo.OvertimePolicies', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.OvertimePolicies (
        Id                        nvarchar(450)  NOT NULL,
        CompanyId                 nvarchar(450)  NULL,
        PolicyName                nvarchar(150)  NOT NULL,
        EffectiveFrom             datetime2      NOT NULL,
        WeeklyStandardHours       decimal(9,2)   NOT NULL CONSTRAINT DF_OTPolicy_WeeklyStd   DEFAULT (45.00),
        WeekStartDay              int            NOT NULL CONSTRAINT DF_OTPolicy_WeekStart   DEFAULT (1),   -- 1 = Monday (System.DayOfWeek)
        DailyOtRule               int            NOT NULL CONSTRAINT DF_OTPolicy_DailyRule   DEFAULT (1),   -- 1 = After scheduled shift
        RequirePreApproval        bit            NOT NULL CONSTRAINT DF_OTPolicy_PreApproval DEFAULT (1),
        ExcludeUnpaidBreaks       bit            NOT NULL CONSTRAINT DF_OTPolicy_ExclBreaks  DEFAULT (1),
        AllowPreShiftOt           bit            NOT NULL CONSTRAINT DF_OTPolicy_PreShift    DEFAULT (0),
        AllowOtOnWeekOff          bit            NOT NULL CONSTRAINT DF_OTPolicy_WeekOff     DEFAULT (0),
        AllowOtOnHoliday          bit            NOT NULL CONSTRAINT DF_OTPolicy_Holiday     DEFAULT (0),
        AllowSelfApproval         bit            NOT NULL CONSTRAINT DF_OTPolicy_SelfAppr    DEFAULT (0),
        AllowRetroactiveRequests  bit            NOT NULL CONSTRAINT DF_OTPolicy_Retro       DEFAULT (0),
        WeeklyEligibilityMode     int            NOT NULL CONSTRAINT DF_OTPolicy_EligMode    DEFAULT (1),   -- 0 DailyOnly, 1 CapAtWeeklyExcess
        WorkingDayMultiplier      decimal(6,3)   NULL,   -- NULL = not configured (no rate is assumed)
        WeekOffMultiplier         decimal(6,3)   NULL,
        HolidayMultiplier         decimal(6,3)   NULL,
        Remarks                   nvarchar(500)  NULL,
        TenantId                  nvarchar(450)  NULL,
        IsDeleted                 bit            NOT NULL CONSTRAINT DF_OTPolicy_IsDeleted DEFAULT (0),
        CreatedOn                 datetime2      NOT NULL,
        CreatedBy                 nvarchar(max)  NOT NULL,
        ModifiedOn                datetime2      NULL,
        ModifiedBy                nvarchar(max)  NULL,
        IsActive                  bit            NOT NULL CONSTRAINT DF_OTPolicy_IsActive DEFAULT (1),
        CONSTRAINT PK_OvertimePolicies PRIMARY KEY (Id),
        CONSTRAINT FK_OvertimePolicies_Companies_CompanyId FOREIGN KEY (CompanyId) REFERENCES dbo.Companies (Id),
        CONSTRAINT CK_OvertimePolicies_WeeklyStd CHECK (WeeklyStandardHours > 0 AND WeeklyStandardHours <= 168),
        CONSTRAINT CK_OvertimePolicies_WeekStart CHECK (WeekStartDay BETWEEN 0 AND 6)
    );
    CREATE INDEX IX_OvertimePolicies_CompanyId ON dbo.OvertimePolicies (CompanyId);
END;

/* ---------------------------------------------------------------- 2. OvertimeRequests */
IF OBJECT_ID(N'dbo.OvertimeRequests', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.OvertimeRequests (
        Id                        nvarchar(450)  NOT NULL,
        RequestNo                 nvarchar(30)   NOT NULL,
        EmployeeId                nvarchar(450)  NOT NULL,
        ShiftId                   nvarchar(450)  NULL,
        OtDate                    datetime2      NOT NULL,
        ScheduledStart            time           NOT NULL,
        ScheduledEnd              time           NOT NULL,
        PlannedStart              time           NOT NULL,
        PlannedEnd                time           NOT NULL,
        CrossesMidnight           bit            NOT NULL CONSTRAINT DF_OTReq_Cross DEFAULT (0),
        DayType                   int            NOT NULL CONSTRAINT DF_OTReq_DayType DEFAULT (1),   -- 1 Working, 2 WeekOff, 3 Holiday
        RequestedHours            decimal(9,2)   NOT NULL,
        ApprovedHours             decimal(9,2)   NOT NULL CONSTRAINT DF_OTReq_Appr DEFAULT (0),
        ActualOtHours             decimal(9,2)   NOT NULL CONSTRAINT DF_OTReq_Actual DEFAULT (0),
        PayableHours              decimal(9,2)   NOT NULL CONSTRAINT DF_OTReq_Payable DEFAULT (0),
        UnapprovedExcessHours     decimal(9,2)   NOT NULL CONSTRAINT DF_OTReq_Excess DEFAULT (0),
        Reason                    nvarchar(500)  NOT NULL,
        Remarks                   nvarchar(500)  NULL,
        SupportingDocumentPath    nvarchar(300)  NULL,
        Status                    int            NOT NULL CONSTRAINT DF_OTReq_Status DEFAULT (1),    -- 1 Pending,2 Approved,3 Rejected,4 Cancelled,5 Completed
        ApprovedBy                nvarchar(max)  NULL,
        ApprovedOn                datetime2      NULL,
        ApprovalRemarks           nvarchar(500)  NULL,
        RejectedBy                nvarchar(max)  NULL,
        RejectedOn                datetime2      NULL,
        RejectedReason            nvarchar(500)  NULL,
        CancelledBy               nvarchar(max)  NULL,
        CancelledOn               datetime2      NULL,
        VerifiedOn                datetime2      NULL,
        VerifiedBy                nvarchar(max)  NULL,
        IsFinalized               bit            NOT NULL CONSTRAINT DF_OTReq_Final DEFAULT (0),
        FinalizedOn               datetime2      NULL,
        FinalizedBy               nvarchar(max)  NULL,
        PayrollId                 nvarchar(max)  NULL,
        PayrollIncludedOn         datetime2      NULL,
        AppliedMultiplier         decimal(6,3)   NULL,
        TenantId                  nvarchar(450)  NULL,
        IsDeleted                 bit            NOT NULL CONSTRAINT DF_OTReq_IsDeleted DEFAULT (0),
        CreatedOn                 datetime2      NOT NULL,
        CreatedBy                 nvarchar(max)  NOT NULL,
        ModifiedOn                datetime2      NULL,
        ModifiedBy                nvarchar(max)  NULL,
        IsActive                  bit            NOT NULL CONSTRAINT DF_OTReq_IsActive DEFAULT (1),
        CONSTRAINT PK_OvertimeRequests PRIMARY KEY (Id),
        CONSTRAINT FK_OvertimeRequests_Employees_EmployeeId FOREIGN KEY (EmployeeId) REFERENCES dbo.Employees (Id),
        CONSTRAINT FK_OvertimeRequests_Shifts_ShiftId       FOREIGN KEY (ShiftId)    REFERENCES dbo.Shifts (Id),
        CONSTRAINT CK_OvertimeRequests_Hours CHECK (RequestedHours > 0 AND ApprovedHours >= 0 AND ActualOtHours >= 0 AND PayableHours >= 0),
        -- Payable can never exceed what was approved, and rejected/cancelled/pending requests are never payable.
        CONSTRAINT CK_OvertimeRequests_Payable CHECK (PayableHours <= ApprovedHours AND (Status IN (2,5) OR PayableHours = 0))
    );
    CREATE UNIQUE INDEX IX_OvertimeRequests_TenantId_RequestNo ON dbo.OvertimeRequests (TenantId, RequestNo);
    CREATE INDEX IX_OvertimeRequests_EmployeeId_OtDate ON dbo.OvertimeRequests (EmployeeId, OtDate);
    CREATE INDEX IX_OvertimeRequests_TenantId_Status   ON dbo.OvertimeRequests (TenantId, Status);
    CREATE INDEX IX_OvertimeRequests_ShiftId           ON dbo.OvertimeRequests (ShiftId);
END;

/* ---------------------------------------------------------------- 3. OvertimeApprovalHistories */
IF OBJECT_ID(N'dbo.OvertimeApprovalHistories', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.OvertimeApprovalHistories (
        Id                  nvarchar(450)  NOT NULL,
        OvertimeRequestId   nvarchar(450)  NOT NULL,
        Action              nvarchar(40)   NOT NULL,
        FromStatus          int            NULL,
        ToStatus            int            NOT NULL,
        HoursBefore         decimal(9,2)   NULL,
        HoursAfter          decimal(9,2)   NULL,
        ActedBy             nvarchar(max)  NULL,
        ActedOn             datetime2      NOT NULL,
        Remarks             nvarchar(500)  NULL,
        TenantId            nvarchar(450)  NULL,
        IsDeleted           bit            NOT NULL CONSTRAINT DF_OTHist_IsDeleted DEFAULT (0),
        CreatedOn           datetime2      NOT NULL,
        CreatedBy           nvarchar(max)  NOT NULL,
        ModifiedOn          datetime2      NULL,
        ModifiedBy          nvarchar(max)  NULL,
        IsActive            bit            NOT NULL CONSTRAINT DF_OTHist_IsActive DEFAULT (1),
        CONSTRAINT PK_OvertimeApprovalHistories PRIMARY KEY (Id),
        CONSTRAINT FK_OvertimeApprovalHistories_OvertimeRequests FOREIGN KEY (OvertimeRequestId) REFERENCES dbo.OvertimeRequests (Id)
    );
    CREATE INDEX IX_OvertimeApprovalHistories_OvertimeRequestId ON dbo.OvertimeApprovalHistories (OvertimeRequestId);
END;

/* ---------------------------------------------------------------- 4. OvertimeWeeklySummaries */
IF OBJECT_ID(N'dbo.OvertimeWeeklySummaries', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.OvertimeWeeklySummaries (
        Id                      nvarchar(450)  NOT NULL,
        EmployeeId              nvarchar(450)  NOT NULL,
        WeekStartDate           datetime2      NOT NULL,
        WeekEndDate             datetime2      NOT NULL,
        ScheduledWorkingHours   decimal(9,2)   NOT NULL,
        ActualWorkedHours       decimal(9,2)   NOT NULL,
        WeeklyStandardHours     decimal(9,2)   NOT NULL,
        WeeklyOtExcess          decimal(9,2)   NOT NULL,
        DailyOtCandidate        decimal(9,2)   NOT NULL,
        RequestedOt             decimal(9,2)   NOT NULL,
        ApprovedOt              decimal(9,2)   NOT NULL,
        ActualOt                decimal(9,2)   NOT NULL,
        PayableOt               decimal(9,2)   NOT NULL,
        PendingOt               decimal(9,2)   NOT NULL,
        ReconciliationNote      nvarchar(400)  NULL,
        IsFinalized             bit            NOT NULL CONSTRAINT DF_OTWeek_Final DEFAULT (0),
        FinalizedOn             datetime2      NULL,
        FinalizedBy             nvarchar(max)  NULL,
        CalculatedOn            datetime2      NOT NULL,
        TenantId                nvarchar(450)  NULL,
        IsDeleted               bit            NOT NULL CONSTRAINT DF_OTWeek_IsDeleted DEFAULT (0),
        CreatedOn               datetime2      NOT NULL,
        CreatedBy               nvarchar(max)  NOT NULL,
        ModifiedOn              datetime2      NULL,
        ModifiedBy              nvarchar(max)  NULL,
        IsActive                bit            NOT NULL CONSTRAINT DF_OTWeek_IsActive DEFAULT (1),
        CONSTRAINT PK_OvertimeWeeklySummaries PRIMARY KEY (Id),
        CONSTRAINT FK_OvertimeWeeklySummaries_Employees_EmployeeId FOREIGN KEY (EmployeeId) REFERENCES dbo.Employees (Id)
    );
    -- One summary per employee per week => recalculation is idempotent.
    CREATE UNIQUE INDEX IX_OvertimeWeeklySummaries_EmployeeId_WeekStartDate ON dbo.OvertimeWeeklySummaries (EmployeeId, WeekStartDate);
END;

/* ---------------------------------------------------------------- 5. Default company OT policy (one per tenant) */
/* Confirmed policy: 45 h/week, Monday-Sunday, OT after scheduled shift, approval mandatory, unpaid breaks excluded.
   Pay multipliers are intentionally left NULL - configure them in HRMS > Overtime > OT Policy. */
IF OBJECT_ID(N'dbo.Tenants', N'U') IS NOT NULL
BEGIN
    INSERT INTO dbo.OvertimePolicies
        (Id, CompanyId, PolicyName, EffectiveFrom, WeeklyStandardHours, WeekStartDay, DailyOtRule, RequirePreApproval,
         ExcludeUnpaidBreaks, AllowPreShiftOt, AllowOtOnWeekOff, AllowOtOnHoliday, AllowSelfApproval, AllowRetroactiveRequests,
         WeeklyEligibilityMode, Remarks, TenantId, IsDeleted, CreatedOn, CreatedBy, IsActive)
    SELECT CONCAT(N'OTP', REPLACE(CONVERT(nvarchar(36), NEWID()), N'-', N'')), NULL, N'Default Overtime Policy',
           CONVERT(datetime2, '2000-01-01'), 45.00, 1, 1, 1, 1, 0, 0, 0, 0, 0, 1,
           N'Default company OT policy (45h week, Mon-Sun, OT after scheduled shift, approval mandatory, unpaid breaks excluded).',
           CONVERT(nvarchar(450), t.Id), 0, SYSUTCDATETIME(), N'DBScript', 1
    FROM dbo.Tenants t
    WHERE NOT EXISTS (SELECT 1 FROM dbo.OvertimePolicies p WHERE p.TenantId = CONVERT(nvarchar(450), t.Id) AND p.IsDeleted = 0);
END;

COMMIT TRANSACTION;
PRINT 'Overtime Management objects created / verified successfully.';
GO

/* =====================================================================
   ROLLBACK (only if the feature must be removed; destroys OT data):
   DROP TABLE dbo.OvertimeApprovalHistories;
   DROP TABLE dbo.OvertimeWeeklySummaries;
   DROP TABLE dbo.OvertimeRequests;
   DROP TABLE dbo.OvertimePolicies;
   ===================================================================== */
