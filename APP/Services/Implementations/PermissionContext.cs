using APP.Services.Interfaces;
using Domain.Helper;
using Newtonsoft.Json;

namespace APP.Services.Implementations
{
    public class PermissionContext : IPermissionContext
    {
        private const string SessionKey = "RbacPermissions";
        private static readonly TimeSpan SessionTtl = TimeSpan.FromSeconds(60);

        private readonly IApiService _api;
        private readonly IHttpContextAccessor _http;
        private HashSet<string>? _set; // per-request

        public PermissionContext(IApiService api, IHttpContextAccessor http)
        {
            _api = api;
            _http = http;
        }

        public async Task<bool> CanAsync(string featureCode, string action)
        {
            if (string.IsNullOrEmpty(featureCode) || string.IsNullOrEmpty(action))
                return false;

            var set = await LoadAsync();
            return set.Contains($"{featureCode}:{action}");
        }

        public Task<bool> CanViewAsync(string featureCode) => CanAsync(featureCode, Actions.View);
        public Task<bool> CanCreateAsync(string featureCode) => CanAsync(featureCode, Actions.Create);
        public Task<bool> CanEditAsync(string featureCode) => CanAsync(featureCode, Actions.Edit);
        public Task<bool> CanDeleteAsync(string featureCode) => CanAsync(featureCode, Actions.Delete);
        public Task<bool> CanApproveAsync(string featureCode) => CanAsync(featureCode, Actions.Approve);

        private async Task<HashSet<string>> LoadAsync()
        {
            if (_set != null) return _set;

            var session = _http.HttpContext?.Session;

            try
            {
                var cachedJson = session?.GetString(SessionKey);
                if (!string.IsNullOrEmpty(cachedJson))
                {
                    var cached = JsonConvert.DeserializeObject<CachedPermissions>(cachedJson);
                    if (cached != null && DateTime.UtcNow - cached.LoadedAtUtc < SessionTtl)
                        return _set = new HashSet<string>(cached.Items, StringComparer.OrdinalIgnoreCase);
                }
            }
            catch { /* corrupt cache entry - reload below */ }

            try
            {
                var items = await _api.GetAsync<List<string>>("rbac/my-permissions") ?? new List<string>();
                _set = new HashSet<string>(items, StringComparer.OrdinalIgnoreCase);

                session?.SetString(SessionKey, JsonConvert.SerializeObject(
                    new CachedPermissions { LoadedAtUtc = DateTime.UtcNow, Items = items }));
            }
            catch
            {
                // Fail closed: if the permission set can't be loaded the
                // user has no permissions for this request (and nothing is
                // cached, so the next request retries).
                _set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            }

            return _set;
        }

        private class CachedPermissions
        {
            public DateTime LoadedAtUtc { get; set; }
            public List<string> Items { get; set; } = new();
        }
    }
}
