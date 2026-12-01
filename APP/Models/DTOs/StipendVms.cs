using Application.DTOs.Payroll;

namespace APP.Models.DTOs
{
    /// <summary>Create + Edit share one editor view.</summary>
    public class StipendEditorVm
    {
        public StipendStructureDto S { get; set; } = new();
        public bool IsEdit { get; set; }
        /// <summary>True when the structure is approved/inactive: saving creates a new draft version instead of overwriting it.</summary>
        public bool CreatesRevision { get; set; }
    }

    public class StipendIndexVm
    {
        public StipendListResult Result { get; set; } = new();
        public StipendListQuery Query { get; set; } = new();
    }
}

namespace APP.Models.DTOs
{
    public class StipendAssignmentIndexVm
    {
        public Application.DTOs.Payroll.StipendAssignmentListResult Result { get; set; } = new();
        public Application.DTOs.Payroll.StipendAssignmentQuery Query { get; set; } = new();
    }

    public class StipendAssignmentFormVm
    {
        public Application.DTOs.Payroll.StipendAssignmentDto A { get; set; } = new();
        public List<Application.DTOs.Payroll.StipendStructureOptionDto> Structures { get; set; } = new();
        public bool CanOverride { get; set; }
        /// <summary>Set for Revise / Edit.</summary>
        public Application.DTOs.Payroll.StipendAssignmentDto? Current { get; set; }
        public List<Application.DTOs.Payroll.StipendBankOptionDto> Banks { get; set; } = new();
    }
}

namespace APP.Models.DTOs
{
    public class StipendProcessingIndexVm
    {
        public Application.DTOs.Payroll.StipendProcessingListResult Result { get; set; } = new();
        public Application.DTOs.Payroll.StipendProcessingQuery Query { get; set; } = new();
    }
}

namespace APP.Models.DTOs
{
    public class StipendPayslipPageVm
    {
        public string? EmployeeId { get; set; }
        public string? EmployeeLabel { get; set; }
        public string Period { get; set; } = "";
        public Application.DTOs.Payroll.StipendPayslipDto? Payslip { get; set; }
    }
}
