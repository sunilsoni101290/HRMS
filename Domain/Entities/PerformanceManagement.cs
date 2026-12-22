using System.ComponentModel.DataAnnotations;

namespace Domain.Entities
{
    public static class GoalStatus
    {
        public const string Draft = "Draft", PendingApproval = "Pending Approval", Approved = "Approved", Rejected = "Rejected", Completed = "Completed", Cancelled = "Cancelled";
    }
    public static class GoalType { public const string Goal = "Goal", Kra = "KRA"; }
    public static class CycleStatus { public const string Draft = "Draft", Open = "Open", Closed = "Closed"; }
    public static class AppraisalStatus
    {
        public const string PendingSelf = "Pending Self Review", PendingManager = "Pending Manager Review", PendingHr = "Pending HR Review", Completed = "Completed";
    }
    public static class FeedbackRelation { public const string Peer = "Peer", Manager = "Manager", Subordinate = "Subordinate"; }
    public static class NominationStatus
    {
        public const string Requested = "Requested", Approved = "Approved", Rejected = "Rejected", Cancelled = "Cancelled";
    }

    /// <summary>An employee goal or KRA. Approved by the reporting manager (or HR when the employee has no manager).</summary>
    public class PerfGoal : BaseEntity
    {
        [Required] public string EmployeeId { get; set; } = "";
        public Employee? Employee { get; set; }
        public string? AppraisalCycleId { get; set; }
        [Required, MaxLength(20)] public string Type { get; set; } = GoalType.Goal;
        [Required, MaxLength(200)] public string Title { get; set; } = "";
        [MaxLength(1000)] public string? Description { get; set; }
        /// <summary>KRA weightage in percent. All KRAs of an employee for a cycle must not exceed 100.</summary>
        public decimal Weightage { get; set; }
        [MaxLength(100)] public string? Target { get; set; }
        public DateTime StartDate { get; set; } = DateTime.Today;
        public DateTime DueDate { get; set; }
        public int Progress { get; set; }
        [Required, MaxLength(30)] public string Status { get; set; } = GoalStatus.Draft;
        public string? DecidedByUserId { get; set; }
        public DateTime? DecidedOn { get; set; }
        [MaxLength(500)] public string? DecisionRemarks { get; set; }
        public ICollection<PerfGoalUpdate> Updates { get; set; } = new List<PerfGoalUpdate>();
        public override string GetSequencePrefix() => "PGL";
    }

    public class PerfGoalUpdate : BaseEntity
    {
        [Required] public string GoalId { get; set; } = "";
        public PerfGoal? Goal { get; set; }
        public int Progress { get; set; }
        [MaxLength(500)] public string? Note { get; set; }
        public override string GetSequencePrefix() => "PGU";
    }

    public class AppraisalCycle : BaseEntity
    {
        [Required, MaxLength(120)] public string Name { get; set; } = "";
        public DateTime PeriodStart { get; set; }
        public DateTime PeriodEnd { get; set; }
        public DateTime SelfReviewDue { get; set; }
        public DateTime ManagerReviewDue { get; set; }
        [Required, MaxLength(20)] public string Status { get; set; } = CycleStatus.Draft;
        public override string GetSequencePrefix() => "APC";
    }

    /// <summary>One employee's appraisal in a cycle: self review (1-5) -> manager review (1-5) -> HR final rating (1-5).</summary>
    public class PerfAppraisal : BaseEntity
    {
        [Required] public string CycleId { get; set; } = "";
        public AppraisalCycle? Cycle { get; set; }
        [Required] public string EmployeeId { get; set; } = "";
        public Employee? Employee { get; set; }
        /// <summary>Reporting manager at the moment the cycle was opened.</summary>
        public string? ManagerEmployeeId { get; set; }
        [Required, MaxLength(30)] public string Status { get; set; } = AppraisalStatus.PendingSelf;
        public int? SelfRating { get; set; }
        [MaxLength(2000)] public string? SelfComments { get; set; }
        public DateTime? SelfSubmittedOn { get; set; }
        public int? ManagerRating { get; set; }
        [MaxLength(2000)] public string? ManagerComments { get; set; }
        public DateTime? ManagerSubmittedOn { get; set; }
        public int? FinalRating { get; set; }
        [MaxLength(2000)] public string? HrRemarks { get; set; }
        public DateTime? FinalizedOn { get; set; }
        public string? FinalizedByUserId { get; set; }
        public override string GetSequencePrefix() => "APR";
    }

    public class PerfSkill : BaseEntity
    {
        [Required, MaxLength(120)] public string Name { get; set; } = "";
        [MaxLength(80)] public string? Category { get; set; }
        public override string GetSequencePrefix() => "PSK";
    }

    /// <summary>Current / target proficiency (1-5) of an employee in a skill. Source = Self | Manager.</summary>
    public class PerfEmployeeSkill : BaseEntity
    {
        [Required] public string EmployeeId { get; set; } = "";
        public Employee? Employee { get; set; }
        [Required] public string SkillId { get; set; } = "";
        public PerfSkill? Skill { get; set; }
        public int CurrentLevel { get; set; }
        public int? TargetLevel { get; set; }
        [Required, MaxLength(10)] public string Source { get; set; } = "Self";
        public string? AssessedByUserId { get; set; }
        public DateTime AssessedOn { get; set; } = DateTime.UtcNow;
        public override string GetSequencePrefix() => "PES";
    }

    /// <summary>A 360 degree feedback request: <see cref="ReviewerEmployeeId"/> rates <see cref="SubjectEmployeeId"/>. The subject only ever sees aggregated results.</summary>
    public class PerfFeedback360 : BaseEntity
    {
        public string? CycleId { get; set; }
        [Required] public string SubjectEmployeeId { get; set; } = "";
        public Employee? Subject { get; set; }
        [Required] public string ReviewerEmployeeId { get; set; } = "";
        public Employee? Reviewer { get; set; }
        [Required, MaxLength(20)] public string Relationship { get; set; } = FeedbackRelation.Peer;
        public int? Rating { get; set; }
        [MaxLength(1500)] public string? Strengths { get; set; }
        [MaxLength(1500)] public string? Improvements { get; set; }
        public bool IsSubmitted { get; set; }
        public DateTime? SubmittedOn { get; set; }
        public override string GetSequencePrefix() => "PFB";
    }

    /// <summary>An employee's nomination (or request) for a training batch.</summary>
    public class TrainingNomination : BaseEntity
    {
        [Required] public string TrainingBatchId { get; set; } = "";
        public TrainingBatch? TrainingBatch { get; set; }
        [Required] public string EmployeeId { get; set; } = "";
        public Employee? Employee { get; set; }
        [Required, MaxLength(20)] public string Status { get; set; } = NominationStatus.Requested;
        /// <summary>Self | Manager | HR - who raised it.</summary>
        [Required, MaxLength(10)] public string RaisedBy { get; set; } = "Self";
        [MaxLength(500)] public string? Remarks { get; set; }
        public string? DecidedByUserId { get; set; }
        public DateTime? DecidedOn { get; set; }
        [MaxLength(500)] public string? DecisionRemarks { get; set; }
        public override string GetSequencePrefix() => "TNM";
    }
}
