using APP.Attributes;
using APP.Services.Interfaces;
using Application.DTOs.Help;
using Application.Services.Help;
using Microsoft.AspNetCore.Mvc;

namespace APP.Controllers
{
    /// <summary>Documentation management. Every action is re-checked by the API against HELP_MANAGE permissions; this controller only relays.</summary>
    [JwtAuthorize]
    public class HelpAdminController : Controller
    {
        private readonly IApiService _api;
        public HelpAdminController(IApiService api) { _api = api; }

        public async Task<IActionResult> Index(string? status, string? moduleKey, bool needsReview = false, string? q = null, int page = 1)
        {
            ViewBag.Status = status; ViewBag.ModuleKey = moduleKey; ViewBag.NeedsReview = needsReview; ViewBag.Q = q;
            ViewBag.Modules = await _api.GetAsync<List<HelpModuleStatus>>("help/manage/module-status") ?? new();
            var url = $"help/manage/articles?page={page}&needsReview={needsReview.ToString().ToLower()}"
                + (string.IsNullOrWhiteSpace(status) ? "" : "&status=" + Uri.EscapeDataString(status))
                + (string.IsNullOrWhiteSpace(moduleKey) ? "" : "&moduleKey=" + Uri.EscapeDataString(moduleKey))
                + (string.IsNullOrWhiteSpace(q) ? "" : "&q=" + Uri.EscapeDataString(q));
            return View(await _api.GetAsync<HelpPage<HelpArticleListItem>>(url) ?? new HelpPage<HelpArticleListItem>());
        }

        [HttpGet]
        public async Task<IActionResult> Edit(string? id)
        {
            ViewBag.Categories = await _api.GetAsync<List<HelpCategoryDto>>("help/manage/categories") ?? new();
            if (string.IsNullOrWhiteSpace(id)) return View(new HelpArticleEdit { ArticleType = "Guide", TargetAudience = "All", Status = "Draft" });
            var a = await _api.GetAsync<HelpArticleEdit>("help/manage/article/" + id);
            if (a == null) { TempData["GlobalError"] = "Article not found."; return RedirectToAction(nameof(Index)); }
            ViewBag.Versions = await _api.GetAsync<List<HelpVersionDto>>($"help/manage/article/{id}/versions") ?? new();
            return View(a);
        }

        [HttpPost]
        public async Task<IActionResult> Save([FromBody] HelpArticleEdit dto)
        {
            try { return Json(await _api.PostAsync<HelpActionResult>("help/manage/article", dto)); }
            catch (Exception ex) { return Json(HelpActionResult.Fail(ex.Message)); }
        }

        /// <summary>action: submit | approve | reject | publish | archive | restore | review</summary>
        [HttpPost]
        public async Task<IActionResult> Transition(string id, string action, string? note)
        {
            var allowed = new[] { "submit", "approve", "reject", "publish", "archive", "restore", "review" };
            if (!allowed.Contains(action)) return Json(HelpActionResult.Fail("Unknown action."));
            try { return Json(await _api.PostAsync<HelpActionResult>($"help/manage/article/{id}/{action}", new HelpReviewRequest { Note = note })); }
            catch (Exception ex) { return Json(HelpActionResult.Fail(ex.Message)); }
        }

        [HttpPost]
        public async Task<IActionResult> Rollback(string id, int versionNumber)
        {
            try { return Json(await _api.PostAsync<HelpActionResult>($"help/manage/article/{id}/rollback", new HelpRollbackRequest { VersionNumber = versionNumber })); }
            catch (Exception ex) { return Json(HelpActionResult.Fail(ex.Message)); }
        }

        [HttpGet]
        public async Task<IActionResult> Preview(string id, int version)
        {
            var v = await _api.GetAsync<HelpArticleView>($"help/manage/article/{id}/version/{version}");
            if (v == null) return NotFound();
            ViewBag.Preview = true;
            return View("~/Views/Help/Article.cshtml", v);
        }

        public async Task<IActionResult> Changes(string? moduleKey)
        {
            ViewBag.ModuleKey = moduleKey;
            ViewBag.Modules = HelpModules.All;
            return View(await _api.GetAsync<List<HelpModuleChangeDto>>("help/manage/module-changes" + (string.IsNullOrWhiteSpace(moduleKey) ? "" : "?moduleKey=" + Uri.EscapeDataString(moduleKey))) ?? new());
        }

        [HttpPost]
        public async Task<IActionResult> RegisterChange(HelpModuleChangeRequest r)
        {
            try { await _api.PostAsync<HelpModuleChangeDto>("help/manage/module-changes", r); TempData["Success"] = "Change registered. Linked guides are now flagged for review."; }
            catch (Exception ex) { TempData["GlobalError"] = ex.Message; }
            return RedirectToAction(nameof(Changes));
        }
    }
}
