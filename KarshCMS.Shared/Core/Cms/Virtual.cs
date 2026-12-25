namespace KarshCMS.Core.Cms;

/// <summary>Read-only record types over content, people, comments and form answers, so charts and reports can use them.</summary>
public static class Virtual
{
    private static EntityDef Make(string name, string label, string plural, string perm, string sql, params (string Name, string Type, string Label, string Arg)[] fields) => new()
    { Name = name, Module = "site", Label = label, Plural = plural, Sql = sql, Attr = new(StringComparer.OrdinalIgnoreCase) { ["hidden"] = "1", ["perm"] = perm }, Fields = fields.Select(f => new FieldDef { Name = f.Name, Type = f.Type, Label = f.Label, Arg = f.Arg }).ToList() };
    private const string Base = "{0}.[id] AS [id],{1} AS [title],{2} AS [published],{3} AS [uid],'' AS [lang],'' AS [alias],0 AS [parent_id],{0}.[created] AS [created],{4} AS [changed]";
    private static string B(string t, string title, string pub, string uid, string changed) => string.Format(CultureInfo.InvariantCulture, Base.Replace("{0}", t), t, title, pub, uid, changed);

    public static async Task<List<EntityDef>> Entities(Site s)
    {
        var l = new List<EntityDef>(); var comment = await s.On("comment"); var types = string.Join("|", (await Nodes.Types(s)).Keys);
        l.Add(Make("site_content", "Content", "Site content", "access content overview", $"SELECT {B("n", "n.[title]", "n.[status]", "n.[uid]", "n.[changed]")},n.[type] AS [type],n.[promote] AS [promote],n.[uid] AS [author],{(comment ? "(SELECT COUNT(*) FROM {comment} k WHERE k.[nid]=n.[id])" : "0")} AS [comments]{When(await s.On("statistics"), ",(SELECT MAX(v.[totalcount]) FROM {node_counter} v WHERE v.[nid]=n.[id]) AS [views]")} FROM {{node}} n",
            [("type", "select", "Content type", types), ("promote", "bool", "On the front page", ""), ("author", "user", "Author", ""), ("comments", "int", "Comments", ""), .. await s.On("statistics") ? new[] { ("views", "int", "Views", "") } : []]));
        l.Add(Make("site_people", "User", "People", "administer users", $"SELECT {B("u", "u.[name]", "u.[active]", "u.[id]", "u.[created]")},u.[active] AS [active] FROM {{users}} u", ("active", "bool", "Active", "")));
        if (comment) l.Add(Make("site_comments", "Comment", "Comments on content", "administer comments", $"SELECT {B("k", "k.[subject]", "k.[status]", "k.[uid]", "k.[changed]")},k.[status] AS [approved] FROM {{comment}} k", ("approved", "bool", "Approved", "")));
        if (await s.On("webform"))
            foreach (var f in await s.Db.Query("SELECT [id],[name],[title] FROM {webform} ORDER BY [title]"))
            {
                var cols = new StringBuilder(); var fs = new List<(string, string, string, string)>(); var text = s.Db.Kind switch { DbKind.MySql => "CHAR(255)", DbKind.SqlServer => "NVARCHAR(255)", _ => "VARCHAR(255)" };
                foreach (var e in (await Forms.Elements(s, f.L("id"))).Where(e => Forms.Types.GetValueOrDefault(e.Type).Answer && e.Type is not ("signature" or "password" or "file" or "grid") && !EntityDef.Reserved.Contains(e.Key)).Take(40))
                {
                    var num = e.Type is "number" or "range" or "rating" or "calc"; var val = $"(SELECT MIN(CAST(d.[data] AS {text})) FROM {{webform_submitted_data}} d WHERE d.[submission]=s.[id] AND d.[component]={e.Id})";
                    cols.Append($",{(num ? $"CAST(NULLIF({val},'') AS DECIMAL(18,4))" : val)} AS [{e.Key}]"); fs.Add((e.Key, num ? "decimal" : e.Type == "date" ? "date" : e.Type == "datetime" ? "datetime" : "text", e.Label, ""));
                }
                l.Add(Make("answers_" + f.S("name"), "Answer", $"Form answers: {f.S("title")}", "access form results", $"SELECT {B("s", $"'#'", "1", "s.[uid]", "s.[created]")}{cols} FROM {{webform_submissions}} s WHERE s.[form_id]={f.L("id")}", [.. fs]));
            }
        return l;
    }
}

/// <summary>Blocks that list what is on the site.</summary>
public static class SiteBlocks
{
    public static async Task<string> Render(Ctx c, string kind, string cfg)
    {
        var n = (int)Math.Clamp(Val.Lng(cfg == "" ? "5" : cfg), 1, 50); async Task<string> Ul(string sql, Func<Row, Task<string>> f, object? a = null) { var sb = new StringBuilder(); foreach (var r in await c.Db.Query(sql + c.Db.Limit(n), a)) sb.Append($"<li>{await f(r)}</li>"); return sb.Length == 0 ? "" : $"<ul class=\"plain\">{sb}</ul>"; }
        async Task<string> NodeLink(Row r) => $"<a href=\"{await Paths.Url(c, "node/" + r.L("id"))}\">{H(r.S("title"))}</a>"; var see = c.Can("access content");
        switch (kind)
        {
            case "Recent content": return see ? await Ul("SELECT [id],[title] FROM {node} n WHERE n.[status]=1" + await Nodes.Shown(c.Site) + Nodes.Only(c) + " ORDER BY n.[created] DESC", NodeLink) : ""; case "Recent blog posts": return see && await c.Site.On("blog") ? await Ul("SELECT [id],[title] FROM {node} n WHERE [status]=1 AND [type]='blog'" + Nodes.Only(c) + " ORDER BY [created] DESC", NodeLink) : ""; case "Active forum topics": return see && await c.Site.On("forum") ? await Ul("SELECT [id],[title] FROM {node} WHERE [status]=1 AND [type]='forum' ORDER BY [changed] DESC", NodeLink) : "";
            case "Popular content": return see && await c.Site.On("statistics") ? await Ul("SELECT n.[id],n.[title] FROM {node} n JOIN {node_counter} k ON k.[nid]=n.[id] WHERE n.[status]=1" + await Nodes.Shown(c.Site) + Nodes.Only(c) + " ORDER BY k.[totalcount] DESC", NodeLink) : ""; case "Recent comments": return await c.Site.On("comment") && c.Can("access comments") ? await Ul("SELECT k.[id],k.[subject],k.[created] FROM {comment} k JOIN {node} n ON n.[id]=k.[nid] WHERE k.[status]=1 AND n.[status]=1 ORDER BY k.[id] DESC", r => Task.FromResult($"<a href=\"{c.U("comment/" + r.L("id"))}\">{H(r.S("subject"))}</a> <small>{Content.Ago(c, r.L("created"))}</small>")) : "";
            case "Who's new": return await Ul("SELECT [id],[name] FROM {users} WHERE [active]=1 ORDER BY [id] DESC", r => NodeView.Who(c, r.L("id"), r.S("name"))); case "Who's online": c.NoCache = true; return $"<p>{Val.Lng(await c.Db.Scalar("SELECT COUNT(*) FROM {users} WHERE [access]>@t", new { t = Site.Now - 900 }))} {H(c.T("users online"))}</p>" + await Ul("SELECT [id],[name] FROM {users} WHERE [access]>@t ORDER BY [access] DESC", r => NodeView.Who(c, r.L("id"), r.S("name")), new { t = Site.Now - 900 });
            case "Latest news": return await c.Site.On("aggregator") && c.Can("access news feeds") ? await Ul("SELECT [title],[link] FROM {aggregator_item} ORDER BY [created] DESC", r => Task.FromResult($"<a href=\"{H(r.S("link"))}\" rel=\"noopener\">{H(r.S("title"))}</a>")) : ""; case "Book navigation": return await c.Site.On("book") && c.Path.StartsWith("node/") && c.Id > 0 ? await Extras.BookNav(c, c.Id) : "";
            case "Most recent poll": return see && await c.Site.On("poll") && await c.Db.One($"SELECT [id] FROM {{node}} WHERE [type]='poll' AND [status]=1 ORDER BY [created] DESC{c.Db.Limit(1)}") is { } p && await Nodes.Load(c.Site, p.L("id")) is { } poll ? $"<p><b>{H(poll.Title)}</b></p>" + await Extras.PollBox(c, poll) : "";
            case "Terms": { var sb = new StringBuilder(); foreach (var t in await Taxonomy.Tree(c.Site, cfg)) sb.Append($"<li style=\"--depth:{t.Depth}\" class=\"indent\"><a href=\"{await Paths.Url(c, "taxonomy/term/" + t.R.L("id"))}\">{H(c.Say("term", t.R.L("id"), "name", t.R.S("name")))}</a></li>"); return sb.Length == 0 ? "" : $"<ul class=\"plain\">{sb}</ul>"; }
            default: return "";
        }
    }
}

/// <summary>REST API for content: /api/v1/node.</summary>
public static class NodeApi
{
    public static void Map()
    {
        Router.Get("api/v1/node", "access content", List); Router.Get("api/v1/node/{id}", null, async c => { var n = await Nodes.Load(c.Site, c.Id); if (n == null || !Nodes.CanView(c, n)) throw new NotFound(); await c.Json(await Out(c, n)); return null; }); Router.Post("api/v1/node", null, c => Write(c, null)); Router.Add("PUT", "api/v1/node/{id}", null, async c => await Write(c, await Workflows.Working(c.Site, await Nodes.Load(c.Site, c.Id) ?? throw new NotFound())));
        Router.Add("DELETE", "api/v1/node/{id}", null, async c => { var n = await Nodes.Load(c.Site, c.Id) ?? throw new NotFound(); if (!Nodes.CanDelete(c, n)) throw new Forbidden(); await Nodes.Delete(c.Site, n.Id, c.Uid); await c.Json(new { ok = true }); return null; });
    }
    private static async Task<object> Out(Ctx c, Node n) => new { id = n.Id, type = n.Type, title = n.Title, status = n.Status, author = n.Author, language = n.Lang, created = n.Created, changed = n.Changed, promote = n.Promote, sticky = n.Sticky, url = c.BaseUrl + await Paths.Url(c, "node/" + n.Id), fields = n.F.ToDictionary(f => f.Key, f => f.Value.Select(r => r.ToDictionary(x => x.Key, x => Val.Str(x.Value)))) };
    private static async Task<Page?> List(Ctx c)
    {
        var w = Nodes.Listable(c); var a = new Row(); if (c.Query("type") is { Length: > 0 } t) { a["t"] = t; w += " AND n.[type]=@t"; } if (c.Query("q") is { Length: > 0 } q) { a["q"] = "%" + q.ToLowerInvariant() + "%"; w += " AND LOWER(n.[title]) LIKE @q"; } var size = (int)Math.Clamp(Val.Lng(c.Query("size") == "" ? "20" : c.Query("size")), 1, 100); var page = (int)Math.Max(1, Val.Lng(c.Query("page")));
        var items = new List<object>(); foreach (var n in await Nodes.Many(c.Site, w, a, "n.[changed] DESC", size, page)) items.Add(await Out(c, n)); await c.Json(new { total = await Nodes.Count(c.Site, w, a), page, items }); return null;
    }
    private static async Task<Page?> Write(Ctx c, Node? n)
    {
        if (c.Uid == 0) throw new Forbidden(); var j = await c.Body() as JsonObject ?? throw new UserError("Send a JSON object."); var isNew = n == null; string S(string k) => j[k]?.ToString() ?? "";
        if (n == null) { var t = (await Nodes.Types(c.Site)).GetValueOrDefault(S("type")) ?? throw new UserError("Unknown content type."); if (!Nodes.CanCreate(c, t.Type)) throw new Forbidden(); n = new Node { Type = t.Type, Uid = c.Uid, Author = c.User.Name, Status = t.On("status", true), Promote = t.On("promote"), Comment = (int)Val.Lng(t.Set("comment", "0")) }; } else if (!Nodes.CanEdit(c, n)) throw new Forbidden();
        if (S("title") != "") n.Title = S("title"); if (c.Can("administer nodes")) { if (j.ContainsKey("status")) n.Status = Val.Bool(S("status")); if (j.ContainsKey("promote")) n.Promote = Val.Bool(S("promote")); if (j.ContainsKey("sticky")) n.Sticky = Val.Bool(S("sticky")); }
        foreach (var i in await Fields.Of(c.Site, "node", n.Type))
        {
            if (j["fields"] is not JsonObject fs || !fs.TryGetPropertyValue(i.Field.Name, out var v)) continue; var cols = Fields.Columns(i.Field); var rows = new List<Row>(); foreach (var x in v is JsonArray arr ? arr.ToList() : [v]) { if (x == null) continue; var r = new Row(); if (x is JsonObject o) { foreach (var col in cols) if (o[col] is { } cv) r[col] = cv.ToString(); } else r[cols[0]] = x.ToString(); if (cols.Contains("format") && !await Filters.CanUse(c, r.S("format"))) r["format"] = await Filters.Fallback(c.Site); if (i.Field.Type == "taxonomy_term_reference" && !long.TryParse(r.S("tid"), out _)) r["tid"] = await Taxonomy.FindOrMake(c.Site, i.Field.Set("vocabulary"), r.S("tid")); rows.Add(r); }
            if (i.D.Required && rows.Count == 0) throw new UserError($"{i.D.Label} field is required."); n.F[i.Field.Name] = i.Field.Cardinality > 0 ? rows.Take(i.Field.Cardinality).ToList() : rows;
        }
        await Nodes.Save(c.Site, n, c.Uid); await Paths.Auto(c.Site, n, (await Nodes.Types(c.Site)).GetValueOrDefault(n.Type)?.Set("url_pattern") ?? ""); await c.Json(await Out(c, n), isNew ? 201 : 200); return null;
    }
}
