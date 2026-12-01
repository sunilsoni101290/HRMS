using Application.DTOs.Permissions;

namespace Application.Interfaces.Permissions
{
    public interface IPermissionService
    {
        // Permission Management CRUD - System Configurator ONLY (see
        // EnsurePermissionAsync in PermissionService). actingUserId is
        // always passed explicitly rather than trusted implicitly, same
        // convention as IErrorLogService/IDatabaseManagementService.
        Task<List<PermissionListDto>> GetAllAsync(string actingUserId);
        Task<PermissionDto> GetByIdAsync(string id, string actingUserId);
        Task<string> CreateAsync(PermissionDto dto, string actingUserId);
        Task<string> UpdateAsync(string id, PermissionDto dto, string actingUserId);
        Task<CreatePermissionsBulkResultDto> CreateBulkAsync(CreatePermissionsBulkRequestDto request, string actingUserId);
        Task<CreatePermissionsMatrixResultDto> CreateMatrixAsync(CreatePermissionsMatrixRequestDto request, string actingUserId);
        Task<bool> DeleteAsync(string id, string actingUserId);
        Task SetActiveAsync(string id, bool isActive, string actingUserId);
        Task<List<PermissionFeatureLookupDto>> GetFeatureLookupAsync(string actingUserId);

        // ---- Central authorization engine (Feature + Action) ----
        // The single permission check used by the API [PermissionAuthorize]
        // filter, the MVC layer (via api/rbac/my-permissions) and the RBAC
        // console. Active roles only, allowed + active permissions only.
        // Backed by a per-user cache ("UserPermissions:{userId}") that is
        // invalidated by PermissionCache.Reset() on any RBAC change.
        Task<bool> HasPermissionAsync(string? userId, string featureCode, string action);

        // Distinct "FEATURE_CODE:Action" strings the user holds.
        Task<IReadOnlyList<string>> GetUserPermissionsAsync(string? userId);

        Task<bool> CanViewAsync(string? userId, string featureCode);
        Task<bool> CanCreateAsync(string? userId, string featureCode);
        Task<bool> CanEditAsync(string? userId, string featureCode);
        Task<bool> CanDeleteAsync(string? userId, string featureCode);
        Task<bool> CanApproveAsync(string? userId, string featureCode);
    }
}
