/* CTC Salary Policies module - schema additions. Idempotent; run once per database BEFORE deploying this build.
   (No EF migration was generated: dotnet was not available. This is equivalent to the model change.)
   1. new columns on CtcSalaryPolicies: PolicyCode, Description, RevisionOfId, EffectiveTo, SubmittedBy/On, RejectedBy/On,
      ApprovalRemarks, TdsMethod
   2. new table CtcSalaryPolicyEvents (append-only audit trail shown on the Details > Audit Timeline)
   3. back-fills PolicyCode for existing policies (CTC-001, CTC-002 ... per tenant). Existing statuses/values are NOT changed.
   New status values 4 = Pending approval, 5 = Rejected need no schema change (PolicyStatus is an int).
   The "CTC Salary Policies" menu row (CTC_POLICY) is created by DbSeeder.ReconcileModulesAsync on the next application
   start under Payroll and granted to Admin; grant other roles from Roles & Permissions.
   Default is a dry run (ROLLBACK). Set @Commit = 1 to apply. */
DECLARE @Commit bit = 0;
SET XACT_ABORT ON;
BEGIN TRAN;

IF OBJECT_ID(N'dbo.CtcSalaryPolicies') IS NULL
BEGIN ROLLBACK; THROW 50000, 'dbo.CtcSalaryPolicies not found - run 02-CtcSalary-Schema.sql first.', 1; END

IF COL_LENGTH('dbo.CtcSalaryPolicies','PolicyCode')      IS NULL ALTER TABLE dbo.CtcSalaryPolicies ADD PolicyCode nvarchar(30) NULL;
IF COL_LENGTH('dbo.CtcSalaryPolicies','Description')     IS NULL ALTER TABLE dbo.CtcSalaryPolicies ADD Description nvarchar(500) NULL;
IF COL_LENGTH('dbo.CtcSalaryPolicies','RevisionOfId')    IS NULL ALTER TABLE dbo.CtcSalaryPolicies ADD RevisionOfId nvarchar(max) NULL;
IF COL_LENGTH('dbo.CtcSalaryPolicies','EffectiveTo')     IS NULL ALTER TABLE dbo.CtcSalaryPolicies ADD EffectiveTo datetime2 NULL;
IF COL_LENGTH('dbo.CtcSalaryPolicies','SubmittedBy')     IS NULL ALTER TABLE dbo.CtcSalaryPolicies ADD SubmittedBy nvarchar(max) NULL;
IF COL_LENGTH('dbo.CtcSalaryPolicies','SubmittedOn')     IS NULL ALTER TABLE dbo.CtcSalaryPolicies ADD SubmittedOn datetime2 NULL;
IF COL_LENGTH('dbo.CtcSalaryPolicies','RejectedBy')      IS NULL ALTER TABLE dbo.CtcSalaryPolicies ADD RejectedBy nvarchar(max) NULL;
IF COL_LENGTH('dbo.CtcSalaryPolicies','RejectedOn')      IS NULL ALTER TABLE dbo.CtcSalaryPolicies ADD RejectedOn datetime2 NULL;
IF COL_LENGTH('dbo.CtcSalaryPolicies','ApprovalRemarks') IS NULL ALTER TABLE dbo.CtcSalaryPolicies ADD ApprovalRemarks nvarchar(500) NULL;
IF COL_LENGTH('dbo.CtcSalaryPolicies','TdsMethod')       IS NULL ALTER TABLE dbo.CtcSalaryPolicies ADD TdsMethod nvarchar(40) NULL;
IF COL_LENGTH('dbo.CtcSalaryPolicies','EmployerPtInCtc') IS NULL ALTER TABLE dbo.CtcSalaryPolicies ADD EmployerPtInCtc bit NOT NULL CONSTRAINT DF_CtcSalaryPolicies_EmployerPtInCtc DEFAULT(0);

IF OBJECT_ID(N'dbo.CtcSalaryPolicyEvents') IS NULL
CREATE TABLE dbo.CtcSalaryPolicyEvents (
    Id nvarchar(450) NOT NULL PRIMARY KEY,
    TenantId nvarchar(450) NULL, IsDeleted bit NOT NULL DEFAULT 0, DeletedOn datetime2 NULL, DeletedBy nvarchar(max) NULL,
    CreatedOn datetime2 NOT NULL, CreatedBy nvarchar(max) NOT NULL, ModifiedOn datetime2 NULL, ModifiedBy nvarchar(max) NULL,
    IsActive bit NOT NULL DEFAULT 1,
    PolicyId nvarchar(450) NOT NULL, Version int NOT NULL, Action nvarchar(30) NOT NULL, Remarks nvarchar(500) NULL
);

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_CtcSalaryPolicyEvents_TenantId_PolicyId_CreatedOn')
    CREATE INDEX IX_CtcSalaryPolicyEvents_TenantId_PolicyId_CreatedOn ON dbo.CtcSalaryPolicyEvents(TenantId, PolicyId, CreatedOn);

-- back-fill the stable policy code (one code per existing policy row, numbered per tenant by creation order).
-- Dynamic SQL: the columns above are created in this same batch, so a plain statement would fail to compile (Msg 207).
EXEC(N'
;WITH n AS (
    SELECT Id, ROW_NUMBER() OVER (PARTITION BY TenantId ORDER BY CreatedOn, Id) AS rn
    FROM dbo.CtcSalaryPolicies WHERE PolicyCode IS NULL)
UPDATE p SET PolicyCode = N''CTC-'' + RIGHT(N''000'' + CAST(n.rn AS nvarchar(10)), 3)
FROM dbo.CtcSalaryPolicies p JOIN n ON n.Id = p.Id;');

EXEC(N'SELECT TenantId, PolicyCode, Version, PolicyStatus, Name FROM dbo.CtcSalaryPolicies ORDER BY TenantId, PolicyCode;');

IF @Commit = 1 BEGIN COMMIT; PRINT 'COMMITTED'; END
ELSE BEGIN ROLLBACK; PRINT 'DRY RUN - rolled back. Set @Commit = 1 to apply.'; END
