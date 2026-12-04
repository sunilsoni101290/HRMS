# eSSL attendance auto-sync - AttenInfo -> AttendanceLogs (direct)

**Flow:** eSSL device -> eTimeTrackLite -> `dbo.AttenInfo` -> `AttenInfoDataSource` -> `EsslAttendanceSyncService`
-> `AttendanceProcessorService.ApplySourcePunchesAsync` (mapping + duplicate check + existing attendance rules)
-> `AttendanceLogs` -> `Attendances`.

`BiometricAttendanceLogs` is **not used** by this flow (no staging row is written or read). The table is **not dropped**
(see "BiometricAttendanceLogs dependencies" below).

**Only source of punches:** `dbo.AttenInfo` (`srno int`, `EmployeeCode nvarchar(50)`, `LogDateTime datetime`,
`Direction nvarchar(50)`; no PK/index). `DeviceLogs` / `DeviceLogs_M_YYYY` are never read.
Sync Now, the background scheduler and manual/historical runs all go through `EsslAttendanceSyncService.SyncAsync`.

## Duplicate protection
`AttendanceLogs.SourceSystem = 'AttenInfo'` + `SourceRecordId = '<TenantId>:<srno>'` (tenant is part of the key text because
`TenantId` is nvarchar(max) and cannot be an index key) with filtered unique index
`UX_AttendanceLogs_Source (SourceSystem, SourceRecordId) WHERE SourceRecordId IS NOT NULL AND IsDeleted = 0`.
Per batch: one bulk lookup by source key, then a same-employee/same-time check (adopts a log written by an earlier crashed
run or by the old staging import), then the unique index as the last backstop (concurrent runs). Employee code + date is
never the key.

## Behaviour
* Incremental: watermark = last `srno` fully written (`EsslAttendanceSyncState.LastProcessedDeviceLogId`,
  `LastProcessedSourceTable = "AttenInfo"`). Keyset pages `WHERE srno > @AfterSrno ORDER BY srno`, `TOP (@BatchSize)`.
* The watermark moves only past punches whose AttendanceLog write is saved (or that are confirmed duplicates / inside the
  existing first-in/last-out window). A failed batch or row stops it before that srno, so it is re-read next run.
* Unmapped employees and punches rejected by the attendance rules (e.g. no shift) are retried automatically while younger than
  7 days (`UnresolvedRetryWindowDays`): the watermark stays behind them. Older ones stop blocking and stay reported; recover
  them with a date-range (historical) sync after fixing the mapping/shift. Unexpected exceptions always block and retry.
* Manual/historical window runs never move the automatic watermark.
* Sync Now and the scheduler share one lock (`EsslAttendanceSyncState.IsSyncRunning`, stale after 30 min).
* The Unmapped Employees screen is built from `GROUP BY EmployeeCode` on `AttenInfo` (the source), minus active mappings.
* Credentials: existing encrypted `EsslIntegrationSetting`; nothing in code, appsettings, scripts, JS, Razor or API responses.

## Sync summary (Sync Now result / sync history)
Fetched = `RecordsFound`; AttendanceLogs inserted = `RecordsImported`; Duplicates skipped = `DuplicateCount`
(includes punches inside the existing first/last window); Attendance records processed = `AttendanceProcessed`
(created + updated); Unmapped = `UnknownEmployeeCount`; Failed = `ErrorCount` (of which `RejectedCount` rule rejections).
Reconciles as: Fetched = Inserted + Duplicates + Unmapped + Failed (logged on every run).

## Deploy
1. `docs/EsslAttenInfoDirect/01-AttendanceLogs-SourceKey.sql` (dry run, then `@Commit = 1`): adds the columns, backfills the key
   from the old staging link, creates the unique index.
2. Build and restart API + APP.
3. `docs/EsslAttenInfoDirect/02-BiometricAttendanceLogs-Dependency-Check.sql` (read-only): lists FKs/modules that depend on the
   staging table and AttenInfo rows the old flow left unprocessed (recover with a date-range sync).

## BiometricAttendanceLogs dependencies (why it is kept)
Still referenced by: `AttendanceLogs.BiometricAttendanceLogId` (FK), the agent-push path `BiometricSyncService` +
`AttendanceProcessorService.ProcessAttendanceWithResultAsync` / `ReconcileFirstInLastOutAsync`, `MonthWiseBiometricSyncService`,
`HistoricalAttendanceSyncService`, `BiometricDeviceService` (punch counters), `BiometricSimulatorService`, and the legacy
`EsslBulkAttendanceLogWriter` (no longer called by the eSSL sync). Retire only after those are migrated/accepted.

## Verification queries
Source: `SELECT COUNT(*), MAX(srno) FROM dbo.AttenInfo;`
HRMS (after Sync Now):
```sql
SELECT COUNT(*) FROM AttendanceLogs WHERE SourceSystem = 'AttenInfo';
SELECT SourceRecordId, COUNT(*) FROM AttendanceLogs WHERE SourceSystem = 'AttenInfo' AND IsDeleted = 0
GROUP BY SourceRecordId HAVING COUNT(*) > 1;          -- must return 0 rows
SELECT COUNT(*) FROM BiometricAttendanceLogs WHERE CreatedOn > '<time you ran Sync Now>' AND SourceTable = 'AttenInfo';  -- must be 0
SELECT TOP 5 * FROM EsslAttendanceSyncStates;                    -- LastProcessedDeviceLogId = last srno written
SELECT TOP 5 * FROM BiometricSyncLogs ORDER BY StartTime DESC;
```
Run Sync Now twice: the second run must insert 0 and `Attendances` must not gain duplicate rows.
