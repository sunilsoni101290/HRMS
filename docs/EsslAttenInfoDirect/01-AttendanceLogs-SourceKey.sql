/* =====================================================================
   eSSL AttenInfo -> AttendanceLogs (direct)  |  Step 1 of 2
   Adds the stable source key to AttendanceLogs, backfills it from the
   existing staging link, and creates the unique index that prevents the
   same source punch from ever being imported twice.

   Idempotent. Run with @Commit = 0 first (dry run, rolls back and prints
   what it would do), then @Commit = 1.
   Does NOT touch BiometricAttendanceLogs rows and drops nothing.
   ===================================================================== */
SET NOCOUNT ON;
SET XACT_ABORT ON;
DECLARE @Commit bit = 0;   -- 0 = dry run (ROLLBACK), 1 = apply

BEGIN TRAN;

IF COL_LENGTH('dbo.AttendanceLogs', 'SourceSystem') IS NULL
    ALTER TABLE dbo.AttendanceLogs ADD SourceSystem nvarchar(30) NULL;
IF COL_LENGTH('dbo.AttendanceLogs', 'SourceRecordId') IS NULL
    ALTER TABLE dbo.AttendanceLogs ADD SourceRecordId nvarchar(200) NULL;

-- Backfill: logs already linked to an AttenInfo-sourced staging row keep their identity
-- (staging DeviceTransactionId is 'ESSL-AttenInfo-<srno>').
EXEC('
UPDATE a
   SET a.SourceSystem   = ''AttenInfo'',
       a.SourceRecordId = CONCAT(a.TenantId, '':'', SUBSTRING(b.DeviceTransactionId, LEN(''ESSL-AttenInfo-'') + 1, 100))
  FROM dbo.AttendanceLogs a
  JOIN dbo.BiometricAttendanceLogs b ON b.Id = a.BiometricAttendanceLogId
 WHERE a.SourceRecordId IS NULL
   AND b.SourceTable = ''AttenInfo''
   AND b.DeviceTransactionId LIKE ''ESSL-AttenInfo-%'';
');

-- Safety: the unique index below needs one live log per source key.
EXEC('
IF EXISTS (SELECT 1 FROM dbo.AttendanceLogs
            WHERE SourceRecordId IS NOT NULL AND IsDeleted = 0
            GROUP BY SourceSystem, SourceRecordId HAVING COUNT(*) > 1)
BEGIN
    SELECT SourceSystem, SourceRecordId, COUNT(*) AS Copies
      FROM dbo.AttendanceLogs
     WHERE SourceRecordId IS NOT NULL AND IsDeleted = 0
     GROUP BY SourceSystem, SourceRecordId HAVING COUNT(*) > 1;
    THROW 50001, ''Duplicate source keys exist in AttendanceLogs - resolve them before creating UX_AttendanceLogs_Source.'', 1;
END');

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'UX_AttendanceLogs_Source' AND object_id = OBJECT_ID('dbo.AttendanceLogs'))
    EXEC('CREATE UNIQUE INDEX UX_AttendanceLogs_Source
            ON dbo.AttendanceLogs (SourceSystem, SourceRecordId)
            WHERE SourceRecordId IS NOT NULL AND IsDeleted = 0;');

-- ---- report ----
EXEC('
SELECT COUNT(*) AS LogsWithSourceKey FROM dbo.AttendanceLogs WHERE SourceRecordId IS NOT NULL;
SELECT COUNT(*) AS StagedAttenInfoRowsStillUnprocessed
  FROM dbo.BiometricAttendanceLogs
 WHERE SourceTable = ''AttenInfo'' AND IsProcessed = 0 AND IsDeleted = 0;');

IF @Commit = 1 COMMIT TRAN; ELSE BEGIN ROLLBACK TRAN; PRINT 'DRY RUN - rolled back. Set @Commit = 1 to apply.'; END
