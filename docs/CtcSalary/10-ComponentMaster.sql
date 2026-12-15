/* PROSAEC HRMS - Advanced Salary Component Master: new columns on the EXISTING dbo.SalaryComponents (no new table).
   Idempotent. @Commit = 0 dry run. Existing components keep working: ComponentCategory 0 = legacy (derived from ComponentType). */
DECLARE @Commit bit = 0;
SET XACT_ABORT ON;
BEGIN TRAN;

DECLARE @t TABLE(n sysname, ddl nvarchar(400));
INSERT @t VALUES
 ('ComponentCategory','int NOT NULL CONSTRAINT DF_SC_Category DEFAULT 0'),
 ('CalculationMethod','int NOT NULL CONSTRAINT DF_SC_Method DEFAULT 1'),
 ('DefaultValue','decimal(18,4) NULL'), ('MinAmount','decimal(18,4) NULL'), ('MaxAmount','decimal(18,4) NULL'),
 ('Formula','nvarchar(300) NULL'),
 ('IncludeInGross','bit NOT NULL CONSTRAINT DF_SC_InGross DEFAULT 1'),
 ('IncludeInCtc','bit NOT NULL CONSTRAINT DF_SC_InCtc DEFAULT 1'),
 ('IsPfWage','bit NOT NULL CONSTRAINT DF_SC_PfWage DEFAULT 0'),
 ('IsEsiWage','bit NOT NULL CONSTRAINT DF_SC_EsiWage DEFAULT 0'),
 ('IsGratuityWage','bit NOT NULL CONSTRAINT DF_SC_GratWage DEFAULT 0'),
 ('IsBonusWage','bit NOT NULL CONSTRAINT DF_SC_BonusWage DEFAULT 0'),
 ('ShowOnPayslip','bit NOT NULL CONSTRAINT DF_SC_Payslip DEFAULT 1'),
 ('IsProratable','bit NOT NULL CONSTRAINT DF_SC_Prorata DEFAULT 1'),
 ('RoundingMode','int NOT NULL CONSTRAINT DF_SC_Round DEFAULT 0'),
 ('SortOrder','int NOT NULL CONSTRAINT DF_SC_Sort DEFAULT 0'),
 ('EffectiveFrom','datetime2 NULL'), ('EffectiveTo','datetime2 NULL');

DECLARE @n sysname, @d nvarchar(400), @sql nvarchar(600);
DECLARE c CURSOR LOCAL FAST_FORWARD FOR SELECT n, ddl FROM @t;
OPEN c; FETCH NEXT FROM c INTO @n, @d;
WHILE @@FETCH_STATUS = 0
BEGIN
  IF COL_LENGTH('dbo.SalaryComponents', @n) IS NULL
  BEGIN SET @sql = N'ALTER TABLE dbo.SalaryComponents ADD ' + QUOTENAME(@n) + N' ' + @d; EXEC(@sql); PRINT 'added ' + @n; END
  FETCH NEXT FROM c INTO @n, @d;
END
CLOSE c; DEALLOCATE c;

/* Wage flags for existing components follow the legacy PF / ESIC flags (only where nothing has been set yet) */
EXEC(N'UPDATE dbo.SalaryComponents SET IsPfWage = IsPFApplicable, IsEsiWage = IsESICApplicable
       WHERE ComponentCategory = 0 AND IsPfWage = 0 AND IsEsiWage = 0 AND (IsPFApplicable = 1 OR IsESICApplicable = 1)');

IF @Commit = 1 COMMIT ELSE ROLLBACK;
PRINT CASE WHEN @Commit=1 THEN 'COMMITTED' ELSE 'DRY RUN - rolled back' END;
