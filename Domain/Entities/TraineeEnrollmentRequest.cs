using System;
using System.ComponentModel.DataAnnotations;

namespace Domain.Entities
{
    public static class EnrollmentRequestStatus
    {
        public const string Pending = "Pending", Approved = "Approved", Rejected = "Rejected", Cancelled = "Cancelled";
    }

    /// <summary>
    /// A trainee's request (made from the Self Service Portal) to be enrolled into a training batch. Nothing is enrolled until HR
    /// approves it; approval runs the existing batch enrolment rules (capacity, status, date clashes) and writes the normal
    /// TrainingBatchTrainee row, so the request is only the workflow record.
    /// </summary>
    public class TraineeEnrollmentRequest : BaseEntity
    {
        [Required] public string TraineeId { get; set; } = "";
        public virtual Trainee? Trainee { get; set; }
        [Required] public string TrainingBatchId { get; set; } = "";
        public virtual TrainingBatch? TrainingBatch { get; set; }
        public DateTime RequestedOn { get; set; } = DateTime.UtcNow;
        /// <summary>Pending | Approved | Rejected | Cancelled</summary>
        [Required, MaxLength(20)] public string Status { get; set; } = EnrollmentRequestStatus.Pending;
        [MaxLength(500)] public string? Remarks { get; set; }
        public string? DecidedBy { get; set; }
        public DateTime? DecidedOn { get; set; }
        [MaxLength(500)] public string? DecisionRemarks { get; set; }
        public override string GetSequencePrefix() => "TER";
    }
}
