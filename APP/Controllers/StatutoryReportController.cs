using APP.Attributes;
using APP.Excel;
using APP.Helpers;
using APP.Models.DTOs;
using APP.Services.Interfaces;
using Application.DTOs.StatutoryReports;
using ClosedXML.Excel;
using Domain.Helper;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;
using System.Globalization;
using static Domain.Enums.EnumExtensions;

namespace APP.Controllers
{
    public class StatutoryReportRunVm
    {
        public StatutoryReportInfo Info { get; set; } = new();
        public ReportTable Table { get; set; } = new();
        public StatutoryReportFilter Filter { get; set; } = new();
        public bool CanExport { get; set; }
    }

    /// <summary>Employee Statutory &amp; Taxation Reports: Report Center, filters, on-screen report, Excel, PDF, Print and the Statutory Dashboard.</summary>
    [JwtAuthorize]
    public class StatutoryReportController : Controller
    {
        private const string Feature = AppFeatureConstants.STATUTORY_REPORTS;
        private readonly IApiService _api;
        private readonly IPermissionContext _perm;

        public StatutoryReportController(IApiService api, IPermissionContext perm) { _api = api; _perm = perm; }

        // ------------------------------------------------------------------ Report Center ------------------------------------------------------------------

        [HttpGet, PermissionAuthorize(Feature, Actions.View)]
        public async Task<IActionResult> Index()
        {
            try { return View(await _api.GetAsync<List<StatutoryReportInfo>>("statutory-reports/catalog") ?? new()); }
            catch (Exception ex) { ViewBag.Error = ApiMessage(ex); return View(new List<StatutoryReportInfo>()); }
        }

        [HttpGet, PermissionAuthorize(Feature, Actions.View)]
        public async Task<IActionResult> Run(string reportKey, StatutoryReportFilter filter)
        {
            filter ??= new StatutoryReportFilter();
            var vm = new StatutoryReportRunVm { Filter = filter, CanExport = await _perm.CanAsync(Feature, Actions.Export) };
            await BindFilterListsAsync(filter);
            try
            {
                var catalog = await _api.GetAsync<List<StatutoryReportInfo>>("statutory-reports/catalog") ?? new();
                vm.Info = catalog.FirstOrDefault(c => c.Key == reportKey) ?? new StatutoryReportInfo { Key = reportKey, Title = reportKey };
                if (!vm.Info.Available) { ViewBag.Error = "This report is planned for the next phase and is not available yet."; return View(vm); }
                vm.Table = await _api.GetAsync<ReportTable>($"statutory-reports/run/{Uri.EscapeDataString(reportKey)}{Qs(filter)}") ?? new ReportTable();
            }
            catch (Exception ex) { ViewBag.Error = ApiMessage(ex); }
            return View(vm);
        }

        // ------------------------------------------------------------------ outputs ------------------------------------------------------------------

        [HttpGet, PermissionAuthorize(Feature, Actions.Print)]
        public async Task<IActionResult> Print(string reportKey, StatutoryReportFilter filter)
        {
            var table = await GetExportTableAsync(reportKey, filter);
            return View(table);
        }

        [HttpGet, PermissionAuthorize(Feature, Actions.Export)]
        public async Task<IActionResult> ExportExcel(string reportKey, StatutoryReportFilter filter)
        {
            try
            {
                var table = await GetExportTableAsync(reportKey, filter);
                return File(BuildWorkbook(table), "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", FileName(table, "xlsx"));
            }
            catch (Exception ex) { TempData["GlobalError"] = ApiMessage(ex); return RedirectToAction(nameof(Run), new { reportKey }); }
        }

        [HttpGet, PermissionAuthorize(Feature, Actions.Export)]
        public async Task<IActionResult> ExportPdf(string reportKey, StatutoryReportFilter filter)
        {
            try
            {
                var table = await GetExportTableAsync(reportKey, filter);
                return File(BuildPdf(table), "application/pdf", FileName(table, "pdf"));
            }
            catch (Exception ex) { TempData["GlobalError"] = ApiMessage(ex); return RedirectToAction(nameof(Run), new { reportKey }); }
        }

        // ------------------------------------------------------------------ Dashboard ------------------------------------------------------------------

        [HttpGet, PermissionAuthorize(AppFeatureConstants.STATUTORY_DASHBOARD, Actions.View)]
        public async Task<IActionResult> Dashboard(StatutoryReportFilter filter)
        {
            filter ??= new StatutoryReportFilter();
            await BindFilterListsAsync(filter);
            ViewBag.Filter = filter;
            try { return View(await _api.GetAsync<StatutoryDashboardDto>("statutory-reports/dashboard" + Qs(filter)) ?? new StatutoryDashboardDto()); }
            catch (Exception ex) { ViewBag.Error = ApiMessage(ex); return View(new StatutoryDashboardDto()); }
        }

        // ------------------------------------------------------------------ helpers ------------------------------------------------------------------

        private async Task<ReportTable> GetExportTableAsync(string reportKey, StatutoryReportFilter filter)
            => await _api.GetAsync<ReportTable>($"statutory-reports/export/{Uri.EscapeDataString(reportKey)}{Qs(filter ?? new StatutoryReportFilter())}") ?? new ReportTable();

        private static string Qs(StatutoryReportFilter f)
        {
            var parts = new List<string>();
            void A(string k, object? v)
            {
                if (v == null) return;
                var s = v is DateTime d ? d.ToString("yyyy-MM-dd") : Convert.ToString(v, CultureInfo.InvariantCulture);
                if (!string.IsNullOrWhiteSpace(s)) parts.Add($"{k}={Uri.EscapeDataString(s)}");
            }
            A("CompanyId", f.CompanyId); A("BranchId", f.BranchId); A("DepartmentId", f.DepartmentId); A("DesignationId", f.DesignationId); A("EmployeeId", f.EmployeeId);
            A("EmploymentType", f.EmploymentType); A("EmploymentStatus", f.EmploymentStatus); A("Year", f.Year); A("Month", f.Month); A("FinancialYearId", f.FinancialYearId);
            A("FromDate", f.FromDate); A("ToDate", f.ToDate); A("AsOnDate", f.AsOnDate); A("SeparationReason", f.SeparationReason); A("RetirementAge", f.RetirementAge);
            A("StatutoryCategory", f.StatutoryCategory); A("View", f.View); A("Page", f.Page); A("PageSize", f.PageSize);
            return parts.Count == 0 ? "" : "?" + string.Join("&", parts);
        }

        private static string ApiMessage(Exception ex)
        {
            if (ex is ApiException api && !string.IsNullOrWhiteSpace(api.ResponseContent))
            {
                try
                {
                    using var doc = System.Text.Json.JsonDocument.Parse(api.ResponseContent);
                    if (doc.RootElement.TryGetProperty("message", out var m) || doc.RootElement.TryGetProperty("Message", out m)) return m.GetString() ?? ex.Message;
                }
                catch { }
            }
            return ex.Message;
        }

        private static string FileName(ReportTable t, string ext)
        {
            var name = new string((t.Title ?? "Report").Where(c => char.IsLetterOrDigit(c) || c == ' ' || c == '-').ToArray()).Trim().Replace(' ', '_');
            return $"{(string.IsNullOrEmpty(name) ? "Report" : name)}_{DateTime.Now:yyyyMMdd_HHmm}.{ext}";
        }

        private async Task BindFilterListsAsync(StatutoryReportFilter f)
        {
            async Task<SelectList> L(string url, string? selected)
            {
                try { return new SelectList(await _api.GetAsync<List<DropdownDto>>(url) ?? new List<DropdownDto>(), "Value", "Text", selected); }
                catch { return new SelectList(new List<DropdownDto>(), "Value", "Text"); }
            }
            ViewBag.CompanyList = await L("dropdown/company", f.CompanyId);
            ViewBag.DesignationList = await L("dropdown/designation", f.DesignationId);
            try
            {
                var years = await _api.GetAsync<List<FinancialYearDto>>("financialyear") ?? new();
                ViewBag.FinancialYearList = new SelectList(years.OrderByDescending(x => x.StartDate).Select(x => new { Value = x.Id, Text = x.Name }).ToList(), "Value", "Text", f.FinancialYearId);
            }
            catch { ViewBag.FinancialYearList = new SelectList(new List<DropdownDto>(), "Value", "Text"); }
            ViewBag.EmploymentTypeList = new SelectList(Enum.GetValues<EmploymentType>().Where(x => x != EmploymentType.Unknown)
                .Select(x => new { Value = (int)x, Text = x.ToString() }).ToList(), "Value", "Text", f.EmploymentType);
        }

        // ------------------------------------------------------------------ Excel ------------------------------------------------------------------

        private static byte[] BuildWorkbook(ReportTable t)
        {
            using var wb = new XLWorkbook();
            var ws = wb.Worksheets.Add(ExcelStyler.SafeSheetName(t.Title, "Report"));
            const int headerRow = 5;
            ws.Cell(1, 1).Value = t.Title; ws.Cell(1, 1).Style.Font.Bold = true; ws.Cell(1, 1).Style.Font.FontSize = 14; ws.Cell(1, 1).Style.Font.FontColor = ExcelStyler.HeaderTextColor;
            ws.Cell(2, 1).Value = t.Category + (string.IsNullOrWhiteSpace(t.PeriodText) ? "" : "  |  " + t.PeriodText);
            ws.Cell(3, 1).Value = "Generated on " + t.GeneratedOn.ToString("dd-MMM-yyyy HH:mm", CultureInfo.InvariantCulture) + "  |  Amounts in Indian Rupees";

            var cols = t.Columns;
            for (var c = 0; c < cols.Count; c++) ws.Cell(headerRow, c + 1).Value = cols[c].Header;

            var r = headerRow + 1;
            foreach (var row in t.Rows)
            {
                for (var c = 0; c < cols.Count && c < row.Count; c++)
                {
                    var cell = ws.Cell(r, c + 1); var v = row[c];
                    switch (cols[c].Type)
                    {
                        case ReportColumnType.Money: cell.Value = (double)ReportCell.ToDecimal(v); cell.Style.NumberFormat.Format = ExcelStyler.RupeeFormat; break;
                        case ReportColumnType.Number: cell.Value = (double)ReportCell.ToDecimal(v); cell.Style.NumberFormat.Format = "#,##0.##"; break;
                        case ReportColumnType.Percent: cell.Value = (double)ReportCell.ToDecimal(v); cell.Style.NumberFormat.Format = "0.##\"%\""; break;
                        case ReportColumnType.Date:
                            var d = ReportCell.ToDate(v);
                            if (d.HasValue) { cell.Value = d.Value; cell.Style.DateFormat.Format = ExcelStyler.DateFormat; cell.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center; }
                            break;
                        default: cell.Value = ReportCell.ToText(v); break;
                    }
                }
                r++;
            }
            var lastData = r - 1;
            ExcelStyler.FinalizeSheet(ws, headerRow, cols.Count, Math.Max(headerRow, lastData));

            if (cols.Any(c => c.Total) && lastData >= headerRow + 1)
            {
                ws.Cell(r, 1).Value = "Grand Total";
                for (var c = 0; c < cols.Count; c++)
                {
                    if (!cols[c].Total) continue;
                    var letter = ws.Column(c + 1).ColumnLetter();
                    var cell = ws.Cell(r, c + 1);
                    cell.FormulaA1 = $"SUM({letter}{headerRow + 1}:{letter}{lastData})";
                    cell.Style.NumberFormat.Format = cols[c].Type == ReportColumnType.Money ? ExcelStyler.RupeeFormat : "#,##0.##";
                }
                var range = ws.Range(r, 1, r, cols.Count);
                range.Style.Font.Bold = true;
                range.Style.Border.TopBorder = XLBorderStyleValues.Thin;
                range.Style.Fill.BackgroundColor = XLColor.FromHtml("#F2F5FA");
                r++;
            }
            r++;
            foreach (var n in t.Notes) { ws.Cell(r, 1).Value = "Note: " + n; ws.Cell(r, 1).Style.Font.Italic = true; r++; }

            using var ms = new MemoryStream();
            wb.SaveAs(ms);
            return ms.ToArray();
        }

        // ------------------------------------------------------------------ PDF ------------------------------------------------------------------

        private static byte[] BuildPdf(ReportTable t)
        {
            QuestPDF.Settings.License = LicenseType.Community;
            var cols = t.Columns;
            var size = cols.Count > 14 ? PageSizes.A3.Landscape() : PageSizes.A4.Landscape();

            static IContainer Cell(IContainer c, bool header, bool total = false)
            {
                var x = c.Border(0.5f).BorderColor("#7F8FA9").PaddingVertical(3).PaddingHorizontal(4);
                if (header) x = x.Background("#DCE6F4");
                else if (total) x = x.Background("#F2F5FA");
                return x;
            }

            var bytes = Document.Create(doc =>
            {
                doc.Page(p =>
                {
                    p.Size(size);
                    p.Margin(20);
                    p.DefaultTextStyle(s => s.FontSize(cols.Count > 14 ? 7 : 8));
                    p.Header().Column(h =>
                    {
                        h.Item().Text(t.Title).Bold().FontSize(14);
                        h.Item().Text($"{t.Category}{(string.IsNullOrWhiteSpace(t.PeriodText) ? "" : "  |  " + t.PeriodText)}").FontSize(9);
                        h.Item().PaddingBottom(6).Text($"Generated on {t.GeneratedOn:dd-MMM-yyyy HH:mm}  |  Amounts in Indian Rupees (INR)").FontSize(8);
                    });
                    p.Content().Table(table =>
                    {
                        table.ColumnsDefinition(cd => { foreach (var _ in cols) cd.RelativeColumn(); });
                        table.Header(h => { foreach (var c in cols) h.Cell().Element(e => Cell(e, true)).AlignCenter().Text(c.Header).Bold(); });
                        foreach (var row in t.Rows)
                            for (var i = 0; i < cols.Count; i++)
                            {
                                var text = ReportCell.Format(i < row.Count ? row[i] : null, cols[i].Type);
                                var cell = table.Cell().Element(e => Cell(e, false));
                                if (cols[i].Type is ReportColumnType.Money or ReportColumnType.Number or ReportColumnType.Percent) cell.AlignRight().Text(text);
                                else cell.Text(text);
                            }
                        if (cols.Any(c => c.Total) && t.Rows.Count > 0)
                            for (var i = 0; i < cols.Count; i++)
                            {
                                var text = i == 0 ? "Grand Total" : cols[i].Total && i < t.Totals.Count ? ReportCell.Format(t.Totals[i], cols[i].Type) : "";
                                var cell = table.Cell().Element(e => Cell(e, false, true));
                                if (cols[i].Total) cell.AlignRight().Text(text).Bold(); else cell.Text(text).Bold();
                            }
                    });
                    p.Footer().Column(f =>
                    {
                        foreach (var n in t.Notes.Take(4)) f.Item().Text("Note: " + n).FontSize(7).Italic();
                        f.Item().AlignCenter().Text(x => { x.Span("Page "); x.CurrentPageNumber(); x.Span(" of "); x.TotalPages(); });
                    });
                });
            }).GeneratePdf();
            return bytes;
        }
    }
}
