using System.Net;
using Microsoft.AspNetCore.Html;

namespace APP.Helpers
{
    /// <summary>Server-side helpers so every Training detail screen renders label/value pairs and missing values identically.</summary>
    public static class TrainingUi
    {
        public static IHtmlContent Item(string label, string? value) => new HtmlString(
            "<div class=\"training-detail-item\"><div class=\"k\">" + WebUtility.HtmlEncode(label) + "</div><div class=\"v" +
            (string.IsNullOrWhiteSpace(value) ? " empty\">-" : "\">" + WebUtility.HtmlEncode(value)) + "</div></div>");

        public static string Date(DateTime? d) => d.HasValue ? d.Value.ToString("dd-MMM-yyyy") : "";
    }
}
