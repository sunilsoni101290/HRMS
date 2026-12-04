/* =====================================================================
   eSSL AttenInfo -> AttendanceLogs (direct)  |  Step 2 of 2
   READ-ONLY dependency report for dbo.BiometricAttendanceLogs.
   The new eSSL sync no longer writes to it. DO NOT DROP the table until
   every item below is understood. This script changes nothing.
   ===================================================================== */
SET NOCOUNT ON;

-- 1. Foreign keys that point at the table (AttendanceLogs.BiometricAttendanceLogId is expected).
SELECT fk.name AS ForeignKey, OBJECT_NAME(fk.parent_object_id) AS ReferencingTable
  FROM sys.foreign_keys fk
 WHERE fk.referenced_object_id = OBJECT_ID('dbo.BiometricAttendanceLogs');

-- 2. Views / procedures / functions / triggers whose definition mentions it.
SELECT o.type_desc, OBJECT_SCHEMA_NAME(o.object_id) AS SchemaName, o.name
  FROM sys.sql_modules m JOIN sys.objects o ON o.object_id = m.object_id
 WHERE m.definition LIKE '%BiometricAttendanceLogs%';

-- 3. What the table still holds, by origin.
SELECT ISNULL(SourceTable, '(agent / manual)') AS Origin,
       COUNT(*) AS Total,
       SUM(CASE WHEN IsProcessed = 1 THEN 1 ELSE 0 END) AS Processed,
       SUM(CASE WHEN IsProcessed = 0 THEN 1 ELSE 0 END) AS Pending,
       MIN(PunchTime) AS FirstPunch, MAX(PunchTime) AS LastPunch
  FROM dbo.BiometricAttendanceLogs WHERE IsDeleted = 0
 GROUP BY SourceTable;

-- 4. AttenInfo-staged rows that were never applied (unmapped / rejected under the old flow).
--    They are NOT picked up by the new sync (its watermark is already past them). Recover them
--    by running a date-range sync (eSSL Sync -> historical window) once the mapping exists:
--    punches already applied are skipped, the rest are written straight to AttendanceLogs.
SELECT EmployeeCode, COUNT(*) AS PendingPunches, MIN(PunchTime) AS FirstPunch, MAX(PunchTime) AS LastPunch
  FROM dbo.BiometricAttendanceLogs
 WHERE SourceTable = 'AttenInfo' AND IsProcessed = 0 AND IsDeleted = 0
 GROUP BY EmployeeCode ORDER BY PendingPunches DESC;

/* RETIREMENT (only after sign-off, never automatic):
   - Keep the table while the agent-push path (BiometricSyncService), Month Wise / Historical sync,
     device punch counters and the simulator still use it (see docs/EsslAttenInfoSync.md).
   - To archive instead of dropping:   SELECT * INTO dbo.BiometricAttendanceLogs_Archive FROM dbo.BiometricAttendanceLogs;
   - Dropping also requires removing the FK from AttendanceLogs.BiometricAttendanceLogId. Not done here. */
