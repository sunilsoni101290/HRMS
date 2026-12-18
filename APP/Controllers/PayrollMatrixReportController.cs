using APP.Attributes;
using APP.Excel;
using APP.Helpers;
using APP.Models;
using APP.Models.DTOs;
using APP.Services.Interfaces;
using Application.DTOs.Payroll;
using ClosedXML.Excel;
using Domain.Helper;
using Microsoft.AspNetCore.Mvc;
using Newtonsoft.Json.Linq;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;
using System.Globalization;

namespace APP.Controllers
{
    public class PayrollMatrixVm
    {
        public PayrollMatrixLookups Lookups { get; set; } = new();
        public bool CanExport { get; set; }
        public bool CanPrint { get; set; }
        public string? Error { get; set; }
    }

    /// <summary>Employee-wise CTC &amp; Salary Component Matrix: filters, on-screen matrix (JSON from the API), Excel, PDF and Print.</summary>
    [JwtAuthorize]
    public class PayrollMatrixReportController : Controller
    {
        private const string Feature = AppFeatureConstants.PAYROLL_MATRIX;
        private readonly IApiService _api;
        private readonly IPermissionContext _perm;

        public PayrollMatrixReportController(IApiService api, IPermissionContext perm) { _api = api; _perm = perm; }

        [HttpGet, PermissionAuthorize(Feature, Actions.View)]
        public async Task<IActionResult> Index()
        {
            var vm = new PayrollMatrixVm
            {
                CanExport = await _perm.CanAsync(Feature, Actions.Export),
                CanPrint = await _perm.CanAsync(Feature, Actions.Print)
            };
            try { vm.Lookups = await _api.GetAsync<PayrollMatrixLookups>("payroll-matrix/lookups") ?? new PayrollMatrixLookups(); }
            catch (Exception ex) { vm.Error = ApiMessage(ex); }
            return View(vm);
        }

        /// <summary>JSON for the on-screen matrix (paged).</summary>
        [HttpGet, PermissionAuthorize(Feature, Actions.View)]
        public Task<IActionResult> Data(PayrollMatrixFilter filter) => Proxy("payroll-matrix" + Qs(filter));

        /// <summary>JSON with every filtered row, used by Print.</summary>
        [HttpGet, PermissionAuthorize(Feature, Actions.Print)]
        public Task<IActionResult> PrintData(PayrollMatrixFilter filter) => Proxy("payroll-matrix/export" + Qs(filter));

        [HttpGet, PermissionAuthorize(Feature, Actions.Export)]
        public async Task<IActionResult> ExportExcel(PayrollMatrixFilter filter, string? view)
        {
            try
            {
                var r = await _api.GetAsync<PayrollMatrixResult>("payroll-matrix/export" + Qs(filter)) ?? new PayrollMatrixResult();
                return File(BuildWorkbook(r, view, Describe(filter, view)), "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", FileName(r, "xlsx"));
            }
            catch (Exception ex) { TempData["GlobalError"] = ApiMessage(ex); return RedirectToAction(nameof(Index)); }
        }

        [HttpGet, PermissionAuthorize(Feature, Actions.Export)]
        public async Task<IActionResult> ExportPdf(PayrollMatrixFilter filter, string? view)
        {
            try
            {
                var r = await _api.GetAsync<PayrollMatrixResult>("payroll-matrix/export" + Qs(filter)) ?? new PayrollMatrixResult();
                return File(BuildPdf(r, view, Describe(filter, view)), "application/pdf", FileName(r, "pdf"));
            }
            catch (Exception ex) { TempData["GlobalError"] = ApiMessage(ex); return RedirectToAction(nameof(Index)); }
        }

        // ------------------------------------------------------------------ helpers ------------------------------------------------------------------

        private async Task<IActionResult> Proxy(string url)
        {
            try
            {
                var r = await _api.GetAsync<JObject>(url);
                return Content((r ?? new JObject()).ToString(), "application/json");
            }
            catch (ApiException ae) when (ae.StatusCode == 403) { return StatusCode(403, new { message = "You do not have access to the selected branch or employees." }); }
            catch (ApiException ae) when (ae.StatusCode == 401) { return StatusCode(401, new { message = "Session expired." }); }
            catch (UnauthorizedAccessException) { return StatusCode(401, new { message = "Session expired." }); }
            catch (Exception ex) { return StatusCode(502, new { message = ApiMessage(ex) }); }
        }

        private static string Qs(PayrollMatrixFilter f)
        {
            var parts = new List<string>();
            void A(string k, object? v)
            {
                if (v == null) return;
                var s = v is DateTime d ? d.ToString("yyyy-MM-dd") : Convert.ToString(v, CultureInfo.InvariantCulture);
                if (!string.IsNullOrWhiteSpace(s)) parts.Add($"{k}={Uri.EscapeDataString(s)}");
            }
            A("Period", f.Period); A("BranchIds", f.BranchIds); A("DepartmentId", f.DepartmentId); A("DesignationId", f.DesignationId); A("EmployeeId", f.EmployeeId);
            A("SalaryTemplateId", f.SalaryTemplateId); A("PolicyId", f.PolicyId); A("EmploymentStatus", f.EmploymentStatus);
            A("Page", f.Page); A("PageSize", f.PageSize);
            return parts.Count == 0 ? "" : "?" + string.Join("&", parts);
        }

        private static string ApiMessage(Exception ex)
        {
            if (ex is ApiException api && !string.IsNullOrWhiteSpace(api.ResponseContent))
            {
                try { var j = JObject.Parse(api.ResponseContent); var m = (string?)(j["message"] ?? j["Message"]); if (!string.IsNullOrWhiteSpace(m)) return m!; } catch { }
            }
            return ex.Message;
        }

        private static string FileName(PayrollMatrixResult r, string ext) => $"Employee_CTC_Salary_Matrix_{r.Period:MMM-yyyy}.{ext}";

        private static string Describe(PayrollMatrixFilter f, string? view)
        {
            var p = new List<string> { "View: " + (string.IsNullOrWhiteSpace(view) ? "Monthly" : char.ToUpper(view[0]) + view[1..].ToLower()) };
            if (!string.IsNullOrEmpty(f.EmploymentStatus)) p.Add("Status: " + f.EmploymentStatus);
            if (!string.IsNullOrEmpty(f.BranchIds)) p.Add("Branch filter applied");
            if (!string.IsNullOrEmpty(f.DepartmentId)) p.Add("Department filter applied");
            if (!string.IsNullOrEmpty(f.DesignationId)) p.Add("Designation filter applied");
            if (!string.IsNullOrEmpty(f.EmployeeId)) p.Add("Employee filter applied");
            if (!string.IsNullOrEmpty(f.SalaryTemplateId)) p.Add("Salary structure filter applied");
            if (!string.IsNullOrEmpty(f.PolicyId)) p.Add("CTC policy filter applied");
            return string.Join("  |  ", p);
        }

        // ------------------------------------------------------------------ column plan shared by Excel and PDF ------------------------------------------------------------------

        private sealed class Leaf { public string Title = ""; public string? Sub; public Func<PayrollMatrixRow, decimal?> Get = _ => null; }
        private sealed class Item { public string Title = ""; public List<Leaf> Leaves = new(); }
        private sealed class GroupPlan { public string Title = ""; public string Fill = ""; public string Soft = ""; public List<Item> Items = new(); public int Span => Items.Sum(i => i.Leaves.Count); }

        private static PayrollMatrixAmount? Amt(PayrollMatrixRow r, string key)
        {
            foreach (var a in r.Amounts) if (string.Equals(a.Key, key, StringComparison.OrdinalIgnoreCase)) return a.Value;
            return null;
        }

        private static Item MakeItem(string name, string mode, Func<PayrollMatrixRow, PayrollMatrixAmount?> get)
        {
            var it = new Item { Title = name };
            if (mode != "annual") it.Leaves.Add(new Leaf { Title = name, Sub = mode == "both" ? "Monthly" : null, Get = r => get(r)?.Monthly });
            if (mode != "monthly") it.Leaves.Add(new Leaf { Title = name, Sub = mode == "both" ? "Annual" : null, Get = r => get(r)?.Annual });
            return it;
        }

        private static (string mode, List<GroupPlan> groups) BuildPlan(PayrollMatrixResult r, string? view)
        {
            var mode = (view ?? "monthly").Trim().ToLowerInvariant();
            if (mode != "annual" && mode != "both") mode = "monthly";

            GroupPlan G(string title, string fill, string soft, string group, string totalTitle, Func<PayrollMatrixRow, PayrollMatrixAmount?> total)
            {
                var gp = new GroupPlan { Title = title, Fill = fill, Soft = soft };
                foreach (var c in r.Columns.Where(cc => cc.Group == group)) { var k = c.Key; gp.Items.Add(MakeItem(c.Name, mode, row => Amt(row, k))); }
                gp.Items.Add(MakeItem(totalTitle, mode, total));
                return gp;
            }

            var groups = new List<GroupPlan>
            {
                G("Earnings (A)", "#CFEED6", "#F1FAF3", "Earning", "Total Earnings (A)", x => x.HasStructure ? new PayrollMatrixAmount { Monthly = x.TotalEarnings, Annual = x.AnnualEarnings } : null),
                G("Employee Deductions (B)", "#FFD9BD", "#FFF6EE", "Deduction", "Employee Deductions (B)", x => x.HasStructure ? new PayrollMatrixAmount { Monthly = x.EmployeeDeductions, Annual = x.AnnualDeductions } : null),
                G("Employer Cost - Inside CTC (C)", "#DCCFF5", "#F7F3FD", "Employer", "Employer Contributions (C)", x => x.HasStructure ? new PayrollMatrixAmount { Monthly = x.EmployerContributions, Annual = x.AnnualEmployer } : null)
            };
            var sum = new GroupPlan { Title = "CTC Summary", Fill = "#CFE0F5", Soft = "#EEF4FB" };
            sum.Items.Add(MakeItem("Net Salary (A - B)", mode, x => x.HasStructure ? new PayrollMatrixAmount { Monthly = x.NetSalary, Annual = x.AnnualNet } : null));
            sum.Items.Add(MakeItem("Total CTC (A + C)", mode, x => x.HasStructure ? new PayrollMatrixAmount { Monthly = x.TotalCtc, Annual = x.AnnualCtc } : null));
            sum.Items.Add(new Item { Title = "Annual CTC", Leaves = { new Leaf { Title = "Annual CTC", Get = x => x.HasStructure ? x.AnnualCtc : (decimal?)null } } });
            groups.Add(sum);
            return (mode, groups);
        }

        private static readonly string[] InfoHeaders = { "Sr. No.", "Employee Code", "Employee Name", "Department", "Designation", "Branch", "Date of Joining" };

        // ------------------------------------------------------------------ Excel ------------------------------------------------------------------

        private static byte[] BuildWorkbook(PayrollMatrixResult r, string? view, string filters)
        {
            var (mode, groups) = BuildPlan(r, view);
            using var wb = new XLWorkbook();
            var ws = wb.AddWorksheet("CTC Salary Matrix");

            int info = InfoHeaders.Length;
            int headRows = mode == "both" ? 3 : 2;
            int top = 5;                                  // first header row
            int lastHead = top + headRows - 1;
            int firstData = lastHead + 1;

            ws.Cell(1, 1).Value = "Employee-wise CTC & Salary Component Matrix";
            ws.Cell(1, 1).Style.Font.Bold = true; ws.Cell(1, 1).Style.Font.FontSize = 15;
            ws.Cell(2, 1).Value = $"Salary period: {r.Period:MMMM yyyy}   (structure effective on {r.AsOf:dd-MMM-yyyy})   |   Amounts in INR";
            ws.Cell(3, 1).Value = filters;
            ws.Cell(4, 1).Value = $"Generated on {r.GeneratedOn:dd-MMM-yyyy HH:mm}   |   {r.TotalEmployees} employee(s), {r.EmployeesWithStructure} with a salary structure";
            ws.Range(2, 1, 4, 1).Style.Font.FontColor = XLColor.FromHtml("#44536B");

            void Head(IXLRange rg, string fill)
            {
                if (rg.RowCount() > 1 || rg.ColumnCount() > 1) rg.Merge();
                rg.Style.Font.Bold = true; rg.Style.Fill.BackgroundColor = XLColor.FromHtml(fill);
                rg.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center; rg.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
                rg.Style.Alignment.WrapText = true; rg.Style.Border.OutsideBorder = XLBorderStyleValues.Thin;
            }

            // fixed employee columns (merged over every header row)
            for (int i = 0; i < info; i++) { ws.Cell(top, i + 1).Value = InfoHeaders[i]; Head(ws.Range(top, i + 1, lastHead, i + 1), "#E3E9F3"); }

            // grouped headers
            var leaves = new List<(Leaf Leaf, GroupPlan Group)>();
            int col = info + 1;
            foreach (var g in groups)
            {
                if (g.Span == 0) continue;
                bool banner = g.Title != "CTC Summary";
                int gStart = col;
                foreach (var it in g.Items)
                {
                    int span = it.Leaves.Count;
                    int hr = banner ? top + 1 : top;               // component-name row
                    if (mode == "both")
                    {
                        // name over the Monthly / Annual pair; the summary columns have no banner so their name spans two rows
                        ws.Cell(hr, col).Value = it.Title; Head(ws.Range(hr, col, top + 1, col + span - 1), g.Fill);
                        for (int k = 0; k < span; k++) { ws.Cell(top + 2, col + k).Value = it.Leaves[k].Sub; Head(ws.Range(top + 2, col + k, top + 2, col + k), g.Fill); }
                    }
                    else
                    {
                        ws.Cell(hr, col).Value = it.Title;
                        Head(ws.Range(hr, col, lastHead, col + span - 1), g.Fill);
                    }
                    foreach (var l in it.Leaves) leaves.Add((l, g));
                    col += span;
                }
                if (banner)
                {
                    ws.Cell(top, gStart).Value = g.Title;
                    Head(ws.Range(top, gStart, top, col - 1), g.Fill);
                }
            }
            int lastCol = col - 1;
            ws.Row(top).Height = 22;

            // body
            int row = firstData, n = 0;
            foreach (var x in r.Rows)
            {
                n++;
                ws.Cell(row, 1).Value = n;
                ws.Cell(row, 2).Value = x.EmployeeCode; ws.Cell(row, 3).Value = x.EmployeeName; ws.Cell(row, 4).Value = x.Department ?? "";
                ws.Cell(row, 5).Value = x.Designation ?? ""; ws.Cell(row, 6).Value = x.Branch ?? "";
                if (x.DateOfJoining.HasValue) { ws.Cell(row, 7).Value = x.DateOfJoining.Value; ws.Cell(row, 7).Style.DateFormat.Format = "dd-mmm-yyyy"; }
                for (int i = 0; i < leaves.Count; i++)
                {
                    var c = ws.Cell(row, info + 1 + i);
                    var v = leaves[i].Leaf.Get(x);
                    if (v.HasValue) { c.Value = (double)v.Value; c.Style.NumberFormat.Format = ExcelStyler.RupeeFormat; }
                    else { c.Value = "-"; c.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Right; c.Style.Font.FontColor = XLColor.FromHtml("#99A3B5"); }
                    c.Style.Fill.BackgroundColor = XLColor.FromHtml(leaves[i].Group.Soft);
                }
                row++;
            }
            int lastData = row - 1;

            // grand total (formulas so the sheet reconciles on its own)
            ws.Cell(row, 1).Value = $"Grand Total ({r.EmployeesWithStructure} employees)";
            ws.Range(row, 1, row, info).Merge();
            for (int i = 0; i < leaves.Count; i++)
            {
                var c = ws.Cell(row, info + 1 + i);
                if (lastData >= firstData)
                {
                    var letter = ws.Column(info + 1 + i).ColumnLetter();
                    c.FormulaA1 = $"SUM({letter}{firstData}:{letter}{lastData})";
                }
                else c.Value = 0;
                c.Style.NumberFormat.Format = ExcelStyler.RupeeFormat;
            }
            var tr = ws.Range(row, 1, row, lastCol);
            tr.Style.Font.Bold = true; tr.Style.Fill.BackgroundColor = XLColor.FromHtml("#DDE8F7");
            tr.Style.Border.TopBorder = XLBorderStyleValues.Medium; tr.Style.Border.BottomBorder = XLBorderStyleValues.Double;

            foreach (var w in r.Warnings) { row += 2; ws.Cell(row, 1).Value = "Note: " + w; ws.Cell(row, 1).Style.Font.Italic = true; }
            ws.Cell(row + 1, 1).Value = "Note: '-' = component not applicable / not assigned to the employee; 0.00 = applicable but nil. Annual = monthly x 12, except employer cost taken from a stored CTC-policy calculation.";
            ws.Cell(row + 1, 1).Style.Font.Italic = true;

            // layout
            ws.Column(1).Width = 7; ws.Column(2).Width = 14; ws.Column(3).Width = 26; ws.Column(4).Width = 18; ws.Column(5).Width = 20;
            ws.Column(6).Width = 16; ws.Column(7).Width = 14;
            for (int c = info + 1; c <= lastCol; c++) ws.Column(c).Width = 15;
            ws.Range(firstData, info + 1, lastData + 1, lastCol).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Right;
            ws.SheetView.Freeze(lastHead, 3);                       // headers + Sr / Code / Name stay visible
            ws.PageSetup.PageOrientation = XLPageOrientation.Landscape;
            ws.PageSetup.PaperSize = XLPaperSize.A3Paper;
            ws.PageSetup.FitToPages(1, 0);
            ws.PageSetup.SetRowsToRepeatAtTop(top, lastHead);
            ws.PageSetup.SetColumnsToRepeatAtLeft(1, 3);
            ws.PageSetup.Footer.Center.AddText("Page ", XLHFOccurrence.AllPages);
            ws.PageSetup.Footer.Center.AddText(XLHFPredefinedText.PageNumber, XLHFOccurrence.AllPages);

            using var ms = new MemoryStream();
            wb.SaveAs(ms);
            return ms.ToArray();
        }

        // ------------------------------------------------------------------ PDF ------------------------------------------------------------------

        private static byte[] BuildPdf(PayrollMatrixResult r, string? view, string filters)
        {
            QuestPDF.Settings.License = LicenseType.Community;
            var (mode, groups) = BuildPlan(r, view);
            var leaves = groups.SelectMany(g => g.Items.SelectMany(i => i.Leaves.Select(l => (Leaf: l, Group: g)))).ToList();
            const int info = 4;                                                  // Sr, Code, Name, Department/Designation
            int headRows = mode == "both" ? 3 : 2;
            float fs = leaves.Count > 40 ? 5.5f : leaves.Count > 24 ? 6.5f : 7.5f;

            static IContainer Cell(IContainer c, string fill, bool bold = false)
                => c.Border(0.4f).BorderColor("#7F8FA9").Background(fill).PaddingVertical(2).PaddingHorizontal(2);

            var bytes = Document.Create(doc =>
            {
                doc.Page(p =>
                {
                    p.Size(PageSizes.A3.Landscape());
                    p.Margin(18);
                    p.DefaultTextStyle(s => s.FontSize(fs));
                    p.Header().Column(h =>
                    {
                        h.Item().Text("Employee-wise CTC & Salary Component Matrix").Bold().FontSize(14);
                        h.Item().Text($"Salary period: {r.Period:MMMM yyyy}  |  {filters}").FontSize(8);
                        h.Item().PaddingBottom(5).Text($"Generated on {r.GeneratedOn:dd-MMM-yyyy HH:mm}  |  Amounts in Indian Rupees (INR)  |  {r.TotalEmployees} employee(s)").FontSize(8);
                    });
                    p.Content().Table(t =>
                    {
                        t.ColumnsDefinition(cd =>
                        {
                            cd.ConstantColumn(22); cd.ConstantColumn(46); cd.RelativeColumn(2.6f); cd.RelativeColumn(2.4f);
                            foreach (var _ in leaves) cd.RelativeColumn(1.35f);
                        });

                        t.Header(h =>
                        {
                            string[] ih = { "#", "Emp Code", "Employee Name", "Department / Designation" };
                            for (int i = 0; i < info; i++)
                                h.Cell().Row(1).Column((uint)(i + 1)).RowSpan((uint)headRows).Element(e => Cell(e, "#E3E9F3")).AlignCenter().AlignMiddle().Text(ih[i]).Bold();
                            uint col = info + 1;
                            foreach (var g in groups)
                            {
                                if (g.Span == 0) continue;
                                bool banner = g.Title != "CTC Summary";
                                uint gStart = col;
                                foreach (var it in g.Items)
                                {
                                    uint span = (uint)it.Leaves.Count;
                                    uint hr = banner ? 2u : 1u;
                                    if (mode == "both")
                                    {
                                        h.Cell().Row(hr).Column(col).ColumnSpan(span).RowSpan(banner ? 1u : 2u).Element(e => Cell(e, g.Fill)).AlignCenter().AlignMiddle().Text(it.Title).Bold();
                                        for (uint k = 0; k < span; k++)
                                            h.Cell().Row(3).Column(col + k).Element(e => Cell(e, g.Fill)).AlignCenter().Text(it.Leaves[(int)k].Sub ?? "");
                                    }
                                    else h.Cell().Row(hr).Column(col).ColumnSpan(span).RowSpan((uint)headRows - hr + 1).Element(e => Cell(e, g.Fill)).AlignCenter().AlignMiddle().Text(it.Title).Bold();
                                    col += span;
                                }
                                if (banner) h.Cell().Row(1).Column(gStart).ColumnSpan(col - gStart).Element(e => Cell(e, g.Fill)).AlignCenter().Text(g.Title).Bold();
                            }
                        });

                        int n = 0;
                        foreach (var x in r.Rows)
                        {
                            n++;
                            t.Cell().Element(e => Cell(e, "#FFFFFF")).AlignCenter().Text(n.ToString());
                            t.Cell().Element(e => Cell(e, "#FFFFFF")).Text(x.EmployeeCode);
                            t.Cell().Element(e => Cell(e, "#FFFFFF")).Text(x.EmployeeName);
                            t.Cell().Element(e => Cell(e, "#FFFFFF")).Text($"{x.Department} {(string.IsNullOrEmpty(x.Designation) ? "" : "/ " + x.Designation)}".Trim());
                            foreach (var (leaf, grp) in leaves)
                            {
                                var v = leaf.Get(x);
                                t.Cell().Element(e => Cell(e, grp.Soft)).AlignRight().Text(v.HasValue ? v.Value.ToString("N2", new CultureInfo("en-IN")) : "-");
                            }
                        }
                        if (r.Rows.Count > 0)
                        {
                            t.Cell().ColumnSpan(info).Element(e => Cell(e, "#DDE8F7")).AlignRight().Text($"Grand Total ({r.EmployeesWithStructure} employees)").Bold();
                            foreach (var (leaf, _) in leaves)
                            {
                                var v = leaf.Get(r.Totals);
                                t.Cell().Element(e => Cell(e, "#DDE8F7")).AlignRight().Text(v.HasValue ? v.Value.ToString("N2", new CultureInfo("en-IN")) : "-").Bold();
                            }
                        }
                    });
                    p.Footer().Column(f =>
                    {
                        foreach (var w in r.Warnings.Take(2)) f.Item().Text("Note: " + w).FontSize(6.5f).Italic();
                        f.Item().Text("'-' = not applicable / not assigned; 0.00 = applicable but nil.").FontSize(6.5f).Italic();
                        f.Item().AlignCenter().Text(x => { x.Span("Page "); x.CurrentPageNumber(); x.Span(" of "); x.TotalPages(); });
                    });
                });
            }).GeneratePdf();
            return bytes;
        }
    }
}
