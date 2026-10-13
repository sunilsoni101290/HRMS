using APP.Attributes;
using APP.Helpers;
using APP.Models.DTOs;
using APP.Services.Interfaces;
using Microsoft.AspNetCore.Mvc;

namespace APP.Controllers
{
    #region Role Controller

    // "Roles & Permissions" page (Role list + Menu Access / Action
    // Permissions editor). Role Management stays System Configurator ONLY
    // (same lock-down as before); the real, data-driven check is still
    // IRoleService.EnsurePermissionAsync on the API side, so actingUserId is
    // appended to every call. The permission matrix itself is read/saved via
    // the central RBAC endpoints (RbacController -> api/rbac), which re-check
    // Feature + Action and write the RBAC audit trail.
    [JwtAuthorize]
    [SystemConfiguratorOnly]
    public class RoleController : Controller
    {
        private readonly IApiService _apiService;
        private readonly string _tenantId;
        private readonly string _userId;

        public RoleController(IApiService apiService)
        {
            _apiService = apiService;
            _tenantId = SessionHelper.GetActiveTenantId;
            _userId = SessionHelper.GetActiveUserId;
        }

        private string Acting => $"actingUserId={Uri.EscapeDataString(_userId ?? "")}";

        [HttpGet]
        public IActionResult Index() => View();

        // ---------------- AJAX (JSON) ----------------

        [HttpGet]
        public Task<IActionResult> List()
            => Run(async () => await _apiService.GetAsync<List<RoleListDto>>($"role?{Acting}"));

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Save([FromBody] RoleDto dto)
        {
            if (dto == null || string.IsNullOrWhiteSpace(dto.Name))
                return BadRequestJson("Role name is required.");

            dto.Name = dto.Name.Trim();
            if (dto.Name.Length > 100) return BadRequestJson("Role name must be 100 characters or fewer.");
            if (!string.IsNullOrWhiteSpace(dto.Code) && dto.Code.Trim().Length > 50)
                return BadRequestJson("Role code must be 50 characters or fewer.");
            dto.Code = string.IsNullOrWhiteSpace(dto.Code) ? null : dto.Code.Trim();

            try
            {
                if (string.IsNullOrWhiteSpace(dto.Id))
                {
                    dto.TenantId = _tenantId;
                    dto.CreatedBy = _userId;
                    await _apiService.PostAsync<dynamic>($"role?{Acting}", dto);
                }
                else
                {
                    dto.ModifiedBy = _userId;
                    dto.ModifiedOn = DateTime.UtcNow;
                    await _apiService.PutAsync<dynamic>($"role/{Uri.EscapeDataString(dto.Id)}?{Acting}", dto);
                }

                return Json(new { success = true, message = "Role saved successfully." });
            }
            catch (ApiException ex) when (ex.StatusCode == 403 || ex.StatusCode == 401)
            {
                return new JsonResult(new { success = false, message = "You do not have permission to manage roles." }) { StatusCode = ex.StatusCode };
            }
            catch (Exception)
            {
                return BadRequestJson("A role with this name already exists, or the request was invalid.");
            }
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public Task<IActionResult> ToggleActive(string id)
            => Run(async () =>
            {
                await _apiService.PutAsync<dynamic>($"role/toggle-active/{Uri.EscapeDataString(id)}?{Acting}", new { });
                return (object?)new { done = true };
            });

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Delete(string id)
        {
            try
            {
                var ok = await _apiService.DeleteAsync($"role/{Uri.EscapeDataString(id)}?{Acting}");
                if (!ok) return BadRequestJson("This role still has users assigned to it - reassign them first.");
                return Json(new { success = true, message = "Role deleted successfully." });
            }
            catch (Exception)
            {
                return BadRequestJson("This role still has users assigned to it - reassign them first.");
            }
        }

        private IActionResult BadRequestJson(string message)
            => new JsonResult(new { success = false, message }) { StatusCode = 400 };

        private async Task<IActionResult> Run(Func<Task<object?>> call)
        {
            try
            {
                return Json(new { success = true, data = await call() });
            }
            catch (ApiException ex)
            {
                var message = ex.StatusCode switch
                {
                    401 => "Your session has expired. Please sign in again.",
                    403 => "You do not have permission to perform this action.",
                    _ => "The request could not be completed."
                };
                return new JsonResult(new { success = false, message }) { StatusCode = ex.StatusCode };
            }
            catch (Exception)
            {
                return new JsonResult(new { success = false, message = "Something went wrong. Please try again." }) { StatusCode = 500 };
            }
        }
    }

    #endregion
}
