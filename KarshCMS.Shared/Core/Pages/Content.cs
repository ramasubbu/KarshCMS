namespace KarshCMS.Core.Pages;

/// <summary>Public side: pages, record pages, listings, views, forms, search, comments.</summary>
public static class Content
{
    public static void Map()
    {
        Router.Post("submit/{entity}", null, Submit);
        Router.Post("comment/{entity}/{id}", null, Comment);
        Router.Get("lookup/{entity}", null, Lookup);
        Router.Post("calc/{entity}", null, Calc);
        Router.Post("ask", null, Ask);
    }

    /// <summary>Anything the router doesn't own: front page, aliases, public listings, views.</summary>
    public static async Task<Page?> Resolve(Ctx c)
    {
        var path = c.Path;
        if (path == "")
        {
            var front = (await c.Site.Var("site_frontpage")).Trim('/');
            // An uploaded design already has its own home page sections, so nothing is added to them.
            if (front == "" && (await Themes.Active(c)).Uploaded) return new Page("", "") { Full = true };
            if (front == "" || front == "node") return await NodePages.Front(c);
            path = front;
            if (Router.Match("GET", path, out var rv) is { } route && (route.Perm == null || c.Can(route.Perm))) { c.R = rv; return await route.Run(c); }
        }
        if (await Views.Page(c, path) is { } view) return view; if (c.Http.Response.HasStarted) return null; // a feed was sent
        var ents = (await c.Site.Entities()).Values.Where(e => e.Public).ToList();
        if (ents.FirstOrDefault(e => e.Path == path) is { } le)
        {
            if (!c.Can(le, "view")) throw new Forbidden();
            var q = new ListQuery { Page = (int)Math.Max(1, Val.Lng(c.Query("page"))), Size = 12, Search = c.Query("q"), Filters = Picked(c, le) };
            return new Page(c.T(le.Plural), await Filters(c, le) + await Cards(c, le, q, true)) { Full = true };
        }
        var parts = path.Split('/');
        foreach (var e in ents.Where(e => parts.Length == 2 && e.Path == parts[0]))
            if (await c.Db.One($"SELECT * FROM {{{e.Name}}} WHERE [alias]=@a", new { a = parts[^1] }) is { } r) return await Record(c, e, r);
        throw new NotFound();
    }

    private static bool IsEmpty(string html) => html.Contains("class=\"empty\"");

    /// <summary>What installed business apps offer on the front page. Empty when none is installed.</summary>
    public static async Task<string> ProductFront(Ctx c)
    {
        var main = (await c.Site.Enabled()).Values.Where(m => !m.Core).ToList(); if (main.Count == 0) return ""; var sb = new StringBuilder();
        if (await c.Site.Feature("shop")) sb.Append($"<section class=\"strip\"><h2>{H(c.T("New in the shop"))}</h2>{await Shop.Grid(c, new ListQuery { Size = 8 })}</section>");
        foreach (var e in main.SelectMany(m => m.Entities).Where(e => e.Public && e.Name != "catalog_product" && c.Can(e, "view")).Take(4))
            if (await Cards(c, e, new ListQuery { Size = 3 }) is var h && !IsEmpty(h)) sb.Append($"<section class=\"strip\"><h2><a href=\"{c.U(e.Path)}\">{H(c.T(e.Plural))}</a></h2>{h}</section>");
        var doors = new List<(string Label, string Path, string App)>();
        foreach (var m in main)
        {
            foreach (var e in m.Entities.Where(e => e.Has("submit"))) doors.Add((c.T(e.A("cta", "New " + e.Label.ToLowerInvariant())), "form/" + e.Name, m.Title));
            foreach (var (f, label) in new[] { ("feed", "Open the feed"), ("chat", "Open chat"), ("meet", "Start a meeting"), ("match", "Meet people"), ("notebook", "Open your notebooks") }) if (m.Features.Contains(f)) doors.Add((c.T(label), f, m.Title));
        }
        if (doors.Count > 0) sb.Append($"<section class=\"strip doors\">{Join(doors.DistinctBy(d => d.Path), d => $"<a class=\"door\" href=\"{c.U(d.Path)}\"><b>{H(d.Label)}</b><small>{H(c.T(d.App))}</small></a>")}</section>");
        return sb.ToString();
    }

    public static async Task<Dictionary<string, string>> Translated(Ctx c, string entity, long id)
    {
        if (await c.Site.Var("i18n_source") is var src && c.Lang == (src == "" ? c.DefaultLang : src)) return [];
        var t = await c.Db.One("SELECT [data] FROM {entity_tr} WHERE [entity]=@e AND [record_id]=@id AND [lang_code]=@l", new { e = entity, id, l = c.Lang });
        return t == null ? [] : JsonSerializer.Deserialize<Dictionary<string, string>>(t.S("data")) ?? [];
    }

    /// <summary>Shows a record in its translation. A title that is made of other fields is made again.</summary>
    private static async Task Put(Ctx c, EntityDef e, Row r, Dictionary<string, string> words)
    {
        var any = false; foreach (var (k, v) in words) if (v != "") { r[k] = v; any = true; } if (any && e.F("title") == null) r["title"] = await c.Store.TitleOf(e, r);
    }

    public static async Task<Page> Record(Ctx c, EntityDef e, Row r)
    {
        if (!c.Can(e, "view") && !(c.CanOwn(e, "view") && await c.Store.Owns(e, r.L("id"), c.Uid))) throw new Forbidden();
        if (!c.Can(e, "edit") && !await c.Store.IsPublic(e, r)) throw new NotFound();
        await c.Store.AddRefTitles(e, [r]); if (e.Name == "catalog_product") await Connect.Offers(c.Site, [r]);
        await Put(c, e, r, await Translated(c, e.Name, r.L("id")));
        var img = e.Fields.FirstOrDefault(f => f.Type == "image" && r.Has(f.Name)); var body = e.Fields.FirstOrDefault(f => f.Type == "html") ?? e.Fields.FirstOrDefault(f => f.Type == "long");
        var fields = Join(e.Fields.Where(f => f != img && f != body && f.Name is not ("title" or "markup" or "hide_title") && f.Type is not ("secret" or "code") && !f.Has("hidden") && !f.Has("private") && r.Has(f.Name)), f => $"<div><dt>{H(c.T(f.Label))}</dt><dd>{(f.Money ? H(c.Money(r.D(f.Name))) : Ui.Show(c, f, r, false))}</dd></div>");
        var tpl = await Themes.TemplateFile(c.Site, await Themes.Active(c), "node--" + e.Name, "node") ?? "{{{ body }}}{{{ fields }}}";
        var data = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase); foreach (var kv in r) data[kv.Key] = kv.Value;
        data["type"] = e.Name; data["type_label"] = e.Label; data["image"] = img == null ? "" : r.S(img.Name); data["url"] = c.U($"{e.Path}/{r.S("alias")}");
        data["body"] = r.Has("markup") ? r.S("markup") : body != null && r.Has(body.Name) ? Ui.Show(c, body, r) : "";
        data["fields"] = fields == "" ? "" : $"<dl class=\"facts\">{fields}</dl>";
        var sb = new StringBuilder(Template.Render(tpl, data));
        if (e.Name == "catalog_product" && await c.Site.Feature("shop")) sb.Append(Shop.BuyBox(c, r));
        sb.Append(await Connect.Public(c, e, r));
        if (e.Has("apply") && await c.Site.Entity(e.A("apply")) is { } ae) sb.Append($"<p><a class=\"btn btn-primary\" href=\"{c.U($"form/{ae.Name}")}?{e.A("applyfield")}={r.L("id")}\">{H(c.T(ae.A("cta", "Apply")))}</a></p>");
        if (e.Has("comments")) sb.Append(await Comments(c, e.Name, r.L("id")));
        var p = new Page(r.S("title"), sb.ToString())
        {
            Actions = c.Can(e, "edit") ? $"<a class=\"btn btn-sm\" href=\"{c.U($"record/{e.Name}/{r.L("id")}/edit")}\">{H(c.T("Edit"))}</a>" : "",
            Description = Plain(body == null ? "" : r.S(body.Name), 155), Image = img == null ? "" : r.S(img.Name)
        };
        if (r.B("hide_title")) p.Data["hide_title"] = true;
        return p;
    }

    public static async Task<string> Comments(Ctx c, string entity, long id)
    {
        var rows = await c.Db.Query("SELECT c.*, u.[name] AS author FROM {sys_comment} c LEFT JOIN {users} u ON u.[id]=c.[uid] WHERE c.[entity]=@e AND c.[record_id]=@id AND c.[approved]=1 ORDER BY c.[id]", new { e = entity, id });
        var form = c.Uid > 0 ? Ui.Form(c, Ui.Hidden("_back", "/" + c.Path) + Ui.Area(c, "body", "Add a comment", "", "", 3), "Post comment", c.U($"comment/{entity}/{id}")) : $"<p><a href=\"{c.U("user/login")}?back=/{Url(c.Path)}\">{H(c.T("Sign in to comment"))}</a></p>";
        return $"<section class=\"comments\"><h2>{H(c.T("Comments"))} ({rows.Count})</h2>{Join(rows, r => $"<div class=\"comment\"><b>{H(r.S("author"))}</b> <small>{Ago(c, r.L("created"))}</small><p>{H(r.S("body")).Replace("\n", "<br>")}</p></div>")}{form}</section>";
    }

    public static string Ago(Ctx c, long unix)
    {
        var s = Site.Now - unix;
        return s < 60 ? H(c.T("just now")) : s < 3600 ? $"{s / 60} min" : s < 86400 ? $"{s / 3600} h" : s < 604800 ? $"{s / 86400} d" : DateTimeOffset.FromUnixTimeSeconds(unix).ToString("d MMM yyyy", Locale.Now);
    }

    private static async Task<Page?> Comment(Ctx c)
    {
        if (c.Uid == 0) throw new Forbidden();
        var e = await c.Store.Def(c.R["entity"]);
        if (!e.Has("comments") || !c.Can(e, "view")) throw new NotFound();
        await c.Store.Save("sys_comment", new Row { ["entity"] = e.Name, ["record_id"] = c.Id, ["body"] = c.F("body"), ["approved"] = await c.Site.Var("comment_approval") == "1" && !c.User.Super ? 0 : 1 }, 0, null, c.Uid);
        c.Msg(c.T("Comment posted."));
        return c.Back("");
    }

    private static Dictionary<string, string> Picked(Ctx c, EntityDef e) => c.Http.Request.Query.Where(q => e.F(q.Key) is { Type: "select" or "status" or "ref" or "tags" }).ToDictionary(q => q.Key, q => q.Value.ToString());

    private static async Task<string> Filters(Ctx c, EntityDef e)
    {
        var sel = "";
        foreach (var f in e.Fields.Where(f => f.Type is "select" or "ref" && !f.Has("private")).Take(3))
        {
            var l = new List<(string, string)>();
            if (f.Type == "select") l = f.Options.Select(o => (o, c.T(o))).ToList();
            else if (await c.Site.Entity(f.Arg) is { } re && (c.Can(re, "view") || re.Name == "sys_term")) l = (await c.Db.Query($"SELECT [id],[title] FROM {{{re.Name}}} ORDER BY [title]{c.Db.Limit(100)}")).Select(r => (r.S("id"), r.S("title"))).ToList();
            if (l.Count > 0) sel += $"<select name=\"{f.Name}\" aria-label=\"{H(c.T(f.Label))}\"><option value=\"\">{H(c.T(f.Label))}</option>{Ui.Options(l, c.Query(f.Name))}</select>";
        }
        return $"<form class=\"filters\"><input type=\"search\" name=\"q\" value=\"{H(c.Query("q"))}\" placeholder=\"{H(c.T("Search"))}\" aria-label=\"{H(c.T("Search"))}\">{sel}<button class=\"btn\">{H(c.T("Show"))}</button></form>";
    }

    public static async Task<string> Cards(Ctx c, EntityDef e, ListQuery q, bool pager = false)
    {
        q.PublishedOnly = true;
        var pub = e.A("publicwhere"); if (pub != "") q.Where = q.Where == "" ? pub : q.Where + " and " + pub;
        var (rows, total) = await c.Store.List(e, q);
        if (rows.Count == 0) return $"<div class=\"empty\">{H(c.T("Nothing here yet."))}</div>";
        if (await c.Site.On("locale")) foreach (var t in await c.Db.Query($"SELECT [record_id],[data] FROM {{entity_tr}} WHERE [entity]=@e AND [lang_code]=@l AND [record_id] IN ({string.Join(",", rows.Select(r => r.L("id")))})", new { e = e.Name, l = c.Lang })) if (rows.FirstOrDefault(r => r.L("id") == t.L("record_id")) is { } r) await Put(c, e, r, JsonSerializer.Deserialize<Dictionary<string, string>>(t.S("data")) ?? []);
        var img = e.Fields.FirstOrDefault(f => f.Type == "image"); var sum = e.F("summary") ?? e.Fields.FirstOrDefault(f => f.Type is "long" or "html"); var price = e.Fields.FirstOrDefault(f => f.Type == "money" && !f.Has("private"));
        var meta = e.Fields.Where(f => f != img && f != sum && f != price && f.Name != "title" && f.Name != e.A("title") && f.Type is "select" or "ref" or "date" or "datetime" or "text" && !f.Has("private") && !f.Has("hidden")).Where(f => f != price && f != img && f.Name != "title" && f.Name != e.A("title")).Take(3).ToList();
        string Card(Row r)
        {
            var href = c.U($"{e.Path}/{r.S("alias")}");
            var m = string.Join(" · ", meta.Where(f => r.Has(f.Name)).Select(f => Regex.Replace(Ui.Show(c, f, r, false), "<[^>]+>", "")));
            return $"<a class=\"tile\" href=\"{href}\">{(img != null && r.Has(img.Name) ? $"<img src=\"{H(r.S(img.Name))}\" alt=\"\" loading=\"lazy\">" : "")}<b>{H(r.S("title"))}</b>{(price != null && r.Has(price.Name) ? $"<strong>{H(c.Money(r.D(price.Name)))}</strong>" : "")}<small>{m}</small>{(sum != null && r.Has(sum.Name) ? $"<span>{H(Plain(r.S(sum.Name), 110))}</span>" : "")}</a>";
        }
        return "<div class=\"cards\">" + Join(rows, Card) + "</div>" + (pager ? Ui.Pager(c, total, q.Page, q.Size) : "");
    }

    // ---- public forms -----------------------------------------------------------------------------
    public static bool MaySubmit(Ctx c, EntityDef e) => e.A("submit") switch { "anonymous" => true, "authenticated" => c.Uid > 0, _ => false } || c.Can(e, "create");
    private static bool PublicField(FieldDef f) => !f.Computed && !f.Has("private") && !f.Has("hidden") && f.Type is not ("status" or "user" or "secret" or "code");
    public static string FieldHtml(Ctx c, FieldDef f, Row row) => Ui.Wrap(c, f.Name, f.Label, Ui.Control(c, f, row), f.A("help"), f.Required, f.Long ? "wide" : f.Type == "bool" ? "check" : "");

    /// <summary>For links a visitor can't search: their own records, such as a parent's children, or the few that are marked "pick".</summary>
    private static async Task<List<(string, string)>?> OwnChoices(Ctx c, FieldDef f)
    {
        if (f.Type != "ref" || await c.Site.Entity(f.Arg) is not { } to || c.Can(to, "view") || to.Public) return null; if (to.Has("owner") && c.Uid > 0) return (await c.Store.List(to, new ListQuery { Owner = c.Uid, Size = 200, Sort = "title", Desc = false })).Rows.Select(r => (r.S("id"), r.S("title"))).ToList();
        return to.Has("pick") ? (await c.Store.List(to, new ListQuery { Size = 500, Sort = "title", Desc = false })).Rows.Select(r => (r.S("id"), r.S("title"))).ToList() : [];
    }
    private static async Task<string> PublicControl(Ctx c, FieldDef f, Row row)
    {
        if (await OwnChoices(c, f) is not { } own) return FieldHtml(c, f, row); if (own.Count == 0) return f.Required ? $"<div class=\"field wide\"><p class=\"msg msg-error\">{H(c.T($"{f.Label}: your account isn't linked to one yet. Please ask the office."))}</p></div>" : "";
        return Ui.Select(c, f.Name, f.Label, row.Has(f.Name) ? row.S(f.Name) : own.Count == 1 ? own[0].Item1 : "", f.Required && own.Count == 1 ? own : own.Prepend(("", "")), f.A("help"), f.Required);
    }

    public static async Task<string> PublicForm(Ctx c, EntityDef e)
    {
        if (!e.Has("submit")) throw new UserError($"{e.Plural} can't be sent from the public site.");
        if (!MaySubmit(c, e)) return $"<p><a class=\"btn btn-primary\" href=\"{c.U("user/login")}?back=/{Url(c.Path)}\">{H(c.T("Sign in to continue"))}</a></p>";
        var row = new Row();
        foreach (var f in e.Fields)
            if (c.Query(f.Name) is { Length: > 0 } v) row[f.Name] = v;
            else if (c.Uid > 0 && f.Type == "email") row[f.Name] = c.User.Email;
            else if (f.Has("default")) row[f.Name] = f.A("default") == "today" ? DateTime.Today.ToString("yyyy-MM-dd") : f.A("default");
        await c.Store.AddRefTitles(e, [row]);
        var controls = new StringBuilder(); foreach (var f in e.Fields.Where(PublicField)) controls.Append(await PublicControl(c, f, row));
        return Ui.Form(c, $"<div class=\"fields\">{controls}</div><div class=\"trap\" aria-hidden=\"true\"><input name=\"_website\" tabindex=\"-1\" autocomplete=\"off\"></div>", e.A("cta", "Send"), c.U("submit/" + e.Name), "", true);
    }

    private static async Task<Page?> Submit(Ctx c)
    {
        var e = await c.Store.Def(c.R["entity"]);
        if (!e.Has("submit") || !MaySubmit(c, e)) throw new Forbidden();
        await Flood(c, "submit", 30);
        if (c.F("_website") != "") return c.Redirect("");
        var (row, lines) = await Ui.Read(c, e);
        foreach (var f in e.Fields.Where(f => !PublicField(f))) row.Remove(f.Name);
        row.Remove("published"); row.Remove("alias");
        foreach (var f in e.Fields.Where(f => row.Has(f.Name))) if (await OwnChoices(c, f) is { } own && !own.Any(o => o.Item1 == row.S(f.Name))) throw new UserError($"{f.Label}: choose one from the list.");
        var id = await c.Store.Save(e.Name, row, 0, lines, c.Uid);
        await Connect.Submitted(c, e, id);
        var to = await c.Site.Var("site_mail");
        if (to != "") await Mail.Queue(c.Site, to, $"New {e.Label.ToLowerInvariant()}: {(await c.Store.Load(e.Name, id))?.S("title")}", $"See it at {c.BaseUrl}/record/{e.Name}/{id}", e.Module);
        c.Msg(c.T(e.A("thanks", "Thank you. We've received it.")));
        return c.Uid > 0 && e.Has("owner") ? c.Redirect("user") : c.Redirect("");
    }

    public static async Task Flood(Ctx c, string what, int max)
    {
        var key = what + ":" + c.Ip;
        await c.Db.Exec("DELETE FROM {flood} WHERE [created]<@t", new { t = Site.Now - 3600 });
        if (Val.Lng(await c.Db.Scalar("SELECT COUNT(*) FROM {flood} WHERE [name]=@n", new { n = key })) >= max) throw new UserError("Too many tries. Please wait an hour and try again.");
        await c.Db.Insert("flood", new Row { ["name"] = key, ["created"] = Site.Now });
    }

    /// <summary>The site assistant: answers only from what this visitor may already see.</summary>
    private static async Task<Page?> Ask(Ctx c)
    {
        if (c.Uid == 0) throw new Forbidden();
        await Flood(c, "ask", 60);
        var sb = new StringBuilder(); var words = Regex.Matches(c.F("q").ToLowerInvariant(), @"[\p{L}\p{N}]{4,}").Select(m => m.Value).Distinct().Take(5).Append("").ToList();
        foreach (var e in (await c.Site.Entities()).Values.Where(e => e.Public && c.Can(e, "view")))
            foreach (var r in (await Task.WhenAll(words.Select(w => c.Store.List(e, new ListQuery { Search = w, Size = 4, PublishedOnly = true, Where = e.A("publicwhere") })))).SelectMany(x => x.Rows).DistinctBy(r => r.L("id")).Take(8))
                if (sb.Length < 40000) sb.Append($"{e.Label}: {string.Join("; ", e.Fields.Where(f => r.Has(f.Name) && !f.Has("private") && f.Type is not ("image" or "file" or "secret" or "code")).Select(f => f.Label + " " + Plain(f.IsRef ? r.S(f.Name + "__title") : r.S(f.Name), 500)))}\n");
        if (c.Can("access content")) foreach (var n in await Nodes.Many(c.Site, "n.[status]=1", null, "n.[changed] DESC", 40)) if (sb.Length < 40000) sb.Append($"Page: {n.Title}; {Plain(n.Text(), 700)}\n");
        await c.Json(new { html = Markdown(await Ai.Ask(c.Site, null, Ai.Rules, $"<records>\n{sb}\n</records>\n\nQuestion: {c.F("q")}")) });
        return null;
    }

    // ---- lookups and live totals --------------------------------------------------------------------
    private static async Task<Page?> Lookup(Ctx c)
    {
        var name = c.R["entity"]; c.NoCache = true;
        if (name == "_user")
        {
            c.Need("access admin"); var q = "%" + c.Query("q").ToLowerInvariant() + "%";
            await c.Json((await c.Db.Query($"SELECT [id],[name] FROM {{users}} WHERE LOWER([name]) LIKE @q OR LOWER([email]) LIKE @q ORDER BY [name]{c.Db.Limit(20)}", new { q })).Select(r => new { id = r.L("id"), title = r.S("name") }));
            return null;
        }
        var e = await c.Store.Def(name);
        if (!c.Can(e, "view") && !e.Public) throw new Forbidden();
        var staff = c.Can(e, "view") && c.Can("access admin");
        var (rows, _) = await c.Store.List(e, new ListQuery { Search = c.Query("q"), Size = 20, Sort = "title", Desc = false, PublishedOnly = !staff });
        await c.Json(rows.Select(r => new { id = r.L("id"), title = r.S("title"), data = staff ? e.Fields.Where(f => !f.Long && f.Type != "secret").ToDictionary(f => f.Name, f => r.S(f.Name)) : new Dictionary<string, string>() }));
        return null;
    }

    private static async Task<Page?> Calc(Ctx c)
    {
        var e = await c.Store.Def(c.R["entity"]);
        if (!c.Can(e, "create") && !c.Can(e, "edit") && !MaySubmit(c, e)) throw new Forbidden();
        var row = new Row(); var (posted, lines) = await Ui.Read(c, e);
        foreach (var f in e.Fields.Where(f => !f.Computed)) row[f.Name] = c.Store.Normalise(f, posted.Get(f.Name));
        await c.Store.Compute(e, row, lines);
        var o = new Dictionary<string, string>();
        void Add(EntityDef d, Row r, string prefix) { foreach (var f in d.Fields.Where(f => f.Computed && f.Type != "auto")) o[prefix + f.Name] = f.Money ? c.BaseMoney(r.D(f.Name)) : r.S(f.Name); }
        Add(e, row, "");
        foreach (var ch in await c.Store.Children(e))
            if (lines.TryGetValue(ch.Name, out var ls)) for (var i = 0; i < ls.Count; i++) Add(ch, ls[i], $"L.{ch.Name}.#{i}.");
        await c.Json(o);
        return null;
    }
}
