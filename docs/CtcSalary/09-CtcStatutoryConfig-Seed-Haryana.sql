/* Seed ONE DRAFT statutory configuration from Prosaec_Salary_Structure_2026.xlsx (Settings sheet), Haryana, effective 2026-04-01.
   Percent units (12 = 12%). Created as DRAFT (ConfigStatus = 1): review with a labour-law consultant, then Approve in
   Payroll > CTC Salary Policies > Statutory Configuration. Idempotent. Set @TenantId to your tenant. @Commit = 0 is a dry run. */
DECLARE @TenantId nvarchar(450) = N'<YOUR-TENANT-ID>';
DECLARE @Commit bit = 0;
SET XACT_ABORT ON;
BEGIN TRAN;
IF NOT EXISTS (SELECT 1 FROM dbo.CtcStatutoryConfigs WHERE TenantId=@TenantId AND StateName=N'Haryana' AND EffectiveFrom='2026-04-01' AND IsDeleted=0)
INSERT dbo.CtcStatutoryConfigs(Id,TenantId,Name,StateName,EffectiveFrom,ConfigStatus,SourceNote,
  MinWageUnskilled,MinWageSemiSkilled,MinWageSkilled,MinWageHighlySkilled,BasicPctOfCtc,HraPctOfBasic,ConveyancePctOfBasic,
  MedicalBelowThreshold,MedicalOtherwise,MedicalCtcThreshold,WageBase,FixedDivisor,
  PfWageCeiling,EmployeePfRate,EmployerPfRate,EpsRate,EdliRate,PfAdminRate,IncludeEdliAdminInCtc,
  EsiWageCeiling,EsiWageCeilingDisabled,EmployeeEsiRate,EmployerEsiRate,
  LwfApplicable,LwfEmployeeRate,LwfEmployeeCap,LwfEmployerMultiple,ProfessionalTaxMonthly,
  IncludeGratuityInCtc,GratuityDays,GratuityDivisor,IncludeBonusInCtc,BonusEligibilityLimit,BonusCalcFloor,BonusRate,
  OvertimeMultiplier,OvertimeHoursPerMonth,CreatedBy)
VALUES(CONVERT(nvarchar(450),NEWID()),@TenantId,N'Haryana 2026 (workbook draft)',N'Haryana','2026-04-01',1,
  N'Prosaec_Salary_Structure_2026.xlsx Settings; Haryana notification 2/25/26-2 Lab 09-04-2026; EPF ceiling S.O. 5109(E) - confirm',
  15220.71,16780.74,18500.81,19425.85,50,40,10,1250,2000,30000,N'CodeWages',31,
  25000,12,12,8.33,0.5,0.5,1,
  21000,25000,0.75,3.25,
  1,0.2,35,2,0,
  1,15,26,1,21000,7000,8.33,
  2,208,N'seed');
IF @Commit = 1 COMMIT ELSE ROLLBACK;
PRINT CASE WHEN @Commit=1 THEN 'COMMITTED' ELSE 'DRY RUN - rolled back' END;
