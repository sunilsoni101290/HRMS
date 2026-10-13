using Microsoft.Extensions.Primitives;

namespace Application.Services.Permissions
{
    // Process-wide invalidation switch for the cached per-user permission
    // sets ("UserPermissions:{userId}" entries in IMemoryCache - see
    // PermissionService.GetUserPermissionsAsync). Every cached entry is
    // linked to the current token, so Reset() drops all of them at once.
    // Called from every place that changes who can do what: role
    // permission changes, user-role changes, permission/role (de)activation.
    // Static on purpose so services that don't take IPermissionService
    // (RoleService, UserService) can still invalidate.
    public static class PermissionCache
    {
        private static readonly object _lock = new();
        private static CancellationTokenSource _cts = new();

        public static IChangeToken GetChangeToken()
        {
            lock (_lock)
            {
                return new CancellationChangeToken(_cts.Token);
            }
        }

        public static void Reset()
        {
            lock (_lock)
            {
                _cts.Cancel();
                _cts.Dispose();
                _cts = new CancellationTokenSource();
            }
        }

        public static string KeyFor(string userId) => $"UserPermissions:{userId}";
    }
}
