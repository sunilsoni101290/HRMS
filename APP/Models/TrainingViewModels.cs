using Application.DTOs.Training;

namespace APP.Models
{
    public class TrainingMasterPageVm
    {
        public string Kind { get; set; } = "";
        public string Title { get; set; } = "";
        public string Subtitle { get; set; } = "";
        public string Icon { get; set; } = "bi bi-tags";
        public bool CanAdd { get; set; }
        public bool CanEdit { get; set; }
        public bool CanDelete { get; set; }
        public bool CanExport { get; set; }
    }

    public class TraineeIndexVm
    {
        public TraineeListResult Result { get; set; } = new();
        public TraineeListQuery Query { get; set; } = new();
        public TrainingLookups Lookups { get; set; } = new();
        /// <summary>True on "Trainee Status Management": same list, but the row action is Change Status.</summary>
        public bool StatusMode { get; set; }
        public bool CanRegister { get; set; }
        public bool CanEdit { get; set; }
        public bool CanDelete { get; set; }
        public bool CanExport { get; set; }
        public bool CanChangeStatus { get; set; }
    }

    public class TraineeFormVm
    {
        public TraineeDto T { get; set; } = new();
        public TrainingLookups Lookups { get; set; } = new();
        public bool IsEdit { get; set; }
        public bool CanUploadDocuments { get; set; }
    }

    public class TraineeProfileVm
    {
        public TraineeDto T { get; set; } = new();
        public List<TraineeHistoryItem> History { get; set; } = new();
        public bool CanEdit { get; set; }
        public bool CanDelete { get; set; }
        public bool CanChangeStatus { get; set; }
        public bool CanViewDocuments { get; set; }
        public bool CanUploadDocuments { get; set; }
        public bool CanDeleteDocuments { get; set; }
    }
}

namespace APP.Models
{
    // ---- Phase 2: planning
    public class ProgramIndexVm
    {
        public ProgramListResult Result { get; set; } = new();
        public ProgramQuery Query { get; set; } = new();
        public TrainingLookups Lookups { get; set; } = new();
        public bool CanAdd { get; set; } public bool CanEdit { get; set; } public bool CanDelete { get; set; } public bool CanExport { get; set; }
    }
    public class ProgramFormVm
    {
        public ProgramDto P { get; set; } = new();
        public TrainingLookups Lookups { get; set; } = new();
        public PlanningLookups Planning { get; set; } = new();
        public bool IsEdit { get; set; }
    }
    public class ProgramDetailVm
    {
        public ProgramDto P { get; set; } = new();
        public List<TraineeHistoryItem> History { get; set; } = new();
        public bool CanEdit { get; set; } public bool CanDelete { get; set; } public bool CanCreateBatch { get; set; }
    }

    public class BatchIndexVm
    {
        public BatchListResult Result { get; set; } = new();
        public BatchQuery Query { get; set; } = new();
        public TrainingLookups Lookups { get; set; } = new();
        public PlanningLookups Planning { get; set; } = new();
        public bool CanAdd { get; set; } public bool CanEdit { get; set; } public bool CanDelete { get; set; } public bool CanExport { get; set; }
    }
    public class BatchFormVm
    {
        public BatchDto B { get; set; } = new();
        public TrainingLookups Lookups { get; set; } = new();
        public PlanningLookups Planning { get; set; } = new();
        public bool IsEdit { get; set; }
    }
    public class BatchDetailVm
    {
        public BatchDto B { get; set; } = new();
        public List<TraineeHistoryItem> History { get; set; } = new();
        public bool CanEdit { get; set; } public bool CanDelete { get; set; } public bool CanAddSession { get; set; } public bool CanViewSessions { get; set; }
    }

    public class ScheduleIndexVm
    {
        public SessionListResult Result { get; set; } = new();
        public SessionQuery Query { get; set; } = new();
        public TrainingLookups Lookups { get; set; } = new();
        public PlanningLookups Planning { get; set; } = new();
        public bool CanAdd { get; set; } public bool CanEdit { get; set; } public bool CanDelete { get; set; } public bool CanExport { get; set; }
    }
    public class ScheduleFormVm
    {
        public SessionDto S { get; set; } = new();
        public TrainingLookups Lookups { get; set; } = new();
        public PlanningLookups Planning { get; set; } = new();
        public bool IsEdit { get; set; }
    }
    public class ScheduleDetailVm
    {
        public SessionDto S { get; set; } = new();
        public List<TraineeHistoryItem> History { get; set; } = new();
        public bool CanEdit { get; set; } public bool CanDelete { get; set; }
    }

    // ---------------------------------------------------------------- Phase 3: operations
    public class AttendanceIndexVm
    {
        public OpsLookups Ops { get; set; } = new();
        public string? BatchId { get; set; }
        public AttendanceBatchDto? Data { get; set; }
        public bool CanMark { get; set; } public bool CanExport { get; set; }
    }
    public class AttendanceMarkVm { public AttendanceSheetDto Sheet { get; set; } = new(); public bool CanEdit { get; set; } }

    public class MaterialIndexVm
    {
        public MaterialListResult Result { get; set; } = new();
        public MaterialQuery Query { get; set; } = new();
        public OpsLookups Ops { get; set; } = new();
        public bool CanAdd { get; set; } public bool CanEdit { get; set; } public bool CanDelete { get; set; }
    }
    public class MaterialFormVm { public MaterialDto M { get; set; } = new(); public OpsLookups Ops { get; set; } = new(); public bool IsEdit { get; set; } }

    public class AssessmentIndexVm
    {
        public AssessmentListResult Result { get; set; } = new();
        public AssessmentQuery Query { get; set; } = new();
        public OpsLookups Ops { get; set; } = new();
        public bool CanAdd { get; set; } public bool CanEdit { get; set; } public bool CanDelete { get; set; } public bool CanExport { get; set; }
    }
    public class AssessmentFormVm { public AssessmentDto A { get; set; } = new(); public OpsLookups Ops { get; set; } = new(); public bool IsEdit { get; set; } }
    public class AssessmentDetailVm
    {
        public AssessmentDto A { get; set; } = new();
        public List<TraineeHistoryItem> History { get; set; } = new();
        public bool CanEdit { get; set; } public bool CanDelete { get; set; }
    }

    public class FeedbackIndexVm
    {
        public FeedbackListResult Result { get; set; } = new();
        public FeedbackQuery Query { get; set; } = new();
        public OpsLookups Ops { get; set; } = new();
        public bool CanAdd { get; set; } public bool CanEdit { get; set; } public bool CanDelete { get; set; } public bool CanExport { get; set; }
    }
    public class FeedbackFormVm
    {
        public FeedbackDto F { get; set; } = new();
        public OpsLookups Ops { get; set; } = new();
        public List<EligibleTraineeItem> Trainees { get; set; } = new();
        public bool IsEdit { get; set; }
    }

    // ---------------------------------------------------------------- Phase 4: trainee stipend
    public class TraineeStipendAssignmentIndexVm
    {
        public StipendAssignmentListResult Result { get; set; } = new();
        public StipendAssignmentQuery Query { get; set; } = new();
        public bool CanAdd { get; set; } public bool CanEdit { get; set; } public bool CanDelete { get; set; } public bool CanExport { get; set; }
    }
    public class TraineeStipendAssignmentFormVm { public StipendAssignmentDto A { get; set; } = new(); public StipendLookups Lookups { get; set; } = new(); public bool IsEdit { get; set; } }

    public class TraineeStipendRunIndexVm
    {
        public StipendRunListResult Result { get; set; } = new();
        public StipendRunQuery Query { get; set; } = new();
        public bool CanAdd { get; set; }
    }
    public class TraineeStipendRunDetailVm
    {
        public StipendRunDto R { get; set; } = new();
        public List<TraineeHistoryItem> History { get; set; } = new();
        public bool CanEdit { get; set; } public bool CanApprove { get; set; }
    }

    // ---------------------------------------------------------------- Phase 5: completion / certification / conversion
    public class TrainingCompletionIndexVm
    {
        public OpsLookups Lookups { get; set; } = new();
        public string? BatchId { get; set; }
        public CompletionBatchDto? Batch { get; set; }
        public bool CanEdit { get; set; } public bool CanApprove { get; set; } public bool CanIssue { get; set; }
    }
    public class TrainingCertificateIndexVm
    {
        public CertificateListResult Result { get; set; } = new();
        public CertificateQuery Query { get; set; } = new();
        public bool CanApprove { get; set; } public bool CanExport { get; set; }
    }
    public class TrainingCertificateVerifyVm { public string? Code { get; set; } public CertificateDto? Cert { get; set; } public bool Searched { get; set; } public string? Message { get; set; } }
    public class TrainingConversionIndexVm
    {
        public ConversionListResult Result { get; set; } = new();
        public ConversionQuery Query { get; set; } = new();
        public bool CanAdd { get; set; } public bool CanApprove { get; set; }
    }
    public class DashTableVm { public string Title { get; set; } = ""; public List<DashRow> Rows { get; set; } = new(); public string Empty { get; set; } = ""; }
    public class TrainingDashboardVm { public TrainingDashboardDto D { get; set; } = new(); }
    public class TrainingReportsVm { public ReportLookups Lookups { get; set; } = new(); public ReportQuery Query { get; set; } = new(); public ReportResult? Result { get; set; } public bool CanExport { get; set; } public string? Error { get; set; } }
    public class TrainingConversionFormVm { public ConversionDto C { get; set; } = new(); public List<EligibleTraineeItem> Trainees { get; set; } = new(); public string? SelectedTraineeId { get; set; } }
}
