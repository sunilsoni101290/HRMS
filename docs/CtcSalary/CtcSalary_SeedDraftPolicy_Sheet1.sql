/* Inserts ONE DRAFT policy that reproduces HR workbook Sheet1.
   It is NOT approved: HR must review the Basic (45% of CTC) and HRA (40% of Basic) rules, then click Approve on
   CtcSalary/Policies. Set @TenantId and @UserId first. Default is a dry run (ROLLBACK). */
DECLARE @TenantId nvarchar(max) = N'<<TENANT_ID>>';
DECLARE @UserId   nvarchar(max) = N'<<USER_ID>>';
DECLARE @Commit bit = 0;

SET XACT_ABORT ON;
BEGIN TRAN;

IF @TenantId LIKE N'<<%' OR @UserId LIKE N'<<%'
BEGIN ROLLBACK; THROW 50000, 'Set @TenantId and @UserId first.', 1; END

IF NOT EXISTS (SELECT 1 FROM dbo.CtcSalaryPolicies WHERE TenantId = @TenantId AND Name = N'Sheet1 CTC Policy' AND IsDeleted = 0)
INSERT dbo.CtcSalaryPolicies
 (Id, TenantId, IsDeleted, CreatedOn, CreatedBy, IsActive, Name, Version, PolicyStatus, EffectiveFrom,
  BasicMethod, BasicPercent, BasicFixedMonthly, HraMethod, HraPercent, HraFixedMonthly,
  TransportMonthly, MedicalMonthly, SpecialMonthly,
  PfEnabled, PfBasicCeiling, EmployeePfRate, EmployerPfRate, EmployeePfMax, EmployerPfMax,
  EsiEnabled, EmployeeEsiRate, EmployerEsiRate, EsiGrossLimit, PreferEsiAtBoundary,
  GratuityRate, OtherEmployerBenefitsMonthly, AllowNegativeOtherAllowance, RoundingTolerance)
VALUES
 (N'CSP-SHEET1-' + CONVERT(nvarchar(36), NEWID()), @TenantId, 0, SYSUTCDATETIME(), @UserId, 1, N'Sheet1 CTC Policy',
  ISNULL((SELECT MAX(Version) FROM dbo.CtcSalaryPolicies WHERE TenantId = @TenantId), 0) + 1, 1, '2026-04-01',
  2, 45, NULL, 1, 40, NULL,
  1600, 1250, 4500,
  1, 15000, 12, 12, 1800, 1800,
  1, 0.75, 3.25, 21000, 0,
  4.81, 0, 0, 1);

SELECT Id, Name, Version, PolicyStatus FROM dbo.CtcSalaryPolicies WHERE TenantId = @TenantId;

IF @Commit = 1 BEGIN COMMIT; PRINT 'COMMITTED (policy is Draft - approve it in the UI)'; END
ELSE BEGIN ROLLBACK; PRINT 'DRY RUN - rolled back.'; END
