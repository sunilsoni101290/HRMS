using Microsoft.Extensions.Configuration;

namespace APP.Models
{
    /// <summary>
    /// Marketing / display content for the login page ("HRMS at a Glance" and "More Than HR Management").
    /// The values below are ILLUSTRATIVE DEFAULTS, not verified business figures. Confirm or replace them
    /// before go-live, without touching the view, by adding a "LoginPage" section to appsettings.json, e.g.
    ///
    /// "LoginPage": {
    ///   "MetricsTitle": "HRMS at a Glance",
    ///   "Metrics": [ { "Value": "250+", "Label": "Employees Managed", "Icon": "users", "Color": "purple" } ],
    ///   "BenefitsTitle": "More Than HR Management",
    ///   "Benefits": [ "Automate & streamline HR operations." ]
    /// }
    ///
    /// Icon: users | building | activity | star.  Color: purple | blue | green | pink.
    /// Set "ShowHighlights": false to hide the whole panel.
    /// </summary>
    public class LoginPageContent
    {
        public bool ShowHighlights { get; set; } = true;
        public string MetricsTitle { get; set; } = "HRMS at a Glance";
        public string BenefitsTitle { get; set; } = "More Than HR Management";
        public List<LoginMetric> Metrics { get; set; } = new();
        public List<string> Benefits { get; set; } = new();

        public static LoginPageContent From(IConfiguration? config)
        {
            var model = new LoginPageContent();
            var section = config?.GetSection("LoginPage");
            if (section != null && section.Exists()) section.Bind(model);   // binder fills the empty lists, so defaults never duplicate
            if (model.Metrics.Count == 0) model.Metrics = DefaultMetrics();
            if (model.Benefits.Count == 0) model.Benefits = DefaultBenefits();
            return model;
        }

        private static List<LoginMetric> DefaultMetrics() => new()
        {
            new LoginMetric { Value = "10K+",  Label = "Employees Managed",       Icon = "users",    Color = "purple" },
            new LoginMetric { Value = "100+",  Label = "Organizations Onboarded", Icon = "building", Color = "blue" },
            new LoginMetric { Value = "99.9%", Label = "System Uptime",           Icon = "activity", Color = "green" },
            new LoginMetric { Value = "SLA",   Label = "Reliable & Responsive",   Icon = "star",     Color = "pink" },
        };

        private static List<string> DefaultBenefits() => new()
        {
            "Automate & streamline HR operations.",
            "Ensure compliance & data security.",
            "Enhance employee experience.",
        };
    }

    public class LoginMetric
    {
        public string Value { get; set; } = "";
        public string Label { get; set; } = "";
        public string Icon { get; set; } = "users";
        public string Color { get; set; } = "blue";
    }
}
