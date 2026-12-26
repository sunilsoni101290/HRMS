using APP.Attributes;
using APP.Models;
using APP.Services.Interfaces;
using Application.DTOs.Training;
using Domain.Helper;
using Microsoft.AspNetCore.Mvc;

namespace APP.Controllers
{
    [JwtAuthorize]
    public class TrainingCertificateController : TrainingControllerBase
    {
        private const string F = AppFeatureConstants.TRAINING_CERTIFICATE;
        public TrainingCertificateController(IApiService api, IPermissionContext perm, APP.Excel.IExcelEngine excel) : base(api, perm, excel) { }

        [HttpGet, PermissionAuthorize(F, Actions.View)]
        public async Task<IActionResult> Index([FromQuery] CertificateQuery q)
        {
            q.Page = Math.Max(1, q.Page); q.PageSize = q.PageSize is < 5 or > 100 ? 25 : q.PageSize;
            var url = $"{Cmp}/certificates?search={E(q.Search)}&status={E(q.Status)}&page={q.Page}&pageSize={q.PageSize}";
            return View(new TrainingCertificateIndexVm { Result = await _api.GetAsync<CertificateListResult>(url) ?? new(), Query = q, CanApprove = await _perm.CanAsync(F, Actions.Approve), CanExport = await _perm.CanAsync(F, Actions.Export) });
        }

        [HttpPost, ValidateAntiForgeryToken, PermissionAuthorize(F, Actions.Create)]
        public async Task<IActionResult> Issue(string completionId, string? batchId, string? authorizedSignatory)
        {
            try
            {
                var r = await _api.PostAsync<TrainingActionResult>($"{Cmp}/certificates", new CertificateIssueRequest { CompletionId = completionId, AuthorizedSignatory = authorizedSignatory });
                TempData["Success"] = r.Message; return RedirectToAction(nameof(Print), new { id = r.Id });
            }
            catch (Exception ex) { TempData["Error"] = ApiMessage(ex); return RedirectToAction("Index", "TrainingCompletion", new { batchId }); }
        }

        /// <summary>Print-ready certificate. Use the browser's Print > Save as PDF to download.</summary>
        [HttpGet, PermissionAuthorize(F, Actions.View)]
        public async Task<IActionResult> Print(string id)
        {
            var c = await TryGet<CertificateDto>($"{Cmp}/certificates/{E(id)}");
            if (c == null) return NotFound();
            APP.Helpers.CertificateVerifyHelper.Prepare(this, c);
            return View(c);
        }

        [HttpPost, ValidateAntiForgeryToken, PermissionAuthorize(F, Actions.Approve)]
        public async Task<IActionResult> CancelCert(string id, string? remarks)
        {
            try { var r = await _api.PostAsync<TrainingActionResult>($"{Cmp}/certificates/{E(id)}/cancel", new CertificateReasonRequest { Remarks = remarks }); TempData["Success"] = r.Message; }
            catch (Exception ex) { TempData["Error"] = ApiMessage(ex); }
            return RedirectToAction(nameof(Index));
        }

        [HttpPost, ValidateAntiForgeryToken, PermissionAuthorize(F, Actions.Approve)]
        public async Task<IActionResult> Reissue(string id, string? remarks, string? authorizedSignatory)
        {
            try { var r = await _api.PostAsync<TrainingActionResult>($"{Cmp}/certificates/{E(id)}/reissue", new CertificateReasonRequest { Remarks = remarks, AuthorizedSignatory = authorizedSignatory }); TempData["Success"] = r.Message; return RedirectToAction(nameof(Print), new { id = r.Id }); }
            catch (Exception ex) { TempData["Error"] = ApiMessage(ex); return RedirectToAction(nameof(Index)); }
        }

        [HttpGet, PermissionAuthorize(F, Actions.Export)]
        public async Task<IActionResult> Export([FromQuery] CertificateQuery q)
        {
            var list = await _api.GetAsync<List<CertificateDto>>($"{Cmp}/certificates/export?search={E(q.Search)}&status={E(q.Status)}") ?? new();
            var cols = new List<APP.Excel.ExcelColumn<CertificateDto>>
            {
                new("Certificate No", x => x.CertificateNumber, (x, v) => { }), new("Verification Code", x => x.VerificationCode, (x, v) => { }), new("Trainee Code", x => x.TraineeCode, (x, v) => { }),
                new("Trainee", x => x.TraineeName, (x, v) => { }), new("Program", x => x.ProgramName, (x, v) => { }), new("Batch", x => x.BatchName, (x, v) => { }),
                new("Completion Date", x => D(x.CompletionDate), (x, v) => { }), new("Grade", x => x.Grade, (x, v) => { }), new("Status", x => x.Status, (x, v) => { }),
                new("Issued On", x => D(x.IssuedOn), (x, v) => { }), new("Cancel Reason", x => x.CancelReason, (x, v) => { })
            };
            return File(_excel.Export(list, cols, "Certificates"), Xlsx, "Training-Certificates.xlsx");
        }
    }

    [JwtAuthorize]
    public class TrainingCertificateVerifyController : TrainingControllerBase
    {
        private const string F = AppFeatureConstants.TRAINING_CERT_VERIFY;
        public TrainingCertificateVerifyController(IApiService api, IPermissionContext perm, APP.Excel.IExcelEngine excel) : base(api, perm, excel) { }

        [HttpGet, PermissionAuthorize(F, Actions.View)]
        public async Task<IActionResult> Index(string? code)
        {
            var vm = new TrainingCertificateVerifyVm { Code = code?.Trim() };
            if (!string.IsNullOrEmpty(vm.Code))
            {
                vm.Searched = true;
                try { vm.Cert = await TryGet<CertificateDto>($"{Cmp}/certificates/verify?code={E(vm.Code)}"); if (vm.Cert == null) vm.Message = "No certificate matches this number or verification code."; }
                catch (Exception ex) { vm.Message = ApiMessage(ex); }
            }
            return View(vm);
        }
    }

    [JwtAuthorize]
    public class TrainingConversionController : TrainingControllerBase
    {
        private const string F = AppFeatureConstants.TRAINING_CONVERSION;
        public TrainingConversionController(IApiService api, IPermissionContext perm, APP.Excel.IExcelEngine excel) : base(api, perm, excel) { }

        [HttpGet, PermissionAuthorize(F, Actions.View)]
        public async Task<IActionResult> Index([FromQuery] ConversionQuery q)
        {
            q.Page = Math.Max(1, q.Page); q.PageSize = q.PageSize is < 5 or > 100 ? 25 : q.PageSize;
            var url = $"{Cmp}/conversions?search={E(q.Search)}&status={E(q.Status)}&page={q.Page}&pageSize={q.PageSize}";
            return View(new TrainingConversionIndexVm { Result = await _api.GetAsync<ConversionListResult>(url) ?? new(), Query = q, CanAdd = await _perm.CanAsync(F, Actions.Create), CanApprove = await _perm.CanAsync(F, Actions.Approve) });
        }

        [HttpGet, PermissionAuthorize(F, Actions.Create)]
        public async Task<IActionResult> Initiate(string? traineeId)
        {
            var vm = new TrainingConversionFormVm { SelectedTraineeId = traineeId };
            vm.Trainees = ((await TryGet<ConversionLookups>($"{Cmp}/conversions/lookups")) ?? new()).Trainees;
            if (!string.IsNullOrEmpty(traineeId))
            {
                try { vm.C = await TryGet<ConversionDto>($"{Cmp}/conversions/preview/{E(traineeId)}") ?? new(); vm.C.TraineeId = traineeId; }
                catch (Exception ex) { TempData["Error"] = ApiMessage(ex); }
            }
            return View(vm);
        }

        [HttpPost, ValidateAntiForgeryToken, PermissionAuthorize(F, Actions.Create)]
        public async Task<IActionResult> Initiate(ConversionDto dto)
        {
            try { var r = await _api.PostAsync<TrainingActionResult>($"{Cmp}/conversions", dto); TempData["Success"] = r.Message; return RedirectToAction(nameof(Index)); }
            catch (Exception ex) { TempData["Error"] = ApiMessage(ex); return RedirectToAction(nameof(Initiate), new { traineeId = dto.TraineeId }); }
        }

        [HttpPost, ValidateAntiForgeryToken, PermissionAuthorize(F, Actions.Approve)]
        public async Task<IActionResult> Link(string id, string employeeId, string? remarks)
        {
            try { var r = await _api.PostAsync<TrainingActionResult>($"{Cmp}/conversions/{E(id)}/link", new ConversionLinkRequest { EmployeeId = employeeId, Remarks = remarks }); TempData["Success"] = r.Message; }
            catch (Exception ex) { TempData["Error"] = ApiMessage(ex); }
            return RedirectToAction(nameof(Index));
        }

        [HttpPost, ValidateAntiForgeryToken, PermissionAuthorize(F, Actions.Approve)]
        public async Task<IActionResult> CancelConversion(string id, string? remarks)
        {
            try { var r = await _api.PostAsync<TrainingActionResult>($"{Cmp}/conversions/{E(id)}/cancel", new CertificateReasonRequest { Remarks = remarks }); TempData["Success"] = r.Message; }
            catch (Exception ex) { TempData["Error"] = ApiMessage(ex); }
            return RedirectToAction(nameof(Index));
        }
    }
}
