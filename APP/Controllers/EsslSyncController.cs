using APP.Attributes;
using APP.Helpers;
using APP.Models.DTOs;
using APP.Services.Interfaces;
using Domain.Helper;
using Microsoft.AspNetCore.Mvc;

namespace APP.Controllers
{
    // Attendance -> eSSL Sync. Thin proxy over api/EsslSync; the API re-checks
    // the same Feature + Action permission. Intentionally NOT in
    // EssRestrictionAttribute.AdminOnlyControllers so any role granted the
    // permission can open it.
    [JwtAuthorize]
    public class EsslSyncController : Controller
    {
        private readonly IApiService _api;
        private readonly IPermissionContext _perm;

        public EsslSyncController(IApiService api, IPermissionContext perm)
        {
            _api = api;
            _perm = perm;
        }

        [HttpGet]
        [PermissionAuthorize(AppFeatureConstants.ESSL_SYNC, Actions.View)]
        public async Task<IActionResult> Index()
        {
            ViewBag.CanSync = await _perm.CanAsync(AppFeatureConstants.ESSL_SYNC, Actions.Sync);
            ViewBag.CanConfigure = await _perm.CanAsync(AppFeatureConstants.ESSL_SYNC, Actions.Configure);
            return View();
        }

        [HttpGet]
        [PermissionAuthorize(AppFeatureConstants.ESSL_SYNC, Actions.View)]
        public Task<IActionResult> Status()
            => Run(async () => (await _api.GetAsync<ApiResponse<EsslSyncStatusDto>>("EsslSync/status"))?.Data);

        [HttpPost]
        [ValidateAntiForgeryToken]
        [PermissionAuthorize(AppFeatureConstants.ESSL_SYNC, Actions.Sync)]
        public async Task<IActionResult> SyncNow([FromBody] EsslSyncRequestDto? model = null)
        {
            try
            {
                var r = await _api.PostAsync<ApiResponse<object>>("EsslSync/sync-now", model ?? new EsslSyncRequestDto());
                return Json(new { success = r?.Success ?? false, message = r?.Message });
            }
            catch (ApiException ex)
            {
                return new JsonResult(new { success = false, message = Friendly(ex.StatusCode) }) { StatusCode = ex.StatusCode };
            }
            catch (Exception)
            {
                return new JsonResult(new { success = false, message = "Unable to start synchronization. Please try again." })
                { StatusCode = 500 };
            }
        }

        [HttpGet]
        [PermissionAuthorize(AppFeatureConstants.ESSL_SYNC, Actions.View)]
        public Task<IActionResult> Logs(int page = 1, int size = 10)
            => Run(async () => (await _api.GetAsync<ApiResponse<PagedResult<EsslSyncHistoryDto>>>(
                $"EsslSync/logs?PageNumber={Math.Max(1, page)}&PageSize={Math.Clamp(size, 1, 100)}"))?.Data);

        [HttpGet]
        [PermissionAuthorize(AppFeatureConstants.ESSL_SYNC, Actions.View)]
        public Task<IActionResult> Unmapped()
            => Run(async () => (await _api.GetAsync<ApiResponse<List<EsslUnmappedEmployeeDto>>>("EsslSync/unmapped"))?.Data);

        public class SyncControlModel
        {
            public bool Enabled { get; set; }
            public int IntervalMinutes { get; set; } = 5;
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [PermissionAuthorize(AppFeatureConstants.ESSL_SYNC, Actions.Configure)]
        public async Task<IActionResult> SaveSettings([FromBody] SyncControlModel model)
        {
            try
            {
                var r = await _api.PostAsync<ApiResponse<object>>("EsslSync/settings", model);
                return Json(new { success = r?.Success ?? false, message = r?.Message });
            }
            catch (ApiException ex)
            {
                return new JsonResult(new { success = false, message = Friendly(ex.StatusCode) }) { StatusCode = ex.StatusCode };
            }
            catch (Exception)
            {
                return new JsonResult(new { success = false, message = "Unable to save settings." }) { StatusCode = 500 };
            }
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [PermissionAuthorize(AppFeatureConstants.ESSL_SYNC, Actions.Sync)]
        public async Task<IActionResult> ResetStuck()
        {
            try
            {
                var r = await _api.PostAsync<ApiResponse<object>>("EsslSync/reset-stuck", new { });
                return Json(new { success = r?.Success ?? false, message = r?.Message });
            }
            catch (ApiException ex)
            {
                return new JsonResult(new { success = false, message = Friendly(ex.StatusCode) }) { StatusCode = ex.StatusCode };
            }
            catch (Exception)
            {
                return new JsonResult(new { success = false, message = "Unable to reset." }) { StatusCode = 500 };
            }
        }

        private static string Friendly(int code) => code switch
        {
            401 => "Your session has expired. Please sign in again.",
            403 => "You do not have permission to perform this action.",
            _ => "The request could not be completed."
        };

        private async Task<IActionResult> Run(Func<Task<object?>> call)
        {
            try
            {
                return Json(new { success = true, data = await call() });
            }
            catch (ApiException ex)
            {
                return new JsonResult(new { success = false, message = Friendly(ex.StatusCode) }) { StatusCode = ex.StatusCode };
            }
            catch (Exception)
            {
                return new JsonResult(new { success = false, message = "Something went wrong. Please try again." })
                { StatusCode = 500 };
            }
        }
    }
}
