using System;
using System.Collections.Generic;

namespace Application.DTOs.Training
{
    // ------------------------------------------------------------------ dashboard
    public class DashChartPoint { public string Label { get; set; } = ""; public decimal Value { get; set; } public decimal Value2 { get; set; } }
    public class DashRow { public string Title { get; set; } = ""; public string? Sub { get; set; } public string? Meta { get; set; } public DateTime? On { get; set; } public string? Link { get; set; } }

    public class TrainingDashboardDto
    {
        public DateTime GeneratedOn { get; set; }
        public int TotalTrainees { get; set; }
        public int ActiveTrainees { get; set; }
        public int CompletedTrainees { get; set; }
        public int DiscontinuedTrainees { get; set; }
        public int TotalPrograms { get; set; }
        public int ActiveBatches { get; set; }
        public int UpcomingBatches { get; set; }
        public int PendingAssessments { get; set; }
        public int CertificatesPending { get; set; }
        /// <summary>Null when the caller has no stipend permission (stipend data is restricted).</summary>
        public decimal? MonthlyStipendExpense { get; set; }
        public bool StipendVisible { get; set; }

        public List<DashChartPoint> MonthlyStats { get; set; } = new();       // Value = registered, Value2 = completed
        public List<DashChartPoint> DepartmentWise { get; set; } = new();
        public List<DashChartPoint> BatchProgress { get; set; } = new();      // Value = % sessions completed
        public List<DashChartPoint> CompletionRate { get; set; } = new();     // by outcome
        public List<DashChartPoint> Attendance { get; set; } = new();         // by status
        public List<DashChartPoint> PassFail { get; set; } = new();
        public List<DashChartPoint> Expense { get; set; } = new();            // last months, empty without stipend permission

        public List<DashRow> TodaySessions { get; set; } = new();
        public List<DashRow> UpcomingTraining { get; set; } = new();
        public List<DashRow> RecentTrainees { get; set; } = new();
        public List<DashRow> PendingApprovals { get; set; } = new();
        public List<DashRow> PendingAssessmentRows { get; set; } = new();
        public List<DashRow> CertificatesToIssue { get; set; } = new();
    }

    // ------------------------------------------------------------------ reports
    public class ReportQuery
    {
        public string? Type { get; set; }
        public DateTime? From { get; set; }
        public DateTime? To { get; set; }
        public string? BranchId { get; set; }
        public string? DepartmentId { get; set; }
        public string? ProgramId { get; set; }
        public string? BatchId { get; set; }
        public string? Status { get; set; }
    }

    public class ReportTypeItem { public string Key { get; set; } = ""; public string Name { get; set; } = ""; public bool Restricted { get; set; } }

    public class ReportLookups
    {
        public List<ReportTypeItem> Types { get; set; } = new();
        public List<TrainingLookupItem> Branches { get; set; } = new();
        public List<TrainingLookupItem> Departments { get; set; } = new();
        public List<TrainingLookupItem> Programs { get; set; } = new();
        public List<TrainingLookupItem> Batches { get; set; } = new();
    }

    public class ReportResult
    {
        public string Key { get; set; } = "";
        public string Title { get; set; } = "";
        public List<string> Columns { get; set; } = new();
        public List<List<string>> Rows { get; set; } = new();
        public bool Truncated { get; set; }
        public DateTime GeneratedOn { get; set; }
    }
}
