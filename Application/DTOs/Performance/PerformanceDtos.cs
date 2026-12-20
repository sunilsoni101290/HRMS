namespace Application.DTOs.Performance
{
    public class GoalDto
    {
        public string Id { get; set; } = "";
        public string EmployeeId { get; set; } = "";
        public string EmployeeName { get; set; } = "";
        public string Type { get; set; } = "";
        public string Title { get; set; } = "";
        public string? Description { get; set; }
        public decimal Weightage { get; set; }
        public string? Target { get; set; }
        public DateTime StartDate { get; set; }
        public DateTime DueDate { get; set; }
        public int Progress { get; set; }
        public string Status { get; set; } = "";
        public string? DecisionRemarks { get; set; }
        public bool CanEdit { get; set; }
        public bool CanSubmit { get; set; }
        public bool CanUpdateProgress { get; set; }
    }

    public class GoalSaveDto
    {
        public string? Id { get; set; }
        public string Type { get; set; } = "Goal";
        public string Title { get; set; } = "";
        public string? Description { get; set; }
        public decimal Weightage { get; set; }
        public string? Target { get; set; }
        public DateTime StartDate { get; set; } = DateTime.Today;
        public DateTime DueDate { get; set; } = DateTime.Today.AddMonths(3);
    }

    public class MyGoalsDto
    {
        public bool HasEmployee { get; set; }
        public decimal KraWeightageUsed { get; set; }
        public List<GoalDto> Goals { get; set; } = new();
    }

    public class CycleDto
    {
        public string Id { get; set; } = "";
        public string Name { get; set; } = "";
        public DateTime PeriodStart { get; set; }
        public DateTime PeriodEnd { get; set; }
        public DateTime SelfReviewDue { get; set; }
        public DateTime ManagerReviewDue { get; set; }
        public string Status { get; set; } = "";
        public int Total { get; set; }
        public int Completed { get; set; }
    }

    public class CycleSaveDto
    {
        public string? Id { get; set; }
        public string Name { get; set; } = "";
        public DateTime PeriodStart { get; set; } = new DateTime(DateTime.Today.Year, 1, 1);
        public DateTime PeriodEnd { get; set; } = new DateTime(DateTime.Today.Year, 12, 31);
        public DateTime SelfReviewDue { get; set; } = DateTime.Today.AddDays(15);
        public DateTime ManagerReviewDue { get; set; } = DateTime.Today.AddDays(30);
    }

    public class AppraisalDto
    {
        public string Id { get; set; } = "";
        public string CycleId { get; set; } = "";
        public string CycleName { get; set; } = "";
        public string EmployeeId { get; set; } = "";
        public string EmployeeName { get; set; } = "";
        public string Status { get; set; } = "";
        public DateTime SelfReviewDue { get; set; }
        public DateTime ManagerReviewDue { get; set; }
        public int? SelfRating { get; set; }
        public string? SelfComments { get; set; }
        public int? ManagerRating { get; set; }
        public string? ManagerComments { get; set; }
        public int? FinalRating { get; set; }
        public string? HrRemarks { get; set; }
        public decimal GoalProgress { get; set; }
        public int GoalCount { get; set; }
        public bool CanSelf { get; set; }
        public bool CanManager { get; set; }
        public bool CanHr { get; set; }
    }

    public class MyAppraisalsDto
    {
        public bool HasEmployee { get; set; }
        public List<AppraisalDto> Items { get; set; } = new();
    }

    public class SkillDto
    {
        public string Id { get; set; } = "";
        public string Name { get; set; } = "";
        public string? Category { get; set; }
    }

    public class EmpSkillDto
    {
        public string SkillId { get; set; } = "";
        public string Name { get; set; } = "";
        public string? Category { get; set; }
        public int Current { get; set; }
        public int? Target { get; set; }
        public string Source { get; set; } = "";
    }

    public class MySkillsDto
    {
        public bool HasEmployee { get; set; }
        public List<EmpSkillDto> Skills { get; set; } = new();
    }

    public class TeamSkillsDto
    {
        public string EmployeeId { get; set; } = "";
        public string EmployeeName { get; set; } = "";
        public List<EmpSkillDto> Skills { get; set; } = new();
    }

    public class Feedback360TaskDto
    {
        public string Id { get; set; } = "";
        public string SubjectName { get; set; } = "";
        public string Relationship { get; set; } = "";
    }

    public class Feedback360ResultDto
    {
        public bool HasEmployee { get; set; }
        public int Submitted { get; set; }
        /// <summary>Results are shown only once at least this many reviewers have answered, so nobody can be identified.</summary>
        public int MinResponses { get; set; } = 3;
        public bool Enough { get; set; }
        public decimal? Average { get; set; }
        public List<KeyValuePair<string, decimal>> ByRelationship { get; set; } = new();
        public List<string> Strengths { get; set; } = new();
        public List<string> Improvements { get; set; } = new();
    }

    public class Feedback360AdminRowDto
    {
        public string Id { get; set; } = "";
        public string Subject { get; set; } = "";
        public string Reviewer { get; set; } = "";
        public string Relationship { get; set; } = "";
        public bool IsSubmitted { get; set; }
        public int? Rating { get; set; }
    }

    public class EmployeeOptionDto
    {
        public string Id { get; set; } = "";
        public string Name { get; set; } = "";
    }

    public class BatchOptionDto
    {
        public string Id { get; set; } = "";
        public string Code { get; set; } = "";
        public string Name { get; set; } = "";
        public string Program { get; set; } = "";
        public DateTime StartDate { get; set; }
        public DateTime EndDate { get; set; }
        public string Status { get; set; } = "";
        public int Capacity { get; set; }
        public int Taken { get; set; }
        public string? MyStatus { get; set; }
    }

    public class NominationDto
    {
        public string Id { get; set; } = "";
        public string BatchId { get; set; } = "";
        public string BatchName { get; set; } = "";
        public DateTime StartDate { get; set; }
        public DateTime EndDate { get; set; }
        public string EmployeeId { get; set; } = "";
        public string EmployeeName { get; set; } = "";
        public string Status { get; set; } = "";
        public string RaisedBy { get; set; } = "";
        public string? Remarks { get; set; }
        public string? DecisionRemarks { get; set; }
    }

    public class PerformanceAccessDto
    {
        public bool HasEmployee { get; set; }
        public bool IsManager { get; set; }
        public bool IsHr { get; set; }
    }
}
