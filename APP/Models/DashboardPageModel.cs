namespace APP.Models
{
    // View model for the HRMS dashboard shell. Widget data is loaded
    // asynchronously from api/dashboard-insights (one request per widget);
    // only the already-authorized Quick Access tiles are built server-side.
    public class DashboardPageModel
    {
        public string Greeting { get; set; } = "";
        public string FullName { get; set; } = "";
        public string CompanyName { get; set; } = "";
        public List<QuickAccessTile> Tiles { get; set; } = new();
    }

    public class QuickAccessTile
    {
        public string Label { get; set; } = "";
        public string Icon { get; set; } = "";        // bootstrap-icons class
        public string Accent { get; set; } = "blue";  // blue | green | orange | purple | pink | teal
        public string Url { get; set; } = "";
    }
}
