using APP.Attributes;
using APP.Services.Interfaces;
using Application.DTOs.Ess;
using Microsoft.AspNetCore.Mvc;

namespace APP.Controllers
{
    [JwtAuthorize]
    public class EssGrowthController : Controller
    {
        private readonly IApiService _api;
        public EssGrowthController(IApiService api) { _api = api; }

        [HttpGet]
        public async Task<IActionResult> Index()
        {
            try { return View(await _api.GetAsync<EssGrowthDto>("ess/growth/me") ?? new EssGrowthDto()); }
            catch (Exception ex) { TempData["Error"] = ex.Message; return View(new EssGrowthDto()); }
        }
    }
}
