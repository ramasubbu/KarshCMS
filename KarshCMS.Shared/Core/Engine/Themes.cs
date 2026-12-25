using System.IO.Compression;
using AngleSharp.Dom;
using AngleSharp.Html.Dom;
using AngleSharp.Html.Parser;

namespace KarshCMS.Core.Engine;

public sealed class Theme
{
    public string Name = "", Title = "", Description = "", Base = "", Dir = "", Layout = "", Module = "", Art = "", Look = "";
    /// <summary>Buttons in the opening banner. They show only while the theme's product is turned on.</summary>
    public List<(string Path, string Label)> Links = [];
    public Dictionary<string, string> Regions = [];
    public List<string> Styles = [], Scripts = [];
    public Dictionary<string, string> Settings = [];
    public bool Admin, Uploaded;
}

/// <summary>Finds themes, renders pages through them, and turns uploaded HTML/CSS/JS into themes.</summary>
public static class Themes
{
    public static string UserDir(Site s) => Path.Combine(s.Dir, "themes");

    public static Dictionary<string, Theme> All(Site s)
    {
        var d = new Dictionary<string, Theme>();
        foreach (var (root, up) in s.Manager.Folders(s, "themes"))
            if (Directory.Exists(root))
                foreach (var dir in Directory.EnumerateDirectories(root))
                    if (File.Exists(Path.Combine(dir, "theme.info"))) { var t = Read(dir); t.Uploaded = up; d[t.Name] = t; }
        return d;
    }

    private static Theme Read(string dir)
    {
        var t = new Theme { Name = Path.GetFileName(dir), Dir = dir };
        foreach (var line in File.ReadAllLines(Path.Combine(dir, "theme.info")))
        {
            var i = line.IndexOf('='); if (i < 0) continue;
            var k = line[..i].Trim(); var v = line[(i + 1)..].Trim();
            if (k.StartsWith("regions[")) t.Regions[k[8..^1]] = v;
            else if (k.StartsWith("settings[")) t.Settings[k[9..^1]] = v;
            else if (k.StartsWith("link[")) t.Links.Add((k[5..^1], v));
            else switch (k)
            {
                case "name": t.Title = v; break;
                case "description": t.Description = v; break;
                case "base": t.Base = v; break;
                case "layout": t.Layout = v; break;
                case "module": t.Module = v; break;
                case "art": t.Art = v; break;
                case "look": t.Look = v; break;
                case "styles[]": t.Styles.Add(v); break;
                case "scripts[]": t.Scripts.Add(v); break;
                case "admin": t.Admin = v == "1"; break;
            }
        }
        return t;
    }

    /// <summary>Themes a person can choose: a product's own design is offered only while that product is turned on.</summary>
    public static async Task<List<Theme>> Offered(Site s)
    {
        var on = await s.ModulesOn(); var cur = await s.Var("theme", "meridian");
        return (await Map(s)).Values.Where(t => !t.Admin && t.Name != "_core" && (t.Module == "" || t.Name == cur || on.Contains(t.Module))).OrderBy(t => t.Module != "").ThenBy(t => t.Title).ToList();
    }

    /// <summary>The illustrated opening banner of the front page. An empty headline shows the Welcome banner blocks instead.</summary>
    private static async Task<string> Masthead(Ctx c, Theme t, Dictionary<string, string> set, Dictionary<string, object?> regions)
    {
        if (t.Art == "" || c.Path != "") return "";
        var head = set.GetValueOrDefault("headline", ""); var lead = set.GetValueOrDefault("lead", ""); var blocks = Val.Str(regions.GetValueOrDefault("hero"));
        var copy = head != "" || blocks == "" ? $"<h1>{H(c.T(head != "" ? head : await c.Site.Var("site_name", "KarshCMS")))}</h1>{When(lead != "", $"<p>{H(c.T(lead))}</p>")}" : blocks;
        regions["hero"] = "";
        var links = t.Module == "" || await c.Site.On(t.Module) ? t.Links : [];
        var go = Join(links.Select((l, i) => (l, i)), x => { var staff = c.Uid == 0 && x.l.Path.StartsWith("app/"); return $"<a class=\"btn {(x.i == 0 ? "btn-primary" : "btn-quiet")}\" href=\"{c.U(staff ? "user/login" : x.l.Path)}\">{H(c.T(staff ? "Sign in" : x.l.Label))}</a>"; });
        return $"<section class=\"mast mast-{(t.Look == "" ? "split" : t.Look)}\"><div class=\"mast-in\"><div class=\"mast-copy\">{copy}{When(go != "", $"<div class=\"mast-go\">{go}</div>")}</div><img class=\"mast-art\" src=\"/theme/{t.Name}/{H(t.Art)}?v={await ModuleFiles.Stamp(c.Site)}\" alt=\"\" fetchpriority=\"high\"></div></section>";
    }

    public static Task<Dictionary<string, Theme>> Map(Site s) => s.Cached("themes", () => Task.FromResult(All(s)));

    public static async Task<Theme> Active(Ctx c)
    {
        var all = await Map(c.Site);
        var name = await c.Site.Var("theme", "meridian");
        foreach (var rule in (await c.Site.Var("theme_rules")).Split('\n'))
            if (rule.Split('|') is { Length: 2 } p && PathMatch(p[0].Trim(), c.Path) && all.ContainsKey(p[1].Trim())) { name = p[1].Trim(); break; }
        if (await c.Site.Var("theme_switch") == "1" && c.Http.Request.Cookies["kc_theme"] is { } pick && all.ContainsKey(pick)) name = pick;
        if (c.Query("_theme") is { Length: > 0 } pv && c.Can("administer site") && all.ContainsKey(pv)) { name = pv; c.NoCache = true; }
        return all.GetValueOrDefault(name) ?? all["meridian"];
    }

    /// <summary>Drupal page patterns: one per line, * is a wildcard, &lt;front&gt; is the home page.</summary>
    public static bool PathMatch(string patterns, string path) => patterns.Split('\n').Select(p => p.Trim().Trim('/')).Where(p => p != "")
        .Any(p => p == "<front>" ? path == "" : Regex.IsMatch(path, "^" + Regex.Escape(p).Replace("\\*", ".*") + "$", RegexOptions.IgnoreCase));

    public static async Task<string?> TemplateFile(Site s, Theme t, params string[] names)
    {
        var all = await Map(s); var here = await s.Cached("tplfiles", () => Task.FromResult(new System.Collections.Concurrent.ConcurrentDictionary<string, bool>()));
        for (Theme? x = t; x != null; x = x.Base != "" ? all.GetValueOrDefault(x.Base) : null)
            foreach (var n in names)
                foreach (var f in new[] { Path.Combine(x.Dir, "templates", n + ".html"), Path.Combine(x.Dir, n + ".html") })
                    if (here.GetOrAdd(f, File.Exists)) return await s.Cached("tpl:" + f, () => File.ReadAllTextAsync(f));
        return null;
    }

    public static async Task<Dictionary<string, string>> Settings(Site s, Theme t)
    {
        var all = await Map(s); var d = new Dictionary<string, string>();
        if (t.Base != "" && all.GetValueOrDefault(t.Base) is { } b) foreach (var kv in b.Settings) d[kv.Key] = kv.Value;
        foreach (var kv in t.Settings) d[kv.Key] = kv.Value;
        foreach (var k in d.Keys.ToList()) d[k] = await s.Var($"theme.{t.Name}.{k}", d[k]);
        return d;
    }

    public static async Task<Dictionary<string, string>> Regions(Site s, Theme t)
    {
        var d = new Dictionary<string, string>();
        if (t.Regions.Count == 0 && t.Base != "" && (await Map(s)).GetValueOrDefault(t.Base) is { } b) foreach (var kv in b.Regions) d[kv.Key] = kv.Value;
        foreach (var kv in t.Regions) d[kv.Key] = kv.Value;
        foreach (var l in (await s.Var($"theme.{t.Name}.regions")).Split('\n')) if (l.Split('=', 2) is { Length: 2 } p) d[p[0].Trim()] = p[1].Trim();
        return d;
    }

    /// <summary>Layout rows such as: header | left:3 content:6 right:3 | footer</summary>
    public static async Task<string> Layout(Site s, Theme t)
    {
        var v = await s.Var($"theme.{t.Name}.layout", t.Layout);
        if (v == "" && t.Base != "") v = (await Map(s)).GetValueOrDefault(t.Base)?.Layout ?? "";
        return v;
    }

    public static async Task Render(Ctx c, Page p, int status = 200)
    {
        c.Http.Response.StatusCode = status;
        c.Http.Response.ContentType = "text/html; charset=utf-8";
        if (p.Bare) { await c.Http.Response.WriteAsync(await Speak(c, p.Body)); return; }
        p = await ModuleFiles.Dress(c, p);
        if (p.NodeType != "") c.PageType = p.NodeType; if (p.Tabs.Count > 0 || p.Actions != "") c.NoCache = true;
        var admin = p.Admin || c.Path.Split('/')[0] is "admin" or "app" or "record";
        var html = await Speak(c, admin ? await AdminShell.Render(c, p) : await Public(c, p));
        if (!c.NoCache && c.Uid == 0 && !c.IsPost && status == 200 && await c.Site.Var("page_cache", "1") == "1")
            c.Site.PageCache[CacheKey(c)] = (DateTime.UtcNow.AddSeconds(Val.Lng(await c.Site.Var("page_cache_ttl", "300"))), html);
        if (c.Cost.Asked > 0) c.Http.Response.Headers["Server-Timing"] = string.Create(CultureInfo.InvariantCulture, $"db;desc=\"{c.Cost.Asked} queries\";dur={c.Cost.Ms:0.0}");
        await c.Http.Response.WriteAsync(html);
    }

    /// <summary>Puts a finished page in the visitor's language. A page that is open in the web editor is left alone, because its text is saved again.</summary>
    private static async Task<string> Speak(Ctx c, string html)
    {
        if (c.Lang == "en" || c.Editing || c.Drafting || !html.StartsWith("<")) return html; var words = await Locale.PageWords(c.Site, c.Lang); if (words.Count == 0) return html;
        html = Locale.Html(html, words); var end = html.LastIndexOf("</body>", StringComparison.Ordinal); if (end < 0) return html;
        var mark = words.Aggregate(17u, (h, w) => h * 31 + (uint)w.Value.Length * 7 + w.Value[0]); return html[..end] + $"<script src=\"/locale.js?l={H(c.Lang)}&amp;v={words.Count}-{mark:x}\" defer></script>" + html[end..];
    }

    public static string CacheKey(Ctx c) => c.Http.Request.Path + c.Http.Request.QueryString.ToString() + "|" + (c.Http.Request.Cookies["kc_cur"] ?? "") + "|" + (c.Http.Request.Cookies["kc_theme"] ?? "");

    private static async Task<string> Public(Ctx c, Page p)
    {
        if (c.Query("webedit") is { Length: > 0 } we && !c.IsPost && await WebEditor.May(c)) { c.NoCache = true; if (we == "1") c.Editing = true; else c.Drafting = true; }
        var t = await Active(c);
        var set = await Settings(c.Site, t);
        var siteName = await c.Site.Var("site_name", "KarshCMS");
        var regions = await Blocks.Regions(c, t, p);
        var head = await Head(c, t, p, siteName, set);
        var data = new Dictionary<string, object?>
        {
            ["title"] = p.Title, ["site_name"] = siteName, ["slogan"] = await c.Site.Var("site_slogan"), ["lang"] = c.Lang, ["dir"] = c.Rtl ? "rtl" : "ltr", ["front"] = c.Path == "",
            ["home"] = c.U(""), ["logo"] = await c.Site.Var("logo"), ["head"] = head, ["scripts"] = await Scripts(c, t) + (c.Editing ? await WebEditor.Meta(c, t, p) : ""), ["region"] = regions, ["messages"] = c.Messages(), ["settings"] = set.ToDictionary(k => k.Key, k => (object?)k.Value),
            ["body_class"] = $"theme-{t.Name} path-{(c.Path == "" ? "front" : EntityStore.Slug(c.Path))}{When(c.Uid > 0, " signed-in")}{When(p.Full, " full")}{When(c.Editing, " we-on")}", ["year"] = DateTime.Today.Year, ["path"] = c.Path,
            ["user"] = new Dictionary<string, object?> { ["id"] = c.Uid, ["name"] = c.User.Name }, ["admin_bar"] = await AdminShell.Toolbar(c, true), ["type"] = p.NodeType, ["breadcrumb"] = Trail(c, p), ["tabs"] = AdminShell.Tabs(c, p.Tabs)
        };
        var mast = await Masthead(c, t, set, regions); data["layout"] = LayoutHtml(await Layout(c.Site, t), regions, p.Full, mast);
        var tpl = await TemplateFile(c.Site, t, c.Path == "" ? "page--front" : "page--" + c.Path.Split('/')[0], "page") ?? "{{{head}}}{{{layout}}}";
        return Template.Render(tpl, data);
    }

    public static string Trail(Ctx c, Page p) => c.Path == "" || p.Full ? "" : $"<nav class=\"breadcrumb\" aria-label=\"{H(c.T("You are here"))}\"><a href=\"{c.U("")}\">{H(c.T("Home"))}</a>{Join(p.Crumbs, x => $" <i>»</i> <a href=\"{c.U(x.Path)}\">{H(c.T(x.Title))}</a>")}</nav>";

    /// <summary>Empty side regions collapse and the content region takes their space.</summary>
    private static string LayoutHtml(string layout, Dictionary<string, object?> regions, bool full, string mast = "")
    {
        // While a page is edited, empty regions are shown below their row, so something can be put in them.
        static bool Bare(string h) => h.StartsWith("<template data-we-in") && !h.Contains("data-we=\"");
        var sb = new StringBuilder();
        foreach (var row in layout.Split('|', StringSplitOptions.RemoveEmptyEntries))
        {
            var cells = row.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(x => x.Split(':')).Select(x => (Name: x[0], Span: x.Length > 1 && int.TryParse(x[1], out var n) ? n : 12))
                .Where(x => Val.Str(regions.GetValueOrDefault(x.Name)) != "" && !(full && x.Name.StartsWith("sidebar"))).ToList();
            var bare = cells.Where(x => x.Name != "content" && Bare(Val.Str(regions[x.Name]))).ToList(); cells = cells.Except(bare).ToList(); void Rest() { if (bare.Count > 0) sb.Append($"<div class=\"we-rest\">{Join(bare, x => $"<div class=\"region region-{H(x.Name)}\">{regions[x.Name]}</div>")}</div>"); }
            if (cells.Count == 0) Rest();
            if (cells.Count == 0) continue;
            if (cells.Any(x => x.Name == "content"))
            {
                var used = cells.Where(x => x.Name != "content").Sum(x => x.Span);
                cells = cells.Select(x => x.Name == "content" ? (x.Name, Math.Max(12 - used, 1)) : x).ToList();
            }
            var main = cells.Any(x => x.Name == "content");
            sb.Append($"<{(main ? "main id=\"main\"" : "div")} class=\"row row-{cells[0].Name}{When(main, " row-main")}\"><div class=\"inner\">");
            foreach (var x in cells) sb.Append($"<div class=\"region region-{H(x.Name)}\" style=\"--span:{x.Span}\">{regions[x.Name]}</div>");
            sb.Append($"</div></{(main ? "main" : "div")}>"); Rest();
            if (mast != "" && cells.Any(x => x.Name == "header")) { sb.Append(mast); mast = ""; }
        }
        return mast + sb;
    }

    private static async Task<string> Head(Ctx c, Theme t, Page p, string siteName, Dictionary<string, string> set)
    {
        var desc = p.Description != "" ? p.Description : await c.Site.Var("site_description");
        var v = await ModuleFiles.Stamp(c.Site);
        var sb = new StringBuilder("<meta charset=\"utf-8\"><meta name=\"viewport\" content=\"width=device-width,initial-scale=1,viewport-fit=cover\">");
        sb.Append($"<title>{H(p.Title == "" || p.Title == siteName ? siteName : p.Title + " | " + siteName)}</title>");
        if (desc != "") sb.Append($"<meta name=\"description\" content=\"{H(desc)}\"><meta property=\"og:description\" content=\"{H(desc)}\">");
        sb.Append($"<meta property=\"og:title\" content=\"{H(p.Title)}\"><meta property=\"og:site_name\" content=\"{H(siteName)}\">");
        if (p.Image != "") sb.Append($"<meta property=\"og:image\" content=\"{H(c.BaseUrl + p.Image)}\">");
        foreach (var l in (await c.Site.SysRows("sys_language", "[weight],[id]")).Where(l => l.B("enabled")))
            sb.Append($"<link rel=\"alternate\" hreflang=\"{H(l.S("code"))}\" href=\"{H(c.BaseUrl)}{(l.S("code") == c.DefaultLang ? "" : "/" + l.S("code"))}/{H(c.Path)}\">");
        sb.Append($"<link rel=\"manifest\" href=\"/manifest.webmanifest\"><meta name=\"theme-color\" content=\"{H(await c.Site.Var("app_color", "#0b6e4f"))}\">");
        sb.Append(await Icons(c));
        sb.Append($"<link rel=\"stylesheet\" href=\"/theme/_core/karsh.css?v={v}\">");
        var all = await Map(c.Site); var chain = new List<Theme>();
        for (Theme? x = t; x != null; x = x.Base != "" ? all.GetValueOrDefault(x.Base) : null) chain.Insert(0, x);
        foreach (var x in chain) foreach (var s in x.Styles) sb.Append($"<link rel=\"stylesheet\" href=\"{(s.StartsWith("http") ? H(s) : $"/theme/{x.Name}/{H(s)}?v={v}")}\">");
        if (c.UsesComponents || c.Editing) { var css2 = await Components.Css(c.Site); sb.Append($"<link rel=\"stylesheet\" href=\"/components.css?v={Mark(css2)}\">"); }
        var vars = Join(set.Where(k => k.Key is not ("headline" or "lead") && Regex.IsMatch(k.Key, @"^[\w-]+$") && !Regex.IsMatch(k.Value, @"[;{}<>]")), k => $"--{k.Key}:{k.Value};");
        if (vars != "") sb.Append($"<style>:root{{{vars}}}</style>");
        if (p.Feed != "") sb.Append($"<link rel=\"alternate\" type=\"application/rss+xml\" title=\"RSS\" href=\"{H(c.U(p.Feed))}\">"); if (await c.Site.Var("site_keywords") is { Length: > 0 } kw) sb.Append($"<meta name=\"keywords\" content=\"{H(kw)}\">");
        sb.Append(await c.Site.Var("head_html"));
        var css = await c.Site.Var($"theme.{t.Name}.css"); if (css != "") sb.Append($"<style>{css.Replace("</", "<\\/")}</style>");
        return sb.ToString();
    }

    /// <summary>The favicon, the home-screen icon, and the animated opening screen of the installed app.</summary>
    public static async Task<string> Icons(Ctx c)
    {
        var icon = await c.Site.Var("app_icon"); var color = await c.Site.Var("app_color", "#0b6e4f"); if (!Regex.IsMatch(color, "^#[0-9a-fA-F]{6}$")) color = "#0b6e4f"; var show = await c.Site.Var("app_splash", "app");
        var links = icon == "" ? "<link rel=\"icon\" href=\"/app-icon.svg\" type=\"image/svg+xml\"><link rel=\"alternate icon\" href=\"/favicon.ico\" sizes=\"48x48\"><link rel=\"apple-touch-icon\" href=\"/theme/_core/apple-touch-icon.png\">" : $"<link rel=\"icon\" href=\"{H(icon)}\"><link rel=\"apple-touch-icon\" href=\"{H(icon)}\">";
        if (show == "off") return links; var when = show == "always" ? "true" : "matchMedia('(display-mode: standalone)').matches||navigator.standalone";
        return links + $"<style>html.splash::before{{content:\"\";position:fixed;inset:0;z-index:99999;background:{color} url(/app-splash.svg) center/min(38vw,200px) no-repeat;animation:splash-out .4s 1.5s ease forwards;pointer-events:none}}@keyframes splash-out{{to{{opacity:0;visibility:hidden}}}}</style><script>try{{if(({when})&&!sessionStorage.getItem('karsh-splash')){{sessionStorage.setItem('karsh-splash','1');var d=document.documentElement;d.classList.add('splash');setTimeout(function(){{d.classList.remove('splash')}},2000)}}}}catch(e){{}}</script>";
    }

    private static string Mark(string text) => Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(Encoding.UTF8.GetBytes(text)))[..10].ToLowerInvariant();
    private static async Task<string> Scripts(Ctx c, Theme t)
    {
        var v = await ModuleFiles.Stamp(c.Site);
        var sb = new StringBuilder($"<script src=\"/theme/_core/karsh.js?v={v}\" defer></script>");
        foreach (var s in t.Scripts) sb.Append($"<script src=\"{(s.StartsWith("http") ? H(s) : $"/theme/{t.Name}/{H(s)}?v={v}")}\"></script>");
        if (c.UsesComponents || c.Editing) sb.Append($"<script src=\"/components.js?v={Mark(await Components.Script(c.Site))}\" defer></script>");
        return sb.ToString();
    }

    private static readonly Dictionary<string, string> Mime = new()
    {
        [".css"] = "text/css; charset=utf-8", [".js"] = "text/javascript; charset=utf-8", [".svg"] = "image/svg+xml", [".png"] = "image/png", [".jpg"] = "image/jpeg", [".jpeg"] = "image/jpeg", [".gif"] = "image/gif", [".webp"] = "image/webp", [".avif"] = "image/avif",
        [".ico"] = "image/x-icon", [".woff"] = "font/woff", [".woff2"] = "font/woff2", [".ttf"] = "font/ttf", [".otf"] = "font/otf", [".eot"] = "application/vnd.ms-fontobject", [".mp4"] = "video/mp4", [".webm"] = "video/webm", [".mp3"] = "audio/mpeg", [".wav"] = "audio/wav", [".ogg"] = "audio/ogg", [".m4a"] = "audio/mp4",
        [".pdf"] = "application/pdf", [".json"] = "application/json", [".txt"] = "text/plain; charset=utf-8", [".csv"] = "text/csv", [".map"] = "application/json"
    };

    /// <summary>Serves a file from a folder without ever leaving it.</summary>
    public static async Task Serve(HttpContext h, string root, string rel, bool download = false)
    {
        var full = Path.GetFullPath(Path.Combine(root, rel)); var ext = Path.GetExtension(full).ToLowerInvariant();
        if (!full.StartsWith(Path.GetFullPath(root) + Path.DirectorySeparatorChar) || !File.Exists(full) || !download && !Mime.ContainsKey(ext)) { h.Response.StatusCode = 404; return; }
        h.Response.Headers.CacheControl = "public,max-age=" + (h.Request.Query.ContainsKey("v") ? "31536000,immutable" : ext is ".css" or ".js" ? "0,must-revalidate" : "3600");
        h.Response.Headers.XContentTypeOptions = "nosniff";
        if (!Mime.ContainsKey(ext)) h.Response.Headers.ContentDisposition = "attachment";
        await h.Response.SendFileAsync(h.Request, full, Mime.GetValueOrDefault(ext, "application/octet-stream"));
    }

    // ---- building a theme from uploaded files -----------------------------------------------------

    private static readonly HashSet<string> Accept = [.. Mime.Keys, ".html", ".htm", ".info"];

    public static async Task<Dictionary<string, byte[]>> Unpack(IEnumerable<UploadedFile> files)
    {
        var d = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase); long total = 0;
        foreach (var f in files.Where(f => f.Length > 0))
        {
            if (f.FileName.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
            {
                await using var s = f.OpenReadStream(); using var z = new ZipArchive(s, ZipArchiveMode.Read);
                foreach (var e in z.Entries.Where(e => e.Length > 0))
                {
                    var n = e.FullName.Replace('\\', '/').TrimStart('/');
                    if (n.Split('/').Any(x => x is ".." or "__MACOSX") || !Accept.Contains(Path.GetExtension(n).ToLowerInvariant())) continue;
                    if ((total += e.Length) > 200_000_000 || d.Count > 3000) throw new UserError("That zip is too large to be a theme.");
                    using var m = new MemoryStream(); await using (var es = e.Open()) await es.CopyToAsync(m);
                    d[n] = m.ToArray();
                }
            }
            else if (Accept.Contains(Path.GetExtension(f.FileName).ToLowerInvariant()))
            {
                using var m = new MemoryStream(); await f.CopyToAsync(m); d[f.FileName.Replace('\\', '/').TrimStart('/')] = m.ToArray();
            }
        }
        // Drop a single wrapping folder so index.html sits at the top.
        while (d.Count > 0 && d.Keys.Select(k => k.Split('/')[0]).Distinct().Count() == 1 && d.Keys.All(k => k.Contains('/')))
            d = d.ToDictionary(k => k.Key[(k.Key.IndexOf('/') + 1)..], k => k.Value, StringComparer.OrdinalIgnoreCase);
        return d;
    }

    /// <summary>
    /// Creates theme.info, templates and blocks from plain web files. Each top-level part of the page (header, nav, sections,
    /// footer…) becomes a region holding a block with its original markup, so the site looks the same and can be rearranged.
    /// </summary>
    public static async Task<(string Theme, List<string> Report)> Build(Ctx c, string title, Dictionary<string, byte[]> files)
    {
        var s = c.Site; var report = new List<string>();
        var name = Regex.Replace(title.ToLowerInvariant(), "[^a-z0-9]+", "_").Trim('_');
        if (name == "" || name.StartsWith('_')) throw new UserError("Give the theme a name using letters or numbers.");
        if ((await Map(s)).GetValueOrDefault(name) is { Uploaded: false }) throw new UserError("A built-in theme already uses that name.");
        var dir = Path.Combine(UserDir(s), name);
        if (files.Count == 0) throw new UserError("Choose your .html, .css and .js files, or a .zip of them.");
        if (Directory.Exists(dir)) throw new UserError("You already have a theme with that name. Delete it first or pick another name.");
        Directory.CreateDirectory(Path.Combine(dir, "templates"));
        foreach (var (rel, bytes) in files.Where(f => !f.Key.EndsWith(".html", StringComparison.OrdinalIgnoreCase) && !f.Key.EndsWith(".htm", StringComparison.OrdinalIgnoreCase) || files.ContainsKey("theme.info")))
        {
            var full = Path.GetFullPath(Path.Combine(dir, rel));
            if (!full.StartsWith(Path.GetFullPath(dir) + Path.DirectorySeparatorChar)) continue;
            Directory.CreateDirectory(Path.GetDirectoryName(full)!);
            await File.WriteAllBytesAsync(full, bytes);
        }
        if (files.ContainsKey("theme.info")) { s.Invalidate(); report.Add("This was already a KarshCMS theme, so it was installed as it is."); return (name, report); }

        var pages = files.Keys.Where(k => k.EndsWith(".html", StringComparison.OrdinalIgnoreCase) || k.EndsWith(".htm", StringComparison.OrdinalIgnoreCase)).OrderBy(k => k.Count(x => x == '/')).ThenBy(k => k).ToList();
        var main = pages.FirstOrDefault(k => Regex.IsMatch(Path.GetFileNameWithoutExtension(k), "^(index|home|default)$", RegexOptions.IgnoreCase)) ?? pages.FirstOrDefault();
        var parser = new HtmlParser();
        var doc = parser.ParseDocument(main == null ? "<html><head></head><body><header></header><main></main><footer></footer></body></html>" : Encoding.UTF8.GetString(files[main]));
        var assets = files.Keys.Where(k => !pages.Contains(k)).ToList();

        string Asset(string url, string from)
        {
            if (url == "" || Regex.IsMatch(url, @"^([a-z][a-z0-9+.-]*:|//|#|/theme/)", RegexOptions.IgnoreCase)) return url;
            var tail = url.IndexOfAny(['?', '#']) is var q && q >= 0 ? url[q..] : ""; var clean = Uri.UnescapeDataString(tail == "" ? url : url[..^tail.Length]);
            if (Regex.IsMatch(clean, @"\.html?$", RegexOptions.IgnoreCase))
            {
                var n = Path.GetFileNameWithoutExtension(clean); return (n.ToLowerInvariant() is "index" or "home" ? "/" : "/" + EntityStore.Slug(n)) + tail;
            }
            var basis = Path.GetDirectoryName(from)?.Replace('\\', '/') ?? "";
            var parts = new List<string>(clean.StartsWith('/') ? [] : basis.Split('/', StringSplitOptions.RemoveEmptyEntries));
            foreach (var p in clean.Split('/')) { if (p == "..") { if (parts.Count > 0) parts.RemoveAt(parts.Count - 1); } else if (p is not ("." or "")) parts.Add(p); }
            var exact = string.Join("/", parts);
            var hit = assets.FirstOrDefault(a => a.Equals(exact, StringComparison.OrdinalIgnoreCase)) ?? assets.FirstOrDefault(a => Path.GetFileName(a).Equals(Path.GetFileName(clean), StringComparison.OrdinalIgnoreCase));
            return hit == null ? url : $"/theme/{name}/{hit}{tail}";
        }
        string Css(string css, string from) => Regex.Replace(css, @"url\(\s*(['""]?)([^'"")]+)\1\s*\)", m => $"url({m.Groups[1].Value}{Asset(m.Groups[2].Value.Trim(), from)}{m.Groups[1].Value})");
        void Rewrite(IParentNode root, string from)
        {
            foreach (var el in root.QuerySelectorAll("[src],[href],[poster],[srcset],[style],[data-src],[data-bg],[action]"))
            {
                foreach (var a in new[] { "src", "href", "poster", "data-src", "data-bg" }) if (el.GetAttribute(a) is { } v) el.SetAttribute(a, Asset(v, from));
                if (el.GetAttribute("srcset") is { } ss) el.SetAttribute("srcset", string.Join(", ", ss.Split(',').Select(x => x.Trim().Split(' ', 2)).Select(x => Asset(x[0], from) + (x.Length > 1 ? " " + x[1] : ""))));
                if (el.GetAttribute("style") is { } st) el.SetAttribute("style", Css(st, from));
            }
            foreach (var st in root.QuerySelectorAll("style")) st.TextContent = Css(st.TextContent, from);
        }
        foreach (var a in assets.Where(a => a.EndsWith(".css", StringComparison.OrdinalIgnoreCase)))
            await File.WriteAllTextAsync(Path.Combine(dir, a), Css(Encoding.UTF8.GetString(files[a]), a));

        Rewrite(doc, main ?? "");
        var linked = doc.QuerySelectorAll("link[href],script[src]").Select(e => (e.GetAttribute("href") ?? e.GetAttribute("src") ?? "").Split('?')[0]).ToHashSet();
        var info = new StringBuilder($"name = {title}\ndescription = Built from uploaded files on {DateTime.Now:d MMM yyyy}\n");
        foreach (var a in assets.Where(a => !linked.Contains($"/theme/{name}/{a}")))
        {
            if (a.EndsWith(".css", StringComparison.OrdinalIgnoreCase)) { info.AppendLine($"styles[] = {a}"); report.Add($"{a} wasn't linked from the page, so the theme loads it on every page."); }
            if (a.EndsWith(".js", StringComparison.OrdinalIgnoreCase)) { info.AppendLine($"scripts[] = {a}"); report.Add($"{a} wasn't linked from the page, so the theme loads it on every page."); }
        }

        var body = doc.Body!;
        IElement root2 = body;
        string[] semantic = ["header", "nav", "main", "section", "footer", "aside", "article", "form"];
        List<IElement> Kids(IElement e) => e.Children.Where(k => k.LocalName is not ("script" or "style" or "link" or "noscript" or "template")).ToList();
        while (Kids(root2) is { Count: 1 } only && !semantic.Contains(only[0].LocalName) && only[0].Children.Length > 0) root2 = only[0];

        var regions = new List<(string Key, string Label)>(); var made = new List<(string Region, string Title, string Html, bool FrontOnly)>();
        string Key(string want) { want = Regex.Replace(want.ToLowerInvariant(), "[^a-z0-9]+", "_").Trim('_'); if (want == "" || char.IsDigit(want[0])) want = "section_" + want; if (want.Length > 40) want = want[..40]; var k = want; for (var i = 2; regions.Any(r => r.Key == k) || k == "content"; i++) k = want + "_" + i; return k; }
        string Guess(IElement e)
        {
            var hint = ((e.Id ?? "") + " " + (e.ClassName ?? "")).ToLowerInvariant();
            if (e.LocalName == "header") return "header"; if (e.LocalName == "nav") return "navigation"; if (e.LocalName == "footer") return "footer"; if (e.LocalName == "aside") return "sidebar";
            foreach (var w in new[] { "header", "topbar", "navbar", "footer", "sidebar", "hero", "banner" }) if (hint.Contains(w)) return w is "navbar" ? "navigation" : w;
            return e.Id is { Length: > 0 } id ? id : e.ClassList.FirstOrDefault(x => !Regex.IsMatch(x, @"^(container|row|col|section|wrapper|py-|px-|p-|m-|bg-|d-|text-)", RegexOptions.IgnoreCase)) ?? "section";
        }
        void Carve(IElement e, bool everywhere)
        {
            var g = Guess(e); var k = Key(g); var label = ModuleDef.Humanise(k);
            regions.Add((k, label));
            made.Add((k, label, e.OuterHtml, !everywhere));
            e.Replace(doc.CreateTextNode($"[[region:{k}]]"));
        }
        INode? contentHost = null;
        foreach (var e in Kids(root2))
        {
            var g = Guess(e);
            if (e.LocalName == "main" || (e.Id ?? "").ToLowerInvariant() is "main" or "content" && Kids(e).Count > 0)
            {
                foreach (var k in Kids(e)) Carve(k, false);
                e.AppendChild(doc.CreateTextNode("[[region:content]]")); contentHost = e;
            }
            else Carve(e, g is "header" or "navigation" or "footer" or "topbar" or "sidebar");
        }
        if (contentHost == null)
        {
            var wrap = doc.CreateElement("main"); wrap.Id = "main"; wrap.TextContent = "[[region:content]]";
            var foot = root2.ChildNodes.FirstOrDefault(n => n.TextContent.StartsWith("[[region:footer"));
            if (foot != null) root2.InsertBefore(wrap, foot); else root2.AppendChild(wrap);
        }
        regions.Add(("content", "Main content"));

        // Head and shell template
        var head = doc.Head!; foreach (var x in head.QuerySelectorAll("title,meta[charset],meta[name=viewport],meta[name=description]").ToList()) x.Remove();
        var shell = doc.CreateElement("div");
        body.InsertBefore(doc.CreateTextNode("[[admin_bar]][[messages]]"), body.FirstChild);
        body.AppendChild(doc.CreateTextNode("[[scripts]]"));
        body.ClassName = ((body.ClassName ?? "") + " [[body_class]]").Trim();
        var html = $"<!DOCTYPE html>\n<html lang=\"{{{{ lang }}}}\" dir=\"{{{{ dir }}}}\">\n<head>\n{{{{{{ head }}}}}}\n<link rel=\"stylesheet\" href=\"/theme/_core/adapt.css\">\n{Escape(head.InnerHtml)}\n</head>\n{Escape(body.OuterHtml)}\n</html>";
        html = Regex.Replace(html, @"\[\[region:(\w+)\]\]", "{{{ region.$1 }}}"); html = Regex.Replace(html, @"\[\[(admin_bar|messages|scripts)\]\]", "{{{ $1 }}}").Replace("[[body_class]]", "{{ body_class }}");
        await File.WriteAllTextAsync(Path.Combine(dir, "templates", "page.html"), html);
        await File.WriteAllTextAsync(Path.Combine(dir, "templates", "node.html"), "<article class=\"kc-node type-{{ type }}\">\n{% if image %}<img src=\"{{ image }}\" alt=\"\">{% endif %}\n{{{ body }}}\n{{{ fields }}}\n</article>\n");
        await File.WriteAllTextAsync(Path.Combine(dir, "templates", "block.html"), "{% if title %}<h2 class=\"block-title\">{{ title }}</h2>{% endif %}{{{ body }}}\n");
        foreach (var (k, l) in regions) info.AppendLine($"regions[{k}] = {l}");
        await File.WriteAllTextAsync(Path.Combine(dir, "theme.info"), info.ToString());

        var w = 0;
        foreach (var b in made)
            await c.Store.Save("sys_block", new Row { ["title"] = b.Title, ["kind"] = "HTML", ["body"] = b.Html, ["theme"] = name, ["region"] = b.Region, ["weight"] = w++, ["pages"] = b.FrontOnly ? "<front>" : "", ["pages_mode"] = "Only these pages", ["enabled"] = 1, ["show_title"] = 0 }, 0, null, c.Uid);
        await c.Store.Save("sys_block", new Row { ["title"] = "Main page content", ["kind"] = "Main content", ["theme"] = name, ["region"] = "content", ["weight"] = w, ["enabled"] = 1 }, 0, null, c.Uid);
        report.Insert(0, $"{made.Count} regions found: {string.Join(", ", made.Select(m => m.Title))}.");

        foreach (var pg in pages.Where(p => p != main))
        {
            var d2 = parser.ParseDocument(Encoding.UTF8.GetString(files[pg])); Rewrite(d2, pg);
            var b2 = d2.QuerySelector("main") ?? d2.Body!;
            if (b2.LocalName == "body") foreach (var x in b2.QuerySelectorAll("header,nav,footer,script").ToList()) x.Remove();
            var ttl = (d2.Title ?? "").Split('|', '–', '—')[0].Trim(); if (ttl == "") ttl = ModuleDef.Humanise(Path.GetFileNameWithoutExtension(pg).Replace('-', '_'));
            var alias = EntityStore.Slug(Path.GetFileNameWithoutExtension(pg));
            if (await c.Db.One("SELECT [id] FROM {url_alias} WHERE [alias]=@a", new { a = alias }) != null || Router.Owns(alias)) { report.Add($"{pg} was skipped because /{alias} already exists."); continue; }
            if (!(await Nodes.Types(s)).ContainsKey("designed_page")) await Nodes.SaveType(s, new Cms.NodeType { Type = "designed_page", Name = "Designed page", Description = "Pages brought in with a theme. They keep their own HTML.", S = new() { ["status"] = "1", ["submitted"] = "0", ["comment"] = "0", ["hide_title"] = "1", ["url_pattern"] = "[node:title]" } });
            var node = new Cms.Node { Type = "designed_page", Title = ttl, Uid = c.Uid, F = { ["body"] = [new Row { ["value"] = b2.InnerHtml, ["format"] = "imported_html" }] } }; if (!(await Filters.Formats(s)).Any(f => f.S("format") == "imported_html")) { await c.Db.Insert("filter_format", new Row { ["format"] = "imported_html", ["name"] = "Imported HTML", ["weight"] = 20, ["status"] = 1 }); s.Invalidate(); }
            await Nodes.Save(s, node, c.Uid); await Paths.Set(s, "node/" + node.Id, alias);
            report.Add($"{pg} became the page /{alias}.");
        }
        s.Invalidate();
        return (name, report);
        static string Escape(string x) => x.Replace("{{", "&#123;&#123;").Replace("{%", "&#123;%");
    }
}

/// <summary>Works out which blocks show on this page and renders them into regions.</summary>
public static class Blocks
{
    public static async Task<Dictionary<string, object?>> Regions(Ctx c, Theme t, Page p)
    {
        var d = (await Themes.Regions(c.Site, t)).Keys.ToDictionary(k => k, _ => (object?)"");
        // A theme without blocks of its own borrows the main theme's, so it can be previewed.
        var all = await c.Site.SysRows("sys_block", "[weight],[id]"); var from = all.Any(b => b.S("theme") == t.Name) ? t.Name : await c.Site.Var("theme", "meridian"); if (!all.Any(b => b.S("theme") == from)) from = "meridian";
        var mine = all.Where(b => b.S("theme") == from).ToList(); if (c.Editing || c.Drafting) mine = await WebEditor.Rows(c, from, mine); c.BlockTheme = from; c.BlockRows = mine.Where(b => Visible(c, b)).ToList();
        if ((await c.Site.Var("pages_without_title")) is { Length: > 0 } bare && bare.Split('\n').Contains(c.Path == "" ? "<front>" : c.Path)) p.Data["hide_title"] = true;
        var list = c.BlockRows.Where(b => b.B("enabled") && b.L("parent") == 0 && d.ContainsKey(b.S("region"))).ToList();
        if (!list.Any(b => b.S("kind") == "Main content") && !mine.Any(b => b.S("kind") == "Main content" && b.B("enabled"))) d["content"] = MainContent(c, p);
        foreach (var b in list) d[b.S("region")] = Val.Str(d[b.S("region")]) + await One(c, t, p, b);
        if (c.Editing) foreach (var k in d.Keys.ToList()) d[k] = WebEditor.Region(c, k, Val.Str(d[k]));
        return d;
    }

    /// <summary>One block in its template and its box, with the mark the web editor looks for.</summary>
    private static async Task<string> One(Ctx c, Theme t, Page p, Row b)
    {
            try
            {
                if (b.S("kind") is "Record list" or "Record form" && await c.Site.Entity(b.S("config").Split(',')[0].Trim()) == null) return WebEditor.Mark(c, b, ""); // its module is turned off
                var html = b.S("kind") == "Main content" ? MainContent(c, p) : b.S("kind") == "Section" ? await WebEditor.Section(c, b, k => One(c, t, p, k)) : await Render(c, b);
                if (html == "") return WebEditor.Mark(c, b, "");
                if (b.S("kind") is not ("Main content" or "Section" or "Component"))
                {
                    var tpl = await Themes.TemplateFile(c.Site, t, "block--" + EntityStore.Slug(b.S("kind")), "block") ?? "{{{body}}}";
                    html = Template.Render(tpl, new Dictionary<string, object?> { ["title"] = b.B("show_title") ? c.T(b.S("title")) : "", ["body"] = html, ["kind"] = EntityStore.Slug(b.S("kind")), ["class"] = b.S("css_class"), ["id"] = b.L("id") });
                }
                return WebEditor.Mark(c, b, Components.Box(c, b, html));
            }
            catch (UserError e) { return c.Editing || c.Can("administer site") ? WebEditor.Mark(c, b, $"<div class=\"msg msg-error\">{H(b.S("title"))}: {H(e.Message)}</div>") : ""; }
            catch (Exception e) when (e is Forbidden or NotFound) { return WebEditor.Mark(c, b, ""); }
    }

    private static string MainContent(Ctx c, Page p) => Themes.Trail(c, p) + (p.Title != "" && !p.Data.ContainsKey("hide_title") ? $"<div class=\"page-head\"><h1>{H(p.Title)}</h1>{p.Actions}</div>" : "") + AdminShell.Tabs(c, p.Tabs) + p.Body + When(p.Feed != "", $"<p class=\"feed-icon\"><a href=\"{H(c.U(p.Feed))}\">RSS</a></p>");

    private static bool Visible(Ctx c, Row b)
    {
        if (b.Has("pages") && (Themes.PathMatch(b.S("pages"), c.Path) || Themes.PathMatch(b.S("pages"), c.Alias)) != (b.S("pages_mode") != "All pages except these")) return false;
        if (b.Has("node_types") && !b.S("node_types").Split(',').Contains(c.PageType)) return false; if (b.Has("roles") && !b.S("roles").Split(',').Any(r => c.User.Roles.Contains(Val.Lng(r)))) return false;
        if (b.Has("langs") && !b.S("langs").Split(',').Contains(c.Lang)) return false;
        return b.S("audience") switch { "Signed-in people" => c.Uid > 0, "Guests" => c.Uid == 0, _ => true };
    }

    public static async Task<string> Render(Ctx c, Row b)
    {
        var cfg = b.S("config"); var body = b.S("body");
        switch (b.S("kind"))
        {
            case "HTML": return body;
            case "Menu": return $"<nav class=\"menu\" aria-label=\"{H(b.S("title"))}\">{await Menu(c, cfg is "" or "main" ? "main-menu" : cfg)}</nav>";
            case "Site branding":
            {
                var logo = await c.Site.Var("logo"); var name = await c.Site.Var("site_name", "KarshCMS");
                return $"<a class=\"brand\" href=\"{c.U("")}\">{(logo == "" ? "" : $"<img src=\"{H(logo)}\" alt=\"\">")}<b>{H(name)}</b></a>";
            }
            case "Hero": return body;
            case "Language switcher":
            {
                var ls = (await c.Site.SysRows("sys_language", "[weight],[id]")).Where(l => l.B("enabled")).ToList();
                return ls.Count < 2 ? "" : $"<select class=\"switch\" data-go aria-label=\"{H(c.T("Language"))}\">{Join(ls, l => $"<option value=\"{(l.S("code") == c.DefaultLang ? "" : "/" + l.S("code"))}/{H(c.Path)}\"{When(l.S("code") == c.Lang, " selected")}>{H(l.S("native_name") == "" ? l.S("title") : l.S("native_name"))}</option>")}</select>";
            }
            case "Currency switcher":
            {
                var cs = (await c.Site.SysRows("sys_currency", "[id]")).Where(x => x.B("enabled")).ToList();
                return cs.Count < 2 ? "" : $"<select class=\"switch\" data-cookie=\"kc_cur\" aria-label=\"{H(c.T("Currency"))}\">{Ui.Options(cs.Select(x => (x.S("code"), x.S("symbol") + " " + x.S("code"))), c.Currency)}</select>";
            }
            case "Theme switcher": return $"<select class=\"switch\" data-cookie=\"kc_theme\" aria-label=\"{H(c.T("Theme"))}\">{Ui.Options((await Themes.Offered(c.Site)).Select(t => (t.Name, t.Title)), (await Themes.Active(c)).Name)}</select>";
            case "Search": return $"<form class=\"searchbox\" action=\"{c.U("search/node")}\" role=\"search\"><input type=\"search\" name=\"keys\" placeholder=\"{H(c.T("Search"))}\" aria-label=\"{H(c.T("Search"))}\"><button class=\"btn\" aria-label=\"{H(c.T("Search"))}\">{Icon("search")}</button></form>";
            case "Sign in": return c.Uid > 0 ? $"<a class=\"btn btn-sm\" href=\"{c.U("user")}\">{H(c.User.Name)}</a>" : $"<a class=\"btn btn-sm\" href=\"{c.U("user/login")}\">{H(c.T("Sign in"))}</a>";
            case "Cart":
            {
                if (await c.Site.Entity("shop_order") == null) return "";
                var n = c.Sid == "" ? 0 : await c.Site.Quick("cart", c.Sid, 30, async () => Val.Lng(await c.Db.Scalar("SELECT SUM([qty]) FROM {cart} WHERE [sid]=@s", new { s = c.Sid }))); if (n > 0) c.NoCache = true;
                return $"<a class=\"btn btn-sm\" href=\"{c.U("cart")}\">{Icon("cart")} {H(c.T("Cart"))}{When(n > 0, $" <b class=\"pill\">{n}</b>")}</a>";
            }
            case "Component": return await Components.Render(c, cfg, b.S("data"), b.L("id"));
            case "Chart":
            {
                var w = new Row(); try { foreach (var x in JsonDocument.Parse(b.S("data") == "" ? "{}" : b.S("data")).RootElement.EnumerateObject()) w[x.Name] = x.Value.ToString(); } catch (JsonException) { /* an empty chart */ }
                if (!w.Has("entity")) return c.Editing ? $"<div class=\"empty\">{H(c.T("Choose the records for this chart in the panel."))}</div>" : ""; w["source"] = "Records"; w["title"] = b.S("title"); if (w.L("max_items") <= 0) w["max_items"] = 12; if (!w.Has("kind")) w["kind"] = "Column"; if (!w.Has("period")) w["period"] = "Month";
                return Charts.Render(c, w.S("kind"), await WidgetData.Build(c, w), b.S("title"));
            }
            case "Dashboard": { var ds = await c.Store.Load("sys_dashboard", Val.Lng(cfg)) ?? throw new NotFound(); if (!c.Can("access admin") || !ds.B("shared") && !c.Can("administer site")) throw new Forbidden(); c.UsesComponents = true; return await Dash.Grid(c, ds.L("id"), false); }
            case "Report": return await Apps.ReportHtml(c, cfg);
            case "View": return await Views.Block(c, cfg);
            case "Form": return await Forms.Block(c, cfg);
            case "User login": return c.Uid > 0 ? "" : $"<form class=\"form login-block\" method=\"post\" action=\"{c.U("user/login")}\"><input type=\"hidden\" name=\"_token\" value=\"{c.Token()}\">{Ui.Hidden("_back", c.Http.Request.Path)}{Ui.Text(c, "name", "Username", "", "", "text", true)}{Ui.Text(c, "pass", "Password", "", "", "password", true).Replace("new-password", "current-password")}<ul class=\"plain\">{When(await c.Site.Var("user_register", "1") != "0", $"<li><a href=\"{c.U("user/register")}\">{H(c.T("Create new account"))}</a></li>")}<li><a href=\"{c.U("user/password")}\">{H(c.T("Request new password"))}</a></li></ul><button class=\"btn\">{H(c.T("Log in"))}</button></form>";
            case "Powered by": return $"<p>{H(c.T("Powered by"))} KarshCMS</p>"; case "Syndicate": return $"<p class=\"feed-icon\"><a href=\"{c.U("rss.xml")}\">RSS</a></p>"; case "Page help": return "";
            case "Recent content" or "Recent blog posts" or "Active forum topics" or "Popular content" or "Recent comments" or "Who's new" or "Who's online" or "Latest news" or "Terms" or "Most recent poll" or "Book navigation": return await SiteBlocks.Render(c, b.S("kind"), cfg);
            case "Record list":
            {
                var p = cfg.Split(','); var e = await c.Store.Def(p[0].Trim());
                if (!e.Public) throw new UserError($"{e.Plural} aren't public.");
                return await Content.Cards(c, e, new ListQuery { Size = (int)Math.Max(Val.Lng(p.ElementAtOrDefault(1)), 0) is var n && n > 0 ? n : 6 });
            }
            case "Record form": return await Content.PublicForm(c, await c.Store.Def(cfg.Trim()));
            case "API data":
                if ((await c.Site.SysRows("sys_api")).FirstOrDefault(a => a.S("title").Equals(cfg, StringComparison.OrdinalIgnoreCase)) is { } api) return await Connector.Render(c.Site, api);
                throw new UserError($"There is no API connector called \"{cfg}\".");
            case "AI assistant": return c.Uid == 0 ? "" : AiBox(c, "", cfg == "" ? "Ask a question" : cfg);
            default: return body;
        }
    }

    public static string AiBox(Ctx c, string module, string label) =>
        $"<form class=\"ai-box\" data-ai=\"{H(module)}\"><input type=\"hidden\" name=\"_token\" value=\"{c.Token()}\"><div class=\"ai-log\" aria-live=\"polite\"></div><div class=\"ai-ask\"><input name=\"q\" placeholder=\"{H(c.T(label))}\" aria-label=\"{H(c.T(label))}\" autocomplete=\"off\"><button class=\"btn btn-primary\">{Icon("spark")} {H(c.T("Ask"))}</button></div></form>";

    public static Task<string> Menu(Ctx c, string menu) => Menus.Render(c, menu, menu != "navigation");
}
