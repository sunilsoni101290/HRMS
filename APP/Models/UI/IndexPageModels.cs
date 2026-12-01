namespace APP.Models.UI
{
    // View models for the shared Index-page partials (Views/Shared/_Index*.cshtml).
    // Every module's Index page builds the same header / row-action markup from these,
    // so the look and behaviour stay identical across the ERP.

    public class IndexAction
    {
        public string Text { get; set; } = "";
        public string Url { get; set; } = "#";
        // default | primary | success | info | warning | danger
        public string Style { get; set; } = "default";
        // icomoon icon, e.g. "icon-plus22"
        public string? Icon { get; set; }
        // false = hidden (role / permission check done by the calling view)
        public bool Visible { get; set; } = true;
    }

    public class IndexHeaderModel
    {
        public string Title { get; set; } = "";
        public string? Subtitle { get; set; }
        public string? Icon { get; set; }
        public List<IndexAction> Actions { get; set; } = new();
    }

    public class RowExtra
    {
        public string Text { get; set; } = "";
        public string Url { get; set; } = "#";
        // When set, rendered as a POST form (anti-forgery) with these hidden fields
        public Dictionary<string, string>? PostFields { get; set; }
        public bool Danger { get; set; }
        public bool Visible { get; set; } = true;
    }

    public class RowActionsModel
    {
        public string Id { get; set; } = "";
        public string? Controller { get; set; }   // null = current controller
        public bool CanView { get; set; } = true;
        public bool CanEdit { get; set; } = true;
        public bool CanDelete { get; set; } = true;
        public string DeleteMessage { get; set; } = "Delete this record?";
        // true = POST form with anti-forgery (preferred); false = GET link (legacy controllers)
        public bool DeleteAsPost { get; set; } = true;
        public List<RowExtra> Extras { get; set; } = new();
    }
}
