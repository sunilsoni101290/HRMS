using System;
using System.Collections.Generic;

namespace Application.DTOs.Payroll
{
    public class StipendPayslipLine { public string Component { get; set; } = ""; public decimal Amount { get; set; } }

    public class StipendPayslipDto
    {
        public string DetailId { get; set; } = "";
        public string PayslipNumber { get; set; } = "";
        public string RunNumber { get; set; } = "";
        public string RunStatus { get; set; } = "";

        public string? CompanyName { get; set; }
        public string? CompanyLogoUrl { get; set; }
        public string? CompanyAddress { get; set; }
        public string? CompanyPhone { get; set; }
        public string? CompanyEmail { get; set; }
        public string? CompanyWebsite { get; set; }

        public string EmployeeId { get; set; } = "";
        public string? EmployeeCode { get; set; }
        public string? EmployeeName { get; set; }
        public string? PhotoUrl { get; set; }
        public string? Department { get; set; }
        public string? Designation { get; set; }
        public string? Location { get; set; }
        public string? Program { get; set; }

        public string PeriodText { get; set; } = "";
        public int PeriodYear { get; set; }
        public int PeriodMonth { get; set; }
        public DateTime PayDate { get; set; }
        public DateTime? StartDate { get; set; }
        public DateTime? EndDate { get; set; }
        public string? StructureName { get; set; }
        public string StructureCode { get; set; } = "";
        public string AssignmentStatus { get; set; } = "";
        public string CalculationText { get; set; } = "";
        public decimal PeriodDays { get; set; }
        public decimal PayableDays { get; set; }

        public List<StipendPayslipLine> Earnings { get; set; } = new();
        public List<StipendPayslipLine> Deductions { get; set; } = new();
        public decimal TotalEarnings { get; set; }
        public decimal TotalDeductions { get; set; }
        public decimal NetAmount { get; set; }
        public string NetInWords { get; set; } = "";
        public List<string> Notes { get; set; } = new();
        public string PaymentMethod { get; set; } = "";
        public string PaymentStatus { get; set; } = "";
    }

    public class StipendPayslipEmailResult { public bool Sent { get; set; } public string Message { get; set; } = ""; }
}
