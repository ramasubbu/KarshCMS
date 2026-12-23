namespace KarshCMS.Core.Cms;

/// <summary>
/// The web editor: changes blocks, regions, views, charts and components on the page itself. Every change goes into the editor's own
/// draft, with undo, and reaches visitors when it is published. What was there before each publishing is kept and can be brought back.
/// </summary>
public static class WebEditor
{
    public const string Perm = "use web editor";
    public static readonly string[] OwnKinds = ["Component", "Section", "Chart", "Dashboard", "Report"];
    private const string Only = "Only these pages", Except = "All pages except these";

    /// <summary>With the module turned off, none of its addresses answer.</summary>
    public static Handler On(Handler h) => async c => { if (!await c.Site.On("web_editor")) throw new NotFound(); return await h(c); };
    public static void Map()
    {
        Router.Get("webedit/catalog", Perm, On(Catalog)); Router.Post("webedit/op", Perm, On(Op)); Router.Post("webedit/publish", Perm, On(Publish)); Router.Get("webedit/history", Perm, On(History));
        Router.Get("webedit/fields", Perm, async c => { var from = c.Query("from"); await c.Json((await LiveData.Fields(c, from)).Select(f => new { v = f.Key, t = c.T(f.Label) })); return null; });
        Router.Get("webedit/chart", Perm, ChartFields); Router.Get("webedit/node/{id}", Perm, NodeGet); Router.Post("webedit/node/{id}", Perm, NodeSave); Router.Post("webedit/page", Perm, On(NewPage));
        ComponentPages.Map();
    }

    public static async Task<bool> May(Ctx c) => c.Uid > 0 && c.Can(Perm) && await c.Site.On("web_editor");

    // ---- drafts ---------------------------------------------------------------------------------------------------
    private static string Pack(IEnumerable<Row> rows) => JsonSerializer.Serialize(rows.Select(r => r.ToDictionary(k => k.Key, k => k.Value is DBNull ? null : k.Value)));
    private static List<Row> Unpack(string json) => JsonDocument.Parse(json).RootElement.EnumerateArray().Select(o => new Row(o.EnumerateObject().Select(p => KeyValuePair.Create(p.Name, p.Value.ValueKind switch
    { JsonValueKind.String => p.Value.GetString(), JsonValueKind.Number => p.Value.TryGetInt64(out var n) ? (object)n : p.Value.GetDecimal(), JsonValueKind.True => 1L, JsonValueKind.False => 0L, _ => (object?)null })))).ToList();
    private static async Task<List<Row>> Live(Ctx c, string theme) => (await c.Site.SysRows("sys_block", "[weight],[id]")).Where(b => b.S("theme") == theme).ToList();
    private static Task<Row?> Current(Ctx c, string theme) => c.Db.One("SELECT * FROM {layout_draft} WHERE [theme]=@t AND [uid]=@u AND [cur]=1", new { t = theme, u = c.Uid });

    /// <summary>The blocks as this person's draft has them, or as they are.</summary>
    public static async Task<List<Row>> Rows(Ctx c, string theme, List<Row> live) => await Current(c, theme) is { } d ? Unpack(d.S("data")).OrderBy(r => r.L("weight")).ToList() : live;

    private static async Task Change(Ctx c, string theme, string tag, Func<List<Row>, Task> body)
    {
        var cur = await Current(c, theme); List<Row> rows; long seq;
        if (cur == null)
        {
            rows = (await Live(c, theme)).Select(r => new Row(r)).ToList(); seq = 0; await c.Db.Exec("DELETE FROM {layout_draft} WHERE [theme]=@t AND [uid]=@u", new { t = theme, u = c.Uid });
            await c.Db.Insert("layout_draft", new Row { ["theme"] = theme, ["uid"] = c.Uid, ["seq"] = 0, ["cur"] = 1, ["tag"] = "", ["changed"] = Site.Now, ["data"] = Pack(rows) });
        }
        else { rows = Unpack(cur.S("data")); seq = cur.L("seq"); }
        await body(rows);
        // Typing in one field is one step back, not one for each letter.
        if (cur != null && seq > 0 && tag != "" && cur.S("tag") == tag && Site.Now - cur.L("changed") < 10) { await c.Db.Update("layout_draft", cur.L("id"), new Row { ["data"] = Pack(rows), ["changed"] = Site.Now }); return; }
        await c.Db.Exec("DELETE FROM {layout_draft} WHERE [theme]=@t AND [uid]=@u AND ([seq]>@s OR ([seq]>0 AND [seq]<@old))", new { t = theme, u = c.Uid, s = seq, old = seq - 60 });
        await c.Db.Exec("UPDATE {layout_draft} SET [cur]=0 WHERE [theme]=@t AND [uid]=@u", new { t = theme, u = c.Uid });
        await c.Db.Insert("layout_draft", new Row { ["theme"] = theme, ["uid"] = c.Uid, ["seq"] = seq + 1, ["cur"] = 1, ["tag"] = tag, ["changed"] = Site.Now, ["data"] = Pack(rows) });
    }

    private static async Task<object> State(Ctx c, string theme)
    {
        var l = await c.Db.Query("SELECT [seq],[cur] FROM {layout_draft} WHERE [theme]=@t AND [uid]=@u ORDER BY [seq]", new { t = theme, u = c.Uid }); var at = l.FindIndex(r => r.B("cur"));
        return new { undo = at > 0, redo = at >= 0 && at < l.Count - 1, dirty = at > 0 };
    }

    // ---- the page being edited --------------------------------------------------------------------------------------
    /// <summary>What the editor in the browser needs to know about this page.</summary>
    public static async Task<string> Meta(Ctx c, Theme t, Page p)
    {
        var regions = await Themes.Regions(c.Site, t); var blocks = new Dictionary<string, object?>(); var kinds = await Names(c);
        foreach (var b in c.BlockRows)
        {
            if (!c.Shown.Contains(b.L("id"))) continue; object? data = null; if (b.S("data").StartsWith('{')) try { data = JsonNode.Parse(b.S("data")); } catch (JsonException) { }
            object? look = null; if (b.S("look").StartsWith('{')) try { look = JsonNode.Parse(b.S("look")); } catch (JsonException) { }
            blocks[b.L("id").ToString()] = new { title = b.S("title"), kind = b.S("kind"), config = b.S("config"), body = b.S("kind") is "HTML" or "Hero" ? b.S("body") : "", data, look, parent = b.L("parent"), slot = b.L("slot"), region = b.S("region"), show_title = b.B("show_title"), pages = b.S("pages"), pages_mode = b.S("pages_mode"), audience = b.S("audience"), roles = b.S("roles"), langs = b.S("langs"), manage = await Manage(c, b), name = kinds.GetValueOrDefault(b.S("kind") + "|" + b.S("config")) ?? c.T(b.S("kind")) };
        }
        var node = Regex.Match(c.Path, @"^node/(\d+)$") is { Success: true } m && await Nodes.Load(c.Site, long.Parse(m.Groups[1].Value)) is { } n ? new { id = n.Id, edit = Nodes.CanEdit(c, n), draft = !n.Status } : null;
        var path = c.Path == "" ? "<front>" : c.Path; var bare = (await c.Site.Var("pages_without_title")).Split('\n').Contains(path);
        var meta = new { token = c.Token(), theme = c.BlockTheme, path, title = p.Title, noTitle = bare, regions = regions.ToDictionary(r => r.Key, r => c.T(r.Value)), blocks, node, tabs = p.Tabs.Select(x => new { t = c.T(x.Title), u = c.U(x.Path) }), state = await State(c, c.BlockTheme), roles = (await c.Site.Roles()).Select(r => new { v = r.L("id").ToString(), t = r.S("name") }), langs = (await c.Site.SysRows("sys_language", "[weight],[id]")).Where(l => l.B("enabled")).Select(l => new { v = l.S("code"), t = l.S("title") }), build = c.Can("administer components"), theming = c.Can("administer themes") ? c.U("admin/appearance") : "", canPage = (await Nodes.Types(c.Site)).Values.Any(x => Nodes.CanCreate(c, x.Type)), t = Words.ToDictionary(w => w, w => c.T(w)) };
        var v = await ModuleFiles.Stamp(c.Site); return $"<script type=\"application/json\" id=\"we-meta\">{JsonSerializer.Serialize(meta)}</script><script src=\"/theme/_core/webedit.js?v={v}\" defer></script>";
    }
    // Only words that need translating are sent; in English they are the same.
    private static readonly string[] Words = ["Add", "Settings", "Page", "Publish", "Undo", "Redo", "Close", "Style", "Content", "Visibility", "Delete", "Copy", "Move up", "Move down"];

    private static async Task<Dictionary<string, string>> Names(Ctx c)
    {
        var d = new Dictionary<string, string>(); foreach (var x in (await Components.All(c.Site)).Values) d["Component|" + x.Name] = c.T(x.Title); foreach (var v in await Views.All(c.Site)) d["View|" + v.Row.S("name")] = c.T("View") + ": " + v.Row.S("title");
        foreach (var x in await c.Site.SysRows("sys_dashboard")) d["Dashboard|" + x.L("id")] = c.T("Dashboard") + ": " + x.S("title"); return d;
    }
    /// <summary>Where the thing inside a block is changed, for the editor's side window.</summary>
    private static async Task<string> Manage(Ctx c, Row b)
    {
        var cfg = b.S("config"); string If(string perm, string path) => c.Can(perm) ? c.U(path) : "";
        switch (b.S("kind"))
        {
            case "View": return (await Views.All(c.Site)).FirstOrDefault(x => x.Row.S("name") == cfg).Row is { } v ? If("administer views", "admin/structure/views/view/" + v.L("id")) : "";
            case "Form": return await c.Db.One("SELECT [id] FROM {webform} WHERE [name]=@n", new { n = cfg }) is { } f ? If("administer forms", "admin/structure/forms/" + f.L("id")) : "";
            case "Menu": return If("administer menu", "admin/structure/menu/manage/" + (cfg is "" or "main" ? "main-menu" : cfg));
            case "Dashboard": return If("administer site", $"admin/reports/dashboards/{Val.Lng(cfg)}") is { Length: > 0 } d ? d + "?edit=1" : "";
            case "Record list" or "Record form": return await c.Site.Entity(cfg.Split(',')[0].Trim()) is { } e && c.Can(e, "view") ? c.U($"app/{e.Module}/{e.Name}") : "";
            case "Site branding": return If("administer site configuration", "admin/config/system/site-information");
            case "Component": return (await Components.All(c.Site)).GetValueOrDefault(cfg) is { Own: true } x ? If("administer components", $"admin/structure/components/{x.Id}/edit") : "";
            default: return "";
        }
    }

    /// <summary>Marks a block, so the editor finds it on the page.</summary>
    public static string Mark(Ctx c, Row b, string html)
    {
        if (!c.Editing) return html; c.Shown.Add(b.L("id"));
        if (html.Trim() == "") html = $"<div class=\"we-none\">{H(b.S("title"))}: {H(c.T("nothing to show here right now"))}</div>";
        var id = $" data-we=\"{b.L("id")}\""; var kids = new AngleSharp.Html.Parser.HtmlParser().ParseDocument("<body>" + html + "</body>").Body!.ChildNodes.Where(n => n is not AngleSharp.Dom.IComment && !(n is AngleSharp.Dom.IText t && t.TextContent.Trim() == "")).ToList();
        if (kids is [AngleSharp.Dom.IElement e] && e.LocalName is not ("script" or "style" or "link" or "template" or "a" or "select" or "iframe") && Regex.Match(html, @"^\s*(<!--.*?-->\s*)*<[a-zA-Z][\w-]*", RegexOptions.Singleline) is { Success: true } m) return html.Insert(m.Length, id);
        return $"<div class=\"we-wrap\"{id}>{html}</div>";
    }
    public static string Region(Ctx c, string key, string html, string slot = "") => !c.Editing ? html : $"<template data-we-in=\"{H(key)}\" data-we-slot=\"{H(slot)}\"></template>{html}<template data-we-out></template>";

    /// <summary>A row of columns. Each column holds blocks of its own.</summary>
    public static async Task<string> Section(Ctx c, Row b, Func<Row, Task<string>> one)
    {
        var spans = Spans(b.S("config")); var sb = new StringBuilder(); var any = false;
        for (var i = 0; i < spans.Count; i++)
        {
            var inner = new StringBuilder(); foreach (var k in c.BlockRows.Where(k => k.L("parent") == b.L("id") && k.L("slot") == i && k.B("enabled") && k.L("id") != b.L("id"))) inner.Append(await one(k)); any |= inner.Length > 0;
            sb.Append($"<div class=\"bx-col\" style=\"--n:{spans[i]}\">{Region(c, b.S("region"), inner.ToString(), $"{b.L("id")}:{i}")}</div>");
        }
        if (!any && !c.Editing) return ""; c.UsesComponents = true; return $"<div class=\"bx-sec\">{sb}</div>";
    }
    public static List<int> Spans(string s) { var l = s.Split(',').Select(x => int.TryParse(x.Trim(), out var n) ? Math.Clamp(n, 1, 12) : 0).Where(n => n > 0).Take(6).ToList(); return l.Count == 0 ? [12] : l; }

    // ---- changes ---------------------------------------------------------------------------------------------------------
    private static async Task<string> ThemeOf(Ctx c, JsonNode j) { var t = Val.Str(j["theme"]?.ToString()); return (await Themes.Map(c.Site)).ContainsKey(t) ? t : throw new UserError("This theme isn't available any more."); }
    private static List<Row> Group(List<Row> rows, string region, long parent, long slot) => rows.Where(r => r.L("parent") == parent && (parent != 0 ? r.L("slot") == slot : r.S("region") == region)).OrderBy(r => r.L("weight")).ThenBy(r => r.L("id")).ToList();
    private static void Put(List<Row> rows, Row row, string region, long parent, long slot, long before)
    {
        if (parent != 0) region = rows.FirstOrDefault(r => r.L("id") == parent)?.S("region") ?? throw new UserError("That column isn't there any more."); var l = Group(rows, region, parent, slot); l.Remove(row);
        row["region"] = region; row["parent"] = parent; row["slot"] = slot; var at = before == 0 ? l.Count : l.FindIndex(r => r.L("id") == before); if (at < 0) at = l.Count; l.Insert(at, row); for (var i = 0; i < l.Count; i++) l[i]["weight"] = (long)i;
        foreach (var k in Under(rows, row.L("id"))) k["region"] = region;
    }
    private static List<Row> Under(List<Row> rows, long id) { var o = new List<Row>(); foreach (var k in rows.Where(r => r.L("parent") == id && r.L("id") != id).ToList()) { o.Add(k); o.AddRange(Under(rows, k.L("id"))); } return o; }
    private static long Fresh(List<Row> rows) => Math.Min(rows.Count == 0 ? 0 : rows.Min(r => r.L("id")), 0) - 1;
    private static Row Blank(string theme, string kind, string config, string title) => new() { ["title"] = title, ["kind"] = kind, ["config"] = config, ["body"] = "", ["data"] = "", ["look"] = "", ["theme"] = theme, ["region"] = "content", ["parent"] = 0L, ["slot"] = 0L, ["weight"] = 0L, ["show_title"] = 0L, ["pages"] = "", ["pages_mode"] = Except, ["audience"] = "Everyone", ["langs"] = "", ["css_class"] = "", ["node_types"] = "", ["roles"] = "", ["enabled"] = 1L, ["published"] = 1L };

    /// <summary>Copies blocks with everything inside them. Gives back the copy of the first.</summary>
    private static Row Clone(List<Row> rows, List<Row> from, string theme)
    {
        var map = new Dictionary<long, long>(); Row? first = null; foreach (var f in from) { var n = new Row(f); var id = Fresh(rows); map[f.L("id")] = id; n["id"] = id; n["theme"] = theme; if (map.TryGetValue(f.L("parent"), out var p)) n["parent"] = p; rows.Add(n); first ??= n; }
        return first ?? throw new UserError("This component is empty.");
    }

    private static async Task<Page?> Op(Ctx c)
    {
        var j = await c.Body() ?? throw new UserError("Nothing was sent."); var theme = await ThemeOf(c, j); string S(string k) => j[k]?.ToString() ?? ""; long L(string k) => Val.Lng(S(k)); var path = S("path"); long made = 0; if (path == "") path = "<front>";
        switch (S("op"))
        {
            case "undo" or "redo":
            {
                if (await Current(c, theme) is not { } cur) break; var back = S("op") == "undo"; var to = await c.Db.One($"SELECT [id] FROM {{layout_draft}} WHERE [theme]=@t AND [uid]=@u AND [seq]{(back ? "<" : ">")}@s ORDER BY [seq] {(back ? "DESC" : "ASC")}{c.Db.Limit(1)}", new { t = theme, u = c.Uid, s = cur.L("seq") });
                if (to != null) { await c.Db.Update("layout_draft", cur.L("id"), new Row { ["cur"] = 0 }); await c.Db.Update("layout_draft", to.L("id"), new Row { ["cur"] = 1 }); } break;
            }
            case "discard": await c.Db.Exec("DELETE FROM {layout_draft} WHERE [theme]=@t AND [uid]=@u", new { t = theme, u = c.Uid }); break;
            case "add":
            {
                Row? row = null; var kind = S("kind"); var config = S("config"); var all = await Components.All(c.Site); var regions = await Themes.Regions(c.Site, (await Themes.Map(c.Site))[theme]); if (L("parent") == 0 && !regions.ContainsKey(S("region"))) throw new UserError("Choose where to put it.");
                if (kind == "Component" && !all.ContainsKey(config)) throw new UserError("That component isn't available any more."); if (!OwnKinds.Contains(kind) && !(await StructurePages.AvailableKinds(c.Site)).Any(k => k.Kind == kind)) throw new UserError("Choose what to add.");
                await Change(c, theme, "", rows =>
                {
                    if (kind == "Component" && all[config].Kind == "saved") row = Clone(rows, Unpack(all[config].Sample), theme);
                    else
                    {
                        row = Blank(theme, kind, config, S("title") is { Length: > 0 } t ? t : kind == "Component" ? all[config].Title : kind); row["id"] = Fresh(rows);
                        if (kind == "Component") row["data"] = all[config].Sample; if (j["data"] is JsonObject o) row["data"] = o.ToJsonString(); if (kind == "HTML") row["body"] = "<p>" + H(c.T("Write your text here.")) + "</p>"; if (kind is "View" or "Record list" or "Recent content" or "Chart") row["show_title"] = 1L; rows.Add(row);
                    }
                    if (L("parent") == 0) { row["pages"] = S("scope") == "all" ? "" : path; row["pages_mode"] = S("scope") == "all" ? Except : Only; } else { row["pages"] = ""; row["pages_mode"] = Except; }
                    Put(rows, row, S("region"), L("parent"), L("slot"), L("before")); made = row.L("id"); return Task.CompletedTask;
                });
                break;
            }
            case "move":
                await Change(c, theme, "", rows =>
                {
                    var row = Find(rows, L("id")); var parent = L("parent"); if (parent == row.L("id") || Under(rows, row.L("id")).Any(k => k.L("id") == parent)) throw new UserError("A row of columns can't be put inside itself.");
                    if (row.S("kind") == "Main content" && parent != 0) throw new UserError("The page's own content stays outside columns."); var was = row.L("parent"); Put(rows, row, S("region"), parent, L("slot"), L("before"));
                    // Something that leaves a column belongs to this page only, as the column did.
                    if (was != 0 && parent == 0 && !row.Has("pages")) { row["pages"] = path; row["pages_mode"] = Only; } if (parent != 0) { row["pages"] = ""; row["pages_mode"] = Except; } return Task.CompletedTask;
                }); break;
            case "copy":
                await Change(c, theme, "", rows =>
                {
                    var row = Find(rows, L("id")); if (row.S("kind") == "Main content") throw new UserError("The page's own content can be shown only once."); var n = Clone(rows, [row, .. Under(rows, row.L("id"))], theme); var l = Group(rows, row.S("region"), row.L("parent"), row.L("slot")).Where(r => r != n).ToList(); var next = l.ElementAtOrDefault(l.IndexOf(row) + 1);
                    Put(rows, n, row.S("region"), row.L("parent"), row.L("slot"), next?.L("id") ?? 0); made = n.L("id"); return Task.CompletedTask;
                }); break;
            case "delete":
                await Change(c, theme, "", rows =>
                {
                    var row = Find(rows, L("id")); if (row.S("kind") == "Main content" && S("scope") != "page") throw new UserError("This shows the text of every page. Hide it on this page instead.");
                    if (S("scope") != "page") { foreach (var k in Under(rows, row.L("id"))) rows.Remove(k); rows.Remove(row); return Task.CompletedTask; }
                    var pages = row.S("pages").Replace("\r", "").Split('\n').Select(x => x.Trim()).Where(x => x != "").ToList();
                    if (row.S("pages_mode") == Only && pages.Count > 0) { pages.Remove(path); if (pages.Count == 0) { foreach (var k in Under(rows, row.L("id"))) rows.Remove(k); rows.Remove(row); return Task.CompletedTask; } } else { if (!pages.Contains(path)) pages.Add(path); row["pages_mode"] = Except; }
                    row["pages"] = string.Join("\n", pages); return Task.CompletedTask;
                }); break;
            case "set":
            {
                var set = j["set"] as JsonObject ?? throw new UserError("Nothing was sent."); var raw = c.Can("administer blocks"); var all = await Components.All(c.Site);
                await Change(c, theme, S("tag"), rows =>
                {
                    var row = Find(rows, L("id"));
                    foreach (var (k, v) in set)
                    {
                        var s = v is JsonObject or JsonArray ? v.ToJsonString() : v?.ToString() ?? "";
                        switch (k)
                        {
                            case "title": row[k] = s.Length > 250 ? s[..250] : s; break; case "show_title": row[k] = s is "1" or "true" ? 1L : 0L; break; case "body": row[k] = raw ? s : Clean(s); break;
                            case "data":
                                if (!raw && all.GetValueOrDefault(row.S("config")) is { } x && x.Fields.Any(f => f.Type == "code")) throw new UserError("Your role can't change embedded code."); if (s.Length > 500_000) throw new UserError("This is too much for one component."); row[k] = s; break;
                            case "look" or "roles" or "langs" or "node_types" or "audience": row[k] = s; break; case "pages": row[k] = s.Replace("\r", ""); break; case "pages_mode": row[k] = s == Only ? Only : Except; break;
                            case "config": row[k] = s; if (row.S("kind") == "Section") { var n = Spans(s).Count; foreach (var kid in rows.Where(r => r.L("parent") == row.L("id") && r.L("slot") >= n)) { kid["weight"] = kid.L("weight") + 1000 * kid.L("slot"); kid["slot"] = (long)(n - 1); } } break;
                        }
                    }
                    return Task.CompletedTask;
                });
                break;
            }
            case "save":
            {
                c.Need("administer components"); var title = S("title").Trim(); if (title == "") throw new UserError("Give the component a name."); var rows = await Rows(c, theme, await Live(c, theme)); var row = Find(rows, L("id")); if (row.S("kind") == "Main content") throw new UserError("The page's own content can't be saved as a component.");
                var name = await FreeName(c.Site, title); await c.Db.Insert("component", new Row { ["name"] = name, ["title"] = title, ["grp"] = "My components", ["icon"] = "star", ["about"] = "Saved from a page", ["kind"] = "saved", ["html"] = "", ["css"] = "", ["js"] = "", ["fields"] = "", ["sample"] = Pack([row, .. Under(rows, row.L("id"))]), ["uid"] = c.Uid, ["created"] = Site.Now, ["changed"] = Site.Now }); c.Site.Invalidate(); break;
            }
            case "title":
            {
                var l = (await c.Site.Var("pages_without_title")).Split('\n').Where(x => x != "" && x != path).ToList(); if (S("show") != "1") l.Add(path); await c.Site.SetVar("pages_without_title", string.Join("\n", l)); c.Site.Invalidate(); break;
            }
            case "restore":
            {
                var old = await c.Db.One("SELECT [data] FROM {layout_revision} WHERE [id]=@id AND [theme]=@t", new { id = L("id"), t = theme }) ?? throw new NotFound(); var then = Unpack(old.S("data")); var live = (await Live(c, theme)).Select(r => r.L("id")).ToHashSet();
                await Change(c, theme, "", rows => { rows.Clear(); var map = new Dictionary<long, long>(); var next = -1L; foreach (var r in then) if (!live.Contains(r.L("id"))) { map[r.L("id")] = next; r["id"] = next--; } foreach (var r in then) if (map.TryGetValue(r.L("parent"), out var p)) r["parent"] = p; rows.AddRange(then); return Task.CompletedTask; }); break;
            }
            default: throw new UserError("The editor asked for something unknown.");
        }
        await c.Json(new { ok = true, id = made, state = await State(c, theme) }); return null;
        static Row Find(List<Row> rows, long id) => rows.FirstOrDefault(r => r.L("id") == id) ?? throw new UserError("That block isn't there any more. Reload the page.");
    }
    public static async Task<string> FreeName(Site s, string title) { var all = await Components.All(s); var stem = Regex.Replace(title.ToLowerInvariant(), "[^a-z0-9]+", "_").Trim('_'); if (stem == "" || char.IsDigit(stem[0])) stem = "my_" + stem; if (stem.Length > 40) stem = stem[..40]; var n = stem; for (var i = 2; all.ContainsKey(n); i++) n = stem + "_" + i; return n; }

    // ---- publishing ----------------------------------------------------------------------------------------------------------
    private static async Task<Page?> Publish(Ctx c)
    {
        var j = await c.Body() ?? throw new UserError("Nothing was sent."); var theme = await ThemeOf(c, j); var path = Val.Str(j["path"]?.ToString()); var added = 0; var changed = 0; var gone = 0; var waiting = false;
        if (await Current(c, theme) is { } cur && cur.L("seq") > 0)
        {
            var draft = Unpack(cur.S("data")); var start = Unpack(Val.Str(await c.Db.Scalar("SELECT [data] FROM {layout_draft} WHERE [theme]=@t AND [uid]=@u AND [seq]=0", new { t = theme, u = c.Uid }))).ToDictionary(r => r.L("id")); var now = await c.Db.Query("SELECT * FROM {sys_block} WHERE [theme]=@t ORDER BY [weight],[id]", new { t = theme }); var live = now.Select(r => r.L("id")).ToHashSet();
            await c.Db.Tx(async () =>
            {
                await c.Db.Insert("layout_revision", new Row { ["theme"] = theme, ["uid"] = c.Uid, ["created"] = Site.Now, ["note"] = path is "" or "<front>" ? "Front page" : path, ["data"] = Pack(now) });
                var map = new Dictionary<long, long>(); var todo = draft.Where(r => r.L("id") < 0).ToList();
                // Columns are saved before what is in them.
                while (todo.Count > 0)
                {
                    var ready = todo.Where(r => r.L("parent") >= 0 || map.ContainsKey(r.L("parent"))).ToList(); if (ready.Count == 0) break;
                    foreach (var r in ready) { todo.Remove(r); var n = new Row(r); n.Remove("id"); if (r.L("parent") < 0) n["parent"] = map[r.L("parent")]; n["theme"] = theme; n["uid"] = c.Uid; n["created"] = Site.Now; n["changed"] = Site.Now; map[r.L("id")] = await c.Db.Insert("sys_block", n); added++; }
                }
                foreach (var r in draft.Where(r => r.L("id") > 0 && live.Contains(r.L("id"))))
                {
                    if (map.TryGetValue(r.L("parent"), out var p)) r["parent"] = p; var was = start.GetValueOrDefault(r.L("id")); var diff = new Row(); foreach (var (k, v) in r) if (k is not ("id" or "changed" or "created" or "uid") && Val.Str(v) != (was?.S(k) ?? "\u0001")) diff[k] = v;
                    if (diff.Count == 0) continue; if (diff.Count > 1 || !diff.ContainsKey("weight")) changed++; diff["changed"] = Site.Now; await c.Db.Update("sys_block", r.L("id"), diff);
                }
                var keep = draft.Select(r => r.L("id")).ToHashSet(); foreach (var id in start.Keys.Where(id => !keep.Contains(id) && live.Contains(id))) { await c.Db.Exec("DELETE FROM {sys_block} WHERE [id]=@id", new { id }); gone++; }
                await c.Db.Exec("DELETE FROM {layout_draft} WHERE [theme]=@t AND [uid]=@u", new { t = theme, u = c.Uid });
            });
            foreach (var old in (await c.Db.Query("SELECT [id] FROM {layout_revision} WHERE [theme]=@t ORDER BY [id] DESC", new { t = theme })).Skip(30)) await c.Db.Exec("DELETE FROM {layout_revision} WHERE [id]=@id", new { id = old.L("id") });
        }
        // A page that was started in the editor goes online with its first publishing.
        if (Regex.Match(path, @"^node/(\d+)$") is { Success: true } m && await Nodes.Load(c.Site, long.Parse(m.Groups[1].Value)) is { Status: false } n2 && Nodes.CanEdit(c, n2) && Val.Str(await c.Db.Scalar("SELECT [log] FROM {node_revision} WHERE [id]=@v", new { v = n2.Vid })) is { } log && log.StartsWith("New page from the web editor"))
        { if (await Workflows.For(c.Site, n2.Type) != null) waiting = !await Workflows.Force(c, n2, true); else { n2.Status = true; await Nodes.Save(c.Site, n2, c.Uid); } if (!waiting && log.EndsWith("menu")) await Menus.Add(c.Site, "main-menu", n2.Title, path, 50); }
        c.Site.Invalidate(); await c.Site.Log("webedit", $"Published {path}: {added} added, {changed} changed, {gone} removed.", c.Uid); await c.Json(new { ok = true, waiting, added, changed, gone, state = await State(c, theme) }); return null;
    }
    private static async Task<Page?> History(Ctx c)
    {
        var rows = await c.Db.Query($"SELECT r.[id],r.[note],r.[created],u.[name] FROM {{layout_revision}} r LEFT JOIN {{users}} u ON u.[id]=r.[uid] WHERE r.[theme]=@t ORDER BY r.[id] DESC{c.Db.Limit(30)}", new { t = c.Query("theme") });
        var l = new List<object>(); foreach (var r in rows) l.Add(new { id = r.L("id"), note = r.S("note"), who = r.S("name"), at = await Dates.Unix(c.Site, r.L("created"), "short") }); await c.Json(l); return null;
    }

    // ---- what can be added ---------------------------------------------------------------------------------------------------
    private static object Show(Ctx c, ComponentField f) => new { k = f.Key, l = c.T(f.Label), t = f.Type, o = f.Options == "" ? null : f.Options, h = f.Help == "" ? null : c.T(f.Help), i = f.Items.Count == 0 ? null : f.Items.Select(x => Show(c, x)) };
    private static async Task<Page?> Catalog(Ctx c)
    {
        var comps = (await Components.All(c.Site)).Values.Select(x => new { id = x.Id, name = x.Name, title = c.T(x.Title), group = c.T(x.Group), icon = x.Icon, about = c.T(x.About), saved = x.Kind == "saved", live = x.Live, fields = x.Fields.Select(f => Show(c, f)) }).ToList();
        var on = await c.Site.ModulesOn(); var blocks = new List<object>(); void B(string kind, string config, string title, string group, string icon, string about) => blocks.Add(new { kind, config, title, group, icon, about });
        foreach (var k in await StructurePages.AvailableKinds(c.Site))
            switch (k.Kind)
            {
                case "Main content" or "Hero" or "Page help": break;
                case "HTML": B("HTML", "", c.T("HTML"), c.T("Site"), "code", c.T(k.About)); break;
                case "Menu": foreach (var m in await Menus.All(c.Site)) B("Menu", m.S("menu_name"), c.T(m.S("title")), c.T("Menus"), "menu", c.T("A menu of links")); break;
                case "View": foreach (var v in (await Views.All(c.Site)).Where(x => x.Row.B("enabled"))) B("View", v.Row.S("name"), v.Row.S("title"), c.T("Views"), "list", v.Row.S("description")); break;
                case "Form": foreach (var f in await c.Db.Query("SELECT [name],[title] FROM {webform} WHERE [status]=1 ORDER BY [title]")) B("Form", f.S("name"), f.S("title"), c.T("Forms"), "lines", c.T("One of your forms")); break;
                case "Terms": foreach (var v in await Taxonomy.Vocabs(c.Site)) B("Terms", v.S("machine_name"), v.S("name"), c.T("Site"), "tag", c.T(k.About)); break;
                case "API data": foreach (var a in await c.Site.SysRows("sys_api")) B("API data", a.S("title"), a.S("title"), c.T("Data"), "cloud", c.T(k.About)); break;
                case "Record list": foreach (var e in (await c.Site.Entities()).Values.Where(x => x.Public && x.Parent == "").OrderBy(x => x.Plural)) B("Record list", e.Name + ",6", c.T(e.Plural), c.T("Records of your apps"), "cards", c.T("Cards of the newest records")); break;
                case "Record form": foreach (var e in (await c.Site.Entities()).Values.Where(x => x.Has("submit")).OrderBy(x => x.Label)) B("Record form", e.Name, c.T(e.Label) + ": " + c.T("form"), c.T("Forms"), "lines", c.T("Visitors fill this in")); break;
                default: B(k.Kind, k.Setting == "count" ? "5" : "", c.T(k.Kind), c.T("Site"), k.Kind switch { "Search" => "search", "Cart" => "cart", "AI assistant" => "spark", "Sign in" or "User login" or "Who's new" or "Who's online" => "user", "Recent comments" => "chat", _ => "box" }, c.T(k.About)); break;
            }
        if (c.Can("access admin")) { B("Chart", "", c.T("Chart"), c.T("Charts and reports"), "chart", c.T("A new chart from any records")); foreach (var d in (await c.Site.SysRows("sys_dashboard")).Where(x => x.B("shared") || c.Can("administer site"))) B("Dashboard", d.L("id").ToString(), d.S("title"), c.T("Charts and reports"), "layout", c.T("A dashboard with all its charts")); foreach (var (path, title, app) in await Apps.ReportNames(c)) B("Report", path, title, c.T("Charts and reports"), "table", app); }
        var types = (await Nodes.Types(c.Site)).Values; var sources = types.Select(t => new { v = "node:" + t.Type, t = c.T(t.Name) }).Prepend(new { v = "node:*", t = c.T("All content") }).Concat((await c.Site.Entities()).Values.Where(e => e.Sql == "" && !e.Name.StartsWith("sys_") && e.Parent == "" && (e.Public || c.Can(e, "view"))).OrderBy(e => e.Plural).Select(e => new { v = "record:" + e.Name, t = c.T(e.Plural) })).ToList();
        var pages = (await Menus.Links(c.Site)).Where(l => l.S("menu_name") == "main-menu" && l.B("enabled")).Select(l => new { t = c.T(l.S("title")), u = l.S("path") }).ToList(); foreach (var n in await c.Db.Query($"SELECT [id],[title] FROM {{node}} ORDER BY [changed] DESC{c.Db.Limit(100)}")) pages.Add(new { t = n.S("title"), u = "node/" + n.L("id") });
        var aliases = new Dictionary<string, string>(); foreach (var p in pages) aliases[p.u] = await Paths.Url(c, p.u);
        await c.Json(new { components = comps, blocks, menus = (await Menus.All(c.Site)).Select(m => new { v = m.S("menu_name"), t = c.T(m.S("title")) }), sources, icons = ComponentIcons.Paths, starters = Starters.Select(s => new { v = s.Key, t = c.T(s.Title), a = c.T(s.About) }), pages = pages.DistinctBy(p => p.u).Select(p => new { p.t, u = aliases[p.u] }), charts = Charts.Kinds, entities = sources.Where(s => s.v.StartsWith("record:")).Select(s => new { v = s.v[7..], s.t }).Concat((await c.Site.Entities()).Values.Where(e => e.Sql != "" && c.Can(e, "view")).Select(e => new { v = e.Name, t = c.T(e.Plural) })) }); return null;
    }
    private static async Task<Page?> ChartFields(Ctx c)
    {
        var e = await c.Store.Def(c.Query("entity")); if (!c.Can(e, "view")) throw new Forbidden(); object O(FieldDef f) => new { v = f.Name, t = c.T(f.Label) };
        await c.Json(new { group = e.Fields.Where(f => !f.Long && f.Type is not ("secret" or "image" or "file" or "tags")).Select(O).Append(new { v = "created", t = c.T("Date added") }), number = e.Fields.Where(f => f.Numeric).Select(O) }); return null;
    }

    // ---- the page's own text --------------------------------------------------------------------------------------------------
    private static async Task<Node> Mine(Ctx c) { var n = await Nodes.Load(c.Site, c.Id) ?? throw new NotFound(); if (!Nodes.CanEdit(c, n)) throw new Forbidden(); return await Workflows.Working(c.Site, n); }
    private static async Task<Page?> NodeGet(Ctx c)
    {
        var n = await Mine(c); var has = (await Fields.Of(c.Site, "node", n.Type)).Any(i => i.Field.Name == "body"); await c.Json(new { title = n.Title, body = n.Text(), has, full = c.U($"node/{n.Id}/edit") }); return null;
    }
    private static async Task<Page?> NodeSave(Ctx c)
    {
        var n = await Mine(c); var j = await c.Body() ?? throw new UserError("Nothing was sent."); n.Title = Val.Str(j["title"]?.ToString()).Trim();
        if (j["body"] is { } b && (await Fields.Of(c.Site, "node", n.Type)).Any(i => i.Field.Name == "body"))
        {
            var old = n.F.GetValueOrDefault("body")?.FirstOrDefault(); var format = old?.S("format") is { Length: > 0 } f && f != "plain_text" ? f : await Filters.CanUse(c, "full_html") ? "full_html" : await Filters.CanUse(c, "filtered_html") ? "filtered_html" : await Filters.Fallback(c.Site);
            if (!await Filters.CanUse(c, format)) throw new UserError("Your role can't change text in this format."); var row = old == null ? new Row() : new Row(old); row["value"] = b.ToString(); row["format"] = format; n.F["body"] = [row];
        }
        n.Log = "Changed in the web editor"; await Nodes.Save(c.Site, n, c.Uid, true); await c.Json(new { ok = true, waiting = await Workflows.For(c.Site, n.Type) is { } flow && (await Workflows.Of(c.Site, flow, n.Id)) is var at && (at.Draft > 0 || !at.Live) }); return null;
    }

    // ---- new pages ------------------------------------------------------------------------------------------------------------
    private static readonly (string Key, string Title, string About, string[] Parts)[] Starters =
    [
        ("blank", "Blank", "An empty page to build on.", []), ("landing", "Landing page", "Banner, features, numbers, testimonials, questions and a call to action.", ["hero", "logos", "features", "split", "stats", "testimonials", "faq", "cta"]),
        ("about", "About us", "Your story, team and numbers.", ["cover", "split", "timeline", "stats", "team"]), ("services", "Services and prices", "What you do and what it costs.", ["heading", "features", "steps", "pricing", "compare", "faq"]),
        ("contact", "Contact", "Details, map and social links.", ["heading", "contact", "map", "social"]), ("news", "News page", "Slider and cards from your content.", ["carousel", "cards", "events"]), ("shopfront", "Shop front", "Slider, product, price list and offers.", ["announce", "carousel", "product", "cards", "countdown", "testimonials"])
    ];
    private static async Task<Page?> NewPage(Ctx c)
    {
        var j = await c.Body() ?? throw new UserError("Nothing was sent."); var theme = await ThemeOf(c, j); var title = Val.Str(j["title"]?.ToString()).Trim(); if (title == "") throw new UserError("Give the page a title.");
        var types = await Nodes.Types(c.Site); var type = types.GetValueOrDefault("page") is { } pg && Nodes.CanCreate(c, "page") ? pg : types.Values.FirstOrDefault(t => Nodes.CanCreate(c, t.Type)) ?? throw new Forbidden(); var start = Starters.FirstOrDefault(s => s.Key == j["starter"]?.ToString());
        var n = new Node { Type = type.Type, Title = title, Uid = c.Uid, Author = c.User.Name, Status = false, Log = "New page from the web editor" + When(j["menu"]?.ToString() is "1" or "true", " menu") }; await Nodes.Save(c.Site, n, c.Uid); await Paths.Auto(c.Site, n, type.Set("url_pattern", "[node:title]")); var path = "node/" + n.Id;
        if (start.Parts is { Length: > 0 } parts)
        {
            var all = await Components.All(c.Site); if (parts[0] is "hero" or "cover" or "carousel" or "heading" or "announce") await c.Site.SetVar("pages_without_title", ((await c.Site.Var("pages_without_title")) + "\n" + path).Trim());
            await Change(c, theme, "", rows => { foreach (var p in parts) if (all.TryGetValue(p, out var x)) { var r = Blank(theme, "Component", p, x.Title); r["id"] = Fresh(rows); r["data"] = x.Sample; r["look"] = "{\"gap\":\"l\"}"; r["pages"] = path; r["pages_mode"] = Only; rows.Add(r); Put(rows, r, "content", 0, 0, 0); } return Task.CompletedTask; });
        }
        await c.Json(new { url = await Paths.Url(c, path) + "?webedit=1" }); return null;
    }
}

/// <summary>Structure > Components: the list, and the page where people make components of their own.</summary>
public static class ComponentPages
{
    private const string P = "administer components", Base = "admin/structure/components";
    public static void Map()
    {
        Router.Get(Base, P, WebEditor.On(List)); Router.Both(Base + "/add", P, WebEditor.On(Edit)); Router.Both(Base + "/{id}/edit", P, Edit); Router.Post(Base + "/{id}/delete", P, Delete); Router.Post(Base + "/preview", P, Preview); Router.Post(Base + "/write", P, Write); Router.Get(Base + "/{id}/export", P, Export); Router.Post(Base + "/import", P, Import);
    }

    private static async Task<Page?> List(Ctx c)
    {
        var all = (await Components.All(c.Site)).Values.ToList(); string Tile(ComponentDef x) => $"<li>{ComponentIcons.Svg(x.Icon)}<div><b>{H(c.T(x.Title))}</b><small>{H(c.T(x.About))}</small><span>" + (x.Own ? When(x.Kind == "template", $"<a href=\"{c.U($"{Base}/{x.Id}/edit")}\">{H(c.T("Edit"))}</a> <a href=\"{c.U($"{Base}/{x.Id}/export")}\">{H(c.T("Export"))}</a> ") + Ui.Button(c, $"{Base}/{x.Id}/delete", "Delete", "link", "Delete this component? Places that use it will show nothing.") : $"<a href=\"{c.U(Base + "/add")}?from={x.Name}\">{H(c.T("Copy and change"))}</a>") + "</span></div></li>";
        var own = all.Where(x => x.Own).ToList(); return new Page("Components", $"<p class=\"hint\">{H(c.T("Components are the building blocks of the web editor. Open any page, choose Edit page, and drag them where you want them."))}</p><h2 class=\"section\">{H(c.T("Made on this site"))}</h2>" + (own.Count == 0 ? $"<div class=\"empty\">{H(c.T("None yet. Create one, or save a block from a page as a component."))}</div>" : $"<ul class=\"comp-list\">{Join(own, Tile)}</ul>") + Join(all.Where(x => !x.Own).GroupBy(x => x.Group), g => $"<h2 class=\"section\">{H(c.T(g.Key))}</h2><ul class=\"comp-list\">{Join(g, Tile)}</ul>")
            + Ui.Card(c.T("Import a component"), Ui.Form(c, $"<div class=\"field\"><input type=\"file\" name=\"file\" accept=\".json\" required></div>", "Import", c.U(Base + "/import"), "", true))) { Crumbs = [("Structure", "admin/structure")], Actions = $"<a class=\"btn btn-primary\" href=\"{c.U(Base + "/add")}\">{Icon("plus")} {H(c.T("Create component"))}</a>" };
    }

    private static async Task<Page?> Edit(Ctx c)
    {
        var all = await Components.All(c.Site); ComponentDef x;
        if (c.Id > 0) x = all.Values.FirstOrDefault(a => a.Id == c.Id && a.Kind == "template") ?? throw new NotFound();
        else if (all.GetValueOrDefault(c.Query("from")) is { Kind: "template" } src) x = new() { Title = src.Title + " 2", Group = "My components", Icon = src.Icon, About = src.About, Html = src.Html, Css = src.Css, Js = src.Js, Source = src.Source, Sample = src.Sample };
        else x = new() { Icon = "star", Html = "<div class=\"box\">\n  <h3 data-edit=\"title\">{{ title }}</h3>\n  <p data-edit=\"text\">{{ text }}</p>\n  {% if link %}<a class=\"btn btn-primary\" href=\"{{ link }}\">{{ button }}</a>{% endif %}\n</div>", Css = ".box{padding:1.5rem;border:1px solid var(--line);border-radius:var(--radius);background:var(--paper)}\n.box h3{margin:0 0 .5rem}", Source = "title = Heading | text\ntext = Text | area\nbutton = Button | text\nlink = Button opens | link", Sample = "{\"title\":\"My component\",\"text\":\"Change this text.\",\"button\":\"Read more\",\"link\":\"/\"}" };
        if (c.IsPost)
        {
            var title = c.F("title").Trim(); if (title == "") throw new UserError("Give the component a name."); var fields = c.F("fields").Replace("\r", ""); if (Components.Parse(fields).Count != fields.Split('\n').Count(l => l.Trim() != "" && !l.Contains('.'))) throw new UserError("Check the fields. A key may only use letters, numbers and _.");
            try { JsonDocument.Parse(c.F("sample")); } catch (JsonException) { throw new UserError("The example values aren't valid."); }
            var row = new Row { ["title"] = title, ["grp"] = c.F("grp").Trim() is { Length: > 0 } g ? g : "My components", ["icon"] = c.F("icon"), ["about"] = c.F("about").Trim(), ["kind"] = "template", ["html"] = c.F("html"), ["css"] = c.F("css"), ["js"] = c.F("js"), ["fields"] = fields, ["sample"] = c.F("sample"), ["changed"] = Site.Now };
            if (c.Id > 0) await c.Db.Update("component", c.Id, row); else { row["name"] = await WebEditor.FreeName(c.Site, title); row["uid"] = c.Uid; row["created"] = Site.Now; await c.Db.Insert("component", row); }
            c.Site.Invalidate(); c.Msg(c.T("The component is saved. It is in the web editor under Add.")); return c.Redirect(Base);
        }
        var v = await ModuleFiles.Stamp(c.Site); var groups = all.Values.Select(a => a.Group).Distinct();
        return new Page(c.Id > 0 ? "Edit component" : "Create component", $"<div class=\"comp-build\" data-compbuild data-token=\"{c.Token()}\" data-preview=\"{c.U(Base + "/preview")}\" data-write=\"{c.U(Base + "/write")}\">" + Ui.Form(c, When(await Ai.Ready(c.Site), $"<div class=\"comp-ai\"><label for=\"cb-ask\"><b>{H(c.T("Describe it and let AI write the first version"))}</b></label><div><input id=\"cb-ask\" placeholder=\"{H(c.T("For example: a doctor card with photo, timings and a booking button"))}\"><button type=\"button\" class=\"btn\" data-ask>{Icon("spark")} {H(c.T("Write it"))}</button></div></div>") + "<div class=\"fields\">" + Ui.Text(c, "title", "Name", x.Title, "", "text", true) + Ui.Text(c, "grp", "Group in the Add panel", x.Group).Replace("<input ", "<input list=\"cb-groups\" ") + $"<datalist id=\"cb-groups\">{Join(groups, g => $"<option>{H(g)}</option>")}</datalist>" + Ui.Select(c, "icon", "Icon", x.Icon, ComponentIcons.Paths.Keys.Order().Select(k => (k, k))) + Ui.Text(c, "about", "What it is for", x.About) + "</div>"
            + $"<fieldset class=\"set\"><legend>{H(c.T("What people fill in"))}</legend><div data-fields></div><p><button type=\"button\" class=\"btn btn-sm\" data-addfield>{Icon("plus")} {H(c.T("Add field"))}</button></p><textarea name=\"fields\" hidden>{H(x.Source)}</textarea><textarea name=\"sample\" hidden>{H(x.Sample)}</textarea></fieldset>"
            + $"<fieldset class=\"set\"><legend>{H(c.T("Template"))}</legend><p class=\"hint\">{H(c.T("HTML with fields in it. Click a field to insert it at the cursor."))}</p><div class=\"chips\" data-chips></div>" + Ui.Area(c, "html", "HTML", x.Html, "Lists: {% for x in items %} … {% endfor %}. Conditions: {% if title %} … {% endif %}. Use three braces for formatted text and icons: {{{ body }}}, {{{ icon_svg }}}. Add data-edit=\"title\" to let people type on the page.", 12, true) + Ui.Area(c, "css", "CSS", x.Css, "It only affects this component. Theme colours: var(--accent), var(--ink), var(--soft), var(--paper), var(--tint), var(--line).", 8, true) + $"<details class=\"more\"{When(x.Js != "", " open")}><summary>{H(c.T("Behaviour (JavaScript)"))}</summary>" + Ui.Area(c, "js", "JavaScript", x.Js, "Runs once for each place the component is used. The variable el is the component.", 6, true) + "</details></fieldset>", "Save component")
            + $"<section class=\"card preview\"><header><h2>{H(c.T("Preview"))}</h2><span><button type=\"button\" class=\"btn btn-sm\" data-w=\"390\">{H(c.T("Phone"))}</button> <button type=\"button\" class=\"btn btn-sm\" data-w=\"\">{H(c.T("Full width"))}</button></span></header><iframe title=\"{H(c.T("Preview"))}\"></iframe></section></div><script src=\"/theme/_core/compbuild.js?v={v}\" defer></script>") { Crumbs = [("Structure", "admin/structure"), ("Components", Base)] };
    }

    private static async Task<Page?> Preview(Ctx c)
    {
        var j = await c.Body() ?? throw new UserError("Nothing was sent."); string S(string k) => j[k]?.ToString() ?? ""; var x = new ComponentDef { Name = "preview", Title = "This component", Html = S("html"), Css = S("css"), Js = S("js"), Source = S("fields"), Fields = Components.Parse(S("fields")) };
        string body; try { body = await Components.Render(c, x, S("sample"), 1); } catch (UserError e) { body = $"<div class=\"msg msg-error\">{H(e.Message)}</div>"; } var t = await Themes.Active(c); var set = await Themes.Settings(c.Site, t); var vars = Join(set.Where(k => k.Key is not ("headline" or "lead") && Regex.IsMatch(k.Key, @"^[\w-]+$") && !Regex.IsMatch(k.Value, @"[;{}<>]")), k => $"--{k.Key}:{k.Value};");
        var core = await Components.Css(c.Site); await c.Json(new { html = $"<!DOCTYPE html><html><head><meta charset=\"utf-8\"><meta name=\"viewport\" content=\"width=device-width\"><base target=\"_blank\"><link rel=\"stylesheet\" href=\"/theme/_core/karsh.css\"><link rel=\"stylesheet\" href=\"/theme/meridian/style.css\"><link rel=\"stylesheet\" href=\"/components.css\"><style>:root{{{vars}}}body{{padding:1.25rem;background:var(--ground)}}{Components.Scoped(x).Replace("</", "<\\/")}</style></head><body>{body}<script src=\"/components.js\"></script><script>document.querySelectorAll('.cmp-preview').forEach(function(el){{{x.Js.Replace("</", "<\\/")}\n}})</script></body></html>" }); return null;
    }

    private static async Task<Page?> Write(Ctx c)
    {
        var ask = Val.Str((await c.Body())?["ask"]?.ToString()).Trim(); if (ask == "") throw new UserError("Describe the component first.");
        var answer = await Ai.Ask(c.Site, null, "You write small web page components. Answer with one JSON object only, no other text, with the string keys title, fields, html, css, js and the object key sample. fields has one line for each value: key = Label | type | options | help. Types: text, area, rich, lines, image, file, link, icon, select (options as value:Label,value:Label), check, range (options as 0-100), date, list. The parts of a list are written as list.key = Label | type. html uses {{ key }} for text, {{{ key }}} for rich text, {{{ key_svg }}} for icons, {% if key %}…{% endif %}, {% for x in items %}{{ x.key }}{% endfor %}. Put data-edit=\"key\" on elements that hold only that text, or data-edit=\"items.{{ x.n }}.key\" inside a list. css uses only var(--accent), var(--on-accent), var(--ink), var(--soft), var(--paper), var(--tint), var(--line), var(--radius), is responsive, and needs no outside files. js is the body of a function whose argument el is the component; leave it empty when it isn't needed. sample has realistic example values for every key.", ask, 3500);
        var m = Regex.Match(answer, @"\{.*\}", RegexOptions.Singleline); JsonNode? o = null; try { o = m.Success ? JsonNode.Parse(m.Value) : null; } catch (JsonException) { } await c.Json(o ?? throw new UserError("The AI service didn't return a component. Try describing it in other words.")); return null;
    }

    private static async Task<Page?> Delete(Ctx c) { await c.Db.Exec("DELETE FROM {component} WHERE [id]=@id", new { id = c.Id }); c.Site.Invalidate(); c.Msg(c.T("The component was deleted.")); return c.Redirect(Base); }
    private static readonly string[] Keys = ["title", "grp", "icon", "about", "kind", "html", "css", "js", "fields", "sample"];
    private static async Task<Page?> Export(Ctx c)
    {
        var r = await c.Db.One("SELECT * FROM {component} WHERE [id]=@id", new { id = c.Id }) ?? throw new NotFound(); c.Http.Response.Headers.ContentDisposition = $"attachment; filename=\"{r.S("name")}.json\""; await c.Json(Keys.ToDictionary(k => k, k => r.S(k))); return null;
    }
    private static async Task<Page?> Import(Ctx c)
    {
        var f = c.Form.Files.FirstOrDefault(x => x.Length > 0) ?? throw new UserError("Choose a file."); Dictionary<string, string>? d; try { d = await JsonSerializer.DeserializeAsync<Dictionary<string, string>>(f.OpenReadStream()); } catch (JsonException) { d = null; }
        if (d == null || d.GetValueOrDefault("title", "") == "") throw new UserError("That isn't a component file."); var row = new Row(); foreach (var k in Keys) row[k] = d.GetValueOrDefault(k, ""); row["name"] = await WebEditor.FreeName(c.Site, d["title"]); row["uid"] = c.Uid; row["created"] = row["changed"] = Site.Now; await c.Db.Insert("component", row); c.Site.Invalidate(); c.Msg(c.T("The component was imported.")); return c.Redirect(Base);
    }
}
