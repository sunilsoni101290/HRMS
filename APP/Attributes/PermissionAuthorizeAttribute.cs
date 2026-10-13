using APP.Services.Interfaces;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;

namespace APP.Attributes
{
    // MVC page/action gate on Feature + Action, e.g.
    //   [PermissionAuthorize(AppFeatureConstants.RBAC, Actions.Edit)]
    // Runs after JwtAuthorize (which owns the "not logged in -> Login"
    // redirect, so an anonymous request is left alone here). Denied
    // requests get HTTP 403 (a small JSON body for AJAX calls, a plain
    // "Access denied" page otherwise). Multiple attributes = all required.
    // The API enforces the same permission independently, so this is not
    // the only line of defence.
    [AttributeUsage(AttributeTargets.Class | AttributeTargets.Method, AllowMultiple = true)]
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
            if (string.IsNullOrEmpty(context.HttpContext.Session.GetString("AccessToken")))
                return; // JwtAuthorizeAttribute handles the redirect to Login

            var permissions = context.HttpContext.RequestServices.GetRequiredService<IPermissionContext>();

            if (await permissions.CanAsync(FeatureCode, Action))
                return;

            var isAjax = string.Equals(context.HttpContext.Request.Headers["X-Requested-With"], "XMLHttpRequest",
                StringComparison.OrdinalIgnoreCase);

            context.Result = isAjax
                ? new JsonResult(new { success = false, message = "You do not have permission to perform this action." })
                  { StatusCode = StatusCodes.Status403Forbidden }
                : new ContentResult
                  {
                      StatusCode = StatusCodes.Status403Forbidden,
                      ContentType = "text/html; charset=utf-8",
                      Content = "<h3 style='font-family:sans-serif;padding:40px'>Access denied (403)</h3>" +
                                "<p style='font-family:sans-serif;padding:0 40px'>You do not have permission to open this page.</p>"
                  };
        }
    }
}
