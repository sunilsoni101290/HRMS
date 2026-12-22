using System;
using System.Collections.Generic;

namespace Application.DTOs.Training
{
    public class LearningAttendanceSummary
    {
        public int Total { get; set; }
        public int Present { get; set; }
        public int Late { get; set; }
        public int Excused { get; set; }
        public int Absent { get; set; }
        public int NotMarked { get; set; }
        /// <summary>(Present + Late) / (Present + Late + Absent); excused and unmarked sessions are not counted. Null when nothing is countable yet.</summary>
        public decimal? Percent { get; set; }
    }

    public class LearningBatchItem
    {
        public string BatchId { get; set; } = "";
        public string Code { get; set; } = "";
        public string Name { get; set; } = "";
        public string ProgramId { get; set; } = "";
        public string ProgramName { get; set; } = "";
        public string Status { get; set; } = "";
        public DateTime StartDate { get; set; }
        public DateTime EndDate { get; set; }
        public string? Trainer { get; set; }
        public string? Location { get; set; }
        public int TotalSessions { get; set; }
        public int CompletedSessions { get; set; }
        public int ProgressPercent { get; set; }
        public decimal? AttendancePercent { get; set; }
    }

    public class LearningSessionItem
    {
        public string SessionId { get; set; } = "";
        public string BatchId { get; set; } = "";
        public string BatchName { get; set; } = "";
        public string ProgramName { get; set; } = "";
        public string Code { get; set; } = "";
        public string Title { get; set; } = "";
        public string? Topic { get; set; }
        public DateTime Date { get; set; }
        public TimeSpan StartTime { get; set; }
        public TimeSpan EndTime { get; set; }
        public string? Trainer { get; set; }
        public string? Location { get; set; }
        public string Status { get; set; } = "";
        /// <summary>Present / Late / Absent / Excused, or null when HR has not marked it.</summary>
        public string? AttendanceStatus { get; set; }
        public string? AttendanceRemarks { get; set; }
        public bool CorrectionPending { get; set; }
        public bool CanRequestCorrection { get; set; }
    }

    public class LearningBatchDetailDto
    {
        public LearningBatchItem Batch { get; set; } = new();
        public List<LearningSessionItem> Sessions { get; set; } = new();
        public LearningAttendanceSummary Attendance { get; set; } = new();
    }

    public class LearningCalendarDto
    {
        public int Year { get; set; }
        public int Month { get; set; }
        public List<LearningSessionItem> Sessions { get; set; } = new();
    }

    public class LearningAttendancePageDto
    {
        public DateTime From { get; set; }
        public DateTime To { get; set; }
        public int CorrectionWindowDays { get; set; }
        public LearningAttendanceSummary Summary { get; set; } = new();
        public List<LearningSessionItem> Rows { get; set; } = new();
        public List<LearningBatchItem> Batches { get; set; } = new();
        public List<AttendanceCorrectionItem> Corrections { get; set; } = new();
    }

    public class AttendanceCorrectionCreate
    {
        public string SessionId { get; set; } = "";
        public string RequestedStatus { get; set; } = "Present";
        public string Reason { get; set; } = "";
    }

    public class AttendanceCorrectionItem
    {
        public string Id { get; set; } = "";
        public string TraineeId { get; set; } = "";
        public string TraineeCode { get; set; } = "";
        public string TraineeName { get; set; } = "";
        public string? Branch { get; set; }
        public string SessionId { get; set; } = "";
        public string SessionTitle { get; set; } = "";
        public DateTime SessionDate { get; set; }
        public string BatchCode { get; set; } = "";
        public string ProgramName { get; set; } = "";
        public string CurrentStatus { get; set; } = "";
        public string RequestedStatus { get; set; } = "";
        public string Reason { get; set; } = "";
        public DateTime RequestedOn { get; set; }
        public string Status { get; set; } = "";
        public DateTime? DecidedOn { get; set; }
        public string? DecisionRemarks { get; set; }
    }
}
