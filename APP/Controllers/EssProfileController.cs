using APP.Attributes;
using APP.Helpers;
using APP.Models;
using APP.Services.Interfaces;
using Application.DTOs.Ess;
using Domain.Entities;
using Domain.Helper;
using Microsoft.AspNetCore.Mvc;

namespace APP.Controllers
{
    /// <summary>
    /// Employee Self Service - My Profile and profile change requests. Every call goes to api/ess/profile, which resolves the employee from the
    /// login; no employee id is ever sent from this app, so the screens cannot be pointed at someone else's record.
    /// </summary>
    [JwtAuthorize]
    public class EssProfileController : Controller
    {
        private const string Api = "ess/profile";
        private readonly IApiService _api;
        public EssProfileController(IApiService api) { _api = api; }

        private static string ApiMessage(Exception ex)
        {
            if (ex is ApiException a && !string.IsNullOrWhiteSpace(a.ResponseContent))
            {
                try
                {
                    using var doc = System.Text.Json.JsonDocument.Parse(a.ResponseContent);
                    if (doc.RootElement.TryGetProperty("message", out var m) || doc.RootElement.TryGetProperty("Message", out m)) return m.GetString() ?? ex.Message;
                }
                catch { }
            }
            return ex.Message;
        }

        private static List<EssFieldMeta> Fields(string category, EssProfileDto p) => category == ProfileChangeCategory.Personal
            ? new()
            {
                new() { Key = "fatherName", Label = "Father's Name", Max = 100, Current = p.Personal.FatherName },
                new() { Key = "motherName", Label = "Mother's Name", Max = 100, Current = p.Personal.MotherName },
                new() { Key = "category", Label = "Category", Max = 30, Current = p.Personal.Category },
                new() { Key = "bloodGroup", Label = "Blood Group", Max = 5, Type = "blood", Current = p.Personal.BloodGroup },
                new() { Key = "religion", Label = "Religion", Max = 50, Current = p.Personal.Religion },
                new() { Key = "languages", Label = "Languages Known", Max = 200, Current = p.Personal.Languages },
            }
            : new()
            {
                new() { Key = "alternateMobile", Label = "Alternate Mobile", Max = 20, Type = "tel", Current = p.Contact.AlternateMobile },
                new() { Key = "personalEmail", Label = "Personal Email", Max = 150, Type = "email", Current = p.Contact.PersonalEmail },
                new() { Key = "currentAddress", Label = "Current Address", Max = 500, Multiline = true, Current = p.Contact.CurrentAddress },
                new() { Key = "permanentAddress", Label = "Permanent Address", Max = 500, Multiline = true, Current = p.Contact.PermanentAddress },
                new() { Key = "city", Label = "City", Max = 100, Current = p.Contact.City },
                new() { Key = "state", Label = "State", Max = 100, Current = p.Contact.State },
            };

        [HttpGet]
        public async Task<IActionResult> Index()
        {
            try { return View(await _api.GetAsync<EssProfileDto>($"{Api}/me") ?? new EssProfileDto()); }
            catch (Exception ex) when (ex is not ApiException { StatusCode: 401 }) { TempData["Error"] = ApiMessage(ex); return View(new EssProfileDto()); }
        }

        [HttpGet]
        public async Task<IActionResult> NewRequest(string category = "Personal")
        {
            if (!ProfileChangeCategory.All.Contains(category)) return RedirectToAction(nameof(Index));
            EssProfileDto? p;
            try { p = await _api.GetAsync<EssProfileDto>($"{Api}/me"); }
            catch (Exception ex) { TempData["Error"] = ApiMessage(ex); return RedirectToAction(nameof(Index)); }
            if (p == null || !p.HasEmployee) return RedirectToAction(nameof(Index));
            if ((category == ProfileChangeCategory.Personal && p.PendingPersonal) || (category == ProfileChangeCategory.Contact && p.PendingContact))
            { TempData["Error"] = "You already have a pending request for this section."; return RedirectToAction(nameof(MyRequests)); }
            var vm = new ProfileChangeFormVm { Category = category, Fields = Fields(category, p) };
            foreach (var f in vm.Fields) vm.Values[f.Key] = f.Current;
            return View(vm);
        }

        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> NewRequest(string category, string? reason, Dictionary<string, string?> values)
        {
            try
            {
                var r = await _api.PostAsync<EssResult>($"{Api}/requests", new ProfileChangeSubmit { Category = category, Reason = reason, Fields = values ?? new() });
                TempData["Success"] = r?.Message ?? "Request submitted.";
                return RedirectToAction(nameof(MyRequests));
            }
            catch (Exception ex) when (ex is not ApiException { StatusCode: 401 })
            {
                TempData["Error"] = ApiMessage(ex);
                var p = await _api.GetAsync<EssProfileDto>($"{Api}/me") ?? new EssProfileDto();
                var vm = new ProfileChangeFormVm { Category = category, Reason = reason, Fields = Fields(category, p), Values = values ?? new() };
                return View(vm);   // keeps what the employee typed
            }
        }

        [HttpGet]
        public async Task<IActionResult> MyRequests([FromQuery] ProfileChangeQuery q)
        {
            var vm = new ProfileChangeListVm { Q = q };
            try { vm.Page = await _api.GetAsync<ProfileChangePage>($"{Api}/requests?Status={Uri.EscapeDataString(q.Status ?? "")}&Page={q.Page}&PageSize={q.PageSize}") ?? new(); }
            catch (Exception ex) { TempData["Error"] = ApiMessage(ex); }
            return View(vm);
        }

        [HttpGet]
        public async Task<IActionResult> RequestDetails(string id)
        {
            try
            {
                var d = await _api.GetAsync<ProfileChangeDetailDto>($"{Api}/requests/{Uri.EscapeDataString(id ?? "")}");
                if (d == null) return NotFound();
                return View(d);
            }
            catch (ApiException ex) when ((int)ex.StatusCode == 404) { return NotFound(); }
            catch (Exception ex) { TempData["Error"] = ApiMessage(ex); return RedirectToAction(nameof(MyRequests)); }
        }

        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> Cancel(string id)
        {
            try { var r = await _api.PostAsync<EssResult>($"{Api}/requests/{Uri.EscapeDataString(id ?? "")}/cancel", new { }); TempData["Success"] = r?.Message; }
            catch (Exception ex) { TempData["Error"] = ApiMessage(ex); }
            return RedirectToAction(nameof(MyRequests));
        }
    }

    /// <summary>HR approval queue for employee profile change requests (HR / admin roles + PROFILE_CHANGE_REQUESTS permission).</summary>
    [JwtAuthorize]
    public class ProfileChangeApprovalController : Controller
    {
        private const string Api = "profile-change-requests";
        private const string F = AppFeatureConstants.PROFILE_CHANGE_REQUESTS;
        private readonly IApiService _api;
        public ProfileChangeApprovalController(IApiService api) { _api = api; }

        private static string Msg(Exception ex) => ex is ApiException a && !string.IsNullOrWhiteSpace(a.ResponseContent)
            ? (System.Text.RegularExpressions.Regex.Match(a.ResponseContent, "\"[Mm]essage\"\\s*:\\s*\"([^\"]*)\"") is { Success: true } m ? m.Groups[1].Value : ex.Message) : ex.Message;

        [HttpGet, PermissionAuthorize(F, Actions.View)]
        public async Task<IActionResult> Index([FromQuery] ProfileChangeQuery q)
        {
            if (string.IsNullOrEmpty(q.Status) && Request.Query["Status"].Count == 0) q.Status = ProfileChangeStatus.Pending;
            var vm = new ProfileChangeListVm { Q = q };
            try
            {
                var url = $"{Api}?Status={Uri.EscapeDataString(q.Status ?? "")}&Category={Uri.EscapeDataString(q.Category ?? "")}&Search={Uri.EscapeDataString(q.Search ?? "")}&Page={q.Page}&PageSize={q.PageSize}";
                vm.Page = await _api.GetAsync<ProfileChangePage>(url) ?? new();
            }
            catch (Exception ex) { TempData["Error"] = Msg(ex); }
            return View(vm);
        }

        [HttpGet, PermissionAuthorize(F, Actions.View)]
        public async Task<IActionResult> Details(string id)
        {
            try
            {
                var d = await _api.GetAsync<ProfileChangeDetailDto>($"{Api}/{Uri.EscapeDataString(id ?? "")}");
                return d == null ? NotFound() : View(d);
            }
            catch (ApiException ex) when ((int)ex.StatusCode == 404) { return NotFound(); }
            catch (Exception ex) { TempData["Error"] = Msg(ex); return RedirectToAction(nameof(Index)); }
        }

        [HttpPost, ValidateAntiForgeryToken, PermissionAuthorize(F, Actions.Approve)]
        public async Task<IActionResult> Review(string id, bool approve, string? remarks)
        {
            try
            {
                var r = await _api.PostAsync<EssResult>($"{Api}/{Uri.EscapeDataString(id ?? "")}/review", new ProfileChangeReview { Approve = approve, Remarks = remarks });
                TempData["Success"] = r?.Message;
                return RedirectToAction(nameof(Index));
            }
            catch (Exception ex) { TempData["Error"] = Msg(ex); return RedirectToAction(nameof(Details), new { id }); }
        }
    }
}
