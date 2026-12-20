using APP.Attributes;
using APP.Helpers;
using APP.Models;
using APP.Services.Interfaces;
using Application.DTOs.Training;
using Domain.Helper;
using Microsoft.AspNetCore.Mvc;
using Newtonsoft.Json.Linq;

namespace APP.Controllers
{
    [JwtAuthorize]
    public class TrainingAttendanceController : TrainingControllerBase
    {
        private const string F = AppFeatureConstants.TRAINING_ATTENDANCE;
        public TrainingAttendanceController(IApiService api, IPermissionContext perm, APP.Excel.IExcelEngine excel) : base(api, perm, excel) { }

        [HttpGet, PermissionAuthorize(F, Actions.View)]
        public async Task<IActionResult> Index(string? batchId)
        {
            var vm = new AttendanceIndexVm
            {
                Ops = await OpsLookupsAsync(), BatchId = batchId,
                CanMark = await _perm.CanAsync(F, Actions.Edit), CanExport = await _perm.CanAsync(F, Actions.Export)
            };
            if (!string.IsNullOrEmpty(batchId))
            {
                try { vm.Data = await _api.GetAsync<AttendanceBatchDto>($"{Ops}/attendance/batch/{E(batchId)}"); }
                catch (Exception ex) when (ex is not ApiException { StatusCode: 401 }) { TempData["Error"] = ApiMessage(ex); }
            }
            return View(vm);
        }

        [HttpGet, PermissionAuthorize(F, Actions.Export)]
        public async Task<IActionResult> Export(string batchId)
        {
            var d = await _api.GetAsync<AttendanceBatchDto>($"{Ops}/attendance/batch/{E(batchId)}");
            var cols = new List<APP.Excel.ExcelColumn<AttendanceSummaryRow>>
            {
                new("Trainee Code", x => x.TraineeCode, (x, v) => { }), new("Trainee", x => x.FullName, (x, v) => { }),
                new("Sessions Held", x => x.SessionsHeld.ToString(), (x, v) => { }), new("Present", x => x.Present.ToString(), (x, v) => { }),
                new("Late", x => x.Late.ToString(), (x, v) => { }), new("Absent", x => x.Absent.ToString(), (x, v) => { }),
                new("Excused", x => x.Excused.ToString(), (x, v) => { }), new("Attendance %", x => x.Percentage.ToString("0.##"), (x, v) => { })
            };
            return File(_excel.Export(d?.Summary ?? new(), cols, "Attendance"), Xlsx, $"Attendance-{d?.BatchCode}.xlsx");
        }

        [HttpGet, PermissionAuthorize(F, Actions.View)]
        public async Task<IActionResult> Mark(string sessionId)
        {
            var s = await TryGet<AttendanceSheetDto>($"{Ops}/attendance/session/{E(sessionId)}");
            if (s == null) return NotFound();
            return View(new AttendanceMarkVm { Sheet = s, CanEdit = await _perm.CanAsync(F, Actions.Edit) });
        }

        [HttpPost, ValidateAntiForgeryToken, PermissionAuthorize(F, Actions.Edit)]
        public async Task<IActionResult> Save(string sessionId, string batchId, List<AttendanceRowDto>? rows)
        {
            try
            {
                var r = await _api.PostAsync<TrainingActionResult>($"{Ops}/attendance/session/{E(sessionId)}", new AttendanceSaveRequest { Rows = rows ?? new() });
                TempData["Success"] = r.Message;
                return RedirectToAction(nameof(Index), new { batchId });
            }
            catch (Exception ex) { TempData["Error"] = ApiMessage(ex); return RedirectToAction(nameof(Mark), new { sessionId }); }
        }
    }
}
