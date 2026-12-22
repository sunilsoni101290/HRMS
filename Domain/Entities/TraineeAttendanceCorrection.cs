using System;
using System.ComponentModel.DataAnnotations;

namespace Domain.Entities
{
    /// <summary>
    /// A trainee's request to correct their own attendance mark of one session (from the Self Service Portal). The attendance row is
    /// changed only when HR approves; Pending / Approved / Rejected / Cancelled use EnrollmentRequestStatus.
    /// </summary>
    public class TraineeAttendanceCorrection : BaseEntity
    {
        [Required] public string TraineeId { get; set; } = "";
        public virtual Trainee? Trainee { get; set; }
        [Required] public string TrainingSessionId { get; set; } = "";
        public virtual TrainingSession? TrainingSession { get; set; }
        /// <summary>The mark at the time of the request (or "Not marked").</summary>
        [Required, MaxLength(20)] public string CurrentStatus { get; set; } = "Not marked";
        [Required, MaxLength(20)] public string RequestedStatus { get; set; } = TrainingAttendanceStatus.Present;
        [Required, MaxLength(500)] public string Reason { get; set; } = "";
        public DateTime RequestedOn { get; set; } = DateTime.UtcNow;
        [Required, MaxLength(20)] public string Status { get; set; } = EnrollmentRequestStatus.Pending;
        public string? DecidedBy { get; set; }
        public DateTime? DecidedOn { get; set; }
        [MaxLength(500)] public string? DecisionRemarks { get; set; }
        public override string GetSequencePrefix() => "TAC";
    }
}
