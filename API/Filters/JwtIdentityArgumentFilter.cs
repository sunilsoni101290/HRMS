using System.Security.Claims;
using Microsoft.AspNetCore.Mvc.Filters;

namespace API.Filters
{
    /// <summary>
    /// Many API actions take <c>actingUserId</c> / <c>tenantId</c> as plain action parameters (bound from the query string) and the APP simply
    /// appends them. Any caller with a valid JWT could therefore send somebody else's id and act as them. This global filter makes the
    /// signed-in token the only source of truth: when the request is authenticated, those arguments are overwritten with the JWT's
    /// <c>UserId</c> / <c>TenantId</c> claims before the action runs. Anonymous requests and actions without such parameters are untouched.
    /// </summary>
    public class JwtIdentityArgumentFilter : IActionFilter
    {
        public void OnActionExecuting(ActionExecutingContext context)
        {
            var user = context.HttpContext.User;
            if (user?.Identity?.IsAuthenticated != true) return;
            var userId = user.FindFirst("UserId")?.Value;
            var tenantId = user.FindFirst("TenantId")?.Value;

            foreach (var key in context.ActionArguments.Keys.ToList())
            {
                if (context.ActionArguments[key] is not string) continue;
                if (!string.IsNullOrEmpty(userId) && string.Equals(key, "actingUserId", StringComparison.OrdinalIgnoreCase))
                    context.ActionArguments[key] = userId;
                else if (!string.IsNullOrEmpty(tenantId) && string.Equals(key, "tenantId", StringComparison.OrdinalIgnoreCase))
                    context.ActionArguments[key] = tenantId;
            }
        }

        public void OnActionExecuted(ActionExecutedContext context) { }
    }
}
