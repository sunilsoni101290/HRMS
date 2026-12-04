using System;

namespace APP.Models.DTOs
{
    // Mirrors Application/DTOs/Attendances/EsslSyncStatusDto.cs.
    public class EsslSyncStatusDto
    {
        public string ServiceStatus { get; set; } = "Stopped";
        public string? ServiceMessage { get; set; }
        public bool IntegrationEnabled { get; set; }
        public bool IsSyncRunning { get; set; }
        public int LiveRead { get; set; }
        public int LiveImported { get; set; }
        public int LiveSkipped { get; set; }
        public int LiveFailed { get; set; }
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
        public string? LastErrorMessage { get; set; }
        public DateTime? NextSyncTime { get; set; }
        public int SyncIntervalMinutes { get; set; }
        public string SourceTable { get; set; } = "AttenInfo";
    }
}
