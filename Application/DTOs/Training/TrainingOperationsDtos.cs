using System;
using System.Collections.Generic;

namespace Application.DTOs.Training
{
    public class OpsLookups
    {
        public List<TrainingLookupItem> Batches { get; set; } = new();
        public List<TrainingLookupItem> Programs { get; set; } = new();
    }

    // ------------------------------------------------------------------ attendance
    public class AttendanceSessionRow
    {
        public string Id { get; set; } = "";
        public string Code { get; set; } = "";
        public string Title { get; set; } = "";
        public DateTime SessionDate { get; set; }
        public string StartTime { get; set; } = "";
        public string EndTime { get; set; } = "";
        public string Status { get; set; } = "";
        public int Marked { get; set; }
        public int Present { get; set; }
    }

    public class AttendanceSummaryRow
    {
        public string TraineeId { get; set; } = "";
        public string TraineeCode { get; set; } = "";
        public string FullName { get; set; } = "";
        public int SessionsHeld { get; set; }
        public int Present { get; set; }
        public int Late { get; set; }
        public int Absent { get; set; }
        public int Excused { get; set; }
        /// <summary>(Present + Late) / (held - excused) x 100; 0 when nothing is countable yet.</summary>
        public decimal Percentage { get; set; }
    }

    public class AttendanceBatchDto
    {
        public string BatchId { get; set; } = "";
        public string BatchCode { get; set; } = "";
        public string BatchName { get; set; } = "";
        public string ProgramName { get; set; } = "";
        public string BatchStatus { get; set; } = "";
        public int Enrolled { get; set; }
        public List<AttendanceSessionRow> Sessions { get; set; } = new();
        public List<AttendanceSummaryRow> Summary { get; set; } = new();
    }

    public class AttendanceRowDto
    {
        public string TraineeId { get; set; } = "";
        public string TraineeCode { get; set; } = "";
        public string FullName { get; set; } = "";
        public string? Status { get; set; }
        public string? Remarks { get; set; }
    }

    public class AttendanceSheetDto
    {
        public string SessionId { get; set; } = "";
        public string SessionCode { get; set; } = "";
        public string Title { get; set; } = "";
        public DateTime SessionDate { get; set; }
        public string StartTime { get; set; } = "";
        public string EndTime { get; set; } = "";
        public string SessionStatus { get; set; } = "";
        public string BatchId { get; set; } = "";
        public string BatchCode { get; set; } = "";
        public string BatchName { get; set; } = "";
        public string BatchStatus { get; set; } = "";
        public bool CanMark { get; set; }
        public string? LockReason { get; set; }
        public List<AttendanceRowDto> Rows { get; set; } = new();
    }

    public class AttendanceSaveRequest { public List<AttendanceRowDto> Rows { get; set; } = new(); }

    // ------------------------------------------------------------------ materials
    public class MaterialQuery
    {
        public string? Search { get; set; }
        public string? ProgramId { get; set; }
        public string? BatchId { get; set; }
        public string? Type { get; set; }
        public int Page { get; set; } = 1;
        public int PageSize { get; set; } = 25;
    }

    public class MaterialDto
    {
        public string? Id { get; set; }
        public string? TrainingProgramId { get; set; }
        public string? ProgramName { get; set; }
        public string? TrainingBatchId { get; set; }
        public string? BatchName { get; set; }
        public string? Title { get; set; }
        public string? MaterialType { get; set; }
        public string? Description { get; set; }
        public string? ExternalUrl { get; set; }
        public string? FileName { get; set; }
        /// <summary>Set by the APP after it stores an upload; returned only by the single-item GET (needed for download).</summary>
        public string? StoredPath { get; set; }
        public string? Extension { get; set; }
        public long FileSize { get; set; }
        public bool HasFile { get; set; }
        public DateTime? UploadedOn { get; set; }
        public string? UploadedBy { get; set; }
    }

    public class MaterialListResult : TrainingPagedResult<MaterialDto> { }

    // ------------------------------------------------------------------ assessments
    public class AssessmentQuery
    {
        public string? Search { get; set; }
        public string? BatchId { get; set; }
        public string? Type { get; set; }
        public string? Status { get; set; }
        public DateTime? From { get; set; }
        public DateTime? To { get; set; }
        public int Page { get; set; } = 1;
        public int PageSize { get; set; } = 25;
    }

    public class AssessmentResultDto
    {
        public string TraineeId { get; set; } = "";
        public string TraineeCode { get; set; } = "";
        public string FullName { get; set; } = "";
        public decimal? MarksObtained { get; set; }
        public bool IsAbsent { get; set; }
        public string Result { get; set; } = "Pending";
        public decimal? Percentage { get; set; }
        public string? Remarks { get; set; }
    }

    /// <summary>Used for the list (Results empty), the detail page (Results = every enrolled trainee) and the save request.</summary>
    public class AssessmentDto
    {
        public string? Id { get; set; }
        public string? Code { get; set; }
        public string? TrainingBatchId { get; set; }
        public string? BatchCode { get; set; }
        public string? BatchName { get; set; }
        public string? BatchStatus { get; set; }
        public string? Title { get; set; }
        public string? AssessmentType { get; set; }
        public DateTime? AssessmentDate { get; set; }
        public decimal MaxMarks { get; set; }
        public decimal PassMarks { get; set; }
        public string? Status { get; set; }
        public string? Remarks { get; set; }
        public int EnrolledCount { get; set; }
        public int EvaluatedCount { get; set; }
        public int PassCount { get; set; }
        public int FailCount { get; set; }
        public int AbsentCount { get; set; }
        public decimal? AveragePercentage { get; set; }
        public List<AssessmentResultDto> Results { get; set; } = new();
    }

    public class AssessmentSummary { public int Total { get; set; } public int Scheduled { get; set; } public int Completed { get; set; } public int Cancelled { get; set; } }
    public class AssessmentListResult : TrainingPagedResult<AssessmentDto> { public AssessmentSummary Summary { get; set; } = new(); }
    public class AssessmentResultsRequest { public List<AssessmentResultDto> Rows { get; set; } = new(); }
    public class AssessmentStatusRequest { public string? Status { get; set; } public string? Remarks { get; set; } }

    // ------------------------------------------------------------------ feedback
    public class FeedbackQuery
    {
        public string? Search { get; set; }
        public string? BatchId { get; set; }
        public int Page { get; set; } = 1;
        public int PageSize { get; set; } = 25;
    }

    public class FeedbackDto
    {
        public string? Id { get; set; }
        public string? TrainingBatchId { get; set; }
        public string? BatchCode { get; set; }
        public string? BatchName { get; set; }
        public string? TraineeId { get; set; }
        public string? TraineeCode { get; set; }
        public string? TraineeName { get; set; }
        public int ContentRating { get; set; }
        public int TrainerRating { get; set; }
        public int FacilityRating { get; set; }
        public int OverallRating { get; set; }
        public bool? WouldRecommend { get; set; }
        public string? Comments { get; set; }
        public DateTime? SubmittedOn { get; set; }
    }

    public class FeedbackSummary
    {
        public int Responses { get; set; }
        public int Enrolled { get; set; }
        public decimal ResponseRate { get; set; }
        public decimal AvgContent { get; set; }
        public decimal AvgTrainer { get; set; }
        public decimal AvgFacility { get; set; }
        public decimal AvgOverall { get; set; }
    }

    public class FeedbackListResult : TrainingPagedResult<FeedbackDto> { public FeedbackSummary Summary { get; set; } = new(); }
}
