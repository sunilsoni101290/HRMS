using APP.Attributes;
using APP.Helpers;
using APP.Services.Interfaces;
using Application.DTOs.Ess;
using Microsoft.AspNetCore.Mvc;

namespace APP.Controllers
{
    /// <summary>ESS Attendance Calendar (month grid, KPIs, insights, day details, trend). Data is loaded by ess-attendance.js from the JSON actions below.</summary>
    [JwtAuthorize]
    public class EssAttendanceController : Controller
    {
        private readonly IApiService _api;
        public EssAttendanceController(IApiService api) { _api = api; }

        private static readonly System.Text.Json.JsonSerializerOptions Camel = new() { PropertyNamingPolicy = System.Text.Json.JsonNamingPolicy.CamelCase };

        [HttpGet]
        public IActionResult Calendar() => View();

        [HttpGet]
        public async Task<IActionResult> CalendarData(int? year, int? month)
        {
            try { return Json(await _api.GetAsync<EssAttendanceCalendarDto>($"ess/attendance/calendar?year={year}&month={month}") ?? new EssAttendanceCalendarDto(), Camel); }
            catch (Exception ex) { return StatusCode(500, new { message = ex.Message }); }
        }

        [HttpGet]
        public async Task<IActionResult> TrendData()
        {
            try { return Json(await _api.GetAsync<List<EssTrendPoint>>("ess/attendance/trend?months=6") ?? new(), Camel); }
            catch (Exception ex) { return StatusCode(500, new { message = ex.Message }); }
        }
    }

    /// <summary>ESS Leave - my balances, my requests, cancel.</summary>
    [JwtAuthorize]
    public class EssLeaveController : Controller
    {
        private readonly IApiService _api;
        public EssLeaveController(IApiService api) { _api = api; }

        private static string Msg(Exception ex) => ex is ApiException a && !string.IsNullOrWhiteSpace(a.ResponseContent)
            ? (System.Text.RegularExpressions.Regex.Match(a.ResponseContent, "\"[Mm]essage\"\\s*:\\s*\"([^\"]*)\"") is { Success: true } m ? m.Groups[1].Value : ex.Message) : ex.Message;

        [HttpGet]
        public async Task<IActionResult> Index(int? year)
        {
            try { return View(await _api.GetAsync<EssLeaveDto>($"ess/leave/me?year={year}") ?? new EssLeaveDto()); }
            catch (Exception ex) when (ex is not ApiException { StatusCode: 401 }) { TempData["Error"] = Msg(ex); return View(new EssLeaveDto()); }
        }

        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> Cancel(string id, int? year)
        {
            try { var r = await _api.PostAsync<EssResult>($"ess/leave/{Uri.EscapeDataString(id ?? "")}/cancel", new { }); TempData["Success"] = r?.Message; }
            catch (Exception ex) when (ex is not ApiException { StatusCode: 401 }) { TempData["Error"] = Msg(ex); }
            return RedirectToAction(nameof(Index), new { year });
        }
    }
}
