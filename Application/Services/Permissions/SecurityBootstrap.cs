using Domain.Helper;
using Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace Application.Services.Permissions
{
    // Bootstrap authority for the security-administration screens ONLY.
    //
    // Permissions are no longer seeded - they are created from the UI. With
    // an empty Permissions table nobody would hold the "Permission" /
    // "Role" / "RBAC" / "Feature" permissions needed to open the very pages
    // that create permissions. So a user holding the active System
    // Configurator role is always allowed to administer these four security
    // features. Nothing else is granted: every business feature (Employee,
    // Payroll, ...) still needs a UI-created Permission assigned to a role.
    public static class SecurityBootstrap
    {
        private static readonly string[] Features =
        {
            AppFeatureConstants.PERMISSION,
            AppFeatureConstants.ROLE,
            AppFeatureConstants.RBAC,
            AppFeatureConstants.APP_FEATURE
        };

        public static IReadOnlyList<string> FeatureCodes => Features;

        public static bool Covers(string? featureCode)
            => !string.IsNullOrEmpty(featureCode) && Features.Contains(featureCode, StringComparer.OrdinalIgnoreCase);

        public static async Task<bool> IsSystemConfiguratorAsync(ApplicationDbContext db, string? userId)
        {
            if (string.IsNullOrEmpty(userId)) return false;

            return await (
                from ur in db.UserRoles.AsNoTracking()
                join r in db.Roles.AsNoTracking() on ur.RoleId equals r.Id
                where ur.UserId == userId && !ur.IsDeleted && r.IsActive
                      && r.Code == ConstantHelper.SYSTEM_CONFIGURATOR
                select ur.Id
            ).AnyAsync();
        }
    }
}
