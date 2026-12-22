using APP.Attributes;
using APP.Models;
using APP.Services.Interfaces;
using Application.DTOs.Training;
using Domain.Helper;
using Microsoft.AspNetCore.Mvc;

namespace APP.Controllers
{
    [JwtAuthorize]
    public class TrainingDashboardController : TrainingControllerBase
    {
        private const string F = AppFeatureConstants.TRAINING_DASHBOARD;
        public TrainingDashboardController(IApiService api, IPermissionContext perm, APP.Excel.IExcelEngine excel) : base(api, perm, excel) { }

        [HttpGet, PermissionAuthorize(F, Actions.View)]
        public async Task<IActionResult> Index()
        {
            var vm = new TrainingDashboardVm();
            try { vm.D = await _api.GetAsync<TrainingDashboardDto>($"{Rpt}/dashboard") ?? new(); }
            catch (Exception ex) { TempData["Error"] = ApiMessage(ex); }
            return View(vm);
        }
    }

    [JwtAuthorize]
    public class TrainingReportsController : TrainingControllerBase
    {
        private const string F = AppFeatureConstants.TRAINING_REPORTS;
        public TrainingReportsController(IApiService api, IPermissionContext perm, APP.Excel.IExcelEngine excel) : base(api, perm, excel) { }

        private string QueryString(ReportQuery q) =>
            $"type={E(q.Type)}&from={D(q.From)}&to={D(q.To)}&branchId={E(q.BranchId)}&departmentId={E(q.DepartmentId)}&programId={E(q.ProgramId)}&batchId={E(q.BatchId)}&status={E(q.Status)}";

        [HttpGet, PermissionAuthorize(F, Actions.View)]
        public async Task<IActionResult> Index([FromQuery] ReportQuery q)
        {
            var vm = new TrainingReportsVm { Query = q, CanExport = await _perm.CanAsync(F, Actions.Export) };
            vm.Lookups = (await TryGet<ReportLookups>($"{Rpt}/lookups")) ?? new();
            if (!string.IsNullOrEmpty(q.Type))
            {
                try { vm.Result = await _api.GetAsync<ReportResult>($"{Rpt}/run?{QueryString(q)}"); }
                catch (Exception ex) { vm.Error = ApiMessage(ex); }
            }
            return View(vm);
        }

        [HttpGet, PermissionAuthorize(F, Actions.Export)]
        public async Task<IActionResult> Export([FromQuery] ReportQuery q)
        {
            ReportResult? r;
            try { r = await _api.GetAsync<ReportResult>($"{Rpt}/run?{QueryString(q)}"); }
            catch (Exception ex) { TempData["Error"] = ApiMessage(ex); return RedirectToAction(nameof(Index), q); }
            if (r == null) return RedirectToAction(nameof(Index), q);
            var cols = new List<APP.Excel.ExcelColumn<List<string>>>();
            for (int i = 0; i < r.Columns.Count; i++) { int k = i; cols.Add(new(r.Columns[k], x => k < x.Count ? x[k] : "", (x, v) => { })); }
            var sheet = r.Title.Length > 30 ? r.Title[..30] : r.Title;
            return File(_excel.Export(r.Rows, cols, sheet.Replace("/", "-")), Xlsx, $"Training-{r.Key}-{DateTime.Today:yyyyMMdd}.xlsx");
        }
    }
}
