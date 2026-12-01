using Application.DTOs.Overtime;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace APP.Models
{
    public class OvertimeIndexViewModel
    {
        public OvertimeRequestListDto List { get; set; } = new();
        public OvertimeWeeklyDto? Week { get; set; }
        public OvertimePolicyDto Policy { get; set; } = new();
        public OvertimeRequestFilterDto Filter { get; set; } = new();
        public SelectList? Departments { get; set; }
        public bool ShowAll { get; set; }
        public bool IsAdmin { get; set; }
        public string? EmployeeLabel { get; set; }
        public string? CurrentEmployeeId { get; set; }
    }

    public class WeeklyHoursViewModel
    {
        public DateTime Date { get; set; }
        public string? DepartmentId { get; set; }
        public string? Search { get; set; }
        public string? EmployeeId { get; set; }
        public bool IsAdmin { get; set; }
        public bool Refreshed { get; set; }
        public List<OvertimeWeeklyDto> Weeks { get; set; } = new();
        public OvertimePolicyDto Policy { get; set; } = new();
        public SelectList? Departments { get; set; }
    }

    public class OvertimeReportViewModel
    {
        public string Tab { get; set; } = "daily";   // daily | weekly | payroll
        public DateTime FromDate { get; set; }
        public DateTime ToDate { get; set; }
        public string? DepartmentId { get; set; }
        public string? Search { get; set; }
        public bool IsAdmin { get; set; }
        public List<OvertimeDailyDto> Daily { get; set; } = new();
        public List<OvertimeWeeklyDto> Weekly { get; set; } = new();
        public List<OvertimePayrollEntryDto> Payroll { get; set; } = new();
        public SelectList? Departments { get; set; }
    }
}
