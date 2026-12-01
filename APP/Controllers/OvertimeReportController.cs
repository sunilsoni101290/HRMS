using APP.Attributes;
using APP.Models;
using APP.Services.Interfaces;
using Application.DTOs.Overtime;
using Microsoft.AspNetCore.Mvc;
using System.Text;

namespace APP.Controllers
{
    // Daily OT report, Weekly OT report and Payroll OT summary. All figures
    // come from the API's single OvertimeCalculationService.
    [JwtAuthorize]
    public class OvertimeReportController : OvertimeControllerBase
    {
        public OvertimeReportController(IApiService apiService) : base(apiService) { }

        [HttpGet]
        public async Task<IActionResult> Index(string tab = "daily", DateTime? fromDate = null, DateTime? toDate = null,
            string? departmentId = null, string? search = null)
        {
            var today = DateTime.Today;
            var rangeFrom = (fromDate ?? new DateTime(today.Year, today.Month, 1)).Date;
            var to = (toDate ?? today).Date;
            tab = tab is "weekly" or "payroll" ? tab : "daily";

            var vm = new OvertimeReportViewModel
            {
                Tab = tab, FromDate = rangeFrom, ToDate = to, DepartmentId = departmentId, Search = search,
                IsAdmin = _isAdmin, Departments = await DepartmentsAsync(departmentId)
            };

            try
            {
                var q = BuildFilter(departmentId, search);
                if (tab == "daily")
                    vm.Daily = await _apiService.GetAsync<List<OvertimeDailyDto>>(
                        $"overtimereport/daily?fromDate={rangeFrom:yyyy-MM-dd}&toDate={to:yyyy-MM-dd}{q}") ?? new();
                else if (tab == "weekly")
                    vm.Weekly = await _apiService.GetAsync<List<OvertimeWeeklyDto>>(
                        $"overtimereport/weekly?date={rangeFrom:yyyy-MM-dd}{q}") ?? new();
                else
                    vm.Payroll = await _apiService.GetAsync<List<OvertimePayrollEntryDto>>(
                        $"overtimerequest/payroll-entries?fromDate={rangeFrom:yyyy-MM-dd}&toDate={to:yyyy-MM-dd}") ?? new();
            }
            catch (Exception ex) { TempData["GlobalError"] = GetErrorMessage(ex.Message); }

            return View(vm);
        }

        private static string BuildFilter(string? dept, string? search)
        {
            var s = "";
            if (!string.IsNullOrWhiteSpace(dept)) s += $"&departmentId={Uri.EscapeDataString(dept)}";
            if (!string.IsNullOrWhiteSpace(search)) s += $"&search={Uri.EscapeDataString(search)}";
            return s;
        }

        // CSV export of whichever tab is being viewed.
        [HttpGet]
        public async Task<IActionResult> Export(string tab = "daily", DateTime? fromDate = null, DateTime? toDate = null,
            string? departmentId = null, string? search = null)
        {
            var result = await Index(tab, fromDate, toDate, departmentId, search) as ViewResult;
            if (result?.Model is not OvertimeReportViewModel vm) return RedirectToAction(nameof(Index));

            static string Q(object? v) => "\"" + (v?.ToString() ?? "").Replace("\"", "\"\"") + "\"";
            var sb = new StringBuilder();
            if (vm.Tab == "daily")
            {
                sb.AppendLine("Date,Employee Code,Employee,Department,Shift,Day Type,First In,Last Out,Scheduled Hrs,Unpaid Break Hrs,Actual Worked Hrs,Daily OT Candidate,Requested OT,Approved OT,Pending OT,Payable OT,Unapproved Excess,Note");
                foreach (var d in vm.Daily)
                    sb.AppendLine(string.Join(",", Q(d.Date.ToString("yyyy-MM-dd")), Q(d.EmployeeCode), Q(d.EmployeeName), Q(d.DepartmentName), Q(d.ShiftName), Q(d.DayTypeName),
                        Q(d.FirstIn?.ToString("HH:mm")), Q(d.LastOut?.ToString("HH:mm")), d.ScheduledWorkingHours, d.UnpaidBreakHours, d.ActualWorkedHours,
                        d.DailyOtCandidateHours, d.RequestedOtHours, d.ApprovedOtHours, d.PendingOtHours, d.PayableOtHours, d.UnapprovedExcessHours, Q(d.Note)));
            }
            else if (vm.Tab == "weekly")
            {
                sb.AppendLine("Employee Code,Employee,Department,Week Start,Week End,Scheduled Hrs,Actual Worked Hrs,Weekly Standard,Weekly OT Excess,Daily OT Candidate,Requested OT,Approved OT,Actual OT,Payable OT,Pending OT,Reconciliation");
                foreach (var w in vm.Weekly)
                    sb.AppendLine(string.Join(",", Q(w.EmployeeCode), Q(w.EmployeeName), Q(w.DepartmentName), Q(w.WeekStartDate.ToString("yyyy-MM-dd")), Q(w.WeekEndDate.ToString("yyyy-MM-dd")),
                        w.ScheduledWorkingHours, w.ActualWorkedHours, w.WeeklyStandardHours, w.WeeklyOtExcess, w.DailyOtCandidate, w.RequestedOt, w.ApprovedOt, w.ActualOt, w.PayableOt, w.PendingOt, Q(w.ReconciliationNote)));
            }
            else
            {
                sb.AppendLine("Request No,Employee Code,Employee,OT Date,Day Type,Payable Hrs,Multiplier");
                foreach (var p in vm.Payroll)
                    sb.AppendLine(string.Join(",", Q(p.RequestNo), Q(p.EmployeeCode), Q(p.EmployeeName), Q(p.OtDate.ToString("yyyy-MM-dd")), Q(p.DayTypeName), p.PayableHours, p.Multiplier?.ToString() ?? "not configured"));
            }
            return File(Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(sb.ToString())).ToArray(), "text/csv",
                $"OT_{vm.Tab}_{DateTime.Now:yyyyMMdd_HHmm}.csv");
        }
    }
}
