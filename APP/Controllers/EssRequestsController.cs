using APP.Attributes;
using APP.Services.Interfaces;
using Application.DTOs.Ess;
using Microsoft.AspNetCore.Mvc;

namespace APP.Controllers
{
    [JwtAuthorize]
    public class EssRequestsController : Controller
    {
        private readonly IApiService _api;
        public EssRequestsController(IApiService api) { _api = api; }

        [HttpGet]
        public async Task<IActionResult> Index(string? type, string? state)
        {
            ViewBag.Type = type; ViewBag.State = state;
            try { return View(await _api.GetAsync<EssRequestsDto>("ess/requests/me") ?? new EssRequestsDto()); }
            catch (Exception ex) { TempData["Error"] = ex.Message; return View(new EssRequestsDto()); }
        }
    }
}
