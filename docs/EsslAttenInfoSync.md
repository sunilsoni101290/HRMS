# eSSL attendance auto-sync - source is dbo.AttenInfo

**Only source of punches:** `dbo.AttenInfo` in the eTimeTrackLite database (`srno int`, `EmployeeCode nvarchar(50)`,
`LogDateTime datetime`, `Direction nvarchar(50)`; no PK/index). `DeviceLogs` / `DeviceLogs_M_YYYY` are no longer read by
anything in the sync (the old discovery / monthly-table / UNION query code was removed).

Flow: eSSL device -> eTimeTrackLite -> `dbo.AttenInfo` -> `AttenInfoDataSource` -> `EsslAttendanceSyncService`
-> `BiometricAttendanceLogs` -> `AttendanceProcessorService` -> `AttendanceLogs` -> `Attendances`.
Sync Now, the background scheduler and manual/historical runs all go through `EsslAttendanceSyncService.SyncAsync`.

## Behaviour
* Incremental: watermark = last `srno` safely processed (`EsslAttendanceSyncState.LastProcessedDeviceLogId`, with
  `LastProcessedSourceTable = "AttenInfo"`). A watermark written by the old DeviceLogs engine is ignored (different id
  space) -> first run imports from srno 0.
* Keyset pagination `WHERE srno > @AfterSrno ORDER BY srno` + `TOP (@BatchSize)` (Settings -> Batch size). No fixed TOP 50.
* Manual/historical run: explicit `LogDateTime` window; does not move the automatic watermark.
* Duplicates: key `ESSL-AttenInfo-<srno>` plus (EmployeeCode, PunchTime) check (also covers rows imported earlier by the
  old DeviceLogs sync and two srno rows for one punch) plus the DB unique index.
* Failures: the watermark never passes the lowest failed srno, so it is retried next run. Unmapped employees are still
  stored in `BiometricAttendanceLogs` (IsProcessed = 0) and processed once a mapping exists.
* Rows with NULL/blank EmployeeCode or NULL LogDateTime are not punches; they stay untouched in the source.
* Credentials: the existing encrypted `EsslIntegrationSetting` (Settings page). Enter server `66.116.230.162,1433`,
  database `mpros6f7_etimetracklite1`, user `mpros6f7_essl` and the password there; nothing is in code/appsettings.

## Verification queries (run yourself)
Source (eTimeTrackLite):
```sql
SELECT COUNT(*) AS SourceRows, MAX(srno) AS LastSrno FROM dbo.AttenInfo;
SELECT COUNT(*) AS DistinctPunches FROM (SELECT DISTINCT EmployeeCode, LogDateTime FROM dbo.AttenInfo) x;
```
HRMS database (after Sync Now; compare with the numbers above):
```sql
SELECT COUNT(*) AS Imported, SUM(CASE WHEN IsProcessed = 1 THEN 1 ELSE 0 END) AS Processed
FROM BiometricAttendanceLogs WHERE SourceTable = 'AttenInfo' AND IsDeleted = 0;

SELECT EmployeeCode, PunchTime, COUNT(*) c FROM BiometricAttendanceLogs
WHERE SourceTable = 'AttenInfo' GROUP BY EmployeeCode, PunchTime HAVING COUNT(*) > 1;   -- must return 0 rows

SELECT TOP 5 * FROM EsslAttendanceSyncStates;   -- LastProcessedDeviceLogId = last srno, LastProcessedSourceTable = AttenInfo
SELECT TOP 5 * FROM BiometricSyncLogs ORDER BY StartTime DESC;
```
Run Sync Now twice: the second run must report 0 imported and `Attendances` must not gain duplicate rows.
