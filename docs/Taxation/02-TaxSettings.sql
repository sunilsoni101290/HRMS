/* Taxation - Phase 2/3: TaxSettings table + EmployeeTaxComputations.Surcharge column + default settings for ONE Financial Year.
   Run once. Idempotent. If you manage the schema with EF migrations instead, run:  dotnet ef migrations add AddTaxSettings  (Infrastructure project)
   and use only the INSERT part of this script. Set @Commit = 1 to apply (default is a dry run: ROLLBACK). */
DECLARE @TenantId nvarchar(450) = N'<YOUR-TENANT-ID>';
DECLARE @FinancialYearName nvarchar(100) = N'';   -- exact FinancialYears.Name; empty = FY containing today
DECLARE @Commit bit = 0;

SET XACT_ABORT ON;
BEGIN TRAN;

IF OBJECT_ID(N'dbo.TaxSettings') IS NULL
BEGIN
    CREATE TABLE dbo.TaxSettings (
        Id nvarchar(450) NOT NULL PRIMARY KEY,
        TenantId nvarchar(450) NULL,
        IsDeleted bit NOT NULL DEFAULT 0,
        DeletedOn datetime2 NULL, DeletedBy nvarchar(max) NULL,
        CreatedOn datetime2 NOT NULL DEFAULT SYSUTCDATETIME(), CreatedBy nvarchar(max) NULL,
        ModifiedOn datetime2 NULL, ModifiedBy nvarchar(max) NULL,
        IsActive bit NOT NULL DEFAULT 1,
        FinancialYearId nvarchar(450) NOT NULL,
        Regime int NOT NULL,
        StandardDeduction decimal(18,2) NOT NULL,
        RebateIncomeLimit decimal(18,2) NOT NULL,
        RebateMaxAmount decimal(18,2) NOT NULL,
        RebateMarginalRelief bit NOT NULL,
        CessRatePercent decimal(9,4) NOT NULL,
        SurchargeTiersJson nvarchar(max) NULL,
        Section80CCap decimal(18,2) NOT NULL, Section80CCD1BCap decimal(18,2) NOT NULL,
        Section80DCap decimal(18,2) NOT NULL, Section24BCap decimal(18,2) NOT NULL,
        CONSTRAINT FK_TaxSettings_FinancialYears FOREIGN KEY (FinancialYearId) REFERENCES dbo.FinancialYears(Id)
    );
    CREATE INDEX IX_TaxSettings_Tenant_FY_Regime ON dbo.TaxSettings (TenantId, FinancialYearId, Regime);
END

IF COL_LENGTH(N'dbo.EmployeeTaxComputations', N'Surcharge') IS NULL
    ALTER TABLE dbo.EmployeeTaxComputations ADD Surcharge decimal(18,2) NOT NULL CONSTRAINT DF_ETC_Surcharge DEFAULT 0;

DECLARE @FyId nvarchar(450), @FyName nvarchar(100);
SELECT TOP 1 @FyId = Id, @FyName = Name FROM dbo.FinancialYears
WHERE TenantId = @TenantId AND IsDeleted = 0
  AND ((@FinancialYearName <> N'' AND Name = @FinancialYearName)
    OR (@FinancialYearName = N'' AND CAST(GETDATE() AS date) BETWEEN CAST(StartDate AS date) AND CAST(EndDate AS date)));
IF @FyId IS NULL BEGIN PRINT 'Financial Year not found - check @TenantId / @FinancialYearName.'; ROLLBACK; RETURN; END
PRINT 'Financial Year: ' + @FyName;

DECLARE @tiers nvarchar(max) = N'[{"Above":5000000,"RatePercent":10},{"Above":10000000,"RatePercent":15},{"Above":20000000,"RatePercent":25}]';
DECLARE @tiersOld nvarchar(max) = N'[{"Above":5000000,"RatePercent":10},{"Above":10000000,"RatePercent":15},{"Above":20000000,"RatePercent":25},{"Above":50000000,"RatePercent":37}]';

IF NOT EXISTS (SELECT 1 FROM dbo.TaxSettings WHERE TenantId=@TenantId AND FinancialYearId=@FyId AND Regime=2 AND IsDeleted=0)
    INSERT dbo.TaxSettings (Id,TenantId,CreatedBy,FinancialYearId,Regime,StandardDeduction,RebateIncomeLimit,RebateMaxAmount,RebateMarginalRelief,CessRatePercent,SurchargeTiersJson,Section80CCap,Section80CCD1BCap,Section80DCap,Section24BCap)
    VALUES (CONCAT(N'TST-', CONVERT(nvarchar(36), NEWID())), @TenantId, N'script', @FyId, 2, 75000, 1200000, 60000, 1, 4, @tiers, 0,0,0,0);

IF NOT EXISTS (SELECT 1 FROM dbo.TaxSettings WHERE TenantId=@TenantId AND FinancialYearId=@FyId AND Regime=1 AND IsDeleted=0)
    INSERT dbo.TaxSettings (Id,TenantId,CreatedBy,FinancialYearId,Regime,StandardDeduction,RebateIncomeLimit,RebateMaxAmount,RebateMarginalRelief,CessRatePercent,SurchargeTiersJson,Section80CCap,Section80CCD1BCap,Section80DCap,Section24BCap)
    VALUES (CONCAT(N'TST-', CONVERT(nvarchar(36), NEWID())), @TenantId, N'script', @FyId, 1, 50000, 500000, 12500, 0, 4, @tiersOld, 150000, 50000, 25000, 200000);

IF @Commit = 1 BEGIN COMMIT; PRINT 'Committed.'; END ELSE BEGIN ROLLBACK; PRINT 'Dry run - nothing saved. Set @Commit = 1 to apply.'; END
