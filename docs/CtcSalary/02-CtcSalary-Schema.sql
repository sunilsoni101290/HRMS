/* CTC -> Salary breakup: schema. Idempotent. Review, then run once per database.
   Equivalent to the EF model (no migration was generated: dotnet was not available). */
SET XACT_ABORT ON;
BEGIN TRAN;

IF OBJECT_ID(N'dbo.CtcSalaryPolicies') IS NULL
CREATE TABLE dbo.CtcSalaryPolicies (
    Id nvarchar(450) NOT NULL PRIMARY KEY,
    TenantId nvarchar(max) NULL, IsDeleted bit NOT NULL DEFAULT 0, CreatedOn datetime2 NOT NULL,
    CreatedBy nvarchar(max) NOT NULL, ModifiedOn datetime2 NULL, ModifiedBy nvarchar(max) NULL, IsActive bit NOT NULL DEFAULT 1,
    Name nvarchar(150) NOT NULL, Version int NOT NULL, PolicyStatus int NOT NULL, EffectiveFrom datetime2 NOT NULL,
    ApprovedBy nvarchar(max) NULL, ApprovedOn datetime2 NULL,
    BasicMethod int NOT NULL, BasicPercent decimal(18,4) NULL, BasicFixedMonthly decimal(18,4) NULL,
    HraMethod int NOT NULL, HraPercent decimal(18,4) NULL, HraFixedMonthly decimal(18,4) NULL,
    TransportMonthly decimal(18,4) NOT NULL, MedicalMonthly decimal(18,4) NOT NULL, SpecialMonthly decimal(18,4) NOT NULL,
    PfEnabled bit NOT NULL, PfBasicCeiling decimal(18,4) NOT NULL, EmployeePfRate decimal(18,4) NOT NULL, EmployerPfRate decimal(18,4) NOT NULL,
    EmployeePfMax decimal(18,4) NOT NULL, EmployerPfMax decimal(18,4) NOT NULL,
    EsiEnabled bit NOT NULL, EmployeeEsiRate decimal(18,4) NOT NULL, EmployerEsiRate decimal(18,4) NOT NULL,
    EsiGrossLimit decimal(18,4) NOT NULL, PreferEsiAtBoundary bit NOT NULL,
    GratuityRate decimal(18,4) NOT NULL, OtherEmployerBenefitsMonthly decimal(18,4) NOT NULL,
    AllowNegativeOtherAllowance bit NOT NULL, RoundingTolerance decimal(18,4) NOT NULL
);

IF OBJECT_ID(N'dbo.CtcProfessionalTaxRules') IS NULL
CREATE TABLE dbo.CtcProfessionalTaxRules (
    Id nvarchar(450) NOT NULL PRIMARY KEY,
    TenantId nvarchar(max) NULL, IsDeleted bit NOT NULL DEFAULT 0, CreatedOn datetime2 NOT NULL,
    CreatedBy nvarchar(max) NOT NULL, ModifiedOn datetime2 NULL, ModifiedBy nvarchar(max) NULL, IsActive bit NOT NULL DEFAULT 1,
    StateId nvarchar(max) NOT NULL, MonthlyAmount decimal(18,2) NOT NULL, EffectiveFrom datetime2 NOT NULL, Remarks nvarchar(max) NULL
);

IF OBJECT_ID(N'dbo.CtcSalaryStructures') IS NULL
CREATE TABLE dbo.CtcSalaryStructures (
    Id nvarchar(450) NOT NULL PRIMARY KEY,
    TenantId nvarchar(450) NULL, IsDeleted bit NOT NULL DEFAULT 0, CreatedOn datetime2 NOT NULL,
    CreatedBy nvarchar(max) NOT NULL, ModifiedOn datetime2 NULL, ModifiedBy nvarchar(max) NULL, IsActive bit NOT NULL DEFAULT 1,
    SalaryStructureId nvarchar(450) NOT NULL, EmployeeId nvarchar(450) NOT NULL, StructureName nvarchar(150) NULL,
    PolicyId nvarchar(max) NULL, PolicyVersion int NOT NULL,
    AnnualCtc decimal(18,2) NOT NULL, MonthlyCtc decimal(18,2) NOT NULL, MonthlyGross decimal(18,2) NOT NULL,
    MonthlyEmployeeDeductions decimal(18,2) NOT NULL, MonthlyNet decimal(18,2) NOT NULL, MonthlyEmployerBenefits decimal(18,2) NOT NULL,
    ProfessionalTaxMonthly decimal(18,2) NOT NULL, TdsMonthly decimal(18,2) NOT NULL, CalculationJson nvarchar(max) NULL,
    CONSTRAINT FK_CtcSalaryStructures_SalaryStructures FOREIGN KEY (SalaryStructureId) REFERENCES dbo.SalaryStructures(Id)
);

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name='IX_CtcSalaryStructures_TenantId_EmployeeId')
    CREATE INDEX IX_CtcSalaryStructures_TenantId_EmployeeId ON dbo.CtcSalaryStructures(TenantId, EmployeeId);
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name='IX_CtcSalaryStructures_SalaryStructureId')
    CREATE INDEX IX_CtcSalaryStructures_SalaryStructureId ON dbo.CtcSalaryStructures(SalaryStructureId);

PRINT 'Schema ready. No policy rows are inserted: HR must enter and approve Basic/HRA rules.';
COMMIT;   -- change to ROLLBACK for a dry run
