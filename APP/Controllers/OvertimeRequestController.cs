using APP.Attributes;
using APP.Helpers;
using APP.Models;
using Application.DTOs.Overtime;
using APP.Services.Interfaces;
using Microsoft.AspNetCore.Mvc;

namespace APP.Controllers
{
    // Controller name must stay "OvertimeRequest" (menu seeding:
    // AppFeatureConstants.OVERTIME_REQUEST_CONTROLLER, API route
    // api/overtimerequest). Dual-audience like ShortLeaveRequest: every
    // employee can apply/view own; Reporting Managers and HR approve. The API
    // is the authority on who may do what.
    [JwtAuthorize]
    public class OvertimeRequestController : OvertimeControllerBase
    {
        public OvertimeRequestController(IApiService apiService) : base(apiService) { }

        [HttpGet]
        public async Task<IActionResult> Index(OvertimeRequestFilterDto filter, bool all = false)
        {
            filter ??= new OvertimeRequestFilterDto();
            // Default window = current month so the list opens focused.
            if (!filter.FromDate.HasValue && !filter.ToDate.HasValue && string.IsNullOrEmpty(filter.Search))
            {
                filter.FromDate = new DateTime(DateTime.Today.Year, DateTime.Today.Month, 1);
                filter.ToDate = filter.FromDate.Value.AddMonths(1).AddDays(-1);
            }

            var qs = BuildQuery(filter);
            var list = await _apiService.GetAsync<OvertimeRequestListDto>(all ? $"overtimerequest{qs}" : $"overtimerequest/my{qs}");

            OvertimeWeeklyDto? week = null;
            if (!string.IsNullOrEmpty(_employeeId))
            {
                try
                {
                    var weeks = await _apiService.GetAsync<List<OvertimeWeeklyDto>>(
                        $"overtimereport/weekly?date={DateTime.Today:yyyy-MM-dd}&employeeId={_employeeId}");
                    week = weeks?.FirstOrDefault();
                }
                catch { /* the weekly card is informational - never block the list */ }
            }

            return View(new OvertimeIndexViewModel
            {
                List = list ?? new OvertimeRequestListDto(),
                Week = week,
                Policy = await PolicyAsync(),
                Filter = filter,
                ShowAll = all,
                IsAdmin = _isAdmin,
                EmployeeLabel = SessionHelper.GetActiveFullName,
                CurrentEmployeeId = _employeeId,
                Departments = await DepartmentsAsync(filter.DepartmentId)
            });
        }

        private static string BuildQuery(OvertimeRequestFilterDto f)
        {
            var p = new List<string>();
            if (!string.IsNullOrWhiteSpace(f.Status)) p.Add($"status={Uri.EscapeDataString(f.Status)}");
            if (!string.IsNullOrWhiteSpace(f.DepartmentId)) p.Add($"departmentId={Uri.EscapeDataString(f.DepartmentId)}");
            if (!string.IsNullOrWhiteSpace(f.Search)) p.Add($"search={Uri.EscapeDataString(f.Search)}");
            if (f.FromDate.HasValue) p.Add($"fromDate={f.FromDate.Value:yyyy-MM-dd}");
            if (f.ToDate.HasValue) p.Add($"toDate={f.ToDate.Value:yyyy-MM-dd}");
            return p.Count == 0 ? "" : "?" + string.Join("&", p);
        }

        #region Create

        [HttpGet]
        public async Task<IActionResult> Create()
        {
            ViewBag.NoEmployeeProfile = string.IsNullOrEmpty(_employeeId);
            ViewBag.EmployeeDisplayName = SessionHelper.GetActiveFullName;
            ViewBag.Policy = await PolicyAsync();
            return View(new CreateOvertimeRequestDto { EmployeeId = _employeeId ?? string.Empty, OtDate = DateTime.Today });
        }

        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> Create(CreateOvertimeRequestDto model, IFormFile? supportingDocument)
        {
            if (string.IsNullOrEmpty(_employeeId))
            {
                TempData["GlobalError"] = "Your login isn't linked to an employee profile, so you can't apply for OT.";
                return RedirectToAction(nameof(Create));
            }
            // Never trust a posted EmployeeId.
            model.EmployeeId = _employeeId;

            if (!ModelState.IsValid)
            {
                ViewBag.EmployeeDisplayName = SessionHelper.GetActiveFullName;
                ViewBag.Policy = await PolicyAsync();
                return View(model);
            }

            try
            {
                model.SupportingDocumentPath = await SaveDocumentAsync(supportingDocument);
                var result = await _apiService.PostAsync<CreateOvertimeRequestDto, OvertimeRequestDto>("overtimerequest", model);
                if (result == null) { TempData["GlobalError"] = "Unable to submit the OT request."; return RedirectToAction(nameof(Create)); }
                TempData["Success"] = $"OT request {result.RequestNo} submitted for approval.";
                return RedirectToAction(nameof(Details), new { id = result.Id });
            }
            catch (ApiException ex)
            {
                ModelState.AddModelError(string.Empty, GetErrorMessage(ex.ResponseContent));
            }
            catch (Exception ex)
            {
                ModelState.AddModelError(string.Empty, GetErrorMessage(ex.Message));
            }
            ViewBag.EmployeeDisplayName = SessionHelper.GetActiveFullName;
            ViewBag.Policy = await PolicyAsync();
            return View(model);
        }

        private static readonly string[] AllowedDocExt = { ".pdf", ".png", ".jpg", ".jpeg", ".doc", ".docx" };

        // Optional supporting document: validated type/size, stored under
        // wwwroot/uploads/overtime with a random name (never the client's name).
        private static async Task<string?> SaveDocumentAsync(IFormFile? file)
        {
            if (file == null || file.Length == 0) return null;
            var ext = Path.GetExtension(file.FileName).ToLowerInvariant();
            if (!AllowedDocExt.Contains(ext)) throw new Exception("Supporting document must be a PDF, image or Word file.");
            if (file.Length > 2 * 1024 * 1024) throw new Exception("Supporting document must be 2 MB or smaller.");
            var dir = Path.Combine(Directory.GetCurrentDirectory(), "wwwroot", "uploads", "overtime");
            Directory.CreateDirectory(dir);
            var name = $"{Guid.NewGuid():N}{ext}";
            await using var fs = new FileStream(Path.Combine(dir, name), FileMode.Create);
            await file.CopyToAsync(fs);
            return $"/uploads/overtime/{name}";
        }

        // AJAX: shift / day-type / hint for the chosen date (own employee only).
        [HttpGet]
        public async Task<IActionResult> Context(DateTime date)
        {
            if (string.IsNullOrEmpty(_employeeId)) return BadRequest(new { Message = "No employee profile." });
            try
            {
                var ctx = await _apiService.GetAsync<OvertimeContextDto>(
                    $"overtimerequest/context?employeeId={Uri.EscapeDataString(_employeeId)}&date={date:yyyy-MM-dd}");
                return Json(ctx);
            }
            catch (ApiException ex) { return BadRequest(new { Message = GetErrorMessage(ex.ResponseContent) }); }
            catch (Exception ex) { return BadRequest(new { Message = GetErrorMessage(ex.Message) }); }
        }

        #endregion

        #region Details / Approvals

        [HttpGet]
        public async Task<IActionResult> Details(string id)
        {
            var data = await _apiService.GetAsync<OvertimeRequestDto>($"overtimerequest/{id}");
            if (data == null) return NotFound();
            ViewBag.IsAdmin = _isAdmin;
            ViewBag.CurrentEmployeeId = _employeeId;
            return View(data);
        }

        [HttpGet]
        public async Task<IActionResult> PendingApprovals()
        {
            ViewBag.IsAdmin = _isAdmin;
            var data = await _apiService.GetAsync<List<OvertimeRequestDto>>("overtimerequest/pending-for-approver");
            return View(data ?? new List<OvertimeRequestDto>());
        }

        #endregion

        #region Workflow (POST)

        private async Task<IActionResult> Act(Func<Task<OvertimeRequestDto?>> call, string success, string fallback)
        {
            try { SetResult(await call() != null, success, "Unable to complete this action."); }
            catch (ApiException ex) { TempData["GlobalError"] = GetErrorMessage(ex.ResponseContent); }
            catch (Exception ex) { TempData["GlobalError"] = GetErrorMessage(ex.Message); }
            return RedirectBack(fallback);
        }

        [HttpPost, ValidateAntiForgeryToken]
        public Task<IActionResult> Approve(string id, decimal? approvedHours, string? remarks)
            => Act(async () => await _apiService.PutAsync<OvertimeRequestDto>($"overtimerequest/{id}/approve",
                new OvertimeApproveDto { ApprovedHours = approvedHours, Remarks = remarks }), "OT request approved.", nameof(PendingApprovals));

        [HttpPost, ValidateAntiForgeryToken]
        public Task<IActionResult> Reject(string id, string reason)
            => Act(async () => await _apiService.PutAsync<OvertimeRequestDto>($"overtimerequest/{id}/reject",
                new OvertimeRejectDto { Reason = reason }), "OT request rejected.", nameof(PendingApprovals));

        [HttpPost, ValidateAntiForgeryToken]
        public Task<IActionResult> Cancel(string id)
            => Act(async () => await _apiService.PutAsync<OvertimeRequestDto>($"overtimerequest/{id}/cancel", new { }),
                "OT request cancelled.", nameof(Index));

        [HttpPost, ValidateAntiForgeryToken]
        public Task<IActionResult> Verify(string id)
            => Act(async () => await _apiService.PutAsync<OvertimeRequestDto>($"overtimerequest/{id}/verify", new { }),
                "Actual OT verified against attendance.", nameof(Index));

        [HttpPost, ValidateAntiForgeryToken]
        public Task<IActionResult> AdditionalApproval(string id, decimal approvedHours, string remarks)
            => Act(async () => await _apiService.PutAsync<OvertimeRequestDto>($"overtimerequest/{id}/additional-approval",
                new OvertimeAdditionalApprovalDto { ApprovedHours = approvedHours, Remarks = remarks }),
                "Additional OT hours authorised.", nameof(Index));

        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> FinalizeWeek(DateTime weekStartDate, string? employeeId)
        {
            try
            {
                var res = await _apiService.PostAsync<OvertimeFinalizeDto, Newtonsoft.Json.Linq.JObject>(
                    "overtimerequest/finalize-week", new OvertimeFinalizeDto { WeekStartDate = weekStartDate, EmployeeId = employeeId });
                TempData["Success"] = $"Finalised {res?["finalized"] ?? res?["Finalized"] ?? 0} OT entr(ies) for payroll.";
            }
            catch (ApiException ex) { TempData["GlobalError"] = GetErrorMessage(ex.ResponseContent); }
            catch (Exception ex) { TempData["GlobalError"] = GetErrorMessage(ex.Message); }
            return RedirectToAction("Index", "WeeklyWorkingHours", new { date = weekStartDate.ToString("yyyy-MM-dd") });
        }

        #endregion
    }
}
