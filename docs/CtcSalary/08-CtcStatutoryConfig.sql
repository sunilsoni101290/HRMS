/* PROSAEC HRMS - Advanced CTC: effective-dated statutory configuration (phase 1).
   Idempotent. @Commit = 0 -> dry run (ROLLBACK). Back up before @Commit = 1.
   Values seeded = Prosaec_Salary_Structure_2026.xlsx 'Settings' sheet (Haryana, effective 2026-04-01) as DRAFT:
   a labour-law consultant must confirm them, then approve (ConfigStatus = 2). */
DECLARE @Commit bit = 0;
SET XACT_ABORT ON;
BEGIN TRAN;

IF OBJECT_ID('dbo.CtcStatutoryConfigs') IS NULL
CREATE TABLE dbo.CtcStatutoryConfigs(
  Id nvarchar(450) NOT NULL PRIMARY KEY, TenantId nvarchar(450) NULL,
  Name nvarchar(120) NOT NULL, StateName nvarchar(60) NULL, EffectiveFrom datetime2 NOT NULL, EffectiveTo datetime2 NULL,
  ConfigStatus int NOT NULL DEFAULT 1, SourceNote nvarchar(200) NULL, ApprovedBy nvarchar(450) NULL, ApprovedOn datetime2 NULL, ApprovalRemarks nvarchar(500) NULL,
  MinWageUnskilled decimal(18,4) NOT NULL, MinWageSemiSkilled decimal(18,4) NOT NULL, MinWageSkilled decimal(18,4) NOT NULL, MinWageHighlySkilled decimal(18,4) NOT NULL,
  BasicPctOfCtc decimal(18,4) NOT NULL, HraPctOfBasic decimal(18,4) NOT NULL, ConveyancePctOfBasic decimal(18,4) NOT NULL,
  MedicalBelowThreshold decimal(18,4) NOT NULL, MedicalOtherwise decimal(18,4) NOT NULL, MedicalCtcThreshold decimal(18,4) NOT NULL,
  WageBase nvarchar(20) NOT NULL DEFAULT 'CodeWages', FixedDivisor int NOT NULL DEFAULT 31,
  PfWageCeiling decimal(18,4) NOT NULL, EmployeePfRate decimal(18,6) NOT NULL, EmployerPfRate decimal(18,6) NOT NULL, EpsRate decimal(18,6) NOT NULL,
  EdliRate decimal(18,6) NOT NULL, PfAdminRate decimal(18,6) NOT NULL, IncludeEdliAdminInCtc bit NOT NULL,
  EsiWageCeiling decimal(18,4) NOT NULL, EsiWageCeilingDisabled decimal(18,4) NOT NULL, EmployeeEsiRate decimal(18,6) NOT NULL, EmployerEsiRate decimal(18,6) NOT NULL,
  LwfApplicable bit NOT NULL, LwfEmployeeRate decimal(18,6) NOT NULL, LwfEmployeeCap decimal(18,4) NOT NULL, LwfEmployerMultiple decimal(18,4) NOT NULL,
  ProfessionalTaxMonthly decimal(18,2) NOT NULL DEFAULT 0,
  IncludeGratuityInCtc bit NOT NULL, GratuityDays decimal(18,4) NOT NULL, GratuityDivisor decimal(18,4) NOT NULL,
  IncludeBonusInCtc bit NOT NULL, BonusEligibilityLimit decimal(18,4) NOT NULL, BonusCalcFloor decimal(18,4) NOT NULL, BonusRate decimal(18,6) NOT NULL,
  OvertimeMultiplier decimal(18,4) NOT NULL, OvertimeHoursPerMonth decimal(18,4) NOT NULL,
  /* percent units: 12 = 12%, 0.75 = 0.75% (see entity). BaseEntity columns - align with an existing table (e.g. sp_help CtcProfessionalTaxRules) if yours differ */
  CreatedBy nvarchar(450) NULL, CreatedOn datetime2 NOT NULL DEFAULT SYSUTCDATETIME(), ModifiedBy nvarchar(450) NULL, ModifiedOn datetime2 NULL,
  IsDeleted bit NOT NULL DEFAULT 0, DeletedOn datetime2 NULL, DeletedBy nvarchar(450) NULL, IsActive bit NOT NULL DEFAULT 1);

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name='IX_CtcStatutoryConfigs_Tenant_State_From')
  CREATE INDEX IX_CtcStatutoryConfigs_Tenant_State_From ON dbo.CtcStatutoryConfigs(TenantId, StateName, EffectiveFrom);

/* Upgrade for a table created by the first version of this script (adds columns added later). Safe to re-run. */
IF COL_LENGTH('dbo.CtcStatutoryConfigs','ApprovedBy') IS NULL      ALTER TABLE dbo.CtcStatutoryConfigs ADD ApprovedBy nvarchar(450) NULL;
IF COL_LENGTH('dbo.CtcStatutoryConfigs','ApprovedOn') IS NULL      ALTER TABLE dbo.CtcStatutoryConfigs ADD ApprovedOn datetime2 NULL;
IF COL_LENGTH('dbo.CtcStatutoryConfigs','ApprovalRemarks') IS NULL ALTER TABLE dbo.CtcStatutoryConfigs ADD ApprovalRemarks nvarchar(500) NULL;
IF COL_LENGTH('dbo.CtcStatutoryConfigs','DeletedOn') IS NULL       ALTER TABLE dbo.CtcStatutoryConfigs ADD DeletedOn datetime2 NULL;
IF COL_LENGTH('dbo.CtcStatutoryConfigs','DeletedBy') IS NULL       ALTER TABLE dbo.CtcStatutoryConfigs ADD DeletedBy nvarchar(450) NULL;

IF @Commit = 1 COMMIT ELSE ROLLBACK;
PRINT CASE WHEN @Commit=1 THEN 'COMMITTED' ELSE 'DRY RUN - rolled back' END;
