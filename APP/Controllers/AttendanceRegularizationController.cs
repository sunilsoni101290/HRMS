using APP.Attributes;
using APP.Excel;
using APP.Helpers;
using APP.Models.DTOs;
using APP.Services.Interfaces;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace APP.Controllers
{
    [JwtAuthorize]
    public class AttendanceRegularizationController : Controller
    {
        private readonly IApiService _apiService;
        private readonly IExcelEngine _excelEngine;
        private string _tenantId;
        private string _userId;

        // The employee record linked to whoever is logged in. When the user
        // is a plain employee (not admin/HR) this is always the one used for
        // "Request Regularization" - never a value picked from a dropdown or
        // posted from the client - so an employee can only ever regularize
        // their own attendance.
        private readonly string? _employeeId;
        private readonly bool _isAdmin;

        public AttendanceRegularizationController(IApiService apiService, IExcelEngine excelEngine)
        {
            _apiService = apiService;
            _excelEngine = excelEngine;
            _tenantId = SessionHelper.GetActiveTenantId;
            _userId = SessionHelper.GetActiveUserId;
            _employeeId = SessionHelper.GetActiveEmployeeId;
            _isAdmin = SessionHelper.IsAdminRole();
        }

        #region Supporting Document

        private static readonly string[] AllowedDocumentExtensions = { ".pdf", ".jpg", ".jpeg", ".png", ".doc", ".docx" };
        private const long MaxDocumentBytes = 5 * 1024 * 1024;

        // Saves an optional supporting document under wwwroot/RegularizationDocument
        // and returns its relative URL (null when nothing was uploaded). The
        // stored name is a fresh GUID - the client's file name is never used
        // on disk. Returns an error message instead when the file is not
        // acceptable.
        private async Task<(string? Url, string? Error)> SaveSupportingDocumentAsync(IFormFile? file)
        {
            if (file == null || file.Length == 0)
                return (null, null);

            var extension = Path.GetExtension(file.FileName).ToLowerInvariant();

            if (!AllowedDocumentExtensions.Contains(extension))
                return (null, "Supporting document must be a PDF, image (JPG/PNG) or Word file.");

            if (file.Length > MaxDocumentBytes)
                return (null, "Supporting document must be 5 MB or smaller.");

            var folder = Path.Combine(Directory.GetCurrentDirectory(), "wwwroot", "RegularizationDocument");
            Directory.CreateDirectory(folder);

            var fileName = Guid.NewGuid().ToString("N") + extension;

            using (var stream = new FileStream(Path.Combine(folder, fileName), FileMode.Create))
            {
                await file.CopyToAsync(stream);
            }

            return ("/RegularizationDocument/" + fileName, null);
        }

        #endregion

        #region CRUD / Lists

        public async Task<IActionResult> Index()
        {
            ViewBag.IsAdmin = _isAdmin;
            await SetApprovalViewBagAsync();
            await LoadDropdowns();

            var data = await _apiService.GetAsync<List<AttendanceRegularizationDto>>("AttendanceRegularization");

            return View(data);
        }

        [HttpGet]
        public async Task<IActionResult> Create(DateTime? date, string? employeeId, bool embed = false)
        {
            await LoadDropdowns();

            ViewBag.IsAdmin = _isAdmin;
            ViewBag.EmployeeDisplayName = SessionHelper.GetActiveFullName;
            ViewBag.NoEmployeeProfile = !_isAdmin && string.IsNullOrEmpty(_employeeId);
            ViewBag.Embed = embed;

            return View(new RequestRegularizationDto
            {
                // Self-service users always request for their own linked
                // employee record. Admin/HR still pick from the dropdown in
                // the view.
                // From the Attendance Calendar's "Apply Regularization": the
                // date is pre-filled; a posted employeeId is only honoured
                // for admin/HR (self-service always uses their own).
                EmployeeId = _isAdmin ? (employeeId ?? string.Empty) : (_employeeId ?? string.Empty),
                Date = date?.Date ?? DateTime.Today
            });
        }

        // Lets the Create view ask, via AJAX, what Attendance already has on
        // record (if anything) for the chosen Employee/Date - shown
        // read-only so the employee can see exactly what they are
        // correcting instead of guessing.
        [HttpGet]
        public async Task<JsonResult> GetOriginalAttendance(string employeeId, DateTime date)
        {
            if (string.IsNullOrEmpty(employeeId))
                return Json(new { firstIn = (DateTime?)null, lastOut = (DateTime?)null });

            var url =
                $"attendance/monthly?employeeId={Uri.EscapeDataString(employeeId)}" +
                $"&month={date.Month}&year={date.Year}";

            var list = await _apiService.GetAsync<List<AttendanceDto>>(url);

            var match = list?.FirstOrDefault(x => x.Date.Date == date.Date);

            return Json(new
            {
                firstIn = match?.FirstIn,
                lastOut = match?.LastOut,
                status = match?.Status.ToString(),
                workingHours = match?.TotalWorkingHours,
                shift = match?.ShiftName
            });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Create(RequestRegularizationDto model, bool embed = false)
        {
            if (model == null)
            {
                await LoadDropdowns();
                ViewBag.IsAdmin = _isAdmin;
                ViewBag.EmployeeDisplayName = SessionHelper.GetActiveFullName;
                return View(model);
            }

            // Never trust a client-supplied EmployeeId for a self-service
            // user - always overwrite it with the one resolved from their
            // own session. Only admin/HR (who use the dropdown to file a
            // request on someone else's behalf) keep the posted value.
            if (!_isAdmin)
            {
                if (string.IsNullOrEmpty(_employeeId))
                {
                    TempData["GlobalError"] = "Your login isn't linked to an employee profile, so you can't request a correction.";
                    return RedirectToAction(nameof(Create), new { embed, date = model.Date.ToString("yyyy-MM-dd"), employeeId = model.EmployeeId });
                }

                model.EmployeeId = _employeeId;
            }

            model.TenantId = _tenantId;
            model.CreatedBy = _userId;

            var (documentUrl, documentError) = await SaveSupportingDocumentAsync(model.UploadDocument);

            if (documentError != null)
            {
                TempData["GlobalError"] = documentError;
                return RedirectToAction(nameof(Create), new { embed, date = model.Date.ToString("yyyy-MM-dd"), employeeId = model.EmployeeId });
            }

            model.SupportingDocument = documentUrl;
            model.UploadDocument = null;

            try
            {
                var result = await _apiService.PostAsync<RequestRegularizationDto, AttendanceRegularizationDto>(
                    "AttendanceRegularization", model);

                if (result == null)
                {
                    TempData["GlobalError"] = "Unable to submit correction request.";
                    return RedirectToAction(nameof(Create), new { embed, date = model.Date.ToString("yyyy-MM-dd"), employeeId = model.EmployeeId });
                }

                TempData["Success"] = "Correction request submitted successfully.";

                if (embed)
                    return View("EmbedDone");

                // Admin/HR land on the org-wide list; a self-service employee
                // should stay inside their own portal and see their own
                // history, not the shared admin list.
                if (!_isAdmin)
                    return RedirectToAction(nameof(MyRequests));

                return RedirectToAction(nameof(Index));
            }
            catch (ApiException ex)
            {
                TempData["GlobalError"] = GetErrorMessage(ex.ResponseContent);
                return RedirectToAction(nameof(Create), new { embed, date = model.Date.ToString("yyyy-MM-dd"), employeeId = model.EmployeeId });
            }
            catch (Exception ex)
            {
                TempData["GlobalError"] = ex.Message;
                return RedirectToAction(nameof(Create), new { embed, date = model.Date.ToString("yyyy-MM-dd"), employeeId = model.EmployeeId });
            }
        }

        private string GetErrorMessage(string json)
        {
            try
            {
                var obj = Newtonsoft.Json.Linq.JObject.Parse(json);

                if (obj["Message"] != null)
                    return obj["Message"]!.ToString();

                if (obj["Errors"] is Newtonsoft.Json.Linq.JArray errors && errors.Count > 0)
                    return errors[0]?.ToString();

                if (obj["errors"] is Newtonsoft.Json.Linq.JObject validationErrors)
                {
                    foreach (var property in validationErrors.Properties())
                    {
                        if (property.Value is Newtonsoft.Json.Linq.JArray arr && arr.Count > 0)
                            return arr[0]?.ToString();
                    }
                }

                return "Unable to submit correction request.";
            }
            catch
            {
                return "Unable to submit correction request.";
            }
        }

        [HttpGet]
        public async Task<IActionResult> Details(string id)
        {
            var data = await _apiService.GetAsync<AttendanceRegularizationDto>($"AttendanceRegularization/{id}");

            ViewBag.IsAdmin = _isAdmin;
            ViewBag.CurrentEmployeeId = _employeeId;

            try
            {
                ViewBag.PunchLogs = await _apiService.GetAsync<List<RegularizationPunchLogDto>>(
                    $"AttendanceRegularization/{id}/punch-logs") ?? new List<RegularizationPunchLogDto>();
            }
            catch (Exception)
            {
                // Punch logs are informational - never block the Details page.
                ViewBag.PunchLogs = new List<RegularizationPunchLogDto>();
            }

            return View(data);
        }

        #endregion

        #region Workflow

        // Approve/Reject/Send Back are not gated by "_isAdmin" - the API
        // enforces the real multi-level rule (Reporting Manager for Level 1,
        // Department Head for Level 2, anyone with the HR role for Level 3)
        // regardless of whether the acting user's own login role happens to
        // be flagged admin. Any unauthorized attempt is rejected server-side
        // with a clear message rather than a bare Forbid.
        private IActionResult RedirectBackOrToMyApprovals()
        {
            var referer = Request.Headers["Referer"].ToString();

            if (!string.IsNullOrEmpty(referer) && Url.IsLocalUrl(referer))
                return Redirect(referer);

            return RedirectToAction(nameof(MyApprovals));
        }

        [HttpPost]
        public async Task<IActionResult> Approve(ApproveRegularizationRequestDto model)
        {
            if (model == null)
                return RedirectToAction(nameof(MyApprovals));

            model.CreatedBy = _userId;
            model.ApprovedBy = _userId;
            model.TenantId = _tenantId;

            try
            {
                var result = await _apiService.PostAsync<ApproveRegularizationRequestDto, bool>(
                    "AttendanceRegularization/approve", model);

                TempData[result ? "Success" : "GlobalError"] = result
                    ? "Correction request approved successfully."
                    : "Unable to approve this correction request.";
            }
            catch (ApiException ex)
            {
                TempData["GlobalError"] = GetErrorMessage(ex.ResponseContent);
            }
            catch (Exception ex)
            {
                TempData["GlobalError"] = ex.Message;
            }

            return RedirectBackOrToMyApprovals();
        }

        [HttpPost]
        public async Task<IActionResult> Reject(RejectRegularizationRequestDto model)
        {
            model.RejectedBy = _userId;
            model.TenantId = _tenantId;

            try
            {
                var result = await _apiService.PostAsync<RejectRegularizationRequestDto, bool>(
                    "AttendanceRegularization/reject", model);

                TempData[result ? "Success" : "GlobalError"] = result
                    ? "Correction request rejected."
                    : "Unable to reject this correction request.";
            }
            catch (ApiException ex)
            {
                TempData["GlobalError"] = GetErrorMessage(ex.ResponseContent);
            }
            catch (Exception ex)
            {
                TempData["GlobalError"] = ex.Message;
            }

            return RedirectBackOrToMyApprovals();
        }

        [HttpPost]
        public async Task<IActionResult> SendBack(SendBackRegularizationRequestDto model)
        {
            model.ActionBy = _userId;

            try
            {
                var result = await _apiService.PostAsync<SendBackRegularizationRequestDto, bool>(
                    "AttendanceRegularization/send-back", model);

                TempData[result ? "Success" : "GlobalError"] = result
                    ? "Correction request sent back to the employee."
                    : "Unable to send this correction request back.";
            }
            catch (ApiException ex)
            {
                TempData["GlobalError"] = GetErrorMessage(ex.ResponseContent);
            }
            catch (Exception ex)
            {
                TempData["GlobalError"] = ex.Message;
            }

            return RedirectBackOrToMyApprovals();
        }

        [HttpGet]
        public async Task<IActionResult> Resubmit(string id)
        {
            var data = await _apiService.GetAsync<AttendanceRegularizationDto>($"AttendanceRegularization/{id}");

            if (data == null)
                return NotFound();

            if (data.EmployeeId != _employeeId && !_isAdmin)
                return Forbid();

            if (data.Status != EnumExtensions.ApprovalStatus.ReturnedToEmployee)
            {
                TempData["GlobalError"] = "Only a correction request that was sent back can be resubmitted.";
                return RedirectToAction(nameof(MyRequests));
            }

            await LoadDropdowns();

            ViewBag.IsAdmin = _isAdmin;
            ViewBag.EmployeeDisplayName = data.EmployeeName;
            ViewBag.SendBackReason = data.SendBackReason;

            return View(new RequestRegularizationDto
            {
                Id = data.Id,
                EmployeeId = data.EmployeeId,
                Date = data.Date,
                RequestedFirstIn = data.RequestedFirstIn,
                RequestedLastOut = data.RequestedLastOut,
                RegularizationType = data.RegularizationType,
                SupportingDocument = data.SupportingDocument,
                Reason = data.Reason
            });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Resubmit(string id, RequestRegularizationDto model)
        {
            if (model == null)
            {
                await LoadDropdowns();
                ViewBag.IsAdmin = _isAdmin;
                return View(model);
            }

            model.TenantId = _tenantId;

            // Never trust a client-supplied EmployeeId for a self-service
            // user - always overwrite it with the one resolved from the
            // caller's own session; the Application layer then verifies
            // this actually matches the request being resubmitted. Only
            // admin/HR keep the posted value.
            model.EmployeeId = _isAdmin
                ? (model.EmployeeId ?? _employeeId ?? string.Empty)
                : (_employeeId ?? string.Empty);

            var (documentUrl, documentError) = await SaveSupportingDocumentAsync(model.UploadDocument);

            if (documentError != null)
            {
                TempData["GlobalError"] = documentError;
                return RedirectToAction(nameof(Resubmit), new { id });
            }

            // null = keep whatever document is already attached.
            model.SupportingDocument = documentUrl;
            model.UploadDocument = null;

            try
            {
                var result = await _apiService.PutAsync<RequestRegularizationDto, AttendanceRegularizationDto>(
                    $"AttendanceRegularization/{id}/resubmit?resubmittedBy={Uri.EscapeDataString(_userId ?? string.Empty)}",
                    model);

                if (result == null)
                {
                    TempData["GlobalError"] = "Unable to resubmit correction request.";
                    return RedirectToAction(nameof(Resubmit), new { id });
                }

                TempData["Success"] = "Correction request resubmitted for approval.";

                return _isAdmin
                    ? RedirectToAction(nameof(Index))
                    : RedirectToAction(nameof(MyRequests));
            }
            catch (ApiException ex)
            {
                TempData["GlobalError"] = GetErrorMessage(ex.ResponseContent);
                return RedirectToAction(nameof(Resubmit), new { id });
            }
            catch (Exception ex)
            {
                TempData["GlobalError"] = ex.Message;
                return RedirectToAction(nameof(Resubmit), new { id });
            }
        }

        // The queue of regularization requests currently awaiting THIS
        // logged-in user's action - as Reporting Manager (Level 1),
        // Department Head (Level 2), or HR (Level 3). Available to anyone,
        // admin or self-service, since org hierarchy is independent of
        // login role.
        [HttpGet]
        public async Task<IActionResult> MyApprovals()
        {
            await LoadDropdowns();

            ViewBag.IsAdmin = _isAdmin;
            ViewBag.ListTitle = "Pending My Approval";
            await SetApprovalViewBagAsync();

            var url =
                $"AttendanceRegularization/pending-for-approver?employeeId={Uri.EscapeDataString(_employeeId ?? string.Empty)}" +
                $"&userId={Uri.EscapeDataString(_userId ?? string.Empty)}";

            var data = await _apiService.GetAsync<List<AttendanceRegularizationDto>>(url);

            return View("Index", data);
        }

        // Exposed to Index.cshtml so it can decide, per row, whether the
        // Approve/Reject/Send Back buttons should even be shown to the
        // person currently viewing the list - the API still re-checks this
        // for real (via IsAuthorizedForLevelAsync/IsHrApproverAsync) when a
        // button is actually clicked, so this is cosmetic-only.
        private async Task SetApprovalViewBagAsync()
        {
            ViewBag.CurrentEmployeeId = _employeeId;

            ViewBag.IsHR = await _apiService.GetAsync<bool>(
                $"AttendanceRegularization/is-hr-approver?userId={Uri.EscapeDataString(_userId ?? string.Empty)}");
        }

        [HttpPost]
        public async Task<IActionResult> Cancel(CancelRegularizationRequestDto model)
        {
            // The Cancel modal is a normal form post, so answer with a redirect
            // + message (like Approve/Reject) - returning Json here made the
            // browser navigate to a raw {"success":true} page.
            if (model == null || string.IsNullOrEmpty(model.AttendanceRegularizationId))
            {
                TempData["GlobalError"] = "Select a correction request to cancel.";
                return RedirectBackOrToMyRequests();
            }

            try
            {
                // Cancelling one's own pending request is a legitimate
                // self-service action, but a non-admin must not be able to
                // cancel someone else's request just by posting a different
                // AttendanceRegularizationId.
                if (!_isAdmin)
                {
                    var existing = await _apiService.GetAsync<AttendanceRegularizationDto>(
                        $"AttendanceRegularization/{model.AttendanceRegularizationId}");

                    if (existing == null || existing.EmployeeId != _employeeId)
                    {
                        TempData["GlobalError"] = "You can only cancel your own correction requests.";
                        return RedirectBackOrToMyRequests();
                    }
                }

                model.CancelledBy = _userId;
                model.TenantId = _tenantId;
                model.CancelledOn = DateTime.UtcNow;

                var result = await _apiService.PostAsync<CancelRegularizationRequestDto, bool>(
                    "AttendanceRegularization/cancel", model);

                TempData[result ? "Success" : "GlobalError"] = result
                    ? "Correction request cancelled successfully."
                    : "Unable to cancel this correction request.";
            }
            catch (ApiException ex)
            {
                TempData["GlobalError"] = GetErrorMessage(ex.ResponseContent);
            }
            catch (Exception ex)
            {
                TempData["GlobalError"] = ex.Message;
            }

            return RedirectBackOrToMyRequests();
        }

        private IActionResult RedirectBackOrToMyRequests()
        {
            var referer = Request.Headers["Referer"].ToString();

            if (!string.IsNullOrEmpty(referer) && Uri.TryCreate(referer, UriKind.Absolute, out var uri)
                && string.Equals(uri.Host, Request.Host.Host, StringComparison.OrdinalIgnoreCase))
                return Redirect(referer);

            return RedirectToAction(_isAdmin ? nameof(Index) : nameof(MyRequests));
        }

        #endregion

        #region Queries

        [HttpGet]
        public async Task<IActionResult> Pending()
        {
            ViewBag.IsAdmin = _isAdmin;
            await SetApprovalViewBagAsync();

            var data = await _apiService.GetAsync<List<AttendanceRegularizationDto>>("AttendanceRegularization/pending");

            return View("Index", data);
        }

        [HttpGet]
        public async Task<IActionResult> Approved()
        {
            ViewBag.IsAdmin = _isAdmin;
            await SetApprovalViewBagAsync();

            var data = await _apiService.GetAsync<List<AttendanceRegularizationDto>>("AttendanceRegularization/approved");

            return View("Index", data);
        }

        [HttpGet]
        public async Task<IActionResult> Rejected()
        {
            ViewBag.IsAdmin = _isAdmin;
            await SetApprovalViewBagAsync();

            var data = await _apiService.GetAsync<List<AttendanceRegularizationDto>>("AttendanceRegularization/rejected");

            return View("Index", data);
        }

        [HttpGet]
        public async Task<IActionResult> Cancelled()
        {
            ViewBag.IsAdmin = _isAdmin;
            await SetApprovalViewBagAsync();

            var data = await _apiService.GetAsync<List<AttendanceRegularizationDto>>("AttendanceRegularization/cancelled");

            return View("Index", data);
        }

        // Self-service: "my own regularization request history" - never
        // trusts a client-supplied employeeId, always the one resolved from
        // the caller's own session. Only admin/HR may look up another
        // employee's history (e.g. from the org-wide Index -> Details).
        [HttpGet]
        public async Task<IActionResult> MyRequests()
        {
            await LoadDropdowns();

            ViewBag.IsAdmin = _isAdmin;
            ViewBag.ListTitle = "My Correction Requests";
            await SetApprovalViewBagAsync();

            if (string.IsNullOrEmpty(_employeeId))
                return View("Index", new List<AttendanceRegularizationDto>());

            var data = await _apiService.GetAsync<List<AttendanceRegularizationDto>>(
                $"AttendanceRegularization/employee/{_employeeId}");

            return View("Index", data);
        }

        [HttpPost]
        public async Task<IActionResult> Filter(AttendanceRegularizationFilterRequestDto model)
        {
            // Non-admins may only ever filter their own requests - never trust
            // a posted EmployeeId to widen the query beyond that.
            if (!_isAdmin)
                model.EmployeeId = _employeeId;

            ViewBag.IsAdmin = _isAdmin;
            await SetApprovalViewBagAsync();

            var data = await _apiService.PostAsync<AttendanceRegularizationFilterRequestDto, List<AttendanceRegularizationDto>>(
                "AttendanceRegularization/filter", model);

            return PartialView("_RegularizationList", data);
        }

        #endregion

        #region Reports

        // Eight reports on one page (employee, department, pending,
        // approved, rejected, correction history, manager-wise, monthly).
        // The API enforces admin/HR; this just renders what it returns.
        [HttpGet]
        public async Task<IActionResult> Report(
            string reportType = "employee", DateTime? fromDate = null, DateTime? toDate = null,
            string? employeeId = null, string? departmentId = null, string? branchId = null,
            EnumExtensions.ApprovalStatus? status = null)
        {
            var today = DateTime.Today;

            var request = new RegularizationReportRequestDto
            {
                ReportType = reportType,
                FromDate = (fromDate ?? new DateTime(today.Year, today.Month, 1)).Date,
                ToDate = (toDate ?? today).Date,
                EmployeeId = employeeId,
                DepartmentId = departmentId,
                BranchId = branchId,
                Status = status
            };

            ViewBag.Request = request;

            await LoadDropdowns();
            ViewBag.Departments = new SelectList(
                await _apiService.GetAsync<List<DropdownDto>>("dropdown/department") ?? new List<DropdownDto>(),
                "Value", "Text", departmentId);

            RegularizationReportDto? report = null;

            try
            {
                report = await _apiService.PostAsync<RegularizationReportRequestDto, RegularizationReportDto>(
                    "AttendanceRegularization/report", request);
            }
            catch (ApiException ex)
            {
                TempData["GlobalError"] = GetErrorMessage(ex.ResponseContent);
            }
            catch (Exception ex)
            {
                TempData["GlobalError"] = ex.Message;
            }

            return View(report ?? new RegularizationReportDto { ReportType = reportType, Title = "Regularization Report" });
        }

        [HttpGet]
        public async Task<IActionResult> ReportExport(
            string reportType = "employee", DateTime? fromDate = null, DateTime? toDate = null,
            string? employeeId = null, string? departmentId = null, string? branchId = null,
            EnumExtensions.ApprovalStatus? status = null)
        {
            var today = DateTime.Today;

            var request = new RegularizationReportRequestDto
            {
                ReportType = reportType,
                FromDate = (fromDate ?? new DateTime(today.Year, today.Month, 1)).Date,
                ToDate = (toDate ?? today).Date,
                EmployeeId = employeeId,
                DepartmentId = departmentId,
                BranchId = branchId,
                Status = status
            };

            RegularizationReportDto report;

            try
            {
                report = await _apiService.PostAsync<RegularizationReportRequestDto, RegularizationReportDto>(
                    "AttendanceRegularization/report", request);
            }
            catch (Exception ex)
            {
                TempData["GlobalError"] = ex.Message;
                return RedirectToAction(nameof(Report), new { reportType });
            }

            string Fmt(DateTime? d) => d?.ToString("dd-MMM-yyyy hh:mm tt") ?? string.Empty;

            byte[] bytes;

            if (report.Summary.Count > 0 || reportType is "manager" or "monthly")
            {
                bytes = _excelEngine.Export(report.Summary, new List<ExcelColumn<RegularizationReportSummaryRowDto>>
                {
                    new() { Header = reportType == "manager" ? "Approver" : "Month", Getter = x => x.Group },
                    new() { Header = "Total", Getter = x => x.Total },
                    new() { Header = "Pending", Getter = x => x.Pending },
                    new() { Header = "Approved", Getter = x => x.Approved },
                    new() { Header = "Rejected", Getter = x => x.Rejected },
                    new() { Header = "Returned", Getter = x => x.Returned },
                    new() { Header = "Cancelled", Getter = x => x.Cancelled }
                }, "Summary");
            }
            else
            {
                bytes = _excelEngine.Export(report.Rows, new List<ExcelColumn<RegularizationReportRowDto>>
                {
                    new() { Header = "Request No.", Getter = x => x.RequestNumber },
                    new() { Header = "Emp Code", Getter = x => x.EmployeeCode },
                    new() { Header = "Employee", Getter = x => x.EmployeeName },
                    new() { Header = "Department", Getter = x => x.DepartmentName },
                    new() { Header = "Date", Getter = x => x.Date.ToString("dd-MMM-yyyy") },
                    new() { Header = "Type", Getter = x => x.RegularizationType },
                    new() { Header = "Original In", Getter = x => Fmt(x.OriginalFirstIn) },
                    new() { Header = "Original Out", Getter = x => Fmt(x.OriginalLastOut) },
                    new() { Header = "Requested In", Getter = x => Fmt(x.RequestedFirstIn) },
                    new() { Header = "Requested Out", Getter = x => Fmt(x.RequestedLastOut) },
                    new() { Header = "Approved/Corrected In", Getter = x => Fmt(x.ApprovedFirstIn) },
                    new() { Header = "Approved/Corrected Out", Getter = x => Fmt(x.ApprovedLastOut) },
                    new() { Header = "Status", Getter = x => x.Status },
                    new() { Header = "Reason", Getter = x => x.Reason },
                    new() { Header = "Approved By", Getter = x => x.ApprovedByName },
                    new() { Header = "Applied On", Getter = x => Fmt(x.AppliedDate) },
                    new() { Header = "Payroll Adjustment Needed", Getter = x => x.PayrollAdjustmentRequired ? "Yes" : "" }
                }, "Regularization");
            }

            return File(
                bytes,
                "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
                $"Regularization_{reportType}_{DateTime.Now:yyyyMMdd}.xlsx");
        }

        #endregion

        #region Dropdowns

        private async Task LoadDropdowns()
        {
            var employees = await _apiService.GetAsync<List<DropdownDto>>($"dropdown/employee");

            ViewBag.EmployeeList = new SelectList(employees, "Value", "Text");

            ViewBag.EmployeeNames = employees.ToDictionary(x => x.Value, x => x.Text);
        }

        #endregion
    }
}
