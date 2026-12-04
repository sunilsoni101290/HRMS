using System;

namespace Application.DTOs.Attendances
{
    /// <summary>
    /// Everything the "eSSL Sync" page needs in one read-only call
    /// (GET api/EsslSync/status) - assembled from the REAL runtime/state
    /// the existing sync engine already maintains (EsslAttendanceSyncState,
    /// BiometricSyncLog, EsslSyncRuntimeState); nothing here is
    /// hard-coded or invented in the UI.
    /// </summary>
    public class EsslSyncStatusDto
    {
        // "Running" | "Stopped" | "Error" - see EsslSyncStatusService.
        public string ServiceStatus { get; set; } = "Stopped";

        // Short human sentence behind the status (e.g. "Integration is disabled").
        public string? ServiceMessage { get; set; }

        public bool IntegrationEnabled { get; set; }

        // A sync (automatic or manual) is executing right now.
        public bool IsSyncRunning { get; set; }

        // ---- Live progress (only meaningful while IsSyncRunning) ----
        public int LiveRead { get; set; }
        public int LiveImported { get; set; }
        public int LiveSkipped { get; set; }
        public int LiveFailed { get; set; }

        // ---- Last completed run (from BiometricSyncLog, EsslDbPull) ----
        public bool HasLastSync { get; set; }
        public DateTime? LastSyncTime { get; set; }
        public string? LastSyncStatus { get; set; }
        public bool LastSyncSucceeded { get; set; }
        public int Fetched { get; set; }
        public int Inserted { get; set; }
        public int Duplicates { get; set; }
        public int AttendancesProcessed { get; set; }
        public int Processed { get; set; }
        public int Unmapped { get; set; }
        public int Failed { get; set; }
        public double DurationSeconds { get; set; }
        public string Duration { get; set; } = "00:00:00";

        // Friendly text only - raw SQL/stack traces stay in ErrorLog.
        public string? LastErrorMessage { get; set; }

        // ---- Schedule ----
        public DateTime? NextSyncTime { get; set; }
        public int SyncIntervalMinutes { get; set; }

        // Always "AttenInfo" - the only punch source.
        public string SourceTable { get; set; } = "AttenInfo";
    }
}
