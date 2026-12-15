using System.Net;
using System.Text;
using System.Text.RegularExpressions;

namespace Application.Services.Help
{
    /// <summary>
    /// Allow-list HTML sanitizer for documentation content (no third-party dependency). It never passes input markup through:
    /// every tag is re-emitted from its parsed name and white-listed attributes, text is re-encoded, and anything it cannot parse is encoded as text.
    /// </summary>
    public static class HelpHtmlSanitizer
    {
        private static readonly HashSet<string> Allowed = new(StringComparer.OrdinalIgnoreCase)
        { "p","br","hr","h1","h2","h3","h4","h5","h6","ul","ol","li","strong","b","em","i","u","s","blockquote","pre","code",
          "table","thead","tbody","tfoot","tr","th","td","a","img","div","span","figure","figcaption","small","sub","sup" };
        private static readonly HashSet<string> Void = new(StringComparer.OrdinalIgnoreCase) { "br", "hr", "img" };
        private static readonly Regex DropBlocks = new(@"<(script|style|iframe|object|embed|noscript|svg|math|template|form|textarea|select|button)\b[^<>]*>.*?</\1\s*>", RegexOptions.IgnoreCase | RegexOptions.Singleline | RegexOptions.Compiled);
        private static readonly Regex Comments = new(@"<!--.*?-->", RegexOptions.Singleline | RegexOptions.Compiled);
        private static readonly Regex Tag = new(@"<(/?)([a-zA-Z][a-zA-Z0-9]*)([^<>]*)>", RegexOptions.Compiled);
        private static readonly Regex Attr = new(@"([a-zA-Z_:][-a-zA-Z0-9_:.]*)\s*(?:=\s*(?:""([^""]*)""|'([^']*)'|([^\s""'>]+)))?", RegexOptions.Compiled);
        private static readonly Regex SafeClass = new(@"^[A-Za-z0-9_\- ]{1,80}$", RegexOptions.Compiled);

        public static string Sanitize(string? html)
        {
            if (string.IsNullOrWhiteSpace(html)) return "";
            var s = html.Length > 2_000_000 ? html[..2_000_000] : html;
            string prev;
            do { prev = s; s = DropBlocks.Replace(s, ""); } while (s != prev);
            s = Comments.Replace(s, "");

            var sb = new StringBuilder(s.Length);
            var open = new Stack<string>();
            int pos = 0;
            foreach (Match m in Tag.Matches(s))
            {
                AppendText(sb, s.Substring(pos, m.Index - pos));
                pos = m.Index + m.Length;
                var closing = m.Groups[1].Value == "/";
                var name = m.Groups[2].Value.ToLowerInvariant();
                if (!Allowed.Contains(name)) continue;               // tag dropped, inner text kept (encoded)

                if (closing)
                {
                    if (Void.Contains(name) || !open.Contains(name)) continue;
                    while (open.Count > 0) { var top = open.Pop(); sb.Append("</").Append(top).Append('>'); if (top == name) break; }
                    continue;
                }

                sb.Append('<').Append(name);
                AppendAttributes(sb, name, m.Groups[3].Value);
                sb.Append('>');
                if (!Void.Contains(name) && !m.Groups[3].Value.TrimEnd().EndsWith("/")) open.Push(name);
                else if (!Void.Contains(name)) sb.Append("</").Append(name).Append('>');
            }
            AppendText(sb, s[pos..]);
            while (open.Count > 0) sb.Append("</").Append(open.Pop()).Append('>');
            return sb.ToString();
        }

        /// <summary>Plain text of (already sanitized) HTML, for search snippets and reading-time estimates.</summary>
        public static string ToText(string? html)
        {
            if (string.IsNullOrEmpty(html)) return "";
            var t = Regex.Replace(html, @"<[^<>]*>", " ");
            return Regex.Replace(WebUtility.HtmlDecode(t), @"\s+", " ").Trim();
        }

        private static void AppendText(StringBuilder sb, string text)
        {
            if (text.Length == 0) return;
            sb.Append(WebUtility.HtmlEncode(WebUtility.HtmlDecode(text)));
        }

        private static void AppendAttributes(StringBuilder sb, string tag, string raw)
        {
            foreach (Match a in Attr.Matches(raw))
            {
                var key = a.Groups[1].Value.ToLowerInvariant();
                var val = a.Groups[2].Success ? a.Groups[2].Value : a.Groups[3].Success ? a.Groups[3].Value : a.Groups[4].Value;
                val = WebUtility.HtmlDecode(val ?? "");
                switch (key)
                {
                    case "href" when tag == "a":
                        if (SafeUrl(val, allowMailto: true))
                        {
                            sb.Append(" href=\"").Append(WebUtility.HtmlEncode(val)).Append('"');
                            if (!val.StartsWith("#") && !val.StartsWith("/")) sb.Append(" target=\"_blank\" rel=\"noopener noreferrer\"");
                        }
                        break;
                    case "title" when tag is "a" or "img":
                    case "alt" when tag == "img":
                        sb.Append(' ').Append(key).Append("=\"").Append(WebUtility.HtmlEncode(Trunc(val, 300))).Append('"'); break;
                    case "src" when tag == "img":
                        if (SafeUrl(val, allowMailto: false)) sb.Append(" src=\"").Append(WebUtility.HtmlEncode(val)).Append('"'); break;
                    case "width" or "height" when tag == "img":
                        if (int.TryParse(val, out var n) && n is > 0 and <= 4000) sb.Append(' ').Append(key).Append("=\"").Append(n).Append('"'); break;
                    case "colspan" or "rowspan" when tag is "td" or "th":
                        if (int.TryParse(val, out var c) && c is > 0 and <= 50) sb.Append(' ').Append(key).Append("=\"").Append(c).Append('"'); break;
                    case "class":
                        if (SafeClass.IsMatch(val)) sb.Append(" class=\"").Append(WebUtility.HtmlEncode(val)).Append('"'); break;
                }
            }
        }

        // http(s), mailto (links only), same-site absolute paths and in-page anchors. No javascript:, data:, vbscript: or protocol-relative URLs.
        private static bool SafeUrl(string url, bool allowMailto)
        {
            var u = Regex.Replace(url, @"[\x00-\x20\x7F-\x9F]", "");
            if (u.Length == 0 || u.Length > 2000) return false;
            if (u.StartsWith("#")) return allowMailto;
            if (u.StartsWith("//")) return false;
            if (u.StartsWith("/")) return true;
            if (u.StartsWith("http://", StringComparison.OrdinalIgnoreCase) || u.StartsWith("https://", StringComparison.OrdinalIgnoreCase)) return true;
            if (allowMailto && u.StartsWith("mailto:", StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        private static string Trunc(string s, int n) => s.Length <= n ? s : s[..n];
    }
}
