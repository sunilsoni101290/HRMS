using Application.Interfaces.Attendances;

namespace Application.Services.Attendances
{
    public class EsslSyncRuntimeState : IEsslSyncRuntimeState
    {
        private readonly object _lock = new();
        private readonly EsslSyncRuntimeSnapshot _s = new();

        public void MarkStarted()
        {
            lock (_lock) { _s.IsStarted = true; _s.StartedAt = DateTime.Now; _s.LastCycleFaulted = false; _s.LastCycleError = null; }
        }

        public void MarkStopped()
        {
            lock (_lock) { _s.IsStarted = false; _s.IsCycleRunning = false; _s.NextCycleAt = null; }
        }

        public void MarkNextCycle(DateTime nextCycleAt, int intervalMinutes)
        {
            lock (_lock) { _s.NextCycleAt = nextCycleAt; _s.IntervalMinutes = intervalMinutes; }
        }

        public void MarkCycleStarted()
        {
            lock (_lock) { _s.IsCycleRunning = true; _s.LastCycleStartedAt = DateTime.Now; }
        }

        public void MarkCycleCompleted(bool faulted, string? error)
        {
            lock (_lock)
            {
                _s.IsCycleRunning = false;
                _s.LastCycleCompletedAt = DateTime.Now;
                _s.LastCycleFaulted = faulted;
                _s.LastCycleError = faulted ? error : null;
            }
        }

        public EsslSyncRuntimeSnapshot GetSnapshot()
        {
            lock (_lock)
            {
                return new EsslSyncRuntimeSnapshot
                {
                    IsStarted = _s.IsStarted,
                    StartedAt = _s.StartedAt,
                    LastCycleStartedAt = _s.LastCycleStartedAt,
                    LastCycleCompletedAt = _s.LastCycleCompletedAt,
                    LastCycleFaulted = _s.LastCycleFaulted,
                    LastCycleError = _s.LastCycleError,
                    NextCycleAt = _s.NextCycleAt,
                    IntervalMinutes = _s.IntervalMinutes,
                    IsCycleRunning = _s.IsCycleRunning
                };
            }
        }
    }
}
