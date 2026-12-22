using System.Net;
using AngleSharp.Dom;
using AngleSharp.Html.Parser;

namespace KarshCMS.Core.Engine;

public static class Html
{
    public static string H(object? v) => WebUtility.HtmlEncode(Val.Str(v));
    public static string Url(string? v) => Uri.EscapeDataString(v ?? "");
    public static string When(bool c, string s) => c ? s : "";
    public static string Join<T>(IEnumerable<T> xs, Func<T, string> f) => string.Concat(xs.Select(f));

    private static readonly string[] Banned = ["script", "style", "object", "embed", "form", "meta", "link", "base", "input", "button", "textarea", "select", "svg", "math", "template", "noscript"];

    /// <summary>Removes anything executable from formatted text typed by people.</summary>
    public static string Clean(string html)
    {
        if (html == "" || !html.Contains('<')) return html;
        var doc = new HtmlParser().ParseDocument("<body>" + html + "</body>");
        foreach (var el in doc.Body!.QuerySelectorAll("*").ToList())
        {
            if (Banned.Contains(el.LocalName) || el.LocalName == "iframe" && !Regex.IsMatch(el.GetAttribute("src") ?? "", @"^https://(www\.)?(youtube\.com|youtube-nocookie\.com|player\.vimeo\.com|www\.google\.com/maps)")) { el.Remove(); continue; }
            foreach (var a in el.Attributes.ToList())
                if (a.Name == "style" && Regex.IsMatch(a.Value, @"position\s*:\s*(fixed|sticky|absolute)|expression\s*\(|z-index|javascript:", RegexOptions.IgnoreCase)) el.SetAttribute("style", string.Join(";", a.Value.Split(';').Where(x => !Regex.IsMatch(x, @"^\s*(position|z-index)|expression\s*\(|javascript:", RegexOptions.IgnoreCase))));
                else if (a.Name.StartsWith("on", StringComparison.OrdinalIgnoreCase) || a.Name is "srcdoc" or "formaction" || a.Name is "href" or "src" or "xlink:href" && Regex.IsMatch(Regex.Replace(a.Value, @"[\s\x00-\x1f]", ""), "^(javascript|vbscript|data:text)", RegexOptions.IgnoreCase))
                    el.RemoveAttribute(a.Name);
        }
        return doc.Body.InnerHtml;
    }

    public static string Plain(string html, int max = 0)
    {
        var s = Regex.Replace(WebUtility.HtmlDecode(Regex.Replace(html, "<[^>]+>", " ")), @"\s+", " ").Trim();
        return max > 0 && s.Length > max ? s[..max].TrimEnd() + "…" : s;
    }

    /// <summary>Safe, minimal Markdown for AI answers.</summary>
    public static string Markdown(string s)
    {
        var sb = new StringBuilder(); var list = "";
        void End() { if (list != "") { sb.Append($"</{list}>"); list = ""; } }
        static string Inline(string t) => Regex.Replace(Regex.Replace(H(t), @"\*\*(.+?)\*\*", "<strong>$1</strong>"), "`(.+?)`", "<code>$1</code>");
        foreach (var raw in s.Replace("\r", "").Split('\n'))
        {
            var l = raw.Trim();
            if (l == "") { End(); continue; }
            if (Regex.Match(l, @"^#{1,6}\s+(.*)") is { Success: true } h) { End(); sb.Append($"<h4>{Inline(h.Groups[1].Value)}</h4>"); }
            else if (Regex.Match(l, @"^[-*]\s+(.*)") is { Success: true } u) { if (list != "ul") { End(); sb.Append("<ul>"); list = "ul"; } sb.Append($"<li>{Inline(u.Groups[1].Value)}</li>"); }
            else if (Regex.Match(l, @"^\d+[.)]\s+(.*)") is { Success: true } o) { if (list != "ol") { End(); sb.Append("<ol>"); list = "ol"; } sb.Append($"<li>{Inline(o.Groups[1].Value)}</li>"); }
            else { End(); sb.Append($"<p>{Inline(l)}</p>"); }
        }
        End();
        return sb.ToString();
    }

    private static readonly Dictionary<string, string> Paths = new()
    {
        ["bell"] = "M6 17V11a6 6 0 0 1 12 0v6l2 2H4zM10 21h4", ["home"] = "M3 11 12 4l9 7v9h-6v-6H9v6H3z", ["file"] = "M6 3h8l4 4v14H6zM14 3v4h4", ["layout"] = "M3 4h18v16H3zM3 9h18M9 9v11", ["brush"] = "M4 20c3 0 5-1 5-4l9-11 2 2-11 9c0 3-2 4-5 4z",
        ["box"] = "M3 7l9-4 9 4v10l-9 4-9-4zM3 7l9 4 9-4M12 11v10", ["users"] = "M9 11a4 4 0 1 0 0-8 4 4 0 0 0 0 8zM2 21c0-4 3-7 7-7s7 3 7 7M17 4a4 4 0 0 1 0 7M22 21c0-3-1-5-4-6",
        ["gear"] = "M12 9a3 3 0 1 0 0 6 3 3 0 0 0 0-6zM12 2v3M12 19v3M2 12h3M19 12h3M5 5l2 2M17 17l2 2M19 5l-2 2M7 17l-2 2", ["globe"] = "M12 3a9 9 0 1 0 0 18 9 9 0 0 0 0-18zM3 12h18M12 3c3 3 3 15 0 18M12 3c-3 3-3 15 0 18",
        ["chart"] = "M4 20V10M10 20V4M16 20v-7M21 20H3", ["plus"] = "M12 5v14M5 12h14", ["search"] = "M11 4a7 7 0 1 0 0 14 7 7 0 0 0 0-14zM16 16l5 5", ["menu"] = "M4 7h16M4 12h16M4 17h16",
        ["spark"] = "M12 3l2 6 6 2-6 2-2 6-2-6-6-2 6-2z", ["phone"] = "M7 2h10v20H7zM11 18h2", ["out"] = "M14 4h6v16h-6M10 8l-4 4 4 4M6 12h10", ["chat"] = "M4 4h16v12H9l-5 5z", ["video"] = "M3 6h12v12H3zM15 10l6-3v10l-6-3z",
        ["x"] = "M6 6l12 12M18 6 6 18", ["sun"] = "M12 8a4 4 0 1 0 0 8 4 4 0 0 0 0-8zM12 2v2M12 20v2M2 12h2M20 12h2M5 5l1 1M18 18l1 1M19 5l-1 1M6 18l-1 1", ["cart"] = "M3 4h3l3 11h9l3-8H7M10 19a1 1 0 1 0 0 2 1 1 0 0 0 0-2zM17 19a1 1 0 1 0 0 2 1 1 0 0 0 0-2z"
    };
    public static string Icon(string n) => $"<svg class=\"ico\" viewBox=\"0 0 24 24\" aria-hidden=\"true\"><path d=\"{Paths.GetValueOrDefault(n, Paths["box"])}\"/></svg>";
}
