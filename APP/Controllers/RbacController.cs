using APP.Attributes;
using APP.Helpers;
using APP.Models.DTOs;
using APP.Services.Interfaces;
using Domain.Helper;
using Microsoft.AspNetCore.Mvc;
using Newtonsoft.Json;

namespace APP.Controllers
{
    #region RBAC Console Controller

    // Role Based Access Control console: summary + architecture, Role ->
    // Permissions matrix, User -> Roles assignment, RBAC audit trail.
    // Reuses the existing Role / User / Feature / Permission screens for
    // their CRUD (linked from the Overview tab) rather than duplicating
    // them. Every action is gated by [PermissionAuthorize] (Feature +
    // Action via the central engine) and the AJAX endpoints proxy to
    // api/rbac, which re-checks the same permission - the acting user and
    // tenant never come from the browser, only from the JWT.
    [JwtAuthorize]
    public class RbacController : Controller
    {
        private readonly IApiService _api;

        public RbacController(IApiService api)
        {
            _api = api;
        }

        [HttpGet]
        [PermissionAuthorize(AppFeatureConstants.RBAC, Actions.View)]
        public IActionResult Index() => View();

        // ---------------- AJAX (JSON) ----------------

        [HttpGet]
        [PermissionAuthorize(AppFeatureConstants.RBAC, Actions.View)]
        public Task<IActionResult> Summary()
            => Run(async () => await _api.GetAsync<RbacSummaryDto>("rbac/summary"));

        [HttpGet]
        [PermissionAuthorize(AppFeatureConstants.RBAC, Actions.View)]
        public Task<IActionResult> Features()
            => Run(async () => await _api.GetAsync<List<RbacFeatureNodeDto>>("rbac/features"));

        [HttpGet]
        [PermissionAuthorize(AppFeatureConstants.RBAC, Actions.View)]
        public Task<IActionResult> Roles()
            => Run(async () => await _api.GetAsync<List<RbacRoleLookupDto>>("rbac/roles"));

        [HttpGet]
        [PermissionAuthorize(AppFeatureConstants.RBAC, Actions.View)]
        public Task<IActionResult> RolePermissions(string roleId)
            => Run(async () => await _api.GetAsync<List<RbacRolePermissionRowDto>>(
                $"rbac/roles/{Uri.EscapeDataString(roleId)}/permissions"));

        [HttpPost]
        [ValidateAntiForgeryToken]
        [PermissionAuthorize(AppFeatureConstants.RBAC, Actions.Edit)]
        public Task<IActionResult> SaveRolePermissions(string roleId, [FromBody] RbacSaveRolePermissionsDto dto)
            => Run(async () => await _api.PutAsync<RbacOperationResult>(
                $"rbac/roles/{Uri.EscapeDataString(roleId)}/permissions", dto));

        [HttpGet]
        [PermissionAuthorize(AppFeatureConstants.RBAC, Actions.View)]
        public Task<IActionResult> Users(string? search)
            => Run(async () => await _api.GetAsync<List<RbacUserLookupDto>>(
                $"rbac/users?search={Uri.EscapeDataString(search ?? "")}"));

        [HttpGet]
        [PermissionAuthorize(AppFeatureConstants.RBAC, Actions.View)]
        public Task<IActionResult> UserRoles(string userId)
            => Run(async () => await _api.GetAsync<List<RbacUserRoleRowDto>>(
                $"rbac/users/{Uri.EscapeDataString(userId)}/roles"));

        [HttpPost]
        [ValidateAntiForgeryToken]
        [PermissionAuthorize(AppFeatureConstants.RBAC, Actions.Edit)]
        public Task<IActionResult> SaveUserRoles(string userId, [FromBody] RbacSaveUserRolesDto dto)
            => Run(async () => await _api.PutAsync<RbacOperationResult>(
                $"rbac/users/{Uri.EscapeDataString(userId)}/roles", dto));

        [HttpGet]
        [PermissionAuthorize(AppFeatureConstants.RBAC, Actions.View)]
        public Task<IActionResult> Audit()
            => Run(async () => await _api.GetAsync<List<RbacAuditLogDto>>("rbac/audit?take=100"));

        // One consistent JSON envelope for success / validation error /
        // unauthorized / forbidden / server error: { success, message, data }.
        private async Task<IActionResult> Run(Func<Task<object?>> call)
        {
            try
            {
                var data = await call();
                return Json(new { success = true, data });
            }
            catch (ApiException ex)
            {
                string? message = null;
                try { message = JsonConvert.DeserializeAnonymousType(ex.ResponseContent ?? "", new { Message = "" })?.Message; }
                catch { /* body wasn't JSON */ }

                message ??= ex.StatusCode switch
                {
                    403 => "You do not have permission to perform this action.",
                    404 => "The requested item was not found.",
                    _ => "The request could not be completed."
                };

                return new JsonResult(new { success = false, message }) { StatusCode = ex.StatusCode };
            }
            catch (UnauthorizedAccessException)
            {
                return new JsonResult(new { success = false, message = "Your session has expired. Please sign in again." })
                { StatusCode = StatusCodes.Status401Unauthorized };
            }
            catch (Exception)
            {
                return new JsonResult(new { success = false, message = "Something went wrong. Please try again." })
                { StatusCode = StatusCodes.Status500InternalServerError };
            }
        }
    }

    #endregion
}
