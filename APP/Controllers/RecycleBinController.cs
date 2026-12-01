using APP.Attributes;
using APP.Helpers;
using APP.Services.Interfaces;
using Microsoft.AspNetCore.Mvc;
using Newtonsoft.Json.Linq;

namespace APP.Controllers
{
    #region Recycle Bin (soft-deleted records)

    /// <summary>
    /// View and restore soft-deleted records of any module. Restricted to Admin / HR roles in the UI;
    /// the API enforces the same rule and writes the audit trail.
    /// </summary>
    [JwtAuthorize]
    public class RecycleBinController : Controller
    {
        private readonly IApiService _api;
        public RecycleBinController(IApiService api) => _api = api;

        [HttpGet]
        public async Task<IActionResult> Index(string? entity, int page = 1)
        {
            if (!SessionHelper.IsAdminOrHrRole()) return StatusCode(403, "Recycle Bin is available to Admin and HR roles only.");

            ViewBag.Entities = await _api.GetAsync<JArray>("recycle-bin/entities");
            ViewBag.Entity = entity;

            JObject? result = null;
            if (!string.IsNullOrWhiteSpace(entity))
            {
                try { result = await _api.GetAsync<JObject>($"recycle-bin/{Uri.EscapeDataString(entity)}?page={page}&pageSize=25"); }
                catch (Exception ex) { TempData["Error"] = ex.Message; }
            }
            return View(result);
        }

        [HttpPost]
        public async Task<IActionResult> Restore(string entity, string id)
        {
            if (!SessionHelper.IsAdminOrHrRole()) return StatusCode(403, "Recycle Bin is available to Admin and HR roles only.");
            try
            {
                await _api.PostAsync<JObject>($"recycle-bin/{Uri.EscapeDataString(entity)}/{Uri.EscapeDataString(id)}/restore", new { });
                TempData["Success"] = "Record restored successfully.";
            }
            catch (Exception ex) { TempData["Error"] = ex.Message; }
            return RedirectToAction(nameof(Index), new { entity });
        }
    }

    #endregion
}
