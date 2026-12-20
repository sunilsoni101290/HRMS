using System;
using System.ComponentModel.DataAnnotations;

namespace Domain.Entities
{
    /// <summary>
    /// Links one login account (User) to one Trainee record. The portal resolves the TraineeId from this mapping on the
    /// server for every request - the browser never supplies a TraineeId. A trainee has at most one active mapping and a
    /// user maps to at most one trainee.
    /// </summary>
    public class TraineeUserMapping : BaseEntity
    {
        [Required, MaxLength(450)] public string TraineeId { get; set; } = "";
        public virtual Trainee? Trainee { get; set; }
        [Required, MaxLength(450)] public string UserId { get; set; } = "";
        public virtual User? User { get; set; }

        public DateTime ActivatedOn { get; set; } = DateTime.UtcNow;
        public DateTime? DeactivatedOn { get; set; }
        [MaxLength(300)] public string? DeactivationReason { get; set; }
        public DateTime? PasswordResetOn { get; set; }

        public override string GetSequencePrefix() => "TUM";
    }
}
