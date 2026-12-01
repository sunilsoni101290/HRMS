using Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace Application.Services.Permissions
{
    // Hierarchical menu gate. A module (parent feature) that HAS its own View
    // permission acts as a gate: if a role/user does not hold that View, every
    // feature underneath it is unavailable - in the sidebar AND in the
    // authorization engine - while the children's own saved permissions stay
    // untouched, so re-enabling the module restores them exactly.
    // A parent with no View permission has no gate (nothing to switch off).
    public static class MenuGate
    {
        // allowedViewCodes: feature codes whose View (or Index) the user holds.
        // Returns the feature codes blocked by a disabled ancestor module.
        public static async Task<HashSet<string>> BlockedCodesAsync(ApplicationDbContext db, ISet<string> allowedViewCodes)
        {
            var feats = await db.AppFeatures.AsNoTracking()
                .Where(f => !f.IsDeleted)
                .Select(f => new { f.Id, f.Code, f.ParentFeatureId })
                .ToListAsync();

            var gateCodes = (await db.Permissions.AsNoTracking()
                    .Where(p => p.IsActive && !p.IsDeleted && p.Action == "View")
                    .Select(p => p.FeatureId)
                    .Distinct()
                    .ToListAsync())
                .Where(c => !string.IsNullOrEmpty(c))
                .ToHashSet(StringComparer.OrdinalIgnoreCase);

            var byId = feats.GroupBy(f => f.Id).ToDictionary(g => g.Key, g => g.First());
            var blocked = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (var f in feats)
            {
                var parentId = f.ParentFeatureId;
                for (var guard = 0; !string.IsNullOrEmpty(parentId) && guard < 20 && byId.TryGetValue(parentId, out var a); guard++)
                {
                    if (gateCodes.Contains(a.Code) && !allowedViewCodes.Contains(a.Code))
                    {
                        blocked.Add(f.Code);
                        break;
                    }
                    parentId = a.ParentFeatureId;
                }
            }
            return blocked;
        }
    }
}
