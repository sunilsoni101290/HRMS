using System;
using System.Collections.Generic;

namespace Application.DTOs.Training
{
    // ------------------------------------------------------------------ programs
    public class ProgramQuery
    {
        public string? Search { get; set; }
        public string? CategoryId { get; set; }
        public string? Status { get; set; }
        public int Page { get; set; } = 1;
        public int PageSize { get; set; } = 25;
    }

    public class ProgramDto
    {
        public string? Id { get; set; }
        public string? Code { get; set; }
        public string? Name { get; set; }
        public string? TrainingCategoryId { get; set; }
        public string? TrainingCategoryName { get; set; }
        public string? TrainingTypeId { get; set; }
        public string? TrainingTypeName { get; set; }
        public string? Description { get; set; }
        public string? Objectives { get; set; }
        public int DurationDays { get; set; }
        public decimal TotalHours { get; set; }
        public decimal? PassPercentage { get; set; }
        public decimal? MinAttendancePercentage { get; set; }
        public bool RequirePractical { get; set; }
        public string? Status { get; set; } = "Active";
        public List<string> SkillIds { get; set; } = new();
        public List<TrainingLookupItem> Skills { get; set; } = new();
        public int BatchCount { get; set; }
    }

    public class ProgramListItem
    {
        public string Id { get; set; } = "";
        public string Code { get; set; } = "";
        public string Name { get; set; } = "";
        public string? CategoryName { get; set; }
        public string? TypeName { get; set; }
        public int DurationDays { get; set; }
        public decimal TotalHours { get; set; }
        public decimal? PassPercentage { get; set; }
        public int BatchCount { get; set; }
        public string Status { get; set; } = "";
    }

    public class ProgramSummary { public int Total { get; set; } public int Active { get; set; } public int Draft { get; set; } public int Retired { get; set; } }
    public class ProgramListResult : TrainingPagedResult<ProgramListItem> { public ProgramSummary Summary { get; set; } = new(); }

    // ------------------------------------------------------------------ batches
    public class BatchQuery
    {
        public string? Search { get; set; }
        public string? ProgramId { get; set; }
        public string? BranchId { get; set; }
        public string? TrainerId { get; set; }
        public string? Status { get; set; }
        public DateTime? From { get; set; }
        public DateTime? To { get; set; }
        public int Page { get; set; } = 1;
        public int PageSize { get; set; } = 25;
    }

    public class BatchDto
    {
        public string? Id { get; set; }
        public string? Code { get; set; }
        public string? Name { get; set; }
        public string? TrainingProgramId { get; set; }
        public string? ProgramName { get; set; }
        public string? BranchId { get; set; }
        public string? BranchName { get; set; }
        public string? TrainingLocationId { get; set; }
        public string? LocationName { get; set; }
        public string? TrainerId { get; set; }
        public string? TrainerName { get; set; }
        public DateTime? StartDate { get; set; }
        public DateTime? EndDate { get; set; }
        public int Capacity { get; set; }
        public int EnrolledCount { get; set; }
        public string? Status { get; set; } = "Planned";
        public string? Remarks { get; set; }
        public List<BatchTraineeDto> Trainees { get; set; } = new();
        public List<SessionListItem> Sessions { get; set; } = new();
    }

    public class BatchTraineeDto
    {
        public string TraineeId { get; set; } = "";
        public string TraineeCode { get; set; } = "";
        public string FullName { get; set; } = "";
        public string? Mobile { get; set; }
        public string? TraineeStatus { get; set; }
        public DateTime EnrolledOn { get; set; }
        public string Status { get; set; } = "";
        public DateTime? RemovedOn { get; set; }
        public string? Remarks { get; set; }
    }

    public class BatchListItem
    {
        public string Id { get; set; } = "";
        public string Code { get; set; } = "";
        public string Name { get; set; } = "";
        public string? ProgramName { get; set; }
        public string? BranchName { get; set; }
        public string? TrainerName { get; set; }
        public string? LocationName { get; set; }
        public DateTime StartDate { get; set; }
        public DateTime EndDate { get; set; }
        public int Capacity { get; set; }
        public int EnrolledCount { get; set; }
        public string Status { get; set; } = "";
    }

    public class BatchSummary { public int Total { get; set; } public int Planned { get; set; } public int Ongoing { get; set; } public int Completed { get; set; } public int Cancelled { get; set; } }
    public class BatchListResult : TrainingPagedResult<BatchListItem> { public BatchSummary Summary { get; set; } = new(); }

    public class BatchStatusRequest { public string? Status { get; set; } public string? Remarks { get; set; } }
    public class BatchEnrollRequest { public List<string> TraineeIds { get; set; } = new(); }
    public class BatchRemoveTraineeRequest { public string? Remarks { get; set; } }

    /// <summary>Trainees that can still be enrolled into a batch (search + paging for the picker).</summary>
    public class EligibleTraineeItem
    {
        public string Id { get; set; } = "";
        public string TraineeCode { get; set; } = "";
        public string FullName { get; set; } = "";
        public string? Mobile { get; set; }
        public string? CategoryName { get; set; }
        public string Status { get; set; } = "";
    }

    // ------------------------------------------------------------------ sessions
    public class SessionQuery
    {
        public string? Search { get; set; }
        public string? BatchId { get; set; }
        public string? TrainerId { get; set; }
        public string? LocationId { get; set; }
        public string? BranchId { get; set; }
        public string? Status { get; set; }
        public DateTime? From { get; set; }
        public DateTime? To { get; set; }
        public int Page { get; set; } = 1;
        public int PageSize { get; set; } = 25;
    }

    public class SessionDto
    {
        public string? Id { get; set; }
        public string? Code { get; set; }
        public string? TrainingBatchId { get; set; }
        public string? BatchCode { get; set; }
        public string? BatchName { get; set; }
        public string? Title { get; set; }
        public string? Topic { get; set; }
        public DateTime? SessionDate { get; set; }
        /// <summary>HH:mm - plain strings keep model binding independent of TimeSpan formats.</summary>
        public string? StartTime { get; set; }
        public string? EndTime { get; set; }
        public string? TrainerId { get; set; }
        public string? TrainerName { get; set; }
        public string? TrainingLocationId { get; set; }
        public string? LocationName { get; set; }
        public string? Status { get; set; } = "Scheduled";
        public string? Remarks { get; set; }
        public int EnrolledCount { get; set; }
    }

    public class SessionListItem
    {
        public string Id { get; set; } = "";
        public string Code { get; set; } = "";
        public string BatchId { get; set; } = "";
        public string? BatchCode { get; set; }
        public string? BatchName { get; set; }
        public string Title { get; set; } = "";
        public DateTime SessionDate { get; set; }
        public string StartTime { get; set; } = "";
        public string EndTime { get; set; } = "";
        public string? TrainerName { get; set; }
        public string? LocationName { get; set; }
        public string Status { get; set; } = "";
    }

    public class SessionSummary { public int Total { get; set; } public int Scheduled { get; set; } public int Completed { get; set; } public int Cancelled { get; set; } public int Today { get; set; } }
    public class SessionListResult : TrainingPagedResult<SessionListItem> { public SessionSummary Summary { get; set; } = new(); }
    public class SessionStatusRequest { public string? Status { get; set; } public string? Remarks { get; set; } }

    /// <summary>Dropdown data for the planning screens.</summary>
    public class PlanningLookups
    {
        public List<TrainingLookupItem> Programs { get; set; } = new();
        public List<TrainingLookupItem> Skills { get; set; } = new();
        public List<TrainingLookupItem> Batches { get; set; } = new();
    }
}
