using static Domain.Enums.EnumExtensions;

namespace Application.DTOs.Attendances
{
    /// <summary>
    /// Outcome of applying ONE biometric punch to attendance with
    /// direction-agnostic rules (device Direction is unreliable - eSSL
    /// devices commonly store every punch as "in"):
    /// earliest punch of the shift day = FirstIn, latest = LastOut.
    /// </summary>
    public class BiometricPunchApplyResult
    {
        public bool Success { get; set; }
        public string? Reason { get; set; }
        public bool AttendanceCreated { get; set; }

        /// <summary>FirstInSet | LastOutSet | NoChange (punch inside the existing first/last window, a duplicate, or a manual entry preserved) | Skipped (nothing to update and creation not allowed).</summary>
        public string Outcome { get; set; } = "NoChange";

        /// <summary>The AttendanceLog type that was written (In for FirstIn, Out for LastOut); null when no log was written.</summary>
        public PunchType? AppliedType { get; set; }
    }
}
