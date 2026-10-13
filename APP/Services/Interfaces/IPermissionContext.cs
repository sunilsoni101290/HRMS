namespace APP.Services.Interfaces
{
    // MVC-side view of the CURRENT user's permissions (Feature + Action),
    // sourced from the API's central engine (api/rbac/my-permissions) - the
    // MVC project has no database access, so this is the one place it asks
    // "can this user do X?". Loaded at most once per request and cached in
    // Session for a short window. Use it for page gates
    // ([PermissionAuthorize]) and button/menu visibility in views; the API
    // still re-checks every call, so this is UX + defence in depth, never
    // the only control.
    public interface IPermissionContext
    {
        Task<bool> CanAsync(string featureCode, string action);
        Task<bool> CanViewAsync(string featureCode);
        Task<bool> CanCreateAsync(string featureCode);
        Task<bool> CanEditAsync(string featureCode);
        Task<bool> CanDeleteAsync(string featureCode);
        Task<bool> CanApproveAsync(string featureCode);
    }
}
