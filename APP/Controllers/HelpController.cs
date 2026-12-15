using APP.Attributes;
using APP.Services.Interfaces;
using Application.DTOs.Help;
using Microsoft.AspNetCore.Mvc;

namespace APP.Controllers
{
    /// <summary>Help Center (read-only): shows published guides, workflows, manuals and search. Visibility rules are enforced by the API.</summary>
    [JwtAuthorize]
    public class HelpController : Controller
    {
        private readonly IApiService _api;
        public HelpController(IApiService api) { _api = api; }

        public async Task<IActionResult> Index()
            => View(await _api.GetAsync<HelpHome>("help/home") ?? new HelpHome());

        public async Task<IActionResult> Manuals(string? categoryId, string? moduleKey, int page = 1)
            => await Listing("Manual", "User Manuals", categoryId, moduleKey, page);

        public async Task<IActionResult> Workflows(string? categoryId, string? moduleKey, int page = 1)
            => await Listing("Workflow", "Workflow Guides", categoryId, moduleKey, page);

        public async Task<IActionResult> Guides(string? categoryId, string? moduleKey, int page = 1)
            => await Listing("Guide", "Guides", categoryId, moduleKey, page);

        private async Task<IActionResult> Listing(string type, string title, string? categoryId, string? moduleKey, int page)
        {
            var url = $"help/articles?type={type}&page={page}&pageSize=20"
                + (string.IsNullOrWhiteSpace(categoryId) ? "" : "&categoryId=" + Uri.EscapeDataString(categoryId))
                + (string.IsNullOrWhiteSpace(moduleKey) ? "" : "&moduleKey=" + Uri.EscapeDataString(moduleKey));
            ViewBag.Title2 = title; ViewBag.Type = type;
            return View("List", await _api.GetAsync<HelpPage<HelpArticleListItem>>(url) ?? new HelpPage<HelpArticleListItem>());
        }

        public async Task<IActionResult> Article(string id)
        {
            var a = await _api.GetAsync<HelpArticleView>("help/article/" + Uri.EscapeDataString(id ?? ""));
            if (a == null) { TempData["GlobalError"] = "This help article is not available."; return RedirectToAction(nameof(Index)); }
            return View(a);
        }

        public async Task<IActionResult> Search(string q, int page = 1)
        {
            ViewBag.Q = q;
            if (string.IsNullOrWhiteSpace(q)) return View(new HelpPage<HelpSearchItem>());
            return View(await _api.GetAsync<HelpPage<HelpSearchItem>>($"help/search?q={Uri.EscapeDataString(q)}&page={page}") ?? new HelpPage<HelpSearchItem>());
        }

        /// <summary>Context help: /Help/ForPage?route=Leave/Index opens the mapped article, or the Help Center when none is published.</summary>
        public async Task<IActionResult> ForPage(string route)
        {
            var r = await _api.GetAsync<HelpContextResult>("help/context?route=" + Uri.EscapeDataString(route ?? ""));
            return r != null && r.Found ? RedirectToAction(nameof(Article), new { id = r.Slug }) : RedirectToAction(nameof(Index));
        }

        [HttpPost]
        public async Task<IActionResult> Feedback([FromBody] HelpFeedbackRequest r)
        {
            try { return Json(await _api.PostAsync<HelpActionResult>("help/feedback", r)); }
            catch { return Json(HelpActionResult.Fail("Could not save feedback.")); }
        }
    }
}
