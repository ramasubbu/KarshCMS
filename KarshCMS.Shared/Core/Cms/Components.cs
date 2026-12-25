namespace KarshCMS.Core.Cms;

/// <summary>One thing a person can fill in on a component, such as its heading or its list of cards.</summary>
public sealed record ComponentField(string Key, string Label, string Type, string Options, string Help, List<ComponentField> Items);

/// <summary>A building block for pages: a template, its style, its behaviour, and the questions that fill it.</summary>
public sealed class ComponentDef
{
    public long Id; public string Name = "", Title = "", Group = "My components", Icon = "box", About = "", Html = "", Css = "", Js = "", Sample = "{}", Live = "", Kind = "template", Source = "";
    public bool Own => Id > 0;
    public List<ComponentField> Fields = [];
}

/// <summary>The built-in components in modules/core/web_editor/components and the ones made on this site.</summary>
public static class Components
{
    public static Task<Dictionary<string, ComponentDef>> All(Site s) => s.Cached("components", async () =>
    {
        var d = new Dictionary<string, ComponentDef>(StringComparer.OrdinalIgnoreCase); var root = Path.Combine(s.Manager.ModulesDir, "core", "web_editor", "components");
        if (Directory.Exists(root)) foreach (var dir in Directory.GetDirectories(root)) if (await Read(dir) is { } x) d[x.Name] = x;
        if (await s.Db.Columns("component") != null) foreach (var r in await s.Db.Query("SELECT * FROM {component} ORDER BY [title]")) { var x = From(r); d[x.Name] = x; }
        return d;
    });

    public static ComponentDef From(Row r)
    {
        var x = new ComponentDef { Id = r.L("id"), Name = r.S("name"), Title = r.S("title"), Group = r.Has("grp") ? r.S("grp") : "My components", Icon = r.Has("icon") ? r.S("icon") : "box", About = r.S("about"), Kind = r.Has("kind") ? r.S("kind") : "template", Html = r.S("html"), Css = r.S("css"), Js = r.S("js"), Sample = r.Has("sample") ? r.S("sample") : "{}", Source = r.S("fields") };
        x.Fields = Parse(x.Source); x.Live = x.Fields.FirstOrDefault(f => f.Type == "list")?.Key ?? ""; return x;
    }

    private static async Task<ComponentDef?> Read(string dir)
    {
        var n = Path.GetFileName(dir); string F(string ext) => Path.Combine(dir, n + ext); if (!File.Exists(F(".info")) || !File.Exists(F(".tpl.html"))) return null;
        var x = new ComponentDef { Name = n, Title = n }; var fields = new StringBuilder();
        foreach (var raw in (await File.ReadAllTextAsync(F(".info"))).Split('\n'))
        {
            var l = raw.Trim(); if (l == "" || l[0] == ';' || l.Split('=', 2) is not { Length: 2 } p) continue; var k = p[0].Trim(); var v = p[1].Trim();
            if (k.StartsWith("field[")) fields.Append(k[6..].TrimEnd(']')).Append(" = ").Append(v).Append('\n');
            else if (k == "name") x.Title = v; else if (k == "description") x.About = v; else if (k == "group") x.Group = v; else if (k == "icon") x.Icon = v; else if (k == "live") x.Live = v; else if (k == "sample") x.Sample = v;
        }
        x.Source = fields.ToString(); x.Fields = Parse(x.Source); x.Html = await File.ReadAllTextAsync(F(".tpl.html"));
        if (File.Exists(F(".css"))) x.Css = await File.ReadAllTextAsync(F(".css")); if (File.Exists(F(".js"))) x.Js = await File.ReadAllTextAsync(F(".js")); return x;
    }

    /// <summary>Reads lines such as: title = Heading | text. A key with a dot belongs to the list before the dot.</summary>
    public static List<ComponentField> Parse(string text)
    {
        var l = new List<ComponentField>();
        foreach (var raw in text.Split('\n'))
        {
            if (raw.Trim().Split('=', 2) is not { Length: 2 } p) continue; var k = p[0].Trim(); var v = p[1].Split('|').Select(x => x.Trim()).ToArray(); if (!Regex.IsMatch(k, @"^[a-z]\w*(\.[a-z]\w*)?$", RegexOptions.IgnoreCase)) continue;
            var f = new ComponentField(k.Split('.')[^1], v[0], v.ElementAtOrDefault(1) is { Length: > 0 } t ? t : "text", v.ElementAtOrDefault(2) ?? "", v.ElementAtOrDefault(3) ?? "", []);
            if (k.Contains('.')) l.FirstOrDefault(x => x.Key == k.Split('.')[0])?.Items.Add(f); else l.Add(f);
        }
        return l;
    }

    // ---- showing one --------------------------------------------------------------------------------------------
    public static async Task<string> Render(Ctx c, string name, string data, long id)
    {
        if (!(await All(c.Site)).TryGetValue(name, out var x) || x.Kind != "template") throw new UserError($"The component \"{name}\" doesn't exist any more.");
        return await Render(c, x, data, id);
    }
    public static async Task<string> Render(Ctx c, ComponentDef x, string data, long id)
    {
        Dictionary<string, object?> v; try { v = Template.FromJson(JsonDocument.Parse(data == "" ? "{}" : data).RootElement) as Dictionary<string, object?> ?? []; } catch (JsonException) { v = []; }
        if (c.Told.Count > 0 && !c.Editing) I18n.Walk(x.Fields, v, (_, s) => c.Say("block", id, I18n.Mark(s), s, true));
        if (x.Html.Contains("languages")) v["languages"] = await Tongues(c, v);
        var bound = false;
        if (x.Live != "" && v.GetValueOrDefault("live") is Dictionary<string, object?> live && Val.Str(live.GetValueOrDefault("from")) != "") { bound = true; v[x.Live] = await LiveData.Items(c, live); }
        await Prepare(c, x.Fields, v);
        foreach (var (k, icon) in new[] { ("dl_svg", "download"), ("pin_svg", "pin"), ("phone_svg", "phone"), ("mail_svg", "mail"), ("clock_svg", "clock"), ("menu_svg", "menu"), ("chat_svg", "chat"), ("music_svg", "music"), ("globe_svg", "globe") }) v.TryAdd(k, ComponentIcons.Svg(icon));
        v["t_more"] = c.T("Read more"); v["uid"] = "c" + Math.Abs(id); v["signed_in"] = c.Uid > 0; v["user_name"] = c.User.Name;
        string html; try { html = Template.Render(x.Html, v); } catch (Exception e) when (e is not UserError) { throw new UserError($"The template of {x.Title} has a mistake: {e.Message}"); }
        if (!c.Editing) html = Regex.Replace(html, " data-edit=\"[^\"]*\"", ""); else if (bound) html = Regex.Replace(html, $" data-edit=\"{Regex.Escape(x.Live)}\\.[^\"]*\"", "");
        c.UsesComponents = true; return $"<div class=\"cmp cmp-{H(x.Name)}\">{html}</div>";
    }

    /// <summary>The languages of this page, for templates that let visitors change language. In the editor there is an example when the site has only one.</summary>
    private static async Task<List<object?>> Tongues(Ctx c, Dictionary<string, object?> v)
    {
        var l = await I18n.Links(c); if (l.Count == 0 && c.Editing) l = [new("en", "English", "English", "#", true), new("hi", "Hindi", "हिन्दी", "#", false)]; var show = Val.Str(v.GetValueOrDefault("show")); v["language_now"] = l.FirstOrDefault(x => x.Now) is { } n ? Label(n) : "";
        return l.Select(x => (object?)new Dictionary<string, object?> { ["code"] = x.Code, ["name"] = x.Name, ["native"] = x.Native, ["label"] = Label(x), ["url"] = x.Url, ["now"] = x.Now }).ToList();
        string Label(I18n.Link x) => show switch { "english" => x.Name, "both" => x.Name == x.Native ? x.Native : $"{x.Native} ({x.Name})", "code" => x.Code.ToUpperInvariant(), _ => x.Native };
    }

    /// <summary>Adds what templates need beside the typed values: icons as pictures, video players, tidy links, lines as lists.</summary>
    private static async Task Prepare(Ctx c, List<ComponentField> fields, Dictionary<string, object?> v)
    {
        foreach (var f in fields)
        {
            if (f.Type == "list")
            {
                if (v.GetValueOrDefault(f.Key) is not List<object?> list) { v[f.Key] = new List<object?>(); continue; }
                var n = 0; var l = new List<object?>(); foreach (var o in list) if (o is Dictionary<string, object?> d) { await Prepare(c, f.Items, d); d["n"] = n++; l.Add(d); } v[f.Key] = l; continue;
            }
            var s = Val.Str(v.GetValueOrDefault(f.Key)); v.TryAdd(f.Key, "");
            switch (f.Type)
            {
                case "rich": v[f.Key] = Clean(s); break;
                case "icon": v[f.Key + "_svg"] = s == "" ? "" : ComponentIcons.Svg(s); break;
                case "link": v[f.Key] = s == "" ? "" : Unsafe(s) ? "#" : await Paths.Url(c, s); break;
                case "image": v[f.Key] = Unsafe(s) ? "" : s; break;
                case "file": v[f.Key] = Unsafe(s) ? "" : s; v[f.Key + "_embed"] = Embed(s); break;
                case "lines": v[f.Key + "_list"] = s.Replace("\r", "").Split('\n').Select(x => x.Trim()).Where(x => x != "").Select(x => (object?)x).ToList(); var pairs = new List<object?>(); foreach (var line in s.Replace("\r", "").Split('\n')) if (line.Split('|', 2) is { Length: 2 } two) pairs.Add(new Dictionary<string, object?> { ["label"] = two[0].Trim(), ["link"] = Unsafe(two[1]) ? "#" : await Paths.Url(c, two[1].Trim()) }); v[f.Key + "_pairs"] = pairs; break;
                case "menu": v[f.Key + "_html"] = await Menus.Render(c, s == "" ? "main-menu" : s, true, true); break;
                case "check": v[f.Key] = s is "1" or "true" ? "1" : ""; break;
                case "range" or "number": v[f.Key] = Regex.IsMatch(s, @"^-?\d+(\.\d+)?$") ? s : "0"; break;
                case "select": if (s != "" && !f.Options.Split(',').Any(o => o.Split(':')[0] == s)) v[f.Key] = f.Options.Split(',')[0].Split(':')[0]; break;
                case "area": if (s.Contains('|')) v[f.Key + "_grid"] = s.Replace("\r", "").Split('\n').Where(x => x.Trim() != "").Select((x, i) => (object?)new Dictionary<string, object?> { ["head"] = i == 0, ["cells"] = x.Split('|').Select(y => (object?)y.Trim()).ToList() }).ToList(); break;
            }
        }
    }
    private static bool Unsafe(string url) => Regex.IsMatch(Regex.Replace(url, @"[\s\u0000-\u001f]", ""), "^(javascript|vbscript|data):", RegexOptions.IgnoreCase);
    public static string Embed(string u) =>
        Regex.Match(u, @"(?:youtu\.be/|youtube\.com/(?:watch\?v=|embed/|shorts/|live/))([\w-]{6,})") is { Success: true } y ? "https://www.youtube-nocookie.com/embed/" + y.Groups[1].Value : Regex.Match(u, @"vimeo\.com/(?:video/)?(\d+)") is { Success: true } m ? "https://player.vimeo.com/video/" + m.Groups[1].Value : "";

    // ---- one style sheet and one script for all of them ------------------------------------------------------------
    public static Task<string> Css(Site s) => s.Cached("components.css", async () =>
    {
        var core = Path.Combine(s.Manager.ThemesDir, "_core", "components.css"); var b = new StringBuilder(File.Exists(core) ? await File.ReadAllTextAsync(core) : "");
        foreach (var x in (await All(s)).Values.Where(x => x.Css.Trim() != "")) b.Append(Scoped(x));
        return b.ToString();
    });
    /// <summary>A component's rules only reach that component, whatever its class names are.</summary>
    public static string Scoped(ComponentDef x) => Scss.Compile($".cmp-{x.Name}{{{x.Css}}}", _ => "");
    public static Task<string> Script(Site s) => s.Cached("components.js", async () =>
    {
        var core = Path.Combine(s.Manager.ThemesDir, "_core", "components.js"); var b = new StringBuilder(File.Exists(core) ? await File.ReadAllTextAsync(core) : "");
        foreach (var x in (await All(s)).Values.Where(x => x.Js.Trim() != "")) b.Append($"\nKarshUI.on({JsonSerializer.Serialize(".cmp-" + x.Name)},function(el){{\n{x.Js}\n}});\n");
        return b.Append("\nKarshUI.start(document);\n").ToString();
    });

    // ---- the box around a block --------------------------------------------------------------------------------------
    private static readonly Regex Colour = new(@"^(#[0-9a-fA-F]{3,8}|var\(--[\w-]+\))$");
    /// <summary>Background, spacing, width and so on, chosen in the editor's Style tab.</summary>
    public static string Box(Ctx c, Row b, string html)
    {
        if (b.S("look") is not { Length: > 2 } look || html == "") return html;
        Dictionary<string, string> k; try { k = JsonDocument.Parse(look).RootElement.EnumerateObject().ToDictionary(p => p.Name, p => p.Value.ToString()); } catch (Exception e) when (e is JsonException or InvalidOperationException) { return html; }
        string G(string n) => k.GetValueOrDefault(n, ""); var cls = new List<string> { "bx" }; var st = new StringBuilder(); if (k.Values.All(v => v is "" or "0" or "false")) return html;
        foreach (var n in new[] { "pad", "padx", "gap", "width", "align", "shadow", "round", "anim" }) if (Regex.IsMatch(G(n), @"^[a-z0-9]{1,10}$") && G(n) != "0") cls.Add($"bx-{n}-{G(n)}");
        foreach (var h in G("hide").Split(',')) if (h is "phone" or "tablet" or "desktop") cls.Add("bx-no-" + h);
        if (Colour.IsMatch(G("bg"))) st.Append(Colour.IsMatch(G("bg2")) ? $"background:linear-gradient(135deg,{G("bg")},{G("bg2")});" : $"background:{G("bg")};");
        if (G("image") is { Length: > 0 } im && Regex.IsMatch(im, @"^(/|https://)[^""'()\\<>\s]+$")) { cls.Add("bx-pic"); st.Append($"--pic:url({im});--shade:{Math.Clamp(Val.Lng(G("shade")), 0, 95)}%;"); }
        if (Colour.IsMatch(G("color"))) st.Append($"color:{G("color")};--ink:{G("color")};--soft:{G("color")};");
        if (Colour.IsMatch(G("line"))) st.Append($"border:1px solid {G("line")};");
        foreach (var x in G("cls").Split(' ', StringSplitOptions.RemoveEmptyEntries)) if (Regex.IsMatch(x, @"^[\w-]+$")) cls.Add(x);
        c.UsesComponents = true; var anchor = Regex.IsMatch(G("anchor"), @"^[A-Za-z][\w-]*$") ? $" id=\"{G("anchor")}\"" : "";
        return $"<div class=\"{string.Join(" ", cls)}\"{anchor}{When(st.Length > 0, $" style=\"{H(st)}\"")}{When(G("anim") != "", " data-ui=\"appear\"")}>{html}</div>";
    }
}

/// <summary>Fills a component's list from content, records of a product, or a view's source, with the fields a person has matched.</summary>
public static class LiveData
{
    public static async Task<List<(string Key, string Label)>> Fields(Ctx c, string from)
    {
        if (from.StartsWith("node:"))
        {
            var type = from[5..]; var l = new List<(string, string)> { ("title", "Title"), ("url", "Address of the page"), ("created", "Date"), ("author", "Author"), ("type", "Kind of content") };
            l.AddRange((await Cms.Fields.Instances(c.Site)).Where(i => i.EntityType == "node" && (type is "" or "*" || i.Bundle == type)).DistinctBy(i => i.Field.Name).Select(i => (i.Field.Name, i.D.Label))); return l;
        }
        var e = await Entity(c, from); return e.Fields.Where(f => f.Type != "secret" && !f.Has("private")).Select(f => (f.Name, f.Label)).Prepend(("url", "Address of the page")).Prepend(("title", "Title")).DistinctBy(x => x.Item1).ToList();
    }

    private static async Task<EntityDef> Entity(Ctx c, string from) { var e = await c.Store.Def(from.Replace("record:", "")); if (!e.Public && !c.Can(e, "view")) throw new Forbidden(); return e; }

    public static async Task<List<object?>> Items(Ctx c, Dictionary<string, object?> live)
    {
        string G(string k, string d = "") => Val.Str(live.GetValueOrDefault(k)) is { Length: > 0 } v ? v : d; var from = G("from"); var size = (int)Math.Clamp(Val.Lng(G("count", "6")), 1, 100); var o = new List<object?>();
        var map = live.GetValueOrDefault("map") as Dictionary<string, object?> ?? [];
        if (from.StartsWith("node:"))
        {
            if (!c.Can("access content")) return o; var type = from[5..]; var cond = "n.[status]=1" + When(type is not ("" or "*"), " AND n.[type]=@t") + Nodes.Only(c); var order = G("sort", "new") switch { "old" => "n.[created]", "title" => "n.[title]", _ => "n.[sticky] DESC, n.[created] DESC" };
            foreach (var n in await Nodes.Many(c.Site, cond, new { t = type }, order, size))
            {
                var d = new Dictionary<string, object?>(); d["link"] = await Paths.Url(c, "node/" + n.Id); var fields = await Cms.Fields.Of(c.Site, "node", n.Type);
                foreach (var (to, src) in map.Select(m => (m.Key, From: Val.Str(m.Value))).Where(m => m.From != ""))
                    d[to] = src switch { "title" => n.Title, "url" => d["link"], "created" => DateTimeOffset.FromUnixTimeSeconds(n.Created).ToLocalTime().ToString(to is "date" or "to" ? "yyyy-MM-dd" : "d MMM yyyy"), "author" => n.Author, "type" => (await Nodes.Types(c.Site)).GetValueOrDefault(n.Type)?.Name ?? n.Type, _ => await Field(c, n, fields.FirstOrDefault(f => f.Field.Name == src)) };
                o.Add(d);
            }
            return o;
        }
        var e = await Entity(c, from); var q = new ListQuery { Size = size, PublishedOnly = e.Public && !c.Can(e, "view"), Where = G("where") }; if (e.Public) { q.PublishedOnly = true; if (e.A("publicwhere") is { Length: > 0 } pw) q.Where = q.Where == "" ? pw : q.Where + " and " + pw; }
        switch (G("sort", "new")) { case "old": q.Desc = false; break; case "title": q.Sort = "title"; q.Desc = false; break; }
        var (rows, _) = await c.Store.List(e, q);
        foreach (var r in rows)
        {
            var url = e.Public ? c.U($"{e.Path}/{r.S("alias")}") : c.U($"app/{e.Module}/{e.Name}/{r.L("id")}"); var d = new Dictionary<string, object?> { ["link"] = url };
            foreach (var (to, src) in map.Select(m => (m.Key, From: Val.Str(m.Value))).Where(m => m.From != ""))
                d[to] = src switch { "title" => r.S("title"), "url" => url, _ => e.F(src) is not { } f || f.Type == "secret" || f.Has("private") ? "" : f.Type is "image" or "file" ? r.S(src) : f.Type == "money" ? c.Money(r.D(src)) : f.Type is "int" or "decimal" or "percent" ? Val.Str(r.D(src)) : f.Long ? Plain(r.S(src), 170) : f.Type is "date" or "datetime" && to is "date" or "to" ? r.S(src) : Plain(Ui.Show(c, f, r, false)) };
            o.Add(d);
        }
        return o;
    }

    private static async Task<string> Field(Ctx c, Node n, Instance? i)
    {
        if (i == null || n.F.GetValueOrDefault(i.Field.Name)?.FirstOrDefault() is not { } v) return "";
        if (i.Field.Type is "image" or "file") return await c.Site.Quick("filepath", v.S("fid"), 600, async () => Val.Str(await c.Db.Scalar("SELECT [path] FROM {file_managed} WHERE [id]=@id", new { id = v.L("fid") }))) is { Length: > 0 } p ? "/files/" + p : "";
        if (v.S("summary") is { Length: > 0 } s) return Plain(s, 170); if (v.Has("value")) return Plain(v.S("value"), 170);
        return Plain(string.Join(", ", await Cms.Fields.Format(c, i, i.Show("teaser"), n.F[i.Field.Name])), 170);
    }
}

public static class ComponentIcons
{
    public static readonly Dictionary<string, string> Paths = new()
    {
        ["check"] = "M4 12.5 9.5 18 20 6.5", ["star"] = "m12 3 2.8 5.8 6.2.9-4.5 4.4 1.1 6.3L12 17.4l-5.6 3 1.1-6.3L3 9.7l6.2-.9z", ["heart"] = "M12 20S4 15 4 9a4 4 0 0 1 8-1.5A4 4 0 0 1 20 9c0 6-8 11-8 11z", ["shield"] = "M12 3 5 6v6c0 4 3 7 7 9 4-2 7-5 7-9V6zM9 12l2 2 4-4", ["truck"] = "M3 6h11v10H3zM14 9h4l3 4v3h-7zM7 19a2 2 0 1 0 0-4 2 2 0 0 0 0 4zM17 19a2 2 0 1 0 0-4 2 2 0 0 0 0 4z", ["clock"] = "M12 3a9 9 0 1 0 0 18 9 9 0 0 0 0-18zM12 7v5l3 3", ["calendar"] = "M4 6h16v14H4zM4 10h16M8 3v4M16 3v4", ["pin"] = "M12 21s7-6 7-12a7 7 0 0 0-14 0c0 6 7 12 7 12zM12 7a2.5 2.5 0 1 0 0 5 2.5 2.5 0 0 0 0-5z",
        ["phone"] = "M5 4h4l2 5-2.5 1.5a11 11 0 0 0 5 5L15 13l5 2v4a1 1 0 0 1-1 1A15 15 0 0 1 4 5a1 1 0 0 1 1-1z", ["mail"] = "M3 6h18v12H3zM3 7l9 6 9-6", ["chat"] = "M4 5h16v11H10l-5 4v-4H4z", ["user"] = "M12 4a4 4 0 1 0 0 8 4 4 0 0 0 0-8zM4 21c0-4 4-6 8-6s8 2 8 6", ["users"] = "M9 5a3.5 3.5 0 1 0 0 7 3.5 3.5 0 0 0 0-7zM2.5 20c0-4 3-6 6.5-6s6.5 2 6.5 6M16 5.5a3 3 0 0 1 0 6M21.5 19c0-2.500-1.500-4-4-4.500", ["home"] = "M4 11 12 4l8 7v9h-5v-6H9v6H4z", ["cart"] = "M3 4h3l3 11h9l3-8H7M10 19a1 1 0 1 0 0 .1M17 19a1 1 0 1 0 0 .1", ["tag"] = "M4 4h8l8 8-8 8-8-8zM8 8h.01", ["card"] = "M3 6h18v12H3zM3 10h18M7 15h3", ["rupee"] = "M7 4h10M7 8h10M9 4c7 0 7 8 0 8H7l8 8", ["gift"] = "M4 9h16v4H4zM6 13v7h12v-7M12 9v11M12 9C8 9 7 4 10 4c2 0 2 5 2 5zM12 9c4 0 5-5 2-5-2 0-2 5-2 5z", ["chart"] = "M4 20V10M10 20V4M16 20v-7M21 20H3",
        ["bars"] = "M4 7h16M4 12h10M4 17h13", ["globe"] = "M12 3a9 9 0 1 0 0 18 9 9 0 0 0 0-18zM3 12h18M12 3c3 3 3 15 0 18M12 3c-3 3-3 15 0 18", ["spark"] = "m12 3 2 7 7 2-7 2-2 7-2-7-7-2 7-2z", ["bolt"] = "M13 3 5 14h6l-1 7 8-11h-6z", ["leaf"] = "M5 19C4 10 10 4 20 4c0 10-6 16-15 15zM5 19 14 10", ["sun"] = "M12 8a4 4 0 1 0 0 8 4 4 0 0 0 0-8zM12 2v3M12 19v3M2 12h3M19 12h3M5 5l2 2M17 17l2 2M19 5l-2 2M7 17l-2 2", ["book"] = "M4 5c3-1 6-1 8 1 2-2 5-2 8-1v14c-3-1-6-1-8 1-2-2-5-2-8-1zM12 6v14", ["school"] = "m2 9 10-5 10 5-10 5zM6 11v5c3 3 9 3 12 0v-5", ["health"] = "M12 5v14M5 12h14M4 4h16v16H4z", ["food"] = "M6 3v8M4 3v5a2 2 0 0 0 4 0V3M6 11v10M17 3c-3 2-3 8 0 9v9", ["car"] = "M4 13l2-6h12l2 6v5H4zM4 13h16M7 18v2M17 18v2", ["plane"] = "M3 12 21 4l-6 17-4-7z", ["camera"] = "M4 7h4l2-3h4l2 3h4v13H4zM12 10a3.500 3.500 0 1 0 0 7 3.500 3.500 0 0 0 0-7z", ["music"] = "M9 18V5l11-2v13M9 18a3 2.500 0 1 1-6 0 3 2.500 0 0 1 6 0zM20 16a3 2.500 0 1 1-6 0 3 2.500 0 0 1 6 0z", ["tool"] = "M14 6a5 5 0 0 0-6 7l-5 5 3 3 5-5a5 5 0 0 0 7-6l-3 3-3-1-1-3z", ["gear"] = "M12 9a3 3 0 1 0 0 6 3 3 0 0 0 0-6zM12 2v4M12 18v4M2 12h4M18 12h4M5 5l3 3M16 16l3 3M19 5l-3 3M8 16l-3 3", ["lock"] = "M6 11h12v9H6zM8 11V8a4 4 0 0 1 8 0v3", ["cloud"] = "M7 18a4 4 0 0 1 0-8 6 6 0 0 1 11 1 3.500 3.500 0 0 1 0 7z", ["download"] = "M12 4v11M7 11l5 5 5-5M4 20h16", ["share"] = "M6 9a3 3 0 1 0 0 6 3 3 0 0 0 0-6zM18 3a3 3 0 1 0 0 6 3 3 0 0 0 0-6zM18 15a3 3 0 1 0 0 6 3 3 0 0 0 0-6zM9 11l6-4M9 13l6 4",
        ["bell"] = "M6 17V11a6 6 0 0 1 12 0v6l2 2H4zM10 21h4", ["help"] = "M12 3a9 9 0 1 0 0 18 9 9 0 0 0 0-18zM9.500 9.500a2.500 2.500 0 1 1 3.500 2.500c-1 .5-1 1-1 2M12 17h.01", ["arrow"] = "M4 12h16M14 6l6 6-6 6", ["play"] = "M7 4l13 8-13 8z", ["image"] = "M4 5h16v14H4zM4 16l5-5 4 4 3-3 4 4M15 9h.01", ["video"] = "M3 6h12v12H3zM15 10l6-3v10l-6-3z", ["text"] = "M5 6V4h14v2M12 4v16M9 20h6", ["lines"] = "M4 6h16M4 10h16M4 14h16M4 18h10", ["list"] = "M9 6h11M9 12h11M9 18h11M4 6h.01M4 12h.01M4 18h.01", ["quote"] = "M9 7H4v6h5V7c0 5-1 8-4 10M19 7h-5v6h5V7c0 5-1 8-4 10", ["table"] = "M4 5h16v14H4zM4 10h16M4 15h16M10 5v14", ["minus"] = "M4 12h16", ["code"] = "m8 7-5 5 5 5M16 7l5 5-5 5", ["layout"] = "M3 4h18v16H3zM3 9h18M9 9v11", ["split"] = "M3 5h8v14H3zM14 7h7M14 12h7M14 17h5", ["cards"] = "M3 6h5v12H3zM10 6h5v12h-5zM17 6h4v12h-4z", ["slides"] = "M6 5h12v14H6zM3 8v8M21 8v8", ["gallery"] = "M4 4h7v7H4zM13 4h7v7h-7zM4 13h7v7H4zM13 13h7v7h-7z", ["tabs"] = "M3 8h18v12H3zM3 8V4h7v4", ["steps"] = "M4 18h5v-5h5V8h6", ["window"] = "M3 5h18v14H3zM3 9h18M17 7h.01", ["cursor"] = "m5 4 14 7-6 2-2 6z", ["box"] = "M3 7l9-4 9 4v10l-9 4-9-4zM3 7l9 4 9-4M12 11v10", ["columns"] = "M3 5h18v14H3zM12 5v14", ["menu"] = "M4 7h16M4 12h16M4 17h16", ["search"] = "M11 4a7 7 0 1 0 0 14 7 7 0 0 0 0-14zM16 16l5 5"
    };
    public static string Svg(string n) => $"<svg class=\"ico\" viewBox=\"0 0 24 24\" aria-hidden=\"true\"><path d=\"{Paths.GetValueOrDefault(n, Paths["star"])}\"/></svg>";
}
