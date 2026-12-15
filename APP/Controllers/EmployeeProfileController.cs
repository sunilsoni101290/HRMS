using System.Text.Json;
using APP.Attributes;
using APP.Helpers;
using APP.Services.Interfaces;
using Application.DTOs.EmployeeDocuments;
using Application.DTOs.EmployeeProfile;
using Domain.Helper;
using Microsoft.AspNetCore.Mvc;
using Newtonsoft.Json.Linq;

namespace APP.Controllers
{
    /// <summary>
    /// Server side of the Employee Profile dashboard (Employee/Details). Tabs that are not needed on first paint (documents, payroll,
    /// attendance, history) are loaded on demand as partials; edits go through the narrow profile endpoints, never a full employee update.
    /// Administrator / HR only: self-service users keep the existing read-only My Profile.
    /// </summary>
    [JwtAuthorize]
    public class EmployeeProfileController : Controller
    {
        private const string Api = "employee-profile";
        private static readonly JsonSerializerOptions Camel = new(JsonSerializerDefaults.Web);

        private readonly IApiService _api;
        private readonly IPermissionContext _perm;

        public EmployeeProfileController(IApiService api, IPermissionContext perm) { _api = api; _perm = perm; }

        private static string E(string v) => Uri.EscapeDataString(v ?? "");
        private JsonResult J(object value, int status = 200) => new(value, Camel) { StatusCode = status };

        private static string ApiMessage(Exception ex)
        {
            var msg = ex is ApiException a && !string.IsNullOrWhiteSpace(a.ResponseContent) ? a.ResponseContent : ex.Message ?? "";
            var i = msg.IndexOf('{');
            if (i >= 0)
            {
                try
                {
                    using var d = JsonDocument.Parse(msg[i..]);
                    if (d.RootElement.ValueKind == JsonValueKind.Object &&
                        (d.RootElement.TryGetProperty("message", out var m) || d.RootElement.TryGetProperty("Message", out m)) && m.GetString() is { } s) return s;
                }
                catch { }
            }
            return msg;
        }

        private static bool Expired(Exception ex) => ex is UnauthorizedAccessException && ex.Message.Contains("Session expired", StringComparison.OrdinalIgnoreCase);
        private static bool Denied(Exception ex) => ex is UnauthorizedAccessException && ex.Message.Contains("403");

        private bool AdminOnly() => SessionHelper.IsAdminRole();

        private IActionResult NoAccessPartial(string what) => PartialView("_NoAccess", what);

        // ------------------------------------------------------------ lazy tabs

        [HttpGet]
        public async Task<IActionResult> Documents(string id, bool compact = false)
        {
            if (!AdminOnly()) return Forbid();
            ViewBag.EmployeeId = id;
            ViewBag.CanCreate = await _perm.CanAsync(AppFeatureConstants.EMPLOYEE_DOCUMENT, Actions.Create);
            if (!await _perm.CanAsync(AppFeatureConstants.EMPLOYEE_DOCUMENT, Actions.View)) return NoAccessPartial("employee documents");
            try
            {
                var r = await _api.GetAsync<PagedDocumentsDto>($"EmployeeDocument/search?EmployeeId={E(id)}&Take={(compact ? 5 : 50)}&SortBy=uploadedon&SortDir=desc");
                return PartialView(compact ? "_ProfileDocumentsMini" : "_ProfileDocuments", r ?? new PagedDocumentsDto());
            }
            catch (Exception ex) when (!Expired(ex)) { return PartialView("_ProfileError", ApiMessage(ex)); }
        }

        [HttpGet]
        public async Task<IActionResult> Payroll(string id)
        {
            if (!AdminOnly()) return Forbid();
            ViewBag.EmployeeId = id;
            ViewBag.CanAssign = await _perm.CanAsync(AppFeatureConstants.SALARY_TEMPLATE, Actions.Create);
            if (!await _perm.CanAsync(AppFeatureConstants.SALARY_STRUCTURE, Actions.View)) return NoAccessPartial("salary information");
            try { return PartialView("_ProfilePayroll", await _api.GetAsync<PayrollSummaryDto>($"{Api}/{E(id)}/payroll") ?? new PayrollSummaryDto()); }
            catch (Exception ex) when (!Expired(ex)) { return PartialView("_ProfileError", ApiMessage(ex)); }
        }

        [HttpGet]
        public async Task<IActionResult> Attendance(string id, int? year, int? month)
        {
            if (!AdminOnly()) return Forbid();
            ViewBag.EmployeeId = id;
            if (!await _perm.CanAsync(AppFeatureConstants.ATTENDANCE, Actions.View)) return NoAccessPartial("attendance");
            try
            {
                var q = year.HasValue && month.HasValue ? $"?year={year}&month={month}" : "";
                return PartialView("_ProfileAttendance", await _api.GetAsync<AttendanceSummaryDto>($"{Api}/{E(id)}/attendance{q}") ?? new AttendanceSummaryDto());
            }
            catch (Exception ex) when (!Expired(ex)) { return PartialView("_ProfileError", ApiMessage(ex)); }
        }

        [HttpGet]
        public async Task<IActionResult> History(string id)
        {
            if (!AdminOnly()) return Forbid();
            if (!await _perm.CanAsync(AppFeatureConstants.EMPLOYEE, Actions.View)) return NoAccessPartial("employee history");
            try { return PartialView("_ProfileHistory", await _api.GetAsync<List<ProfileHistoryItemDto>>($"{Api}/{E(id)}/history?take=150") ?? new()); }
            catch (Exception ex) when (!Expired(ex)) { return PartialView("_ProfileError", ApiMessage(ex)); }
        }

        // ------------------------------------------------------------ edits (JSON, antiforgery)

        [HttpPost][ValidateAntiForgeryToken][PermissionAuthorize(AppFeatureConstants.EMPLOYEE, Actions.Edit)]
        public async Task<IActionResult> SavePersonal(string id, [FromBody] ProfilePersonalDto dto)
        {
            if (!AdminOnly()) return Forbid();
            try { await _api.PutAsync<object>($"{Api}/{E(id)}/personal", dto); return J(new { success = true }); }
            catch (Exception ex) when (!Expired(ex)) { return J(new { success = false, message = ApiMessage(ex) }, 400); }
        }

        [HttpPost][ValidateAntiForgeryToken][PermissionAuthorize(AppFeatureConstants.EMPLOYEE, Actions.Edit)]
        public async Task<IActionResult> SaveContact(string id, [FromBody] ProfileContactDto dto)
        {
            if (!AdminOnly()) return Forbid();
            try { await _api.PutAsync<object>($"{Api}/{E(id)}/contact", dto); return J(new { success = true }); }
            catch (Exception ex) when (!Expired(ex)) { return J(new { success = false, message = ApiMessage(ex) }, 400); }
        }

        [HttpPost][ValidateAntiForgeryToken][PermissionAuthorize(AppFeatureConstants.EMPLOYEE, Actions.Edit)]
        public async Task<IActionResult> ChangeStatus(string id, [FromBody] ChangeStatusRequest dto)
        {
            if (!AdminOnly()) return Forbid();
            try { await _api.PostAsync<object>($"{Api}/{E(id)}/status", dto); return J(new { success = true }); }
            catch (Exception ex) when (!Expired(ex)) { return J(new { success = false, message = ApiMessage(ex) }, 400); }
        }

        /// <summary>Full Aadhaar / PAN on demand: Edit permission, antiforgery, audited by the API; never cached.</summary>
        [HttpPost][ValidateAntiForgeryToken][PermissionAuthorize(AppFeatureConstants.EMPLOYEE, Actions.Edit)]
        public async Task<IActionResult> RevealKyc(string id, string key)
        {
            if (!AdminOnly()) return Forbid();
            try
            {
                var r = await _api.PostAsync<JObject>($"{Api}/{E(id)}/kyc/{E(key)}/reveal", new { });
                Response.Headers["Cache-Control"] = "no-store";
                var n = (string?)r?["number"] ?? (string?)r?["Number"];
                return J(new { ok = n != null, number = n });
            }
            catch (Exception ex) when (!Expired(ex)) { return J(new { ok = false, message = ApiMessage(ex) }, 400); }
        }
    }
}
