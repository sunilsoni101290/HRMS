/* =====================================================================
   State-wise Professional Tax for CTC salary structures
   - creates ProfessionalTaxStateRules / ProfessionalTaxSlabs /
     ProfessionalTaxRegistrations / ProfessionalTaxCalculationAudits
   - adds CtcSalaryPolicies.PtMethod (default 'StateWise') and FixedPtMonthly
   - migrates the legacy flat table dbo.CtcProfessionalTaxRules (left untouched)
   - seeds Maharashtra, Karnataka, West Bengal (old + new slabs) ONLY for states that
     have no rule yet. Statutory values were checked against published notifications
     (see Source column) - re-verify with the state before relying on them in payroll.
   Idempotent. Run with @Commit = 0 first (dry run), then 1.
   ===================================================================== */
SET XACT_ABORT ON;
SET NOCOUNT ON;

DECLARE @Commit   bit           = 0;                    -- 0 = dry run (rolls back)
DECLARE @TenantId nvarchar(max) = NULL;                 -- set to your tenant id (see dbo.Tenants / CtcSalaryPolicies.TenantId)
DECLARE @By       nvarchar(100) = N'PT-StateWise-Script';

IF @TenantId IS NULL
    SELECT TOP 1 @TenantId = TenantId FROM dbo.CtcSalaryPolicies WHERE TenantId IS NOT NULL ORDER BY CreatedOn DESC;

BEGIN TRAN;

------------------------------------------------------------------ tables
IF OBJECT_ID('dbo.ProfessionalTaxStateRules') IS NULL
BEGIN
    CREATE TABLE dbo.ProfessionalTaxStateRules(
        Id nvarchar(450) NOT NULL CONSTRAINT PK_ProfessionalTaxStateRules PRIMARY KEY,
        TenantId nvarchar(max) NULL, IsDeleted bit NOT NULL DEFAULT 0, DeletedOn datetime2 NULL, DeletedBy nvarchar(max) NULL,
        CreatedOn datetime2 NOT NULL, CreatedBy nvarchar(max) NOT NULL, ModifiedOn datetime2 NULL, ModifiedBy nvarchar(max) NULL,
        IsActive bit NOT NULL DEFAULT 1,
        StateId nvarchar(max) NOT NULL, StateCode nvarchar(10) NULL, RuleName nvarchar(150) NOT NULL,
        EffectiveFrom datetime2 NOT NULL, EffectiveTo datetime2 NULL, Version int NOT NULL DEFAULT 1,
        SalaryBasis nvarchar(20) NOT NULL DEFAULT 'Gross', Source nvarchar(300) NULL);
    PRINT 'Created ProfessionalTaxStateRules';
END
IF OBJECT_ID('dbo.ProfessionalTaxSlabs') IS NULL
BEGIN
    CREATE TABLE dbo.ProfessionalTaxSlabs(
        Id nvarchar(450) NOT NULL CONSTRAINT PK_ProfessionalTaxSlabs PRIMARY KEY,
        TenantId nvarchar(max) NULL, IsDeleted bit NOT NULL DEFAULT 0, DeletedOn datetime2 NULL, DeletedBy nvarchar(max) NULL,
        CreatedOn datetime2 NOT NULL, CreatedBy nvarchar(max) NOT NULL, ModifiedOn datetime2 NULL, ModifiedBy nvarchar(max) NULL,
        IsActive bit NOT NULL DEFAULT 1,
        RuleId nvarchar(450) NOT NULL CONSTRAINT FK_ProfessionalTaxSlabs_Rule REFERENCES dbo.ProfessionalTaxStateRules(Id),
        MinimumSalary decimal(18,2) NOT NULL, MaximumSalary decimal(18,2) NULL, ApplicableGender nvarchar(10) NULL,
        TaxAmount decimal(18,2) NOT NULL, CollectionFrequency nvarchar(20) NOT NULL DEFAULT 'Monthly',
        SpecialMonth int NULL, SpecialMonthAmount decimal(18,2) NULL, EffectiveFrom datetime2 NULL, EffectiveTo datetime2 NULL);
    CREATE INDEX IX_ProfessionalTaxSlabs_RuleId ON dbo.ProfessionalTaxSlabs(RuleId);
    PRINT 'Created ProfessionalTaxSlabs';
END
IF OBJECT_ID('dbo.ProfessionalTaxRegistrations') IS NULL
BEGIN
    CREATE TABLE dbo.ProfessionalTaxRegistrations(
        Id nvarchar(450) NOT NULL CONSTRAINT PK_ProfessionalTaxRegistrations PRIMARY KEY,
        TenantId nvarchar(max) NULL, IsDeleted bit NOT NULL DEFAULT 0, DeletedOn datetime2 NULL, DeletedBy nvarchar(max) NULL,
        CreatedOn datetime2 NOT NULL, CreatedBy nvarchar(max) NOT NULL, ModifiedOn datetime2 NULL, ModifiedBy nvarchar(max) NULL,
        IsActive bit NOT NULL DEFAULT 1,
        BranchId nvarchar(max) NOT NULL, StateId nvarchar(max) NOT NULL, RegistrationNumber nvarchar(50) NULL,
        EffectiveFrom datetime2 NOT NULL, EffectiveTo datetime2 NULL);
    PRINT 'Created ProfessionalTaxRegistrations';
END
IF OBJECT_ID('dbo.ProfessionalTaxCalculationAudits') IS NULL
BEGIN
    CREATE TABLE dbo.ProfessionalTaxCalculationAudits(
        Id nvarchar(450) NOT NULL CONSTRAINT PK_ProfessionalTaxCalculationAudits PRIMARY KEY,
        TenantId nvarchar(max) NULL, IsDeleted bit NOT NULL DEFAULT 0, DeletedOn datetime2 NULL, DeletedBy nvarchar(max) NULL,
        CreatedOn datetime2 NOT NULL, CreatedBy nvarchar(max) NOT NULL, ModifiedOn datetime2 NULL, ModifiedBy nvarchar(max) NULL,
        IsActive bit NOT NULL DEFAULT 1,
        EmployeeId nvarchar(max) NOT NULL, EmployeeCode nvarchar(50) NULL, SalaryStructureId nvarchar(max) NULL,
        Method nvarchar(20) NOT NULL, StateId nvarchar(max) NULL, StateName nvarchar(100) NULL,
        RuleId nvarchar(max) NULL, RuleVersion int NOT NULL DEFAULT 0, ApplicableSalary decimal(18,2) NOT NULL,
        ApplicableSlab nvarchar(300) NULL, PeriodStart datetime2 NOT NULL, CalculatedMonthlyPt decimal(18,2) NOT NULL,
        CalculatedAnnualPt decimal(18,2) NOT NULL, CalculatedOn datetime2 NOT NULL, CtcPolicyId nvarchar(max) NULL,
        CtcPolicyVersion int NOT NULL DEFAULT 0, DetailsJson nvarchar(max) NULL);
    PRINT 'Created ProfessionalTaxCalculationAudits';
END

------------------------------------------------------------------ policy columns
IF COL_LENGTH('dbo.CtcSalaryPolicies','PtMethod') IS NULL
BEGIN
    ALTER TABLE dbo.CtcSalaryPolicies ADD PtMethod nvarchar(20) NOT NULL CONSTRAINT DF_CtcSalaryPolicies_PtMethod DEFAULT ('StateWise');
    PRINT 'Added CtcSalaryPolicies.PtMethod (existing policies = StateWise)';
END
IF COL_LENGTH('dbo.CtcSalaryPolicies','FixedPtMonthly') IS NULL
BEGIN
    ALTER TABLE dbo.CtcSalaryPolicies ADD FixedPtMonthly decimal(18,2) NOT NULL CONSTRAINT DF_CtcSalaryPolicies_FixedPtMonthly DEFAULT (0);
    PRINT 'Added CtcSalaryPolicies.FixedPtMonthly';
END

------------------------------------------------------------------ migrate legacy flat rules
IF OBJECT_ID('dbo.CtcProfessionalTaxRules') IS NOT NULL
BEGIN
    INSERT INTO dbo.ProfessionalTaxStateRules(Id,TenantId,CreatedOn,CreatedBy,StateId,StateCode,RuleName,EffectiveFrom,Version,SalaryBasis,Source)
    SELECT 'PTRM' + REPLACE(CAST(NEWID() AS nvarchar(36)),'-',''), l.TenantId, SYSUTCDATETIME(), @By, l.StateId, st.Code,
           CONCAT(COALESCE(st.Name,'State'), ' flat PT (migrated)'), l.EffectiveFrom,
           ROW_NUMBER() OVER (PARTITION BY l.TenantId, l.StateId ORDER BY l.EffectiveFrom), 'Gross',
           CONCAT('Migrated from CtcProfessionalTaxRules ', l.Id)
    FROM dbo.CtcProfessionalTaxRules l
    LEFT JOIN dbo.States st ON st.Id = l.StateId
    WHERE l.IsDeleted = 0
      AND NOT EXISTS (SELECT 1 FROM dbo.ProfessionalTaxStateRules r WHERE r.Source = CONCAT('Migrated from CtcProfessionalTaxRules ', l.Id));

    INSERT INTO dbo.ProfessionalTaxSlabs(Id,TenantId,CreatedOn,CreatedBy,RuleId,MinimumSalary,MaximumSalary,ApplicableGender,TaxAmount,CollectionFrequency)
    SELECT 'PTSM' + REPLACE(CAST(NEWID() AS nvarchar(36)),'-',''), r.TenantId, SYSUTCDATETIME(), @By, r.Id, 0, NULL, NULL, l.MonthlyAmount, 'Monthly'
    FROM dbo.ProfessionalTaxStateRules r
    JOIN dbo.CtcProfessionalTaxRules l ON r.Source = CONCAT('Migrated from CtcProfessionalTaxRules ', l.Id)
    WHERE NOT EXISTS (SELECT 1 FROM dbo.ProfessionalTaxSlabs s WHERE s.RuleId = r.Id);

    -- close every migrated version the day before the next one starts
    UPDATE r SET EffectiveTo = DATEADD(DAY,-1,n.NextFrom)
    FROM dbo.ProfessionalTaxStateRules r
    CROSS APPLY (SELECT MIN(x.EffectiveFrom) NextFrom FROM dbo.ProfessionalTaxStateRules x
                 WHERE x.StateId = r.StateId AND ISNULL(x.TenantId,'') = ISNULL(r.TenantId,'') AND x.EffectiveFrom > r.EffectiveFrom AND x.Source LIKE 'Migrated%') n
    WHERE r.Source LIKE 'Migrated%' AND n.NextFrom IS NOT NULL AND r.EffectiveTo IS NULL;
    PRINT 'Legacy flat PT rules migrated (legacy table kept).';
END

------------------------------------------------------------------ seed MH / KA / WB (only if the state has no rule yet)
DECLARE @mh nvarchar(450) = (SELECT TOP 1 Id FROM dbo.States WHERE Code='MH' OR Name='Maharashtra' ORDER BY Code);
DECLARE @ka nvarchar(450) = (SELECT TOP 1 Id FROM dbo.States WHERE Code='KA' OR Name='Karnataka' ORDER BY Code);
DECLARE @wb nvarchar(450) = (SELECT TOP 1 Id FROM dbo.States WHERE Code='WB' OR Name='West Bengal' ORDER BY Code);

DECLARE @rid nvarchar(450);

-- Maharashtra (women up to 25,000 exempt from 1-Apr-2023; Feb = 300)
IF @mh IS NOT NULL AND NOT EXISTS (SELECT 1 FROM dbo.ProfessionalTaxStateRules WHERE StateId=@mh AND ISNULL(TenantId,'')=ISNULL(@TenantId,'') AND IsDeleted=0)
BEGIN
    SET @rid = 'PTR' + REPLACE(CAST(NEWID() AS nvarchar(36)),'-','');
    INSERT dbo.ProfessionalTaxStateRules(Id,TenantId,CreatedOn,CreatedBy,StateId,StateCode,RuleName,EffectiveFrom,Version,SalaryBasis,Source)
    VALUES(@rid,@TenantId,SYSUTCDATETIME(),@By,@mh,'MH','Maharashtra PT','2023-04-01',1,'Gross','Maharashtra State Tax on Professions Act 1975 schedule (women up to 25,000 exempt from 1-Apr-2023)');
    INSERT dbo.ProfessionalTaxSlabs(Id,TenantId,CreatedOn,CreatedBy,RuleId,MinimumSalary,MaximumSalary,ApplicableGender,TaxAmount,CollectionFrequency,SpecialMonth,SpecialMonthAmount)
    VALUES
    ('PTS'+REPLACE(CAST(NEWID() AS nvarchar(36)),'-',''),@TenantId,SYSUTCDATETIME(),@By,@rid,0,7500,'Male',0,'Monthly',NULL,NULL),
    ('PTS'+REPLACE(CAST(NEWID() AS nvarchar(36)),'-',''),@TenantId,SYSUTCDATETIME(),@By,@rid,7500.01,10000,'Male',175,'Monthly',NULL,NULL),
    ('PTS'+REPLACE(CAST(NEWID() AS nvarchar(36)),'-',''),@TenantId,SYSUTCDATETIME(),@By,@rid,10000.01,NULL,'Male',200,'Monthly',2,300),
    ('PTS'+REPLACE(CAST(NEWID() AS nvarchar(36)),'-',''),@TenantId,SYSUTCDATETIME(),@By,@rid,0,25000,'Female',0,'Monthly',NULL,NULL),
    ('PTS'+REPLACE(CAST(NEWID() AS nvarchar(36)),'-',''),@TenantId,SYSUTCDATETIME(),@By,@rid,25000.01,NULL,'Female',200,'Monthly',2,300);
    PRINT 'Seeded Maharashtra';
END

-- Karnataka (nil below 25,000; 200 per month, Feb 300 from 1-Apr-2025; no gender split)
IF @ka IS NOT NULL AND NOT EXISTS (SELECT 1 FROM dbo.ProfessionalTaxStateRules WHERE StateId=@ka AND ISNULL(TenantId,'')=ISNULL(@TenantId,'') AND IsDeleted=0)
BEGIN
    SET @rid = 'PTR' + REPLACE(CAST(NEWID() AS nvarchar(36)),'-','');
    INSERT dbo.ProfessionalTaxStateRules(Id,TenantId,CreatedOn,CreatedBy,StateId,StateCode,RuleName,EffectiveFrom,Version,SalaryBasis,Source)
    VALUES(@rid,@TenantId,SYSUTCDATETIME(),@By,@ka,'KA','Karnataka PT','2025-04-01',1,'Gross','Karnataka Tax on Professions Act 1976 (25,000 threshold; Feb top-up from 1-Apr-2025)');
    INSERT dbo.ProfessionalTaxSlabs(Id,TenantId,CreatedOn,CreatedBy,RuleId,MinimumSalary,MaximumSalary,ApplicableGender,TaxAmount,CollectionFrequency,SpecialMonth,SpecialMonthAmount)
    VALUES
    ('PTS'+REPLACE(CAST(NEWID() AS nvarchar(36)),'-',''),@TenantId,SYSUTCDATETIME(),@By,@rid,0,24999.99,NULL,0,'Monthly',NULL,NULL),
    ('PTS'+REPLACE(CAST(NEWID() AS nvarchar(36)),'-',''),@TenantId,SYSUTCDATETIME(),@By,@rid,25000,NULL,NULL,200,'Monthly',2,300);
    PRINT 'Seeded Karnataka';
END

-- West Bengal: old schedule to 30-Sep-2026, new schedule (Notification 1407-F.T. / 1607-F.T.) from 1-Oct-2026
IF @wb IS NOT NULL AND NOT EXISTS (SELECT 1 FROM dbo.ProfessionalTaxStateRules WHERE StateId=@wb AND ISNULL(TenantId,'')=ISNULL(@TenantId,'') AND IsDeleted=0)
BEGIN
    SET @rid = 'PTR' + REPLACE(CAST(NEWID() AS nvarchar(36)),'-','');
    INSERT dbo.ProfessionalTaxStateRules(Id,TenantId,CreatedOn,CreatedBy,StateId,StateCode,RuleName,EffectiveFrom,EffectiveTo,Version,SalaryBasis,Source)
    VALUES(@rid,@TenantId,SYSUTCDATETIME(),@By,@wb,'WB','West Bengal PT (to Sep-2026)','2013-04-01','2026-09-30',1,'Gross','West Bengal PT schedule in force until 30-Sep-2026');
    INSERT dbo.ProfessionalTaxSlabs(Id,TenantId,CreatedOn,CreatedBy,RuleId,MinimumSalary,MaximumSalary,ApplicableGender,TaxAmount,CollectionFrequency)
    VALUES
    ('PTS'+REPLACE(CAST(NEWID() AS nvarchar(36)),'-',''),@TenantId,SYSUTCDATETIME(),@By,@rid,0,10000,NULL,0,'Monthly'),
    ('PTS'+REPLACE(CAST(NEWID() AS nvarchar(36)),'-',''),@TenantId,SYSUTCDATETIME(),@By,@rid,10000.01,15000,NULL,110,'Monthly'),
    ('PTS'+REPLACE(CAST(NEWID() AS nvarchar(36)),'-',''),@TenantId,SYSUTCDATETIME(),@By,@rid,15000.01,25000,NULL,130,'Monthly'),
    ('PTS'+REPLACE(CAST(NEWID() AS nvarchar(36)),'-',''),@TenantId,SYSUTCDATETIME(),@By,@rid,25000.01,40000,NULL,150,'Monthly'),
    ('PTS'+REPLACE(CAST(NEWID() AS nvarchar(36)),'-',''),@TenantId,SYSUTCDATETIME(),@By,@rid,40000.01,NULL,NULL,200,'Monthly');

    SET @rid = 'PTR' + REPLACE(CAST(NEWID() AS nvarchar(36)),'-','');
    INSERT dbo.ProfessionalTaxStateRules(Id,TenantId,CreatedOn,CreatedBy,StateId,StateCode,RuleName,EffectiveFrom,Version,SalaryBasis,Source)
    VALUES(@rid,@TenantId,SYSUTCDATETIME(),@By,@wb,'WB','West Bengal PT (from Oct-2026)','2026-10-01',2,'Gross','WB Finance Dept Notification 1407-F.T. (18-Aug-2026), final 1607-F.T. (16-Sep-2026)');
    INSERT dbo.ProfessionalTaxSlabs(Id,TenantId,CreatedOn,CreatedBy,RuleId,MinimumSalary,MaximumSalary,ApplicableGender,TaxAmount,CollectionFrequency)
    VALUES
    ('PTS'+REPLACE(CAST(NEWID() AS nvarchar(36)),'-',''),@TenantId,SYSUTCDATETIME(),@By,@rid,0,20000,NULL,0,'Monthly'),
    ('PTS'+REPLACE(CAST(NEWID() AS nvarchar(36)),'-',''),@TenantId,SYSUTCDATETIME(),@By,@rid,20000.01,30000,NULL,100,'Monthly'),
    ('PTS'+REPLACE(CAST(NEWID() AS nvarchar(36)),'-',''),@TenantId,SYSUTCDATETIME(),@By,@rid,30000.01,50000,NULL,140,'Monthly'),
    ('PTS'+REPLACE(CAST(NEWID() AS nvarchar(36)),'-',''),@TenantId,SYSUTCDATETIME(),@By,@rid,50000.01,100000,NULL,170,'Monthly'),
    ('PTS'+REPLACE(CAST(NEWID() AS nvarchar(36)),'-',''),@TenantId,SYSUTCDATETIME(),@By,@rid,100000.01,NULL,NULL,208,'Monthly');
    PRINT 'Seeded West Bengal (2 versions)';
END

------------------------------------------------------------------ report
SELECT s.Name AS StateName, r.RuleName, r.Version, r.EffectiveFrom, r.EffectiveTo, COUNT(sl.Id) AS Slabs
FROM dbo.ProfessionalTaxStateRules r
LEFT JOIN dbo.States s ON s.Id = r.StateId
LEFT JOIN dbo.ProfessionalTaxSlabs sl ON sl.RuleId = r.Id AND sl.IsDeleted = 0
WHERE r.IsDeleted = 0
GROUP BY s.Name, r.RuleName, r.Version, r.EffectiveFrom, r.EffectiveTo
ORDER BY s.Name, r.EffectiveFrom;

IF @Commit = 1 BEGIN COMMIT TRAN; PRINT 'Committed.'; END
ELSE BEGIN ROLLBACK TRAN; PRINT 'Dry run - rolled back. Set @Commit = 1 to apply.'; END
