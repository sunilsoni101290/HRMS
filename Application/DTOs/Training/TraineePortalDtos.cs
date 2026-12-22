using System;
using System.Collections.Generic;

namespace Application.DTOs.Training
{
    // ---------------------------------------------------------------- portal (the trainee's own data only)
    public class TraineePortalDashboardDto
    {
        public TraineePortalProfileDto Profile { get; set; } = new();
        public TraineePortalKpiDto Kpis { get; set; } = new();
        public List<TraineePortalTrainingDto> ActiveTrainings { get; set; } = new();
        public List<TraineePortalSessionDto> TodaySessions { get; set; } = new();
        public List<TraineePortalSessionDto> UpcomingSessions { get; set; } = new();
        public List<DateTime> SessionDates { get; set; } = new();
        public TraineePortalAttendanceDto Attendance { get; set; } = new();
        public List<TraineePortalAssessmentDto> PendingAssessments { get; set; } = new();
        public List<TraineePortalMaterialDto> RecentMaterials { get; set; } = new();
        public TraineePortalStipendDto? Stipend { get; set; }
        public int FeedbackPending { get; set; }
        public int PendingAssignments { get; set; }
        public List<TraineePortalPendingAssignmentDto> PendingAssignmentItems { get; set; } = new();
        public int AssignmentsDone { get; set; }
        public int AssignmentsTotal { get; set; }
        public int AssessmentsDone { get; set; }
        public int AssessmentsTotal { get; set; }
    }

    public class TraineePortalPendingAssignmentDto
    {
        public string Id { get; set; } = "";
        public string Title { get; set; } = "";
        public DateTime DueDate { get; set; }
    }

    public class TraineePortalProfileDto
    {
        public string TraineeCode { get; set; } = "";
        public string FullName { get; set; } = "";
        public string Status { get; set; } = "";
        public string? Category { get; set; }
        public string? TrainingType { get; set; }
        public string? Program { get; set; }
        public string? Batch { get; set; }
        public string? Department { get; set; }
        public string? Designation { get; set; }
        public string? Branch { get; set; }
        public string? Trainer { get; set; }
        public string? ReportingManager { get; set; }
        public string? Email { get; set; }
        public string? Mobile { get; set; }
        public DateTime JoiningDate { get; set; }
        public DateTime? TrainingStartDate { get; set; }
        public DateTime? ExpectedEndDate { get; set; }
    }

    public class TraineePortalKpiDto
    {
        public int EnrolledPrograms { get; set; }
        public int ActivePrograms { get; set; }
        public int CompletedPrograms { get; set; }
        /// <summary>Null when no attendance has been marked yet.</summary>
        public decimal? AttendancePercent { get; set; }
        public int PendingAssessments { get; set; }
        public int CertificatesEarned { get; set; }
    }

    public class TraineePortalTrainingDto
    {
        public string BatchCode { get; set; } = "";
        public string BatchName { get; set; } = "";
        public string ProgramName { get; set; } = "";
        public string Status { get; set; } = "";
        public DateTime StartDate { get; set; }
        public DateTime EndDate { get; set; }
        public int SessionsTotal { get; set; }
        public int SessionsCompleted { get; set; }
        public int SessionsAttended { get; set; }
        /// <summary>Phase 1: completed sessions / planned sessions. Phase 5 replaces this with the configurable completion rules.</summary>
        public int ProgressPercent { get; set; }
    }

    public class TraineePortalSessionDto
    {
        public string Title { get; set; } = "";
        public string? Topic { get; set; }
        public DateTime Date { get; set; }
        public string Start { get; set; } = "";
        public string End { get; set; } = "";
        public string Batch { get; set; } = "";
        public string? Trainer { get; set; }
        public string? Location { get; set; }
        public string Status { get; set; } = "";
    }

    public class TraineePortalAttendanceDto
    {
        public int Total { get; set; }
        public int Present { get; set; }
        public int Late { get; set; }
        public int Absent { get; set; }
        public int Excused { get; set; }
        public decimal? Percent { get; set; }
        public decimal Hours { get; set; }
    }

    public class TraineePortalAssessmentDto
    {
        public string Title { get; set; } = "";
        public string AssessmentType { get; set; } = "";
        public string Batch { get; set; } = "";
        public DateTime Date { get; set; }
        public decimal MaxMarks { get; set; }
        public decimal PassMarks { get; set; }
    }

    public class TraineePortalMaterialDto
    {
        public string Title { get; set; } = "";
        public string MaterialType { get; set; } = "";
        public string Program { get; set; } = "";
        public string? ExternalUrl { get; set; }
        public DateTime UploadedOn { get; set; }
    }

    public class TraineePortalStipendDto
    {
        public string Period { get; set; } = "";
        public decimal PayableDays { get; set; }
        public decimal AbsentDays { get; set; }
        public decimal Gross { get; set; }
        public decimal Deductions { get; set; }
        public decimal Net { get; set; }
        public string RunStatus { get; set; } = "";
        public string PaymentStatus { get; set; } = "";
    }

    // ---------------------------------------------------------------- HR: trainee login management
    public class TraineeAccessQuery
    {
        public string? Search { get; set; }
        public string? Status { get; set; }
    }

    public class TraineeAccessItem
    {
        public string TraineeId { get; set; } = "";
        public string TraineeCode { get; set; } = "";
        public string FullName { get; set; } = "";
        public string? Email { get; set; }
        public string? Mobile { get; set; }
        public string? Branch { get; set; }
        public string TraineeStatus { get; set; } = "";
        public bool HasLogin { get; set; }
        public bool LoginActive { get; set; }
        public string? Username { get; set; }
        public DateTime? LastLogin { get; set; }
        public DateTime? ActivatedOn { get; set; }
        public string? DeactivationReason { get; set; }
    }

    public class TraineeLoginCreateRequest
    {
        public string TraineeId { get; set; } = "";
        public string? Username { get; set; }
        public string Password { get; set; } = "";
    }

    public class TraineeLoginPasswordRequest
    {
        public string TraineeId { get; set; } = "";
        public string Password { get; set; } = "";
    }

    public class TraineeLoginDeactivateRequest
    {
        public string TraineeId { get; set; } = "";
        public string? Reason { get; set; }
    }
}
