/* =====================================================================
   CTC -> Salary breakup : production schema script
   Creates: CtcSalaryPolicies, CtcProfessionalTaxRules, CtcSalaryStructures
   - Idempotent (safe to re-run); touches no existing table or data.
   - Set @Commit = 1 to keep the changes. Default 0 = dry run (ROLLBACK).
   - Take a backup before running on production.
   ===================================================================== */
DECLARE @Commit bit = 0;   -- <<< change to 1 to apply

SET XACT_ABORT ON;
BEGIN TRAN;

IF OBJECT_ID(N'dbo.CtcSalaryPolicies') IS NULL
CREATE TABLE dbo.CtcSalaryPolicies (
    Id nvarchar(450) NOT NULL PRIMARY KEY,
    TenantId nvarchar(max) NULL,
    IsDeleted bit NOT NULL DEFAULT 0,
    CreatedOn datetime2 NOT NULL,
    CreatedBy nvarchar(max) NOT NULL,
    ModifiedOn datetime2 NULL,
    ModifiedBy nvarchar(max) NULL,
    IsActive bit NOT NULL DEFAULT 1,
    Name nvarchar(150) NOT NULL,
    Version int NOT NULL,
    PolicyStatus int NOT NULL,              -- 1 Draft, 2 Approved, 3 Retired
    EffectiveFrom datetime2 NOT NULL,
    ApprovedBy nvarchar(max) NULL,
    ApprovedOn datetime2 NULL,
    BasicMethod int NOT NULL,               -- 1 % of gross, 2 % of CTC, 3 fixed
    BasicPercent decimal(18,4) NULL,
    BasicFixedMonthly decimal(18,4) NULL,
    HraMethod int NOT NULL,                 -- 1 % of basic, 2 % of gross, 3 fixed
    HraPercent decimal(18,4) NULL,
    HraFixedMonthly decimal(18,4) NULL,
    TransportMonthly decimal(18,4) NOT NULL,
    MedicalMonthly decimal(18,4) NOT NULL,
    SpecialMonthly decimal(18,4) NOT NULL,
    PfEnabled bit NOT NULL,
    PfBasicCeiling decimal(18,4) NOT NULL,
    EmployeePfRate decimal(18,4) NOT NULL,
    EmployerPfRate decimal(18,4) NOT NULL,
    EmployeePfMax decimal(18,4) NOT NULL,
    EmployerPfMax decimal(18,4) NOT NULL,
    EsiEnabled bit NOT NULL,
    EmployeeEsiRate decimal(18,4) NOT NULL,
    EmployerEsiRate decimal(18,4) NOT NULL,
    EsiGrossLimit decimal(18,4) NOT NULL,
    PreferEsiAtBoundary bit NOT NULL,
    GratuityRate decimal(18,4) NOT NULL,
    OtherEmployerBenefitsMonthly decimal(18,4) NOT NULL,
    AllowNegativeOtherAllowance bit NOT NULL,
    RoundingTolerance decimal(18,4) NOT NULL
);

IF OBJECT_ID(N'dbo.CtcProfessionalTaxRules') IS NULL
CREATE TABLE dbo.CtcProfessionalTaxRules (
    Id nvarchar(450) NOT NULL PRIMARY KEY,
    TenantId nvarchar(max) NULL,
    IsDeleted bit NOT NULL DEFAULT 0,
    CreatedOn datetime2 NOT NULL,
    CreatedBy nvarchar(max) NOT NULL,
    ModifiedOn datetime2 NULL,
    ModifiedBy nvarchar(max) NULL,
    IsActive bit NOT NULL DEFAULT 1,
    StateId nvarchar(max) NOT NULL,
    MonthlyAmount decimal(18,2) NOT NULL,
    EffectiveFrom datetime2 NOT NULL,
    Remarks nvarchar(max) NULL
);

IF OBJECT_ID(N'dbo.CtcSalaryStructures') IS NULL
CREATE TABLE dbo.CtcSalaryStructures (
    Id nvarchar(450) NOT NULL PRIMARY KEY,
    TenantId nvarchar(450) NULL,
    IsDeleted bit NOT NULL DEFAULT 0,
    CreatedOn datetime2 NOT NULL,
    CreatedBy nvarchar(max) NOT NULL,
    ModifiedOn datetime2 NULL,
    ModifiedBy nvarchar(max) NULL,
    IsActive bit NOT NULL DEFAULT 1,
    SalaryStructureId nvarchar(450) NOT NULL,
    EmployeeId nvarchar(450) NOT NULL,
    StructureName nvarchar(150) NULL,
    PolicyId nvarchar(max) NULL,
    PolicyVersion int NOT NULL,
    AnnualCtc decimal(18,2) NOT NULL,
    MonthlyCtc decimal(18,2) NOT NULL,
    MonthlyGross decimal(18,2) NOT NULL,
    MonthlyEmployeeDeductions decimal(18,2) NOT NULL,
    MonthlyNet decimal(18,2) NOT NULL,
    MonthlyEmployerBenefits decimal(18,2) NOT NULL,
    ProfessionalTaxMonthly decimal(18,2) NOT NULL,
    TdsMonthly decimal(18,2) NOT NULL,
    CalculationJson nvarchar(max) NULL,
    CONSTRAINT FK_CtcSalaryStructures_SalaryStructures
        FOREIGN KEY (SalaryStructureId) REFERENCES dbo.SalaryStructures(Id)
);

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_CtcSalaryStructures_TenantId_EmployeeId')
    CREATE INDEX IX_CtcSalaryStructures_TenantId_EmployeeId ON dbo.CtcSalaryStructures(TenantId, EmployeeId);
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_CtcSalaryStructures_SalaryStructureId')
    CREATE INDEX IX_CtcSalaryStructures_SalaryStructureId ON dbo.CtcSalaryStructures(SalaryStructureId);

/* Verification */
SELECT t.name AS TableName, COUNT(c.column_id) AS Columns
FROM sys.tables t JOIN sys.columns c ON c.object_id = t.object_id
WHERE t.name IN ('CtcSalaryPolicies','CtcProfessionalTaxRules','CtcSalaryStructures')
GROUP BY t.name;

IF @Commit = 1 BEGIN COMMIT; PRINT 'COMMITTED'; END
ELSE BEGIN ROLLBACK; PRINT 'DRY RUN - rolled back. Set @Commit = 1 to apply.'; END

/* ---------------------------------------------------------------------
   NO policy row is inserted on purpose: Basic and HRA rules must come from
   HR. Enter them on the "Salary Policy" screen (CtcSalary/Policies), then
   click Approve. Only an approved policy allows saving structures.
   --------------------------------------------------------------------- */
