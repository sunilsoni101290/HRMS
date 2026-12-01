using API.Filters;
using Application.DTOs.Rbac;
using Application.Interfaces.Permissions;
using Application.Interfaces.Rbac;
using Domain.Helper;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace API.Controllers
{
    #region RBAC Console API

    // Every endpoint is gated server-side by [PermissionAuthorize] against
    // the RBAC feature (central engine) - hiding UI is never the control.
    // Acting user / tenant come from the JWT claims only. The two
    // "my-permissions"/"check" endpoints only need a valid login: they
    // return the caller's OWN permission set (used by the MVC layer to
    // authorize pages/buttons).
    [ApiController]
    [Route("api/rbac")]
    [Authorize]
    public class RbacController : ControllerBase
    {
        private readonly IRbacService _service;
        private readonly IRbacAuditService _audit;
        private readonly IPermissionService _permissions;

        public RbacController(IRbacService service, IRbacAuditService audit, IPermissionService permissions)
        {
            _service = service;
            _audit = audit;
            _permissions = permissions;
        }

        private string? ActingUserId => User.FindFirst("UserId")?.Value;
        private string? TenantId => User.FindFirst("TenantId")?.Value;

        // ---- caller's own permissions (any authenticated user) ----

        [HttpGet("my-permissions")]
        public async Task<IActionResult> MyPermissions()
            => Ok(await _permissions.GetUserPermissionsAsync(ActingUserId));

        [HttpGet("check")]
        public async Task<IActionResult> Check([FromQuery] string feature, [FromQuery] string action)
            => Ok(new { allowed = await _permissions.HasPermissionAsync(ActingUserId, feature, action) });

        // ---- console data ----

        [HttpGet("summary")]
        [PermissionAuthorize(AppFeatureConstants.RBAC, Actions.View)]
        public async Task<IActionResult> Summary()
            => Ok(await _service.GetSummaryAsync(TenantId!));

        [HttpGet("roles")]
        [PermissionAuthorize(AppFeatureConstants.RBAC, Actions.View)]
        public async Task<IActionResult> Roles()
            => Ok(await _service.GetRolesAsync(TenantId!));

        [HttpGet("features")]
        [PermissionAuthorize(AppFeatureConstants.RBAC, Actions.View)]
        public async Task<IActionResult> Features()
            => Ok(await _service.GetFeatureTreeAsync());

        [HttpGet("roles/{roleId}/permissions")]
        [PermissionAuthorize(AppFeatureConstants.RBAC, Actions.View)]
        public async Task<IActionResult> RolePermissions(string roleId)
            => Ok(await _service.GetRolePermissionsAsync(roleId, TenantId!));

        [HttpPut("roles/{roleId}/permissions")]
        [PermissionAuthorize(AppFeatureConstants.RBAC, Actions.Edit)]
        public async Task<IActionResult> SaveRolePermissions(string roleId, [FromBody] RbacSaveRolePermissionsDto dto)
        {
            var result = await _service.SaveRolePermissionsAsync(roleId, dto?.PermissionIds ?? new(), ActingUserId!, TenantId!);
            return result.Success ? Ok(result) : BadRequest(new { Message = result.Message });
        }

        [HttpGet("users")]
        [PermissionAuthorize(AppFeatureConstants.RBAC, Actions.View)]
        public async Task<IActionResult> Users([FromQuery] string? search)
            => Ok(await _service.SearchUsersAsync(search, TenantId!));

        [HttpGet("users/{userId}/roles")]
        [PermissionAuthorize(AppFeatureConstants.RBAC, Actions.View)]
        public async Task<IActionResult> UserRoles(string userId)
            => Ok(await _service.GetUserRolesAsync(userId, TenantId!));

        [HttpPut("users/{userId}/roles")]
        [PermissionAuthorize(AppFeatureConstants.RBAC, Actions.Edit)]
        public async Task<IActionResult> SaveUserRoles(string userId, [FromBody] RbacSaveUserRolesDto dto)
        {
            var result = await _service.SaveUserRolesAsync(userId, dto?.RoleIds ?? new(), ActingUserId!, TenantId!);
            return result.Success ? Ok(result) : BadRequest(new { Message = result.Message });
        }

        [HttpGet("audit")]
        [PermissionAuthorize(AppFeatureConstants.RBAC, Actions.View)]
        public async Task<IActionResult> Audit([FromQuery] int take = 100)
            => Ok(await _audit.GetRecentAsync(take));
    }

    #endregion
}
