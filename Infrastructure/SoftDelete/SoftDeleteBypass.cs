namespace Infrastructure.SoftDelete
{
    /// <summary>
    /// Explicit, scoped opt-out for technical clean-up that must physically delete rows
    /// (e.g. the biometric simulator's test data). Business code must not use this.
    /// <code>using (SoftDeleteBypass.Begin()) { ctx.Remove(x); ctx.SaveChanges(); }</code>
    /// </summary>
    public static class SoftDeleteBypass
    {
        private static readonly AsyncLocal<int> Depth = new();
        public static bool IsActive => Depth.Value > 0;

        public static IDisposable Begin()
        {
            Depth.Value++;
            return new Scope();
        }

        private sealed class Scope : IDisposable
        {
            private bool _done;
            public void Dispose()
            {
                if (_done) return;
                _done = true;
                Depth.Value--;
            }
        }
    }

    /// <summary>Thrown when a soft delete is refused because active child records still reference the row.</summary>
    public class SoftDeleteBlockedException : InvalidOperationException
    {
        public SoftDeleteBlockedException(string message) : base(message) { }
    }
}
