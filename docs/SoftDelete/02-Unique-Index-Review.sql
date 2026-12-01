/* =====================================================================
   Unique indexes vs soft delete.
   Rows that used to be physically deleted now stay in the table, so a unique index WITHOUT an IsDeleted filter
   would stop a new row from reusing the same code. This script fixes the two indexes on tables that are
   now soft-deleted by the central mechanism (BiometricAgents, BiometricDevices) and matches the EF model change.
   Idempotent; @Commit = 0 is a dry run.
   ===================================================================== */
DECLARE @Commit bit = 0;
SET XACT_ABORT ON;
BEGIN TRAN;

IF EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_BiometricAgents_Tenant_AgentCode' AND filter_definition IS NULL)
BEGIN
    DROP INDEX IX_BiometricAgents_Tenant_AgentCode ON dbo.BiometricAgents;
    CREATE UNIQUE INDEX IX_BiometricAgents_Tenant_AgentCode ON dbo.BiometricAgents(TenantId, AgentCode) WHERE [IsDeleted] = 0;
END

IF EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_BiometricDevices_Tenant_DeviceCode' AND filter_definition IS NULL)
BEGIN
    DROP INDEX IX_BiometricDevices_Tenant_DeviceCode ON dbo.BiometricDevices;
    CREATE UNIQUE INDEX IX_BiometricDevices_Tenant_DeviceCode ON dbo.BiometricDevices(TenantId, DeviceCode) WHERE [IsDeleted] = 0;
END

/* REPORT ONLY - unique indexes still unfiltered (these tables already used manual soft delete before this change,
   so behaviour is unchanged; decide per table whether a deleted Username / Email / EmployeeCode / AssetCode may be reused). */
SELECT OBJECT_NAME(i.object_id) AS TableName, i.name AS IndexName
FROM sys.indexes i
WHERE i.is_unique = 1 AND i.is_primary_key = 0 AND i.filter_definition IS NULL
  AND EXISTS (SELECT 1 FROM sys.columns c WHERE c.object_id = i.object_id AND c.name = 'IsDeleted')
ORDER BY TableName, IndexName;

IF @Commit = 1 BEGIN COMMIT; PRINT 'COMMITTED'; END
ELSE BEGIN ROLLBACK; PRINT 'DRY RUN - rolled back.'; END
