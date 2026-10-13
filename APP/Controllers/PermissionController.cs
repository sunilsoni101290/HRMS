using APP.Attributes;
using APP.Helpers;
using APP.Models.DTOs;
using APP.Services.Interfaces;
using Microsoft.AspNetCore.Mvc;
using Newtonsoft.Json;

namespace APP.Controllers
{
    // Permission Management (the Permission master, created from the UI).
    // System Configurator ONLY: [SystemConfiguratorOnly] stops the page from
    // opening for anyone else, and every action below proxies to api/permission,
    // which re-checks the System Configurator role + Feature/Action
    // permission and the service re-checks again - hiding buttons is never
    // the only protection.
    [JwtAuthorize]
    [SystemConfiguratorOnly]
    public class PermissionController : Controller
    {
        private readonly IApiService _api;

        public PermissionController(IApiService api)
        {
            _api = api;
        }

        [HttpGet]
        public IActionResult Index() => View();

        [HttpGet]
        public Task<IActionResult> List()
            => Run(async () => await _api.GetAsync<List<PermissionListDto>>("permission"));

        [HttpGet]
        public Task<IActionResult> Features()
            => Run(async () => await _api.GetAsync<List<PermissionFeatureLookupDto>>("permission/features"));

        [HttpGet]
        public Task<IActionResult> Actions()
            => Run(async () => await _api.GetAsync<List<string>>("permission/actions"));

        [HttpPost]
        [ValidateAntiForgeryToken]
        public Task<IActionResult> Save([FromBody] PermissionDto dto)
            => Run(async () =>
            {
                if (string.IsNullOrWhiteSpace(dto?.Id))
                    return (object?)await _api.PostAsync<object>("permission", dto!);
                return await _api.PutAsync<object>($"permission/{Uri.EscapeDataString(dto.Id)}", dto);
            });

        [HttpPost]
        [ValidateAntiForgeryToken]
        public Task<IActionResult> SaveBulk([FromBody] CreatePermissionsBulkRequestDto dto)
            => Run(async () => (object?)await _api.PostAsync<object>("permission/bulk", dto!));

        [HttpPost]
        [ValidateAntiForgeryToken]
        public Task<IActionResult> SaveMatrix([FromBody] CreatePermissionsMatrixRequestDto dto)
            => Run(async () => (object?)await _api.PostAsync<object>("permission/bulk-matrix", dto!));

        [HttpPost]
        [ValidateAntiForgeryToken]
        public Task<IActionResult> SetActive(string id, bool value)
            => Run(async () => await _api.PutAsync<object>($"permission/{Uri.EscapeDataString(id)}/active?value={(value ? "true" : "false")}", new { }));

        [HttpPost]
        [ValidateAntiForgeryToken]
        public Task<IActionResult> Delete(string id)
            => Run(async () =>
            {
                await _api.DeleteAsync($"permission/{Uri.EscapeDataString(id)}");
                return (object?)new { done = true };
            });

        // One JSON envelope: { success, message, data }. The API's own
        // validation message (duplicate / in-use / invalid) is passed through.
        private async Task<IActionResult> Run(Func<Task<object?>> call)
        {
            try
            {
                return Json(new { success = true, data = await call() });
            }
            catch (ApiException ex)
            {
                string? message = null;
                object? errors = null;
                try
                {
                    var parsed = JsonConvert.DeserializeAnonymousType(ex.ResponseContent ?? "", new { Message = "", ErrorCode = "", Errors = (List<BulkPermissionErrorDto>?)null });
                    message = parsed?.Message;
                    errors = parsed?.Errors;
                }
                catch { /* not JSON */ }

                message ??= ex.StatusCode switch
                {
                    401 => "Your session has expired. Please sign in again.",
                    403 => "You do not have permission to perform this action.",
                    404 => "The requested item was not found.",
                    _ => "The request could not be completed."
                };

                return new JsonResult(new { success = false, message, errors }) { StatusCode = ex.StatusCode };
            }
            catch (Exception)
            {
                return new JsonResult(new { success = false, message = "Something went wrong. Please try again." }) { StatusCode = 500 };
            }
        }
    }
}
