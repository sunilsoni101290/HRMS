using Domain.Helper;
using Infrastructure;
using Microsoft.EntityFrameworkCore;
using static Domain.Enums.EnumExtensions;

namespace Application.Services.Overtime
{
    // Same permission model as WfhRequestService/ShortLeaveRequestService
    // (copied, like every module here): HR/Admin = holds View on ATTENDANCE
    // through any assigned role; employee id is resolved from User.Id, never
    // trusted from client input.
    internal static class OvertimeAccess
    {
        public static async Task<string?> GetActingEmployeeIdAsync(ApplicationDbContext db, string? userId)
        {
            if (string.IsNullOrEmpty(userId)) return null;
            var user = await db.Users.AsNoTracking().FirstOrDefaultAsync(x => x.Id == userId);
            return user?.EmployeeId;
        }

        public static async Task<bool> IsHrOrAdminAsync(ApplicationDbContext db, string? userId)
        {
            if (string.IsNullOrEmpty(userId)) return false;
            return await (
                from ur in db.UserRoles
                join rp in db.RolePermissions.Where(x => x.IsAllowed) on ur.RoleId equals rp.RoleId
                join p in db.Permissions.Where(x => x.FeatureId == AppFeatureConstants.ATTENDANCE && x.Action == Actions.View)
                    on rp.PermissionId equals p.Id
                where ur.UserId == userId
                select p.Id
            ).AnyAsync();
        }

        public static string FullName(Domain.Entities.Employee? e)
            => e == null ? string.Empty : $"{e.FirstName} {e.LastName}".Trim();
    }
}
