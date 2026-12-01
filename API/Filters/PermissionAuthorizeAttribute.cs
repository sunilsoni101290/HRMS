using Application.Interfaces.Permissions;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;

namespace API.Filters
{
    // Server-side Feature + Action gate for API endpoints, backed by the
    // single central engine (IPermissionService.HasPermissionAsync:
    // UserRoles -> active Role -> RolePermissions(IsAllowed) -> active
    // Permission). Usage:
    //
    //   [PermissionAuthorize(AppFeatureConstants.PAYROLL, Actions.Process)]
    //
    // Multiple attributes on one action are ALL required. Not logged in ->
    // 401, logged in without the permission -> 403. The user id always
    // comes from the validated JWT ("UserId" claim), never from the request
    // body/query, so a direct API call cannot spoof another user.
    [AttributeUsage(AttributeTargets.Class | AttributeTargets.Method, AllowMultiple = true, Inherited = true)]
    public class PermissionAuthorizeAttribute : Attribute, IAsyncAuthorizationFilter
    {
        public string FeatureCode { get; }
        public string Action { get; }

        public PermissionAuthorizeAttribute(string featureCode, string action)
        {
            FeatureCode = featureCode;
            Action = action;
        }

        public async Task OnAuthorizationAsync(AuthorizationFilterContext context)
        {
            var user = context.HttpContext.User;

            if (user?.Identity?.IsAuthenticated != true)
            {
                context.Result = new UnauthorizedObjectResult(new
                {
                    Message = "Authentication is required.",
                    ErrorCode = "UNAUTHENTICATED"
                });
                return;
            }

            var userId = user.FindFirst("UserId")?.Value;
            var permissions = context.HttpContext.RequestServices.GetRequiredService<IPermissionService>();

            if (!await permissions.HasPermissionAsync(userId, FeatureCode, Action))
            {
                context.Result = new ObjectResult(new
                {
                    Message = "You do not have permission to perform this action.",
                    ErrorCode = "FORBIDDEN",
                    Feature = FeatureCode,
                    Action
                })
                { StatusCode = StatusCodes.Status403Forbidden };
            }
        }
    }
}
