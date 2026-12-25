namespace KarshCMS.Core.Engine;

/// <summary>The administration theme: toolbar, shortcuts, breadcrumb, tabs and page, laid out as in Drupal's Toolbar and Seven.</summary>
public static class AdminShell
{
    public static async Task<string> Render(Ctx c, Page p)
    {
        var seg = c.Path.Split('/'); var side = "";
        if (seg[0] is "app" or "record")
        {
            var mods = (await c.Site.Enabled()).Values.Where(m => !m.Core && !m.Hidden && c.Can("use " + m.Name)).OrderBy(m => m.Title).ToList(); var here = seg[0] == "app" && seg.Length > 1 ? seg[1] : seg.Length > 1 ? (await c.Site.Entity(seg[1]))?.Module ?? "" : "";
            if (mods.FirstOrDefault(m => m.Name == here) is { } cur) side = await AppNav(c, cur); else if (mods.FirstOrDefault(m => m.Depends.Contains(here)) is { } user) side = await AppNav(c, user);
            if (mods.Count > 1) side += $"<div class=\"side-group\"><h3>{H(c.T("Your apps"))}</h3>{Join(mods, m => $"<a class=\"app-link\" href=\"{c.U("app/" + m.Name)}\"{When(m.Name == here, " aria-current=\"page\"")}>{Mono(m)}<span>{H(c.T(m.Title))}</span></a>")}</div>";
        }
        var name = c.Say("site", 0, "site_name", await c.Site.Var("site_name", "KarshCMS"), true); var v = await ModuleFiles.Stamp(c.Site); var crumbs = new List<(string, string)> { ("Home", "") }; if (seg[0] == "admin" && c.Path != "admin") crumbs.Add(("Administration", "admin")); crumbs.AddRange(p.Crumbs);
        var help = await c.Site.On("help") && Help.TryGetValue(c.Path, out var h) ? $"<div class=\"help\">{H(c.T(h))}</div>" : ""; var star = "";
        if (seg[0] == "admin" && await c.Site.On("shortcut") && c.Can("customize shortcut links")) { var has = (await ConfigPages.ShortcutLinks(c.Site)).Any(l => l.S("path") == c.Path); star = Ui.Button(c, "admin/config/user-interface/shortcut/add", has ? "−" : "+", "star", "", Ui.Hidden("path", c.Path) + Ui.Hidden("title", p.Title)).Replace("class=\"star\"", $"class=\"star\" title=\"{H(c.T(has ? "Remove from shortcuts" : "Add to shortcuts"))}\" aria-label=\"{H(c.T(has ? "Remove from shortcuts" : "Add to shortcuts"))}\""); }
        const string mode = "<script>try{var t=localStorage.getItem('kc-mode');if(t)document.documentElement.dataset.mode=t}catch(e){}</script>";
        return $"""
<!DOCTYPE html><html lang="{c.Lang}" dir="{(c.Rtl ? "rtl" : "ltr")}"><head><meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1,viewport-fit=cover">
<title>{H(c.T(p.Title))} | {H(name)}</title>{await Themes.Icons(c)}<link rel="manifest" href="/manifest.webmanifest"><link rel="stylesheet" href="/theme/_core/karsh.css?v={v}"><link rel="stylesheet" href="/theme/_core/admin.css?v={v}">{mode}</head>
<body class="admin"><a class="skip" href="#main">{H(c.T("Skip to main content"))}</a>{await Toolbar(c)}
<div class="branding"><nav class="crumbs" aria-label="{H(c.T("You are here"))}">{Join(crumbs, x => $"<a href=\"{c.U(x.Item2)}\">{H(c.T(x.Item1))}</a><i>»</i>")}</nav><div class="title-row"><h1>{H(c.T(p.Title))}</h1>{star}</div>{Tabs(c, p.Tabs)}</div>
<div class="{(side == "" ? "plain-frame" : "frame")}">{When(side != "", $"<aside class=\"side\" id=\"side\">{side}</aside>")}<main id="main"{(p.Data.TryGetValue("refresh", out var rf) ? $" data-refresh=\"{rf}\"" : "")}>{c.Messages()}{help}{When(p.Actions != "", $"<div class=\"actions\">{p.Actions}</div>")}{p.Body}</main></div>
<script src="/theme/_core/karsh.js?v={v}" defer></script></body></html>
""";
    }

    private static readonly Dictionary<string, string> Help = new()
    {
        ["admin/modules"] = "Download additional modules to extend this site's functionality, or build your own. Regularly review and install available updates to maintain a secure and current site.", ["admin/structure/types"] = "Each kind of content, such as an article or an event, has its own form, fields and settings.", ["admin/appearance"] = "Set and configure the default theme for your website, or make one from your own HTML, CSS and JavaScript files.",
        ["admin/structure/forms"] = "Make as many different forms as you need. Every element of a form can be ordered, required, checked, shown under conditions and styled.", ["admin/people"] = "This page lets you search, filter, block, and give roles to registered users.", ["admin/dashboard"] = "The Dashboard allows you to customize this page with the information you want to see first."
    };

    public static string Tabs(Ctx c, List<(string Title, string Path)> tabs)
    {
        if (tabs.Count == 0) return ""; bool On(string p) => p.Split('?')[0] == c.Path; var at = tabs.FindIndex(t => On(t.Path)); if (at < 0) at = tabs.Select((t, i) => (t, i)).Where(x => c.Path.StartsWith(x.t.Path.Split('?')[0] + "/")).OrderByDescending(x => x.t.Path.Length).Select(x => x.i).DefaultIfEmpty(-1).First();
        return $"<nav class=\"local-tasks\" aria-label=\"{H(c.T("Primary tabs"))}\">{Join(tabs.Select((t, i) => (t, i)), x => $"<a href=\"{H(c.U(x.t.Path))}\"{When(x.i == at, " aria-current=\"page\"")}>{H(c.T(x.t.Title))}</a>")}</nav>";
    }

    /// <summary>The bar across the top of every page for people who may use it.</summary>
    public static async Task<string> Toolbar(Ctx c, bool site = false)
    {
        if (c.Drafting) return ""; var edit = site && !c.Editing && !c.IsPost && await WebEditor.May(c) ? $"<a class=\"tb-edit\" href=\"{H(c.Http.Request.Path)}?webedit=1\">{Icon("brush")} {H(c.T("Edit page"))}</a>" : "";
        if (edit != "" && !c.Can("access administration pages")) return edit.Replace("tb-edit", "tb-edit alone");
        if (!c.Can("access administration pages")) return ""; if (!await c.Site.On("toolbar") || !c.Can("access toolbar")) return $"<div class=\"kc-toolbar\" role=\"navigation\"><div class=\"tb-main\"><a href=\"{c.U("")}\">{Icon("home")}</a><a href=\"{c.U("admin")}\">{H(c.T("Administration"))}</a>{edit}<span></span><a href=\"{c.U("user")}\">{H(c.User.Name)}</a><a href=\"{c.U("user/logout")}\">{H(c.T("Log out"))}</a></div></div>";
        var on = await c.Site.ModulesOn(); var items = new (string Path, string Title, string Perm, string Module)[] { ("admin/dashboard", "Dashboard", "access dashboard", "dashboard"), ("admin/content", "Content", "access content overview", "node"), ("admin/structure", "Structure", "access administration pages", "system"), ("admin/appearance", "Appearance", "administer themes", "system"), ("admin/people", "People", "administer users", "user"), ("admin/modules", "Modules", "administer modules", "system"), ("admin/products", "Products", "administer modules", "system"), ("admin/config", "Configuration", "access administration pages", "system"), ("admin/reports", "Reports", "access site reports", "system"), ("admin/help", "Help", "access administration pages", "help") };
        var apps = (await c.Site.Enabled()).Values.Where(m => !m.Core && !m.Hidden && c.Can("use " + m.Name)).OrderBy(m => m.Title).ToList(); var menu = apps.Count == 0 ? "" : $"<details class=\"tb-apps\"><summary{When(c.Path.StartsWith("app/"), " aria-current=\"true\"")}>{H(c.T("Apps"))}</summary><div>{Join(apps, m => $"<a href=\"{c.U("app/" + m.Name)}\">{Mono(m)} {H(c.T(m.Title))}</a>")}</div></details>";
        var links = await c.Site.On("shortcut") ? await ConfigPages.ShortcutLinks(c.Site) : []; var sc = links.Count == 0 && !c.Can("customize shortcut links") ? "" : $"<div class=\"tb-short\">{Join(links.Where(l => Menus.Allowed(c, l.S("path"))), l => $"<a href=\"{c.U(l.S("path"))}\">{H(c.T(l.S("title")))}</a>")}<span></span>{When(c.Can("customize shortcut links") && links.Count > 0, $"<a href=\"{c.U("admin/config/user-interface/shortcut")}\">{H(c.T("Edit shortcuts"))}</a>")}</div>";
        // With several languages everybody can switch here. With one, only who may change it sees which it is.
        var set = c.Can("administer site configuration"); var face = $"{Icon("globe")} <span translate=\"no\">{H(Locale.Get(c.Lang)?.Native ?? c.Lang)}</span>"; var langs = await I18n.Links(c);
        var tongue = langs.Count > 1 ? $"<details class=\"tb-apps tb-langs\"><summary aria-label=\"{H(c.T("Language"))}\">{face}</summary><div>{Join(langs, l => $"<a href=\"{H(l.Url)}\" lang=\"{H(l.Code)}\" translate=\"no\"{When(l.Now, " aria-current=\"true\"")}>{H(l.Native)}</a>")}{When(set, $"<a class=\"tb-more\" href=\"{c.U("admin/config/regional/language/add")}\">{H(c.T("Add languages"))}</a><a class=\"tb-more\" href=\"{c.U("admin/config/regional/site-language")}\">{H(c.T("Site language"))}</a>")}</div></details>"
            : When(set, $"<a class=\"tb-lang\" href=\"{c.U("admin/config/regional/site-language")}\" title=\"{H(c.T("Site language"))}\" aria-label=\"{H(c.T("Site language"))}\">{face}</a>");
        return $"<div class=\"kc-toolbar\"{await AutoTranslate.Quiet(c)} role=\"navigation\" aria-label=\"{H(c.T("Administrative toolbar"))}\"><div class=\"tb-main\"><a class=\"tb-home\" href=\"{c.U("")}\" aria-label=\"{H(c.T("Home"))}\">{Icon("home")}</a><button type=\"button\" class=\"tb-menu\" data-toggle=\"tools\">{Icon("menu")} {H(c.T("Menu"))}</button><nav>{Join(items.Where(i => on.Contains(i.Module) && c.Can(i.Perm) && (i.Path != "admin/products" || apps.Count > 0)), i => $"<a href=\"{c.U(i.Path)}\"{When(c.Path == i.Path || c.Path.StartsWith(i.Path + "/"), " aria-current=\"true\"")}>{H(c.T(i.Title))}</a>")}{menu}</nav>{edit}<span></span>{When(c.Site.Manager.OnDevice && c.Site.Manager.All.Count() + c.Site.Manager.Defined.Count > 1, $"<a href=\"/sites\">{H(c.T("Switch site"))}</a>")}{await Trail.Bell(c)}<a href=\"{c.U("user")}\">{H(c.T("Hello"))} <b>{H(c.User.Name)}</b></a>{tongue}<button type=\"button\" class=\"tb-mode\" data-mode aria-label=\"{H(c.T("Light or dark"))}\">{Icon("sun")}</button><a href=\"{c.U("user/logout")}\">{H(c.T("Log out"))}</a></div>{sc}</div>";
    }

    public static string Mono(ModuleDef m)
    {
        var w = m.Title.Split(' ', StringSplitOptions.RemoveEmptyEntries); var t = w.Length > 1 ? $"{w[0][0]}{w[1][0]}" : m.Title[..Math.Min(2, m.Title.Length)];
        return $"<i class=\"mono h{m.Name.Sum(ch => ch) % 6}\" aria-hidden=\"true\">{H(t.ToUpperInvariant())}</i>";
    }

    private static async Task<string> AppNav(Ctx c, ModuleDef m)
    {
        var ents = (await c.Site.Entities()).Values;
        string A(string path, string label) => $"<a href=\"{c.U(path)}\"{When(c.Path == path || c.Path.StartsWith(path + "/") && path != "app/" + m.Name, " aria-current=\"page\"")}><span>{H(c.T(label))}</span></a>";
        var sb = new StringBuilder($"<div class=\"side-group side-app\"><h3>{H(c.T(m.Title))}</h3>{A("app/" + m.Name, "Dashboard")}");
        foreach (var (f, path, label) in new[] { ("pos", "pos", "Open the till"), ("shop", "shop", "Storefront"), ("chat", "chat", "Chat"), ("meet", "meet", "Meetings"), ("feed", "feed", "Feed"), ("match", "match", "Discover"), ("notebook", "notebook", "Notebooks"), ("accounts", "books", "Books and reports") })
            if (m.Features.Contains(f)) sb.Append(A(path, label));
        var work = await Apps.ScreensFor(c, m); foreach (var w in work) sb.Append(A($"app/{m.Name}/do/{w.Slug}", w.Title)); if (work.Count > 0) sb.Append($"</div><div class=\"side-group\"><h3>{H(c.T("Records"))}</h3>");
        foreach (var b in m.Bulk.Where(b => !m.Screens.Any(s => s["into"] == b.Entity))) sb.Append(A($"app/{m.Name}/bulk/{b.Entity}", b.Label));
        if (m.Reports.Count > 0 || m.Depends.Any(d => c.Site.Library.GetValueOrDefault(d)?.Reports.Count > 0)) sb.Append(A($"app/{m.Name}/reports", "Reports"));
        foreach (var g in ents.Where(e => e.Module == m.Name && e.Parent == "" && !e.Has("hidden") && c.Can(e, "view")).GroupBy(e => e.A("group")).OrderBy(g => g.Key != ""))
            if (g.Key == "") sb.Append(Join(g, e => A($"app/{m.Name}/{e.Name}", e.Plural)));
            else sb.Append($"<details{When(g.Any(e => c.Path.StartsWith($"app/{m.Name}/{e.Name}")), " open")}><summary>{H(c.T(g.Key))}</summary>{Join(g, e => A($"app/{m.Name}/{e.Name}", e.Plural))}</details>");
        foreach (var d in m.Depends.Select(n => c.Site.Library.GetValueOrDefault(n)).OfType<ModuleDef>().Where(d => !d.Core))
        {
            var list = ents.Where(e => e.Module == d.Name && e.Parent == "" && !e.Has("hidden") && c.Can(e, "view")).ToList();
            if (list.Count > 0) sb.Append($"<details{When(list.Any(e => c.Path.StartsWith($"app/{m.Name}/{e.Name}")), " open")}><summary>{H(c.T(d.Title))}</summary>{Join(list, e => A($"app/{m.Name}/{e.Name}", e.Plural))}</details>");
        }
        if (c.Can("administer " + m.Name)) sb.Append(A($"app/{m.Name}/setup", "Set up") + A($"app/{m.Name}/settings", "Settings"));
        return sb + "</div>";
    }
}
