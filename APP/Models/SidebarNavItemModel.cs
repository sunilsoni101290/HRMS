using APP.Models.DTOs;

namespace APP.Models
{
    // View model for the recursive sidebar partial (_SidebarNavItem). Carries
    // the already role/permission-filtered menu list the layout loaded, so
    // the partial never queries anything itself and can never render an
    // entry the user is not allowed to see.
    public class SidebarNavItemModel
    {
        public AppFeatureDto Item { get; set; } = default!;
        public List<AppFeatureDto> Menus { get; set; } = new();
        public string CurrentPath { get; set; } = "";
        public HashSet<string> FavoriteIds { get; set; } = new();
        public int Level { get; set; }

        public List<AppFeatureDto> ChildrenOf(AppFeatureDto parent)
            => Menus.Where(x => x.ParentFeatureId == parent.Id).OrderBy(x => x.DisplayOrder).ToList();

        // A leaf is active when the current path starts with its URL (the
        // same prefix rule the sidebar always used); a group is active when
        // any descendant is. Depth-capped so bad data (a cycle) can't loop.
        public bool IsActive(AppFeatureDto item, Func<string, string> resolveUrl, int depth = 0)
        {
            if (depth > 8) return false;

            var children = ChildrenOf(item);
            if (children.Count > 0)
                return children.Any(c => IsActive(c, resolveUrl, depth + 1));

            if (string.IsNullOrEmpty(item.Url)) return false;

            // A link may carry a #fragment (e.g. an RBAC console tab); the
            // server only sees the path, so match on the path part.
            var path = resolveUrl(item.Url).ToLower();
            var hash = path.IndexOf('#');
            if (hash >= 0) path = path.Substring(0, hash);

            return path.Length > 0 && CurrentPath.StartsWith(path);
        }
    }
}
