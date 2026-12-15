using System.Globalization;

namespace Application.DTOs.StatutoryReports
{
    /// <summary>Column data types a report column can have. The UI/Excel/PDF renderers format by this type (Rupee / dd-MMM-yyyy).</summary>
    public static class ReportColumnType
    {
        public const string Text = "text";
        public const string Money = "money";      // Indian Rupee
        public const string Number = "number";    // plain number (days, years, counts)
        public const string Date = "date";        // dd-MMM-yyyy
        public const string Percent = "percent";
    }

    public class StatutoryReportFilter
    {
        public string? CompanyId { get; set; }
        public string? BranchId { get; set; }
        public string? DepartmentId { get; set; }
        public string? DesignationId { get; set; }
        public string? EmployeeId { get; set; }
        /// <summary>Domain.Enums.EnumExtensions.EmploymentType as int (employee category), null = all.</summary>
        public int? EmploymentType { get; set; }
        /// <summary>All | Active | Left</summary>
        public string? EmploymentStatus { get; set; }
        /// <summary>Payroll month (1-12). With Year = one month; Year only = full calendar year.</summary>
        public int? Year { get; set; }
        public int? Month { get; set; }
        public string? FinancialYearId { get; set; }
        public DateTime? FromDate { get; set; }
        public DateTime? ToDate { get; set; }
        /// <summary>Gratuity "as on" date (default today).</summary>
        public DateTime? AsOnDate { get; set; }
        /// <summary>Gratuity what-if separation reason: Resignation | Retirement | Death | Disablement | Termination.</summary>
        public string? SeparationReason { get; set; }
        /// <summary>Retirement age used by the retirement report (default 60).</summary>
        public int? RetirementAge { get; set; }
        /// <summary>Statutory category filter (e.g. PF / ESI / PT / LWF) for combined reports.</summary>
        public string? StatutoryCategory { get; set; }
        /// <summary>Detail (default) | Summary | Department</summary>
        public string? View { get; set; }
        public int Page { get; set; } = 1;
        public int PageSize { get; set; } = 100;
    }

    public class ReportColumn
    {
        public string Header { get; set; } = "";
        public string Type { get; set; } = ReportColumnType.Text;
        /// <summary>Show a grand total for this column.</summary>
        public bool Total { get; set; }
    }

    public class ReportTable
    {
        public string ReportKey { get; set; } = "";
        public string Title { get; set; } = "";
        public string Category { get; set; } = "";
        public string PeriodText { get; set; } = "";
        public List<ReportColumn> Columns { get; set; } = new();
        /// <summary>Rows of the requested page (all rows when exporting). One value per column, same order.</summary>
        public List<List<object?>> Rows { get; set; } = new();
        /// <summary>Grand totals over ALL filtered rows (not just this page), aligned to Columns (null where no total).</summary>
        public List<object?> Totals { get; set; } = new();
        public int TotalRows { get; set; }
        public int Page { get; set; } = 1;
        public int PageSize { get; set; } = 100;
        public List<string> Notes { get; set; } = new();
        public DateTime GeneratedOn { get; set; } = DateTime.Now;
        /// <summary>Index of the Department column when the report supports department-wise grouping (-1 = none).</summary>
        public int DepartmentColumn { get; set; } = -1;
    }

    public class StatutoryReportInfo
    {
        public string Key { get; set; } = "";
        public string Title { get; set; } = "";
        public string Category { get; set; } = "";
        public string Description { get; set; } = "";
        public bool Available { get; set; } = true;
        /// <summary>Which filters are relevant: period | asOn | employee | reason</summary>
        public string Filters { get; set; } = "period";
    }

    public class StatutoryDashboardDto
    {
        public string PeriodText { get; set; } = "";
        public int TotalEmployees { get; set; }
        public int PfEligibleEmployees { get; set; }
        public int EsiEligibleEmployees { get; set; }
        public decimal EmployeePf { get; set; }
        public decimal EmployerPf { get; set; }          // EPF + EPS + EDLI + admin
        public decimal EmployeeEsi { get; set; }
        public decimal EmployerEsi { get; set; }
        public decimal TotalEsi => EmployeeEsi + EmployerEsi;
        public decimal EstimatedGratuityLiability { get; set; }
        public decimal MonthlyTds { get; set; }
        public decimal AnnualTaxLiability { get; set; }
        public decimal TotalEmployerLiability { get; set; }
        public List<string> Warnings { get; set; } = new();
    }

    /// <summary>Converts the loosely typed cell values (Newtonsoft/System.Text.Json after a round trip) back to usable types.</summary>
    public static class ReportCell
    {
        public static decimal ToDecimal(object? v)
        {
            if (v == null) return 0m;
            if (v is decimal d) return d;
            return decimal.TryParse(Convert.ToString(v, CultureInfo.InvariantCulture), NumberStyles.Any, CultureInfo.InvariantCulture, out var r) ? r : 0m;
        }

        public static DateTime? ToDate(object? v)
        {
            if (v == null) return null;
            if (v is DateTime dt) return dt;
            var s = Convert.ToString(v, CultureInfo.InvariantCulture);
            if (string.IsNullOrWhiteSpace(s)) return null;
            return DateTime.TryParse(s, CultureInfo.InvariantCulture, DateTimeStyles.None, out var r) ? r : null;
        }

        public static string ToText(object? v) => v == null ? "" : Convert.ToString(v, CultureInfo.InvariantCulture) ?? "";

        /// <summary>Display text: Rupee (Indian grouping) / dd-MMM-yyyy / plain.</summary>
        public static string Format(object? v, string type)
        {
            if (v == null) return "";
            switch (type)
            {
                case ReportColumnType.Money:
                    return ToDecimal(v).ToString("#,##,##0.00;-#,##,##0.00", new CultureInfo("en-IN"));
                case ReportColumnType.Number:
                    return ToDecimal(v).ToString("#,##0.##", CultureInfo.InvariantCulture);
                case ReportColumnType.Percent:
                    return ToDecimal(v).ToString("0.##", CultureInfo.InvariantCulture) + "%";
                case ReportColumnType.Date:
                    var d = ToDate(v);
                    return d.HasValue ? d.Value.ToString("dd-MMM-yyyy", CultureInfo.InvariantCulture) : "";
                default:
                    return ToText(v);
            }
        }
    }
}
