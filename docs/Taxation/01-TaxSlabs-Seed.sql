/* Taxation - seed Income Tax slabs (Old + New regime) for ONE Financial Year.
   Tax Computation throws "No Tax Slabs are configured ..." until slabs exist for the FY + regime.
   Figures below are the FY2025-26 (AY 2026-27) slabs. If the Budget changed them for your FY, edit the VALUES or use
   Taxation > Tax Slabs after seeding. Idempotent: skips a (FY, regime) that already has slabs.
   Regime: 1 = Old, 2 = New (TaxRegime enum). Default is a dry run (ROLLBACK); set @Commit = 1 to apply. */
DECLARE @TenantId nvarchar(450) = N'<YOUR-TENANT-ID>';
DECLARE @FinancialYearName nvarchar(100) = N'';   -- exact FinancialYears.Name; leave empty to use the FY containing today
DECLARE @Commit bit = 0;

SET XACT_ABORT ON;
BEGIN TRAN;

DECLARE @FyId nvarchar(450), @FyName nvarchar(100);
SELECT TOP 1 @FyId = Id, @FyName = Name
FROM dbo.FinancialYears
WHERE TenantId = @TenantId AND IsDeleted = 0
  AND ((@FinancialYearName <> N'' AND Name = @FinancialYearName)
    OR (@FinancialYearName = N'' AND CAST(GETDATE() AS date) BETWEEN CAST(StartDate AS date) AND CAST(EndDate AS date)));

IF @FyId IS NULL
BEGIN
    PRINT 'Financial Year not found - check @TenantId / @FinancialYearName.';
    ROLLBACK; RETURN;
END
PRINT 'Financial Year: ' + @FyName;

DECLARE @slabs TABLE (Regime int, SlabOrder int, MinIncome decimal(18,2), MaxIncome decimal(18,2) NULL, RatePercent decimal(9,4));
INSERT @slabs VALUES
 -- Old Regime
 (1,1,       0,  250000,  0),
 (1,2,  250000,  500000,  5),
 (1,3,  500000, 1000000, 20),
 (1,4, 1000000,    NULL, 30),
 -- New Regime
 (2,1,       0,  400000,  0),
 (2,2,  400000,  800000,  5),
 (2,3,  800000, 1200000, 10),
 (2,4, 1200000, 1600000, 15),
 (2,5, 1600000, 2000000, 20),
 (2,6, 2000000, 2400000, 25),
 (2,7, 2400000,    NULL, 30);

INSERT dbo.TaxSlabs (Id, TenantId, FinancialYearId, Regime, SlabOrder, MinIncome, MaxIncome, RatePercent,
                     IsDeleted, IsActive, CreatedOn, CreatedBy)
SELECT CONVERT(nvarchar(450), NEWID()), @TenantId, @FyId, s.Regime, s.SlabOrder, s.MinIncome, s.MaxIncome, s.RatePercent,
       0, 1, GETUTCDATE(), N'seed'
FROM @slabs s
WHERE NOT EXISTS (SELECT 1 FROM dbo.TaxSlabs t
                  WHERE t.TenantId = @TenantId AND t.FinancialYearId = @FyId AND t.Regime = s.Regime AND t.IsDeleted = 0);

PRINT CONCAT('Inserted ', @@ROWCOUNT, ' slab row(s).');

SELECT Regime, SlabOrder, MinIncome, MaxIncome, RatePercent
FROM dbo.TaxSlabs
WHERE TenantId = @TenantId AND FinancialYearId = @FyId AND IsDeleted = 0
ORDER BY Regime, SlabOrder;

IF @Commit = 1 BEGIN COMMIT; PRINT 'COMMITTED'; END
ELSE BEGIN ROLLBACK; PRINT 'DRY RUN - rolled back. Set @Commit = 1 to apply.'; END
