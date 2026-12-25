using System.Security.Cryptography;

namespace KarshCMS.Core.Cms;

/// <summary>One text of a thing that people made, such as the title of a menu link.</summary>
public sealed record Phrase(string Prop, string Label, string Text, bool Long = false);
/// <summary>A thing with texts to translate, such as a term.</summary>
public sealed record Thing(string Id, string Title, string Kind, List<Phrase> Texts);
/// <summary>A group of things. Drupal calls these text groups.</summary>
public sealed record TextGroup(string Key, string Title, string Module, Func<Ctx, Task<List<Thing>>> Things);

/// <summary>
/// Translation of what people made, in two ways as in Drupal 7. Content has one node for each language, joined in a translation set.
/// Terms, menus, blocks, components, views, content types, fields, forms and the site's name stay one thing, with a text for each language.
/// </summary>
public static class I18n
{
    private const string Base = "admin/config/regional/i18n", Perm = "translate interface";
    public static readonly TextGroup[] Groups =
    [
        new("term", "Taxonomy", "taxonomy", async c =>
        {
            var l = new List<Thing>(); foreach (var v in await Taxonomy.Vocabs(c.Site)) foreach (var t in await Taxonomy.Tree(c.Site, v.S("machine_name"))) l.Add(new(t.R.S("id"), t.R.S("name"), v.S("name"), [new("name", "Name", t.R.S("name")), new("description", "Description", t.R.S("description"), true)]));
            l.InsertRange(0, (await Taxonomy.Vocabs(c.Site)).Select(v => new Thing("v" + v.L("id"), v.S("name"), c.T("Vocabulary"), [new("name", "Name", v.S("name")), new("description", "Description", v.S("description"))]))); return l;
        }),
        new("menu", "Menus", "menu", async c =>
        {
            var menus = await Menus.All(c.Site); var l = menus.Select(m => new Thing("m" + m.L("id"), m.S("title"), c.T("Menu"), [new("title", "Title", m.S("title")), new("description", "Description", m.S("description"))])).ToList();
            l.AddRange((await Menus.Links(c.Site)).Where(x => !x.S("menu_name").StartsWith("shortcut-set")).Select(x => new Thing(x.S("id"), x.S("title"), menus.FirstOrDefault(m => m.S("menu_name") == x.S("menu_name"))?.S("title") ?? "", [new("title", "Menu link title", x.S("title")), new("description", "Description", x.S("description"))]))); return l;
        }),
        new("block", "Blocks and components", "block", async c =>
        {
            var l = new List<Thing>(); var all = await Components.All(c.Site); var theme = await c.Site.Var("theme", "meridian");
            foreach (var b in (await c.Site.SysRows("sys_block", "[weight],[id]")).Where(b => b.S("theme") == theme && b.B("enabled")))
            {
                var t = new List<Phrase>(); if (b.B("show_title")) t.Add(new("title", "Block title", b.S("title"))); if (b.S("kind") is "HTML" or "Hero") t.Add(new("body", "Block body", b.S("body"), true));
                if (b.S("kind") == "Component" && all.GetValueOrDefault(b.S("config")) is { } x && Data(b.S("data")) is { } v) { Walk(x.Fields, v, (f, s) => { if (!t.Any(p => p.Prop == Mark(s))) t.Add(new(Mark(s), f.Label, s, f.Type != "text")); return s; }); }
                l.Add(new(b.S("id"), b.S("title"), b.S("kind") == "Component" ? all.GetValueOrDefault(b.S("config"))?.Title ?? "" : c.T(b.S("kind")), t));
            }
            return l;
        }),
        new("view", "Views", "views", async c => (await Views.All(c.Site)).Select(v => new Thing(v.Row.S("id"), v.Row.S("title"), v.C.GetValueOrDefault("path") is { Length: > 0 } p ? "/" + p : c.T("Block"), [new("title", "View name", v.Row.S("title")), new("description", "Description", v.Row.S("description")), new("header", "Header", v.C.GetValueOrDefault("header", ""), true), new("empty", "No results behavior", v.C.GetValueOrDefault("empty", ""), true)])).ToList()),
        new("type", "Content types", "node", async c => (await Nodes.Types(c.Site)).Values.Select(t => new Thing(t.Type, t.Name, t.Type, [new("name", "Name", t.Name), new("description", "Description", t.Description, true), new("help", "Explanation or submission guidelines", t.Help, true), new("title_label", "Title field label", t.TitleLabel)])).ToList()),
        new("field", "Fields", "field", async c => (await Fields.Instances(c.Site)).Select(i => new Thing(FieldId(i), i.D.Label, i.Bundle, [new("label", "Label", i.D.Label), new("description", "Help text", i.D.Description, true)])).ToList()),
        new("form", "Forms", "webform", async c =>
        {
            var l = new List<Thing>(); foreach (var f in await c.Db.Query("SELECT * FROM {webform} ORDER BY [title]"))
            {
                var s = f.Has("settings") ? JsonSerializer.Deserialize<Dictionary<string, string>>(f.S("settings")) ?? [] : []; var t = new List<Phrase> { new("title", "Title", f.S("title")), new("description", "Description", f.S("description"), true), new("confirm", "Confirmation message", s.GetValueOrDefault("confirm", ""), true), new("button", "Submit button label", s.GetValueOrDefault("button", "")) };
                foreach (var e in await Forms.Elements(c.Site, f.L("id"))) { t.Add(new($"e{e.Id}.label", $"{e.Label}", e.Label)); foreach (var (k, big) in Spoken) t.Add(new($"e{e.Id}.{k}", $"{e.Label}: {c.T(ModuleDef.Humanise(k))}", e.Set(k), big)); foreach (var o in e.Options) t.Add(new($"e{e.Id}.{Mark(o.Label)}", $"{e.Label}: {o.Key}", o.Label)); }
                l.Add(new(f.S("id"), f.S("title"), "/form/" + f.S("name"), t));
            }
            return l;
        }),
        new("site", "Site information", "system", async c => [new("0", await c.Site.Var("site_name", "KarshCMS"), c.T("Site information"), [new("site_name", "Site name", await c.Site.Var("site_name", "KarshCMS")), new("site_slogan", "Slogan", await c.Site.Var("site_slogan")), new("site_description", "Default description", await c.Site.Var("site_description"), true)])])
    ];
    /// <summary>The settings of a form element that people read.</summary>
    private static readonly (string Key, bool Long)[] Spoken = [("description", true), ("placeholder", false), ("text", true), ("html", true)];
    public static string FieldId(Instance i) => $"{i.EntityType}.{i.Bundle}.{i.Field.Name}";

    public static void Map()
    {
        Router.Both(Base, Perm, Content); Router.Both(Base + "/{group}", Perm, List); Router.Both(Base + "/{group}/{thing}", Perm, Edit);
    }

    // ---- finding the words ------------------------------------------------------------------------------------------
    /// <summary>Component lists and answers of forms have no number of their own. Their text itself is the key, so they can be put in another order.</summary>
    public static string Mark(string text) => "#" + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text)))[..16].ToLowerInvariant();
    public static Task<Dictionary<string, string>> Words(Site s, string lang) => s.Cached("i18n:" + lang, async () =>
        await s.Db.Columns("i18n_string") == null ? [] : (await s.Db.Query("SELECT [grp],[objid],[prop],[target] FROM {i18n_string} WHERE [lang_code]=@l AND [grp] NOT IN ('node','rec')", new { l = lang })).Where(r => r.S("target") != "").GroupBy(r => $"{r.S("grp")}:{r.S("objid")}:{r.S("prop")}").ToDictionary(g => g.Key, g => g.First().S("target")));

    public static Dictionary<string, object?>? Data(string json) { try { return Template.FromJson(JsonDocument.Parse(json == "" ? "{}" : json).RootElement) as Dictionary<string, object?>; } catch (JsonException) { return null; } }
    /// <summary>Visits every text a person typed into a component, and puts back what the visitor returns.</summary>
    public static void Walk(List<ComponentField> fields, Dictionary<string, object?> v, Func<ComponentField, string, string> f)
    {
        foreach (var x in fields)
            if (x.Type == "list") { if (v.GetValueOrDefault(x.Key) is List<object?> l) foreach (var o in l) if (o is Dictionary<string, object?> d) Walk(x.Items, d, f); }
            else if (x.Type is "text" or "area" or "rich" or "lines" && v.GetValueOrDefault(x.Key) is string s && Regex.IsMatch(s, @"\p{L}")) v[x.Key] = f(x, s);
    }

    // ---- languages of a page -----------------------------------------------------------------------------------------
    public sealed record Link(string Code, string Name, string Native, string Url, bool Now);
    public static async Task<List<Row>> Enabled(Site s) => await s.On("locale") ? (await s.SysRows("sys_language", "[weight],[id]")).Where(l => l.B("enabled")).ToList() : [];

    /// <summary>An address in one language. The default language has no prefix, unless people or browsers may choose another one.</summary>
    public static async Task<string> Url(Ctx c, string code, string path) => (code == c.DefaultLang && !c.Choosy ? "" : "/" + code) + "/" + (path == "" ? "" : await Paths.Alias(c.Site, path, code) is { Length: > 0 } a ? a : path);

    /// <summary>This page in every language, for the language switcher. Content that has a translation goes straight to it.</summary>
    public static async Task<List<Link>> Links(Ctx c)
    {
        var langs = await Enabled(c.Site); if (langs.Count < 2) return []; var set = new Dictionary<string, long>();
        if (c.Multi && Regex.Match(c.Path, @"^node/(\d+)$") is { Success: true } m && await c.Db.One("SELECT [tnid] FROM {node} WHERE [id]=@id", new { id = Val.Lng(m.Groups[1].Value) }) is { } n && n.L("tnid") > 0)
            foreach (var r in await c.Db.Query("SELECT [id],[language] FROM {node} WHERE [tnid]=@t AND [status]=1", new { t = n.L("tnid") })) set[r.S("language")] = r.L("id");
        var o = new List<Link>(); foreach (var l in langs) { var code = l.S("code"); o.Add(new(code, l.S("title"), l.S("native_name") is { Length: > 0 } own ? own : l.S("title"), await Url(c, code, set.TryGetValue(code, out var id) ? "node/" + id : c.Path), code == c.Lang)); }
        return o;
    }

    // ---- administration ------------------------------------------------------------------------------------------------
    private static readonly List<(string, string)> Crumb = [("Configuration", "admin/config")];
    private static async Task<List<(string, string)>> Tabs(Ctx c) { var on = await c.Site.ModulesOn(); return Groups.Where(g => on.Contains(g.Module)).Select(g => (g.Title, $"{Base}/{g.Key}")).Prepend(("Content", Base)).ToList(); }
    /// <summary>The language that the site's own texts were written in.</summary>
    public static async Task<string> Source(Site s) => await s.Var("i18n_source") is { Length: > 0 } x ? x : await s.Var("lang", "en");

    /// <summary>Adds a Translate tab to the page of one thing.</summary>
    public static List<(string, string)> With(Ctx c, List<(string, string)> tabs, string group, string id, string here)
    {
        if (!c.Multi || !c.Can(Perm) || id is "" or "0") return tabs; if (tabs.Count == 0) tabs = [("Edit", here)]; return [.. tabs, ("Translate", $"{Base}/{group}/{id}")];
    }

    /// <summary>What is still missing before anything can be translated, or null.</summary>
    internal static async Task<Page?> Ready(Ctx c)
    {
        if (c.IsPost && c.F("_on") != "") { await Installer.EnableCore(c.Site, ["locale", "translation"]); c.Msg(c.T("The configuration options have been saved.")); return c.Redirect(Base); }
        if (!await c.Site.On("translation")) return new Page("Translate content", $"<p>{H(c.T("Translate pages, taxonomy, menus, blocks, components, views and forms into the languages of this site."))}</p>" + Ui.Form(c, Ui.Hidden("_on", 1), "Turn on content translation")) { Crumbs = Crumb };
        if ((await Enabled(c.Site)).Count < 2) return new Page("Translate content", $"<div class=\"empty\"><p>{H(c.T("Add a second language first."))}</p><a class=\"btn btn-primary\" href=\"{c.U("admin/config/regional/language/add")}\">{H(c.T("Add language"))}</a></div>") { Crumbs = Crumb };
        return null;
    }

    private static async Task<Page?> Content(Ctx c)
    {
        if (await Ready(c) is { } wait) return wait; if (c.Http.Response.StatusCode is 301 or 302) return null; var langs = await Enabled(c.Site);
        if (c.IsPost)
        {
            var to = c.F("lang"); if (!langs.Any(l => l.S("code") == to)) throw new UserError("Choose a language.");
            var ids = c.Form["n"].OfType<string>().Select(Val.Lng).Where(i => i > 0).ToList(); if (ids.Count == 0) throw new UserError("Select the content first.");
            foreach (var id in ids) if (await Nodes.Load(c.Site, id) is { } n && Nodes.CanEdit(c, n)) await c.Db.Exec("UPDATE {node} SET [language]=@l WHERE [id]=@id AND [tnid]=0", new { l = to, id }); c.Site.Invalidate(); c.Msg(c.T("The changes have been saved.")); return c.Back(Base);
        }
        var q = c.Query("q").Trim(); var page = (int)Math.Max(1, Val.Lng(c.Query("page"))); var where = "([tnid]=0 OR [tnid] IS NULL OR [tnid]=[id])" + When(q != "", " AND LOWER([title]) LIKE @q"); object a = new { q = "%" + q.ToLowerInvariant() + "%" }; var types = await Nodes.Types(c.Site);
        var rows = await c.Db.Query($"SELECT [id],[title],[type],[language],[tnid],[status] FROM {{node}} WHERE {where} ORDER BY [changed] DESC{c.Db.Limit(40, (page - 1) * 40)}", a); var sets = rows.Where(r => r.L("tnid") > 0).Select(r => r.L("tnid")).ToList();
        var made = sets.Count == 0 ? null : (await c.Db.Query($"SELECT [id],[tnid],[language] FROM {{node}} WHERE [tnid] IN ({string.Join(",", sets)})")).ToLookup(r => (r.L("tnid"), r.S("language")), r => r.L("id")); var free = rows.Any(r => r.S("language") is "" or "und"); var cells = new List<string[]>();
        foreach (var r in rows)
        {
            var und = r.S("language") is "" or "und"; var x = new List<string> { When(und, $"<label><input type=\"checkbox\" name=\"n\" value=\"{r.L("id")}\" checked aria-label=\"{H(c.T("Select"))}: {H(r.S("title"))}\"></label> ") + $"<a href=\"{await Url(c, und ? c.Lang : r.S("language"), "node/" + r.L("id"))}\">{H(r.S("title"))}</a><br><small>{H(c.T(types.GetValueOrDefault(r.S("type"))?.Name ?? r.S("type")))}</small>" };
            foreach (var l in langs) { var code = l.S("code"); var id = made?[(r.L("tnid"), code)].FirstOrDefault() ?? 0; if (id == 0 && r.S("language") == code) id = r.L("id"); x.Add(und ? "–" : id > 0 ? $"<a href=\"{await Url(c, code, $"node/{id}/edit")}\"><b class=\"badge good\">{H(c.T(id == r.L("id") ? "original" : "edit"))}</b></a>" : $"<a href=\"{await Url(c, code, "node/add/" + r.S("type").Replace('_', '-'))}?translation={r.L("id")}&amp;target={Html.Url(code)}\">{H(c.T("add translation"))}</a>"); }
            cells.Add([.. x]);
        }
        var table = Ui.Table(langs.Select(l => l.S("native_name") is { Length: > 0 } n ? n : l.S("title")).Prepend(c.T("Title")), cells, c.T("No content available."));
        var body = free ? Ui.Form(c, table + Ui.Hidden("_back", c.Http.Request.Path + c.Http.Request.QueryString) + Ui.Select(c, "lang", "The ticked content has no language yet. It was written in", await Source(c.Site), langs.Select(l => (l.S("code"), Name(l)))), "Save") : table;
        return new Page("Translate content", $"<p>{H(c.T("Each language has a page of its own, so every translation can have its own text, pictures and address."))}</p><form class=\"filters\"><input type=\"search\" name=\"q\" value=\"{H(q)}\" placeholder=\"{H(c.T("Title"))}\" aria-label=\"{H(c.T("Title"))}\"><button class=\"btn\">{H(c.T("Filter"))}</button></form>{body}" + Ui.Pager(c, Val.Lng(await c.Db.Scalar($"SELECT COUNT(*) FROM {{node}} WHERE {where}", a)), page, 40)) { Crumbs = Crumb, Tabs = await Tabs(c), Actions = Auto(c) };
    }
    private static string Auto(Ctx c) => $"<a class=\"btn btn-primary\" href=\"{c.U("admin/config/regional/auto-translate")}\">{H(c.T("Translate automatically"))}</a>";
    internal static string Name(Row l) => l.S("native_name") is { Length: > 0 } n && n != l.S("title") ? $"{n} ({l.S("title")})" : l.S("title");
    private static async Task<TextGroup> Group(Ctx c) { var g = Groups.FirstOrDefault(g => g.Key == c.R["group"]) ?? throw new NotFound(); return await c.Site.On(g.Module) ? g : throw new NotFound(); }
    internal static List<Phrase> Full(Thing t) => t.Texts.Where(p => Regex.IsMatch(p.Text, @"\p{L}")).ToList();

    private static async Task<Page?> List(Ctx c)
    {
        if (await Ready(c) is { } wait) return wait; if (c.Http.Response.StatusCode is 301 or 302) return null; var g = await Group(c); var from = await Source(c.Site); var all = await Enabled(c.Site); var langs = all.Where(l => l.S("code") != from).ToList();
        if (c.IsPost) { if (all.Any(l => l.S("code") == c.F("from"))) await c.Site.SetVar("i18n_source", c.F("from")); c.Msg(c.T("The configuration options have been saved.")); return c.Redirect($"{Base}/{g.Key}"); }
        var words = new Dictionary<string, Dictionary<string, string>>(); foreach (var l in langs) words[l.S("code")] = await Words(c.Site, l.S("code")); var q = c.Query("q").Trim();
        var things = (await g.Things(c)).Where(t => Full(t).Count > 0 && (q == "" || t.Title.Contains(q, StringComparison.OrdinalIgnoreCase))).ToList(); var page = (int)Math.Max(1, Val.Lng(c.Query("page")));
        var rows = things.Skip((page - 1) * 50).Take(50).Select(t => langs.Select(l => { var need = Full(t); var done = need.Count(p => words[l.S("code")].ContainsKey($"{g.Key}:{t.Id}:{p.Prop}")); return $"<a href=\"{c.U($"{Base}/{g.Key}/{t.Id}")}#l-{H(l.S("code"))}\"><b class=\"badge{When(done == need.Count, " good")}\">{done} / {need.Count}</b></a>"; }).Prepend($"<a href=\"{c.U($"{Base}/{g.Key}/{t.Id}")}\">{H(t.Title)}</a><br><small>{H(t.Kind)}</small>").ToArray());
        return new Page("Translate content", $"<form class=\"filters\"><input type=\"search\" name=\"q\" value=\"{H(q)}\" placeholder=\"{H(c.T("Title"))}\" aria-label=\"{H(c.T("Title"))}\"><button class=\"btn\">{H(c.T("Filter"))}</button></form>" + Ui.Table(langs.Select(l => l.S("native_name") is { Length: > 0 } n ? n : l.S("title")).Prepend(c.T("Title")), rows, c.T("Nothing here yet.")) + Ui.Pager(c, things.Count, page, 50)
            + $"<details class=\"more\"><summary>{H(c.T("Original language"))}</summary>{Ui.Form(c, Ui.Select(c, "from", "These texts were written in", from, all.Select(l => (l.S("code"), Name(l)))), "Save")}</details>") { Crumbs = Crumb, Tabs = await Tabs(c), Actions = Auto(c) };
    }

    private static async Task<Page?> Edit(Ctx c)
    {
        if (await Ready(c) is { } wait) return wait; if (c.Http.Response.StatusCode is 301 or 302) return null; var g = await Group(c); var t = (await g.Things(c)).FirstOrDefault(x => x.Id == c.R["thing"]) ?? throw new NotFound(); var from = await Source(c.Site); var langs = (await Enabled(c.Site)).Where(l => l.S("code") != from).ToList(); var texts = Full(t);
        var had = (await c.Db.Query("SELECT * FROM {i18n_string} WHERE [grp]=@g AND [objid]=@o", new { g = g.Key, o = t.Id })).GroupBy(r => (r.S("lang_code"), r.S("prop"))).ToDictionary(x => x.Key, x => x.First());
        if (c.IsPost)
        {
            foreach (var l in langs) for (var i = 0; i < texts.Count; i++)
            {
                var p = texts[i]; var key = $"t.{l.S("code")}.{p.Prop}"; if (!c.Form.ContainsKey(key)) continue; var v = c.F(key).Replace("\r", "").Trim(); var old = had.GetValueOrDefault((l.S("code"), p.Prop));
                if (old != null && old.S("target") == v && old.S("source") == p.Text) continue; // a machine's text that nobody touched stays marked as one
                if (v == "") { if (old != null) await c.Db.Exec("DELETE FROM {i18n_string} WHERE [id]=@id", new { id = old.L("id") }); continue; }
                var row = new Row { ["grp"] = g.Key, ["objid"] = t.Id, ["prop"] = p.Prop, ["lang_code"] = l.S("code"), ["source"] = p.Text, ["target"] = v, ["changed"] = Site.Now }; if (old != null) await c.Db.Update("i18n_string", old.L("id"), row); else await c.Db.Insert("i18n_string", row);
            }
            c.Site.Invalidate(); c.Msg(c.T("The translations have been saved.")); return c.Redirect($"{Base}/{g.Key}");
        }
        string Field(string code, Phrase p)
        {
            var old = had.GetValueOrDefault((code, p.Prop)); var n = $"t.{code}.{p.Prop}"; var v = old?.S("target") ?? ""; var big = p.Long || p.Text.Length > 90 || p.Text.Contains('\n'); var plain = Regex.Replace(p.Text, "<[^>]+>", " ");
            return $"<div class=\"field wide\"><label for=\"f-{H(n)}\">{H(c.T(p.Label))}{When(old != null && old.S("source") != p.Text, $" <b class=\"badge warn\">{H(c.T("The original changed"))}</b>")}{When(old?.L("changed") < 0, $" <b class=\"badge\">{H(c.T("automatic"))}</b>")}</label><small class=\"tr-src\" translate=\"no\">{H(plain.Length > 400 ? plain[..400] + "…" : plain)}</small>{(big ? $"<textarea id=\"f-{H(n)}\" name=\"{H(n)}\" rows=\"{(p.Text.Contains('<') ? 8 : 3)}\" data-src=\"{H(p.Text)}\">{H(v)}</textarea>{When(p.Text.Contains('<'), $"<button type=\"button\" class=\"btn btn-sm\" data-copy-src>{H(c.T("Copy the original"))}</button>")}" : $"<input id=\"f-{H(n)}\" name=\"{H(n)}\" value=\"{H(v)}\" data-src=\"{H(p.Text)}\">")}</div>";
        }
        var body = Join(langs, l => $"<fieldset class=\"set\" id=\"l-{H(l.S("code"))}\" data-tr=\"{H(l.S("code"))}\" data-tr-from=\"{H(from)}\"{When(l.B("rtl"), " dir=\"rtl\"")}><legend translate=\"no\">{H(Name(l))}</legend><p><button type=\"button\" class=\"btn btn-sm\" data-tr-go hidden>{H(c.T("Translate in this browser"))}</button> <span role=\"status\"></span></p>{Join(texts, p => Field(l.S("code"), p))}</fieldset>");
        return new Page($"{c.T("Translate")}: {t.Title}", texts.Count == 0 ? $"<div class=\"empty\">{H(c.T("There is no text to translate here."))}</div>" : Ui.Form(c, body, "Save translations")) { Crumbs = [.. Crumb, ("Translate content", Base), (g.Title, $"{Base}/{g.Key}")] };
    }
}
