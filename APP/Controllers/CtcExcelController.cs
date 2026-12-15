using APP.Attributes;
using APP.Excel;
using APP.Helpers;
using APP.Services.Interfaces;
using Application.DTOs.Payroll;
using Domain.Helper;
using Microsoft.AspNetCore.Mvc;
using Newtonsoft.Json.Linq;
using System.Globalization;

namespace APP.Controllers
{
    /// <summary>
    /// Excel side of the Salary Structure Builder: import template, bulk import (row-wise error report), export of current structures
    /// and the monthly/annual breakdown. Every figure is calculated by api/ctc-builder (the server engine); this controller only reads/writes Excel.
    /// </summary>
    [JwtAuthorize]
    public class CtcExcelController : Controller
    {
        private const string Feature = AppFeatureConstants.SALARY_TEMPLATE;
        private const string Xlsx = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";
        private static readonly string[] StdCodes =
        { "BASIC", "HRA", "CONV", "MEDICAL", "SPECIAL", "EPF_EE", "ESI_EE", "LWF_EE", "PT", "EPF_ER", "EPS_ER", "EDLI_ER", "PFADM_ER", "ESI_ER", "LWF_ER", "GRATUITY", "BONUS" };

        private readonly IApiService _api;
        private readonly IExcelEngine _excel;
        private readonly IPermissionContext _perm;
        public CtcExcelController(IApiService api, IExcelEngine excel, IPermissionContext perm) { _api = api; _excel = excel; _perm = perm; }

        // ---------- parsing helpers ----------
        private static bool YesNo(string? v, bool def)
        {
            if (string.IsNullOrWhiteSpace(v)) return def;
            switch (v.Trim().ToLowerInvariant()) { case "yes": case "y": case "true": case "1": return true; case "no": case "n": case "false": case "0": return false; }
            throw new Exception($"'{v}' is not valid - use Yes or No.");
        }
        private static DateTime ParseDate(string v)
        {
            if (DateTime.TryParse(v, CultureInfo.GetCultureInfo("en-IN"), DateTimeStyles.None, out var d)) return d;
            if (double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out var o) && o > 20000) return DateTime.FromOADate(o);
            throw new Exception($"Invalid date '{v}' - use dd-MMM-yyyy (for example 01-Apr-2026).");
        }
        private static CtcSkill ParseSkill(string? v)
        {
            if (string.IsNullOrWhiteSpace(v)) return CtcSkill.Unskilled;
            return v.Trim().ToLowerInvariant().Replace("-", "").Replace(" ", "") switch
            {
                "unskilled" or "0" => CtcSkill.Unskilled, "semiskilled" or "1" => CtcSkill.SemiSkilled,
                "skilled" or "2" => CtcSkill.Skilled, "highlyskilled" or "3" => CtcSkill.HighlySkilled,
                _ => throw new Exception($"Skill '{v}' is not valid - use Unskilled, Semi-skilled, Skilled or Highly skilled.")
            };
        }
        private static PfWagePolicy ParsePf(string? v)
        {
            if (string.IsNullOrWhiteSpace(v)) return PfWagePolicy.Ceiling;
            return v.Trim().ToLowerInvariant().Replace(" ", "") switch
            {
                "ceiling" or "0" => PfWagePolicy.Ceiling, "actualwages" or "actual" or "1" => PfWagePolicy.Actual,
                "notapplicable" or "na" or "2" => PfWagePolicy.NotApplicable,
                _ => throw new Exception($"PF above ceiling '{v}' is not valid - use Ceiling, Actual wages or Not applicable.")
            };
        }

        private static List<ExcelColumn<CtcImportRow>> ImportColumns() => new()
        {
            new("Employee Code*", r => r.EmployeeCode, (r, v) => { if (string.IsNullOrWhiteSpace(v)) throw new Exception("Employee Code is required."); r.EmployeeCode = v.Trim(); }, true, "26012"),
            new("Monthly CTC*", r => r.MonthlyCtc, (r, v) => { if (!decimal.TryParse(v?.Replace(",", ""), NumberStyles.Number, CultureInfo.InvariantCulture, out var m) || m <= 0) throw new Exception("Monthly CTC must be a number greater than zero."); r.MonthlyCtc = m; }, true, 70000),
            new("Effective From*", r => r.EffectiveFrom?.ToString("dd-MMM-yyyy"), (r, v) => { if (string.IsNullOrWhiteSpace(v)) throw new Exception("Effective From is required."); r.EffectiveFrom = ParseDate(v.Trim()); }, true, "01-Apr-2026"),
            new("Work State", r => r.StateName, (r, v) => r.StateName = string.IsNullOrWhiteSpace(v) ? null : v.Trim(), false, "HARYANA"),
            new("Skill Category", r => r.Skill.ToString(), (r, v) => r.Skill = ParseSkill(v), false, "Unskilled"),
            new("PF Above Ceiling", r => r.PfPolicy.ToString(), (r, v) => r.PfPolicy = ParsePf(v), false, "Ceiling"),
            new("EPS Member (Yes/No)", r => r.EpsMember ? "Yes" : "No", (r, v) => r.EpsMember = YesNo(v, true), false, "Yes"),
            new("Already ESI Covered (Yes/No)", r => r.AlreadyEsiCovered ? "Yes" : "No", (r, v) => r.AlreadyEsiCovered = YesNo(v, false), false, "No"),
            new("Person With Disability (Yes/No)", r => r.Disabled ? "Yes" : "No", (r, v) => r.Disabled = YesNo(v, false), false, "No"),
            new("Remarks", r => r.Remarks, (r, v) => r.Remarks = string.IsNullOrWhiteSpace(v) ? null : v.Trim(), false, "Annual revision"),
        };

        private static List<ExcelTemplateReferenceSheet> Reference() => new()
        {
            new("Reference Data", new List<ExcelReferenceColumn>
            {
                new("Skill Category", new[] { "Unskilled", "Semi-skilled", "Skilled", "Highly skilled" }),
                new("PF Above Ceiling", new[] { "Ceiling", "Actual wages", "Not applicable" }),
                new("Yes / No columns", new[] { "Yes", "No" }),
                new("Notes", new[] { "Monthly CTC is the total monthly cost to company.", "All amounts are calculated by the server from the approved statutory configuration.", "One row per employee. A row never changes earlier payroll." }),
            })
        };

        private static string Msg(Exception ex)
        {
            if (ex is ApiException a && !string.IsNullOrWhiteSpace(a.ResponseContent))
                try { var o = JObject.Parse(a.ResponseContent); return (o["Message"] ?? o["message"])?.ToString() ?? ex.Message; } catch { }
            return ex.Message;
        }

        // ---------- import ----------
        [HttpGet, PermissionAuthorize(Feature, Actions.View)]
        public IActionResult Import() => View(new ExcelImportResult());

        [HttpGet, PermissionAuthorize(Feature, Actions.View)]
        public IActionResult DownloadImportTemplate()
        {
            var sample = new CtcImportRow { EmployeeCode = "26012", MonthlyCtc = 70000, EffectiveFrom = new DateTime(2026, 4, 1), StateName = "HARYANA", Remarks = "Annual revision" };
            return File(_excel.BuildTemplate(ImportColumns(), "CTC Import", Reference(), sample), Xlsx, "CTC_Structure_Import_Template.xlsx");
        }

        [HttpPost, ValidateAntiForgeryToken, PermissionAuthorize(Feature, Actions.View)]
        public async Task<IActionResult> Import(IFormFile file, bool dryRun, bool download)
        {
            var result = new ExcelImportResult();
            if (!dryRun && (!await _perm.CanAsync(Feature, Actions.Create) || !await _perm.CanAsync(Feature, Actions.Assign)))
            {
                TempData["GlobalError"] = "You do not have permission to apply structures. Use 'Validate only' or ask for Create and Assign access.";
                return View(result);
            }
            List<ExcelImportRow<CtcImportRow>> rows;
            try { rows = _excel.ReadRows(file, ImportColumns()); }
            catch (ExcelFileValidationException ex) { TempData["GlobalError"] = ex.Message; return View(result); }
            catch (Exception ex) { TempData["GlobalError"] = $"Unable to read the uploaded file: {ex.Message}"; return View(result); }

            var report = new List<CtcImportRowResult>();
            var good = new List<CtcImportRow>();
            foreach (var r in rows)
            {
                r.Item.RowNumber = r.RowNumber;
                if (r.HasErrors) report.Add(new CtcImportRowResult { RowNumber = r.RowNumber, EmployeeCode = r.Item.EmployeeCode, Message = string.Join(" ", r.ParseErrors) });
                else good.Add(r.Item);
            }
            if (good.Count > 0)
            {
                try
                {
                    var api = (await _api.PostAsync<JObject>("ctc-builder/import", new CtcImportRequest { DryRun = dryRun, Rows = good })).ToObject<CtcImportResult>();
                    report.AddRange(api?.Rows ?? new());
                }
                catch (Exception ex) { TempData["GlobalError"] = Msg(ex); return View(result); }
            }
            report = report.OrderBy(x => x.RowNumber).ToList();

            if (download) return File(_excel.Export(report, ReportColumns(), dryRun ? "Statutory Report" : "Import Result"), Xlsx, dryRun ? "CTC_Statutory_Contribution_Report.xlsx" : "CTC_Import_Result.xlsx");

            foreach (var x in report) result.AddRow(x.RowNumber, string.Join(" - ", new[] { x.EmployeeCode, x.EmployeeName }.Where(s => !string.IsNullOrWhiteSpace(s))), x.Success, x.Message);
            if (result.TotalRows == 0) TempData["GlobalError"] = "The uploaded file did not contain any rows.";
            else if (result.FailureCount == 0) TempData["Success"] = dryRun ? $"All {result.SuccessCount} row(s) are valid. Nothing was saved." : $"Structures applied for all {result.SuccessCount} row(s).";
            else TempData["Info"] = $"{result.SuccessCount} of {result.TotalRows} row(s) {(dryRun ? "valid" : "applied")}. {result.FailureCount} failed - see details below.";
            return View(result);
        }

        // Row-wise result / statutory contribution report: one line per employee, with every earning, deduction and employer contribution.
        private static List<ExcelColumn<CtcImportRowResult>> ReportColumns()
        {
            var cols = new List<ExcelColumn<CtcImportRowResult>>
            {
                new("Row", r => r.RowNumber, (r, v) => { }), new("Employee Code", r => r.EmployeeCode, (r, v) => { }), new("Employee Name", r => r.EmployeeName, (r, v) => { }),
                new("Status", r => r.Success ? "OK" : "Failed", (r, v) => { }), new("Message", r => r.Message, (r, v) => { }),
                new("Monthly CTC", r => r.MonthlyCtc, (r, v) => { }), new("Annual CTC", r => r.AnnualCtc, (r, v) => { }),
                new("Gross", r => r.Gross, (r, v) => { }), new("Employer Cost", r => r.EmployerCost, (r, v) => { }),
                new("Employee Deductions", r => r.EmployeeDeductions, (r, v) => { }), new("Net Monthly", r => r.NetMonthly, (r, v) => { }),
                new("Statutory Config", r => r.ConfigName, (r, v) => { }),
            };
            foreach (var code in StdCodes) { var c = code; cols.Add(new(c, r => r.Amounts.Where(kv => string.Equals(kv.Key, c, StringComparison.OrdinalIgnoreCase)).Select(kv => (object?)kv.Value).FirstOrDefault(), (r, v) => { })); }
            return cols;
        }

        // ---------- export of current structures ----------
        [HttpGet, PermissionAuthorize(Feature, Actions.View)]
        public async Task<IActionResult> ExportStructures(DateTime? asOf)
        {
            var d = asOf ?? DateTime.Today;
            var data = (await _api.GetAsync<JArray>("ctc-builder/structures?asOf=" + d.ToString("yyyy-MM-dd")))?.ToObject<List<CtcStructureExportRow>>() ?? new();
            var cols = new List<ExcelColumn<CtcStructureExportRow>>
            {
                new("Employee Code", r => r.EmployeeCode, (r, v) => { }), new("Employee Name", r => r.EmployeeName, (r, v) => { }),
                new("Effective From", r => r.EffectiveFrom.ToString("dd-MMM-yyyy"), (r, v) => { }), new("Effective To", r => r.EffectiveTo?.ToString("dd-MMM-yyyy"), (r, v) => { }),
                new("Source Structure", r => r.SourceTemplate, (r, v) => { }), new("Monthly Gross", r => r.MonthlyGross, (r, v) => { }),
                new("Monthly Deductions", r => r.MonthlyDeductions, (r, v) => { }), new("Monthly Net", r => r.MonthlyNet, (r, v) => { }), new("Annual Gross", r => r.AnnualGross, (r, v) => { }),
            };
            return File(_excel.Export(data, cols, "Salary Structures"), Xlsx, $"CTC_Structures_{d:yyyyMMdd}.xlsx");
        }

        // ---------- monthly / annual breakdown of the Builder screen ----------
        private sealed class BreakdownRow { public string Group = ""; public string Code = ""; public string Name = ""; public string Rule = ""; public decimal Monthly; public decimal Annual; }

        [HttpPost, ValidateAntiForgeryToken, PermissionAuthorize(Feature, Actions.View)]
        public async Task<IActionResult> Breakdown([FromBody] System.Text.Json.JsonElement body)
        {
            CtcStatutoryResult r;
            try { r = (await _api.PostAsync<JObject>("ctc-builder/calculate", JObject.Parse(body.GetRawText()))).ToObject<CtcStatutoryResult>()!; }
            catch (Exception ex) { return BadRequest(new { Message = Msg(ex) }); }
            if (!r.Valid) return BadRequest(new { Message = string.Join(" ", r.Errors) });

            var data = r.Lines.Select(l => new BreakdownRow { Group = l.Group, Code = l.Code, Name = l.Name, Rule = l.Formula, Monthly = l.Monthly, Annual = l.Monthly * 12m }).ToList();
            data.Add(new BreakdownRow { Group = "Summary", Name = "Gross", Monthly = r.Gross, Annual = r.Gross * 12m });
            data.Add(new BreakdownRow { Group = "Summary", Name = "Rounding adjustment", Monthly = r.RoundingAdjustment, Annual = r.RoundingAdjustment * 12m });
            data.Add(new BreakdownRow { Group = "Summary", Name = "CTC", Monthly = r.CtcUsed, Annual = r.AnnualCtc });
            data.Add(new BreakdownRow { Group = "Summary", Name = "Net take-home", Monthly = r.NetMonthly, Annual = r.NetMonthly * 12m });
            var cols = new List<ExcelColumn<BreakdownRow>>
            {
                new("Group", x => x.Group, (x, v) => { }), new("Code", x => x.Code, (x, v) => { }), new("Component", x => x.Name, (x, v) => { }),
                new("Rule", x => x.Rule, (x, v) => { }), new("Monthly", x => x.Monthly, (x, v) => { }), new("Annual", x => x.Annual, (x, v) => { }),
            };
            return File(_excel.Export(data, cols, "CTC Breakdown"), Xlsx, $"CTC_Breakdown_{r.CtcUsed:0}.xlsx");
        }
    }
}
