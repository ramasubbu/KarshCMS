namespace KarshCMS.Core.Pages;

/// <summary>Appearance: themes, upload, theme settings, template editor, block layout.</summary>
public static class Look
{
    public static void Map()
    {
        Router.Get("admin/appearance", "administer themes", List);
        Router.Post("admin/appearance/upload", "administer themes", Upload);
        Router.Post("admin/appearance/{theme}/use", "administer themes", Use);
        Router.Post("admin/appearance/{theme}/on", "administer modules", async c =>
        {
            var t = await Get(c); if (!c.Site.Library.ContainsKey(t.Module)) throw new NotFound();
            var said = await Installer.Enable(c.Site, [t.Module], c.Uid); c.Msg($"{c.T("Turned on:")} {string.Join(", ", said)}."); return c.Redirect("admin/appearance#theme-" + t.Name);
        });
        Router.Post("admin/appearance/{theme}/own", "administer themes", Own);
        Router.Post("admin/appearance/{theme}/delete", "administer themes", Delete);
        Router.Post("admin/appearance/rules", "administer themes", async c => { await c.Site.SetVar("theme_rules", c.F("rules").Replace("\r", "")); c.Msg(c.T("Saved.")); return c.Redirect("admin/appearance"); });
        Router.Both("admin/appearance/{theme}/settings", "administer themes", Settings);
        Router.Both("admin/appearance/{theme}/files", "administer themes", Files);
        Router.Get("admin/structure/block", "administer blocks", async c => c.Redirect("admin/structure/block/list/" + await c.Site.Var("theme", "meridian")));
        Router.Get("admin/structure/block/list/{theme}", "administer blocks", BlockLayout);
        Router.Post("admin/structure/block/list/{theme}/save", "administer blocks", SaveLayout);
        Router.Post("admin/structure/block/list/{theme}/region", "administer blocks", AddRegion);
    }

    private static async Task<Page?> List(Ctx c)
    {
        var all = (await Themes.Map(c.Site)).Values.Where(t => !t.Admin && t.Name != "_core").OrderBy(t => t.Module != "").ThenBy(t => t.Title).ToList(); var on = await c.Site.ModulesOn(); var cur = await c.Site.Var("theme", "meridian"); var rules = await c.Site.Var("theme_rules");
        var hidden = (await Themes.Map(c.Site)).Values.Count(t => !t.Admin && t.Name != "_core") - all.Count;
        string One(Theme t) => $"<article id=\"theme-{t.Name}\" class=\"theme{When(t.Name == cur, " on")}\">{(File.Exists(Path.Combine(t.Dir, "screenshot.webp")) ? $"<a class=\"shot\" href=\"/?_theme={t.Name}\" target=\"_blank\"><img src=\"/theme/{t.Name}/screenshot.webp\" alt=\"{H(c.T("Preview"))}: {H(t.Title)}\" width=\"640\" height=\"440\" loading=\"lazy\"></a>" : $"<iframe src=\"/?_theme={t.Name}\" title=\"{H(t.Title)}\" loading=\"lazy\" tabindex=\"-1\"></iframe>")}<div><h2>{H(t.Title)}</h2><p>{H(t.Description)}</p><footer>{(t.Name == cur ? $"<span class=\"badge good\">{H(c.T("default theme"))}</span>" : Ui.Button(c, $"admin/appearance/{t.Name}/use", "Set default", "btn btn-primary btn-sm"))}{When(t.Module != "" && !on.Contains(t.Module) && c.Can("administer modules"), Ui.Button(c, $"admin/appearance/{t.Name}/on", "Turn on this product", "btn btn-sm"))}{When(t.Module != "" && t.Name != cur && on.Contains(t.Module), Ui.Button(c, $"admin/appearance/{t.Name}/own", rules.Contains($"| {t.Name}\n") || rules.EndsWith($"| {t.Name}") ? "Stop using on its own pages" : "Use on its own pages", "btn btn-sm"))}<a class=\"btn btn-sm\" href=\"{c.U($"admin/appearance/{t.Name}/settings")}\">{H(c.T("Settings"))}</a><a class=\"btn btn-sm\" href=\"{c.U($"admin/structure/block/list/{t.Name}")}\">{H(c.T("Blocks"))}</a><a class=\"btn btn-sm\" href=\"{c.U($"admin/appearance/{t.Name}/files")}\">{H(c.T("Templates"))}</a>{When(t.Uploaded && t.Name != cur, Ui.Button(c, $"admin/appearance/{t.Name}/delete", "Delete", "btn btn-sm", "Delete this theme and its blocks?"))}</footer></div></article>";
        return new Page("Appearance", $"<p>{H(c.T("Set and configure the default theme for your website. Alternative themes are available."))}</p>{Join(all.GroupBy(t => t.Module != ""), g => $"<h2>{H(c.T(g.Key ? "Designs for your products" : "General themes"))}</h2><div class=\"themes\">{Join(g, One)}</div>")}{When(hidden > 0, $"<p class=\"hint\">{hidden} {H(c.T("more designs appear here when you turn on the product they belong to."))}</p>")}"
            + Ui.Card(c.T("Make a theme from your files"), $"<p>{H(c.T("Choose your .html, .css and .js files, with images and fonts, or one .zip. Header, menus, sections and footer become regions with blocks you can move."))}</p>" + Ui.Form(c, Ui.Text(c, "name", "Theme name", "", "", "text", true) + "<div class=\"drop\"><input type=\"file\" name=\"files\" multiple aria-label=\"Files\" accept=\".html,.htm,.css,.js,.zip,.png,.jpg,.jpeg,.gif,.svg,.webp,.woff,.woff2,.ttf,.otf,.ico,.mp4,.json,.map\" required></div>", "Create theme", c.U("admin/appearance/upload"), "", true))
            + Ui.Card(c.T("Different themes for different pages"), Ui.Form(c, Ui.Area(c, "rules", "Rules", await c.Site.Var("theme_rules"), "One per line: path | theme. For example shop* | bazaar", 4, true), "Save rules", c.U("admin/appearance/rules")))) { Tabs = [("List", "admin/appearance"), ("Settings", $"admin/appearance/{cur}/settings")] };
    }

    private static async Task<Page?> Upload(Ctx c)
    {
        var (name, report) = await Themes.Build(c, c.F("name").Trim(), await Themes.Unpack(c.Form.Files));
        await c.Site.Log("theme", $"Created theme {name}. {string.Join(" ", report)}", c.Uid);
        return new Page("Your theme is ready", Ui.Card(c.T("What was set up"), $"<ul>{Join(report, r => $"<li>{H(r)}</li>")}</ul><p><a class=\"btn\" href=\"/?_theme={name}\" target=\"_blank\">{H(c.T("Preview"))}</a> <a class=\"btn\" href=\"{c.U("admin/structure/block/list/" + name)}\">{H(c.T("Arrange blocks"))}</a> {Ui.Button(c, $"admin/appearance/{name}/use", "Set default", "btn btn-primary")}</p>")) { Crumbs = [("Appearance", "admin/appearance")] };
    }
    private static async Task<Theme> Get(Ctx c) => (await Themes.Map(c.Site)).GetValueOrDefault(c.R["theme"]) is { } t && t.Name != "_core" ? t : throw new NotFound();

    /// <summary>Uses a product's design only on that product's own pages, or stops doing so.</summary>
    private static async Task<Page?> Own(Ctx c)
    {
        var t = await Get(c); if (t.Module == "" || !await c.Site.On(t.Module)) throw new UserError("Turn on the product first.");
        var rules = (await c.Site.Var("theme_rules")).Split('\n', StringSplitOptions.RemoveEmptyEntries).ToList(); var had = rules.RemoveAll(r => r.Split('|')[^1].Trim() == t.Name) > 0;
        if (!had)
        {
            var m = (await c.Site.Enabled())[t.Module]; var paths = new List<string>();
            foreach (var e in m.Entities) { if (e.Public && e.Path != "") { paths.Add(e.Path); paths.Add(e.Path + "/*"); } if (e.Has("submit")) paths.Add("form/" + e.Name); }
            foreach (var f in new[] { "shop", "feed", "chat", "meet", "match", "notebook", "live" }) if (m.Features.Contains(f)) { paths.Add(f); paths.Add(f + "/*"); }
            if (paths.Count == 0) throw new UserError("This product has no public pages. Set its design as the default theme instead.");
            rules.AddRange(paths.Distinct().Select(p => $"{p} | {t.Name}"));
        }
        await c.Site.SetVar("theme_rules", string.Join("\n", rules)); c.Msg(c.T(had ? "The pages use your main theme again." : "The design is now used on this product's own pages.")); return c.Redirect("admin/appearance");
    }

    private static async Task<Page?> Use(Ctx c)
    {
        var t = await Get(c); var old = await c.Site.Var("theme", "meridian");
        if (!(await c.Site.SysRows("sys_block", "[weight],[id]")).Any(b => b.S("theme") == t.Name))
        {
            var regions = await Themes.Regions(c.Site, t);
            var ids = new Dictionary<long, long>();
            foreach (var b in (await c.Site.SysRows("sys_block", "[weight],[id]")).Where(b => b.S("theme") == old).OrderBy(b => b.L("parent") != 0).ThenBy(b => b.L("id")).ToList())
            {
                var n = new Row(b); n.Remove("id"); n["theme"] = t.Name; if (!regions.ContainsKey(n.S("region"))) n["region"] = regions.Keys.FirstOrDefault(k => k.StartsWith(n.S("region").Split('_')[0])) ?? "content";
                if (b.L("parent") != 0) n["parent"] = ids.GetValueOrDefault(b.L("parent")); ids[b.L("id")] = await c.Store.Save("sys_block", n, 0, null, c.Uid);
            }
        }
        await c.Site.SetVar("theme", t.Name); c.Msg($"{t.Title} is now your theme."); return c.Redirect("admin/appearance");
    }
    private static async Task<Page?> Delete(Ctx c)
    {
        var t = await Get(c); if (!t.Uploaded || t.Name == await c.Site.Var("theme")) throw new UserError("This theme is in use or built in.");
        Directory.Delete(t.Dir, true); await c.Db.Exec("DELETE FROM {sys_block} WHERE [theme]=@t", new { t = t.Name }); c.Site.Invalidate(); c.Msg(c.T("Theme deleted.")); return c.Redirect("admin/appearance");
    }

    private static async Task<Page?> Settings(Ctx c)
    {
        var t = await Get(c); var set = await Themes.Settings(c.Site, t);
        if (c.IsPost)
        {
            foreach (var k in set.Keys) if (c.Form.ContainsKey("s_" + k)) await c.Site.SetVar($"theme.{t.Name}.{k}", c.F("s_" + k).Trim());
            await c.Site.SetVar($"theme.{t.Name}.css", c.F("css")); if (c.Form.Files.FirstOrDefault(f => f.Length > 0) is { } l) await c.Site.SetVar("logo", await Ui.SaveUpload(c, l)); if (c.F("nologo") == "1" || c.Form["nologo"].LastOrDefault() == "1") await c.Site.SetVar("logo", "");
            c.Msg(c.T("Saved.")); return c.Redirect($"admin/appearance/{t.Name}/settings");
        }
        return new Page(t.Title + " settings", Ui.Form(c, $"<div class=\"fields\">{Join(set, k => Ui.Text(c, "s_" + k.Key, ModuleDef.Humanise(k.Key.Replace('-', '_')), k.Value, "", Regex.IsMatch(k.Value, "^#[0-9a-fA-F]{6}$") ? "color" : "text"))}{When(t.Art != "", $"<p class=\"hint wide\">{H(c.T("Leave Headline empty to show your own Welcome banner blocks over the picture."))}</p>")}{Ui.Wrap(c, "logo", "Logo", "<input type=\"file\" id=\"f-logo\" name=\"logo\" accept=\"image/*\">", "Shown on every theme that has a branding block.")}{Ui.Check(c, "nologo", "Remove the current logo", false)}</div>" + Ui.Area(c, "css", "Your own CSS", await c.Site.Var($"theme.{t.Name}.css"), "", 10, true), "Save settings", "", "", true)) { Crumbs = [("Appearance", "admin/appearance")] };
    }

    private static async Task<Page?> Files(Ctx c)
    {
        var t = await Get(c); var files = Directory.EnumerateFiles(t.Dir, "*", SearchOption.AllDirectories).Where(f => Path.GetExtension(f).ToLowerInvariant() is ".html" or ".css" or ".js" or ".info").Select(f => Path.GetRelativePath(t.Dir, f).Replace('\\', '/')).Order().ToList();
        var cur = c.IsPost ? c.F("file") : c.Query("file"); if (cur == "") cur = files.FirstOrDefault(f => f == "templates/page.html") ?? files.FirstOrDefault() ?? "";
        if (c.IsPost)
        {
            var make = c.F("new").Trim(); if (make != "") { if (!Regex.IsMatch(make, @"^[a-z0-9_\-]+$")) throw new UserError("Template names use small letters, numbers and hyphens, for example node--article."); cur = $"templates/{make}.html"; }
            else if (!files.Contains(cur)) throw new NotFound();
            if (!t.Uploaded) throw new UserError("Built-in themes can't be edited here. Upload your own, or use the theme's own CSS setting.");
            var full = Path.Combine(t.Dir, cur); Directory.CreateDirectory(Path.GetDirectoryName(full)!); await File.WriteAllTextAsync(full, make != "" && c.F("text") == "" ? "{{{ body }}}\n" : c.F("text")); c.Site.Invalidate(); await c.Site.SetVar("asset_version", Site.Now.ToString()); c.Msg(c.T("Saved.")); return c.Redirect($"admin/appearance/{t.Name}/files?file={Url(cur)}");
        }
        if (!files.Contains(cur)) throw new NotFound(); var text = await File.ReadAllTextAsync(Path.Combine(t.Dir, cur));
        return new Page(t.Title + " templates", $"<div class=\"split\"><nav class=\"filelist\">{Join(files, f => $"<a href=\"?file={Url(f)}\"{When(f == cur, " aria-current=\"true\"")}>{H(f)}</a>")}</nav><div>{(t.Uploaded ? Ui.Form(c, Ui.Hidden("file", cur) + Ui.Area(c, "text", cur, text, "", 28, true), "Save file") + Ui.Card(c.T("New template"), $"<p>{H(c.T("Names decide where a template is used: page--shop for pages under shop, node--article for articles, block--menu for menu blocks."))}</p>" + Ui.Form(c, Ui.Text(c, "new", "Template name", "", "", "text", true), "Create template")) : $"<p class=\"hint\">{H(c.T("Built-in themes are read only here."))}</p><pre>{H(text)}</pre>")}</div></div>") { Crumbs = [("Appearance", "admin/appearance")] };
    }

    // ---- blocks -----------------------------------------------------------------------------------------
    private static async Task<Page?> BlockLayout(Ctx c)
    {
        var t = await Get(c); var regions = await Themes.Regions(c.Site, t); var layout = await Themes.Layout(c.Site, t); var blocks = (await c.Site.SysRows("sys_block", "[weight],[id]")).Where(b => b.S("theme") == t.Name && b.L("parent") == 0).ToList();
        string Block(Row b) => $"<li draggable=\"true\" data-id=\"{b.L("id")}\" class=\"{When(!b.B("enabled"), "off")}\" tabindex=\"0\"><span><b>{H(b.S("title"))}</b><small>{H(c.T(b.S("kind")))}{When(b.Has("pages"), " · " + H(b.S("pages").Split('\n')[0]))}</small></span><a href=\"{c.U($"admin/structure/block/manage/{b.L("id")}/configure")}\">{H(c.T("configure"))}</a></li>";
        string Region(string key, int span) => $"<section class=\"drop-region\" data-region=\"{H(key)}\" style=\"--span:{span}\"><h3>{H(c.T(regions.GetValueOrDefault(key, key)))} <a href=\"{c.U("admin/structure/block/add")}?theme={t.Name}&amp;region={Url(key)}\" aria-label=\"{H(c.T("Add block"))}\">{Icon("plus")}</a></h3><ul>{Join(blocks.Where(b => b.S("region") == key && b.B("enabled")), Block)}</ul></section>";
        var used = new HashSet<string>(); var rows = new StringBuilder();
        foreach (var row in layout.Split('|', StringSplitOptions.RemoveEmptyEntries))
        {
            var cells = row.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(x => x.Split(':')).Where(x => regions.ContainsKey(x[0])).ToList(); foreach (var x in cells) used.Add(x[0]);
            if (cells.Count > 0) rows.Append($"<div class=\"lay-row\">{Join(cells, x => Region(x[0], x.Length > 1 && int.TryParse(x[1], out var n) ? n : 12 / cells.Count))}</div>");
        }
        var rest = regions.Keys.Where(k => !used.Contains(k)).ToList(); if (rest.Count > 0) rows.Append(Join(rest, k => $"<div class=\"lay-row\">{Region(k, 12)}</div>"));
        var tabs = $"<div class=\"tabs\">{Join((await Themes.Map(c.Site)).Values.Where(x => !x.Admin && x.Name != "_core"), x => $"<a href=\"{c.U("admin/structure/block/list/" + x.Name)}\"{When(x.Name == t.Name, " aria-current=\"true\"")}>{H(x.Title)}</a>")}</div>";
        return new Page("Blocks", tabs + $"<p class=\"hint\">{H(c.T("This page provides a drag-and-drop interface for assigning a block to a region, and for controlling the order of blocks within regions. Drag blocks to move them. With a keyboard, select a block and press Alt with the arrow keys. Changes save by themselves."))}</p><div class=\"layout-map\" data-blocks=\"{c.U($"admin/structure/block/list/{t.Name}/save")}\" data-token=\"{c.Token()}\">{rows}</div>"
            + Ui.Card(c.T("Disabled blocks"), blocks.All(b => b.B("enabled")) ? $"<p class=\"hint\">{H(c.T("No disabled blocks."))}</p>" : $"<ul class=\"rows\">{Join(blocks.Where(b => !b.B("enabled")), b => $"<li><span>{H(b.S("title"))} <small>{H(c.T(b.S("kind")))}</small></span><a href=\"{c.U($"admin/structure/block/manage/{b.L("id")}/configure")}\">{H(c.T("configure"))}</a></li>")}</ul>")
            + Ui.Card(c.T("Available blocks"), $"<ul class=\"block-kinds\">{Join(await StructurePages.AvailableKinds(c.Site), k => $"<li><a href=\"{c.U("admin/structure/block/add")}?theme={t.Name}&amp;kind={Url(k.Kind)}\"><b>{H(c.T(k.Kind))}</b><small>{H(c.T(k.About))}</small></a></li>")}</ul>")
            + Ui.Card(c.T("Add a region"), Ui.Form(c, "<div class=\"fields\">" + Ui.Text(c, "label", "Name", "", "For example Promo strip", "text", true) + Ui.Select(c, "after", "Place it after", "content", regions.Select(r => (r.Key, c.T(r.Value)))) + "</div>", "Add region", c.U($"admin/structure/block/list/{t.Name}/region")))
            + When(layout != "", Ui.Card(c.T("Rows and widths"), Ui.Form(c, Ui.Hidden("_layout", 1) + Ui.Area(c, "layout", "Layout", layout.Replace("|", "\n").Replace("\n ", "\n").Trim(), "One row per line. Give regions a width out of 12, for example: sidebar_first:3 content:9", 8, true), "Save layout", c.U($"admin/structure/block/list/{t.Name}/region"))))) { Crumbs = [("Structure", "admin/structure")], Actions = $"<a class=\"btn btn-primary\" href=\"{c.U("admin/structure/block/add")}?theme={t.Name}\">{Icon("plus")} {H(c.T("Add block"))}</a>" };
    }
    private static async Task<Page?> SaveLayout(Ctx c)
    {
        var t = await Get(c); var j = await c.Body(); var regions = await Themes.Regions(c.Site, t);
        await c.Db.Tx(async () => { foreach (var r in j!.AsObject()) if (regions.ContainsKey(r.Key)) { var w = 0; foreach (var id in r.Value!.AsArray()) await c.Db.Exec("UPDATE {sys_block} SET [region]=@r,[weight]=@w WHERE [id]=@id AND [theme]=@t", new { r = r.Key, w = w++, id = Val.Lng(id!.ToString()), t = t.Name }); } });
        c.Site.Invalidate(); await c.Json(new { ok = true }); return null;
    }
    private static async Task<Page?> AddRegion(Ctx c)
    {
        var t = await Get(c); var v = $"theme.{t.Name}."; var regions = await Themes.Regions(c.Site, t);
        if (c.F("_layout") != "")
        {
            var rows = c.F("layout").Replace("\r", "").Split('\n').Select(r => r.Trim()).Where(r => r != "").ToList(); foreach (var name in rows.SelectMany(r => r.Split(' ', StringSplitOptions.RemoveEmptyEntries)).Select(x => x.Split(':')[0])) if (!regions.ContainsKey(name)) throw new UserError($"There is no region called \"{name}\". Add it first.");
            if (!rows.Any(r => r.Split(' ').Any(x => x.Split(':')[0] == "content"))) throw new UserError("Keep the content region in the layout, or pages won't show their text."); await c.Site.SetVar(v + "layout", string.Join(" | ", rows));
        }
        else
        {
            var label = c.F("label").Trim(); var key = Regex.Replace(label.ToLowerInvariant(), "[^a-z0-9]+", "_").Trim('_'); if (key == "" || regions.ContainsKey(key)) throw new UserError("Choose a new name in letters A to Z."); var after = c.F("after"); if (!regions.ContainsKey(after)) after = "content";
            await c.Site.SetVar(v + "regions", (await c.Site.Var(v + "regions") + $"\n{key}={label}").Trim()); var layout = await Themes.Layout(c.Site, t);
            if (layout != "") { var rows = layout.Split('|').Select(r => r.Trim()).ToList(); var i = rows.FindIndex(r => r.Split(' ').Any(x => x.Split(':')[0] == after)); rows.Insert(i < 0 ? rows.Count : i + 1, key); await c.Site.SetVar(v + "layout", string.Join(" | ", rows)); }
            else if (t.Uploaded && await Themes.TemplateFile(c.Site, t, "page") is { } tpl)
            {
                var token = $"{{{{{{ region.{key} }}}}}}"; tpl = Regex.Replace(tpl, @"\{\{\{\s*region\." + Regex.Escape(after) + @"\s*\}\}\}", m => m.Value + "\n" + token); await File.WriteAllTextAsync(Path.Combine(t.Dir, "templates", "page.html"), tpl);
            }
        }
        c.Site.Invalidate(); c.Msg(c.T("Layout saved.")); return c.Redirect("admin/structure/block/list/" + t.Name);
    }
}
