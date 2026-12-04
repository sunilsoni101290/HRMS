/* eSSL direct sync: persist "Attendances Processed" per run.
   Idempotent. Run once in SSMS against the HRMS database BEFORE starting the new API build. */
SET XACT_ABORT ON;
DECLARE @Commit bit = 0;   -- 0 = dry run (rolls back), 1 = apply

BEGIN TRAN;
IF COL_LENGTH('dbo.BiometricSyncLogs', 'AttendanceProcessedCount') IS NULL
BEGIN
    ALTER TABLE dbo.BiometricSyncLogs ADD AttendanceProcessedCount int NOT NULL
        CONSTRAINT DF_BiometricSyncLogs_AttendanceProcessedCount DEFAULT (0);
    PRINT 'Added BiometricSyncLogs.AttendanceProcessedCount';
END
ELSE PRINT 'BiometricSyncLogs.AttendanceProcessedCount already exists';

IF @Commit = 1 COMMIT TRAN ELSE BEGIN ROLLBACK TRAN; PRINT 'Dry run - rolled back. Set @Commit = 1 to apply.'; END
