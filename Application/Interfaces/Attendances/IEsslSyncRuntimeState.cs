using System;

namespace Application.Interfaces.Attendances
{
    /// <summary>Point-in-time copy of the automatic sync loop's runtime state.</summary>
    public class EsslSyncRuntimeSnapshot
    {
        /// <summary>The background service's ExecuteAsync is currently running.</summary>
        public bool IsStarted { get; set; }

        public DateTime? StartedAt { get; set; }

        public DateTime? LastCycleStartedAt { get; set; }

        public DateTime? LastCycleCompletedAt { get; set; }

        /// <summary>The last automatic cycle threw out of RunCycleAsync (not a per-tenant sync failure, which SyncAsync records itself).</summary>
        public bool LastCycleFaulted { get; set; }

        public string? LastCycleError { get; set; }

        /// <summary>When the periodic loop will wake up next (server local time).</summary>
        public DateTime? NextCycleAt { get; set; }

        public int IntervalMinutes { get; set; }

        public bool IsCycleRunning { get; set; }
    }

    /// <summary>
    /// Passive, in-memory view of what EsslAttendanceSyncBackgroundService
    /// is doing - written by that service at a few points (started,
    /// cycle begin/end, next wake-up) and READ by the eSSL Sync page to
    /// show a real "Running / Stopped / Error" status and "Next Auto
    /// Sync" time. It never influences scheduling or the sync engine.
    /// Singleton (the background service is hosted in the API process, as
    /// is every reader of this state).
    /// </summary>
    public interface IEsslSyncRuntimeState
    {
        void MarkStarted();
        void MarkStopped();
        void MarkNextCycle(DateTime nextCycleAt, int intervalMinutes);
        void MarkCycleStarted();
        void MarkCycleCompleted(bool faulted, string? error);
        EsslSyncRuntimeSnapshot GetSnapshot();
    }
}
