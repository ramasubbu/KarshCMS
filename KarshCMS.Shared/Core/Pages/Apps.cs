namespace KarshCMS.Core.Pages;

/// <summary>The working screens every product gets: dashboard, lists, boards, calendars, forms, record pages, print, AI.</summary>
public static partial class Apps
{
    public static void Map()
    {
        Router.Get("app/{module}", null, Dashboard);
        Router.Both("app/{module}/settings", null, Settings);
        Router.Post("app/{module}/ask", null, Ask);
        Router.Both("app/{module}/do/{screen}", null, Screen);
        Router.Both("app/{module}/setup", null, Setup);
        Router.Post("app/{module}/{entity}/{id}/note", null, Note);
        Router.Get("notices", null, Notices);
        Router.Post("app/{module}/{entity}/{id}/make/{n}", null, MakeNext);
        Router.Get("app/{module}/reports", null, ReportList);
        Router.Get("app/{module}/reports/{source}/{id}", null, Report);
        Router.Both("app/{module}/bulk/{entity}", null, Bulk);
        Router.Get("app/{module}/{entity}", null, List);
        Router.Both("app/{module}/{entity}/new", null, Edit);
        Router.Get("app/{module}/{entity}/export", null, Export);
        Router.Both("app/{module}/{entity}/import", null, Import);
        Router.Get("app/{module}/{entity}/{id}", null, View);
        Router.Both("app/{module}/{entity}/{id}/edit", null, Edit);
        Router.Get("app/{module}/{entity}/{id}/print", null, Print);
        Router.Post("app/{module}/{entity}/{id}/delete", null, Delete);
        Router.Post("app/{module}/{entity}/{id}/status", null, SetStatus);
        Router.Post("app/{module}/{entity}/{id}/ai", null, RunAi);
        Router.Both("app/{module}/{entity}/{id}/translate", null, Translate);
        Router.Get("record/{entity}/{id}", null, c => Task.FromResult(c.Redirect($"{Home(c)}/{c.R["id"]}")));
        Router.Get("record/{entity}/{id}/edit", null, c => Task.FromResult(c.Redirect($"{Home(c)}/{c.R["id"]}/edit")));
    }
    private static string Home(Ctx c)
    {
        var n = c.R["entity"]; var m = c.Site.Library.Values.FirstOrDefault(m => m.Entities.Any(e => e.Name == n));
        return $"app/{m?.Name ?? "content"}/{n}";
    }

    private static async Task<ModuleDef> Mod(Ctx c)
    {
        var n = c.R["module"]; if (c.Uid == 0) throw new Forbidden();
        var m = (await c.Site.Enabled()).GetValueOrDefault(n) ?? (n == "content" ? new ModuleDef { Name = "content", Title = "Content", Core = true } : throw new NotFound());
        if (!m.Core && !c.Can("use " + n) && !c.Can("administer " + n)) throw new Forbidden();
        return m;
    }
    private static async Task<(ModuleDef M, EntityDef E, string Base)> Ent(Ctx c)
    {
        var m = await Mod(c); var e = await c.Site.Entity(c.R["entity"]) ?? throw new NotFound();
        return (m, e, $"app/{m.Name}/{e.Name}");
    }
    private static List<(string, string)> Crumbs(ModuleDef m, EntityDef? e = null)
    {
        var l = new List<(string, string)>();
        if (!m.Core) l.Add((m.Title, "app/" + m.Name));
        else if (e?.Name.StartsWith("sys_") == true || e == null) l.Add(("Structure", "admin/structure"));
        else l.Add(("Content", "admin/content"));
        if (e != null) l.Add((e.Plural, $"app/{m.Name}/{e.Name}"));
        return l;
    }

    // ---- dashboard --------------------------------------------------------------------------------
    private static async Task<Page?> Dashboard(Ctx c)
    {
        var m = await Mod(c); if (m.Core) return c.Redirect("admin/content");
        // A product with its own application opens it. The CMS's lists and reports of the same records stay at ?view=records.
        if (m.Home.StartsWith("/apps/") && c.Query("view") != "records") { c.Http.Response.Redirect(m.Home); return null; }
        var sb = new StringBuilder(); var cards = ""; var charts = ""; var recent = "";
        var kpis = m.Kpis.Concat(ModuleLibrary.WithDependencies(c.Site.Library, [m.Name]).Where(x => x.Name != m.Name).Reverse().SelectMany(x => x.Kpis)).Take(8);
        foreach (var k in kpis)
        {
            if (await c.Site.Entity(k.Entity) is not { } e || !c.Can(e, "view")) continue;
            var v = await c.Store.Aggregate(k, c.Uid); var money = k.Field != "" && e.F(k.Field)?.Money == true;
            cards += $"<a class=\"kpi\" href=\"{c.U($"app/{m.Name}/{e.Name}")}{When(k.Where != "", "?where=" + Url(k.Where))}\"><span>{H(c.T(k.Label))}</span><b>{H(money ? c.BaseMoney(v) : v.ToString("#,0.##", CultureInfo.InvariantCulture))}</b></a>";
        }
        sb.Append(await SetupBanner(c, m)); if (cards != "") sb.Append($"<div class=\"kpis\">{cards}</div>");
        var work = await ScreensFor(c, m); if (m.Home != "" && m.Home != "app/" + m.Name) work = [new ScreenDef("Open " + m.Title, "home", new() { ["url"] = m.Home, ["about"] = m.Tagline }), .. work];
        if (work.Count > 0) sb.Append($"<nav class=\"launch\" aria-label=\"{H(c.T("Work"))}\">{Join(work, w => $"<a href=\"{(w["url"].StartsWith("/apps/") ? w["url"] : c.U(w["url"] != "" ? w["url"] : $"app/{m.Name}/do/{w.Slug}"))}\">{Icon(KindIcon(w.Kind))}<span><b>{H(c.T(w.Title))}</b><small>{H(c.T(w["about"]))}</small></span></a>")}</nav>");
        foreach (var td in m.Screens.Where(x => x.Kind == "todo").Take(1)) if (await TodoHtml(c, td, m, 6) is { Length: > 0 } todo) sb.Append($"<h2 class=\"section\">{H(c.T("Needs you now"))}</h2>" + todo);
        foreach (var ch in m.Charts)
        {
            if (await c.Site.Entity(ch.Entity) is not { } e || !c.Can(e, "view")) continue;
            var f = e.F(ch.By); var d = (await c.Store.Group(ch)).Select(x => (Label: c.T(x.Label), x.Value)).ToList(); if (d.All(x => x.Value == 0)) d.Clear();
            var data = new ChartData(d.Select(x => x.Label).ToList(), [ch.Label], [d.Select(x => x.Value).ToList()], ch.Sum != "" && e.F(ch.Sum)?.Money == true);
            charts += Ui.Card(c.T(ch.Label), Charts.Render(c, f?.Type is "date" or "datetime" ? "Column" : f?.Type == "status" ? "Donut" : "Bar", data, ch.Label));
        }
        if (charts != "") sb.Append($"<div class=\"cols\">{charts}</div>");
        foreach (var dash in (await c.Site.SysRows("sys_dashboard")).Where(d => d.S("app") == m.Name)) sb.Append($"<h2 class=\"section\">{H(dash.S("title"))}</h2>" + await Dash.Grid(c, dash.L("id"), false));
        sb.Append(Ui.Card(c.T("Ask about your data"), await Ai.Ready(c.Site, m.Name) ? Blocks.AiBox(c, m.Name, "For example: what needs my attention today?") : $"<p class=\"hint\">{H(c.T("Add an AI key to ask questions about this app's records in plain language."))}{When(c.Can("administer " + m.Name), $" <a href=\"{c.U($"app/{m.Name}/settings")}\">{H(c.T("Open settings"))}</a>")}</p>"));
        foreach (var e in m.Entities.Where(e => e.Parent == "" && !e.Has("hidden") && c.Can(e, "view")).Take(4))
        {
            var (rows, _) = await c.Store.List(e, new ListQuery { Size = 5 }); var st = e.Status;
            recent += Ui.Card(c.T(e.Plural), rows.Count == 0 ? $"<div class=\"empty\">{H(c.T("None yet."))}</div>" : $"<ul class=\"rows\">{Join(rows, r => $"<li><a href=\"{c.U($"app/{m.Name}/{e.Name}/{r.L("id")}")}\">{H(r.S("title"))}</a>{(st != null ? Ui.Badge(c, r.S(st.Name)) : $"<small>{Content.Ago(c, r.L("created"))}</small>")}</li>")}</ul>",
                c.Can(e, "create") ? $"<a class=\"btn btn-sm\" href=\"{c.U($"app/{m.Name}/{e.Name}/new")}\">{H(c.T("Add"))}</a>" : "");
        }
        sb.Append($"<div class=\"cols\">{recent}</div>");
        return new Page(m.Title, sb.ToString()) { Actions = When(c.Can("administer site"), Ui.Button(c, "admin/reports/dashboards/from/" + m.Name, "Make an editable dashboard")) + When(m.Home != "", $"<a class=\"btn btn-primary\" href=\"{c.U(m.Home)}\">{H(c.T("Open"))}</a>") };
    }

    private static string KindIcon(string k) => k switch { "home" => "home", "register" or "marks" or "todo" => "file", "timetable" or "schedule" or "gantt" or "map" => "layout", "flow" or "pipeline" => "box", "desk" or "statement" or "lend" => "cart", "profile" or "match" => "users", "find" => "search", "pivot" or "rank" => "chart", "tool" or "run" => "gear", _ => "file" };

    // ---- lists --------------------------------------------------------------------------------------
    private static ListQuery Q(Ctx c, EntityDef e) => new()
    {
        Search = c.Query("q"), Where = c.Query("where"), Sort = c.Query("sort"), Desc = c.Query("dir") != "asc", Page = (int)Math.Max(1, Val.Lng(c.Query("page"))), Size = 50,
        Filters = c.Http.Request.Query.Where(q => e.F(q.Key) != null || q.Key is "parent_id" or "published").ToDictionary(q => q.Key, q => q.Value.ToString()),
        Owner = c.Can(e, "view") ? null : c.CanOwn(e, "view") ? c.Uid : throw new Forbidden()
    };

    private static async Task<Page?> List(Ctx c)
    {
        var (m, e, b) = await Ent(c); var q = Q(c, e); var view = c.Query("view"); var fs = e.ListFields().ToList(); var st = e.Status;
        var date = e.F(e.A("date")) ?? e.Fields.FirstOrDefault(f => f.Type is "date" or "datetime");
        string Keep(string extra) => H("?" + string.Join("&", c.Http.Request.Query.Where(x => x.Key is not ("page" or "view" or "month" or "sort" or "dir") && x.Value != "").Select(x => Url(x.Key) + "=" + Url(x.Value.ToString())).Append(extra)));
        string Tab(string v, string label) => $"<a href=\"{Keep("view=" + v)}\"{When(view == v, " aria-current=\"true\"")}>{H(c.T(label))}</a>";
        var tabs = $"<div class=\"tabs\">{Tab("", "List")}{When(st != null, Tab("board", "Board"))}{When(date != null, Tab("calendar", "Calendar"))}</div>";
        var filter = $"<form class=\"filters\"><input type=\"hidden\" name=\"view\" value=\"{H(view)}\"><input type=\"search\" name=\"q\" value=\"{H(q.Search)}\" placeholder=\"{H(c.T("Search"))}\" aria-label=\"{H(c.T("Search"))}\">{Join(e.Fields.Where(f => f.Type is "status" or "select").Take(4), f => $"<select name=\"{f.Name}\" aria-label=\"{H(c.T(f.Label))}\"><option value=\"\">{H(c.T(f.Label))}</option>{Ui.Options(f.Options.Select(o => (o, c.T(o))), c.Query(f.Name))}</select>")}<button class=\"btn\">{H(c.T("Show"))}</button>{When(q.Where != "", $"<a class=\"badge\" href=\"?\">{H(q.Where)} ×</a>")}</form>";
        string body;
        if (view == "board" && st != null)
        {
            q.Size = 400; var (rows, _) = await c.Store.List(e, q); var extra = fs.Where(f => f != st && f.Name != e.A("title")).ToList();
            string Mini(Row r) => $"<a class=\"card-mini\" draggable=\"true\" data-id=\"{r.L("id")}\" href=\"{c.U($"{b}/{r.L("id")}")}\"><b>{H(r.S("title"))}</b>{Join(extra.Where(f => r.Has(f.Name)).Take(2), f => $"<small>{Regex.Replace(Ui.Show(c, f, r, false), "</?a[^>]*>", "")}</small>")}</a>";
            string Col(string o) { var l = rows.Where(r => r.S(st.Name) == o).ToList(); return $"<section data-status=\"{H(o)}\"><h3>{H(c.T(o))} <small>{l.Count}</small></h3>{Join(l, Mini)}</section>"; }
            body = $"<div class=\"board\" data-board=\"{c.U(b)}\" data-token=\"{c.Token()}\">{Join(st.Options, Col)}</div>";
        }
        else if (view == "calendar" && date != null) body = await Calendar(c, e, b, q, date, Keep);
        else
        {
            var (rows, total) = await c.Store.List(e, q); var tf = e.F(e.A("title")); var cols = fs.Where(f => f != tf).ToList();
            string Head(string n, string l) => $"<th><a href=\"{Keep($"sort={n}&dir={(c.Query("sort") == n && c.Query("dir") != "asc" ? "asc" : "desc")}")}\">{H(c.T(l))}</a></th>";
            if (rows.Count == 0) body = $"<div class=\"empty\"><p>{H(q.Search != "" || q.Filters.Any(f => f.Value != "") ? c.T("Nothing matches. Clear the filters to see everything.") : c.T("None yet."))}</p>{When(c.Can(e, "create"), $"<a class=\"btn btn-primary\" href=\"{c.U(b + "/new")}\">{H(c.T("Add " + e.Label.ToLowerInvariant()))}</a>")}</div>";
            else body = $"<div class=\"table-wrap\"><table class=\"table stack\"><thead><tr>{Head("title", tf?.Label ?? e.Label)}{Join(cols, f => Head(f.Name, f.Label))}</tr></thead><tbody>{Join(rows, r => $"<tr><td data-l=\"{H(c.T(e.Label))}\"><a href=\"{c.U($"{b}/{r.L("id")}")}\"><b>{H(r.S("title"))}</b></a></td>{Join(cols, f => $"<td data-l=\"{H(c.T(f.Label))}\">{Ui.Show(c, f, r)}</td>")}</tr>")}</tbody></table></div><p class=\"count\">{total} {H(c.T(total == 1 ? e.Label : e.Plural).ToLowerInvariant())}</p>{Ui.Pager(c, total, q.Page, q.Size)}";
        }
        var act = $"<a class=\"btn\" href=\"{c.U(b + "/export")}{Keep("")}\">{H(c.T("Export"))}</a>" + When(c.Can(e, "create"), $"<a class=\"btn\" href=\"{c.U(b + "/import")}\">{H(c.T("Import"))}</a><a class=\"btn btn-primary\" href=\"{c.U(b + "/new")}\">{Icon("plus")} {H(c.T("Add " + e.Label.ToLowerInvariant()))}</a>");
        return new Page(e.Plural, tabs + filter + body) { Actions = act, Crumbs = Crumbs(m).Take(1).ToList() };
    }

    private static async Task<string> Calendar(Ctx c, EntityDef e, string b, ListQuery q, FieldDef date, Func<string, string> keep)
    {
        var mo = DateTime.TryParse(c.Query("month") + "-01", out var pm) ? pm : new DateTime(DateTime.Today.Year, DateTime.Today.Month, 1);
        q.Size = 1000; q.Filters[date.Name] = $"{mo:yyyy-MM-dd}..{mo.AddMonths(1).AddDays(-1):yyyy-MM-dd}"; var (rows, _) = await c.Store.List(e, q);
        var by = rows.ToLookup(r => r.S(date.Name) is { Length: >= 10 } s ? s[..10] : "");
        var sb = new StringBuilder($"<div class=\"cal-head\"><a class=\"btn btn-sm\" href=\"{keep($"view=calendar&month={mo.AddMonths(-1):yyyy-MM}")}\">←</a><b>{mo:MMMM yyyy}</b><a class=\"btn btn-sm\" href=\"{keep($"view=calendar&month={mo.AddMonths(1):yyyy-MM}")}\">→</a></div><div class=\"cal\">");
        foreach (var dn in new[] { "Mon", "Tue", "Wed", "Thu", "Fri", "Sat", "Sun" }) sb.Append($"<h4>{H(c.T(dn))}</h4>");
        string Item(Row r) => $"<a href=\"{c.U($"{b}/{r.L("id")}")}\">{(date.Type == "datetime" && r.S(date.Name).Length > 15 ? r.S(date.Name)[11..16] + " " : "")}{H(r.S("title"))}</a>";
        for (var d = mo.AddDays(-(((int)mo.DayOfWeek + 6) % 7)); d < mo.AddMonths(1) || d.DayOfWeek != DayOfWeek.Monday; d = d.AddDays(1))
            sb.Append($"<div class=\"day{When(d.Month != mo.Month, " off")}{When(d == DateTime.Today, " today")}\"><span>{d.Day}</span>{Join(by[d.ToString("yyyy-MM-dd")].OrderBy(r => r.S(date.Name)), Item)}</div>");
        return sb + "</div>";
    }

    // ---- editing --------------------------------------------------------------------------------------
    private static object? Default(FieldDef f, long uid) => f.A("default") switch { "today" => DateTime.Today.ToString("yyyy-MM-dd"), "now" => DateTime.Now.ToString(f.Type == "time" ? "HH:mm" : "yyyy-MM-ddTHH:mm"), "me" => uid, var d => d };

    private static async Task<Page?> Edit(Ctx c)
    {
        var (m, e, b) = await Ent(c); var isNew = !c.R.ContainsKey("id");
        if (!c.Can(e, isNew ? "create" : "edit") && !(!isNew && c.CanOwn(e, "edit") && await c.Store.Owns(e, c.Id, c.Uid))) throw new Forbidden();
        var err = ""; Row row; Dictionary<string, List<Row>> lines = [];
        if (c.IsPost)
        {
            (row, lines) = await Ui.Read(c, e);
            try
            {
                if (isNew && e.Parent != "" && c.F("_parent") != "") row["parent_id"] = Val.Lng(c.F("_parent"));
                var id = await c.Store.Save(e.Name, row, isNew ? 0 : c.Id, lines, c.Uid);
                if (isNew && c.F("_from") != "") await Finished(c, e, id);
                c.Msg(c.T(isNew ? $"{e.Label} added." : "Saved."));
                return c.Back(e.Name.StartsWith("sys_") ? b : $"{b}/{id}");
            }
            catch (UserError x) { err = $"<div class=\"msg msg-error\" role=\"alert\">{H(c.T(x.Message))}</div>"; if (!isNew) row["id"] = c.Id; }
        }
        else if (isNew)
        {
            row = new Row();
            foreach (var f in e.Fields) row[f.Name] = c.Query(f.Name) is { Length: > 0 } v ? v : Default(f, c.Uid);
        }
        else
        {
            row = await c.Store.Load(e.Name, c.Id) ?? throw new NotFound();
            foreach (var ch in await c.Store.Children(e)) lines[ch.Name] = await c.Store.Lines(ch.Name, c.Id);
        }
        return await EditForm(c, m, e, b, row, lines, isNew, err, c.IsPost ? c.F("_from") : "");
    }

    private static async Task<Page?> EditForm(Ctx c, ModuleDef m, EntityDef e, string b, Row row, Dictionary<string, List<Row>> lines, bool isNew, string err, string made)
    {
        await c.Store.AddRefTitles(e, [row]);
        var sb = new StringBuilder(err + When(made != "", Ui.Hidden("_from", made)) + Ui.Hidden("_back", c.IsPost ? c.F("_back") : c.Query("back")) + When(c.Query("parent_id") != "", Ui.Hidden("_parent", c.Query("parent_id"))) + "<div class=\"fields\">" + Join(e.Fields.Where(f => !f.Has("hidden")), f => Content.FieldHtml(c, f, row)) + "</div>");
        foreach (var ch in await c.Store.Children(e)) sb.Append(await LineEditor(c, ch, lines.GetValueOrDefault(ch.Name) ?? []));
        if (e.Public) sb.Append($"<details class=\"more\"><summary>{H(c.T("Publishing"))}</summary><div class=\"fields\">{Ui.Check(c, "published", "Published", !row.ContainsKey("published") || row.B("published"))}{Ui.Text(c, "alias", "Web address", row.S("alias"), "Filled in for you if left empty.")}</div></details>");
        var form = Ui.Form(c, sb.ToString(), "Save", isNew ? c.U(b + "/new") : "", $"<a class=\"btn\" href=\"{c.U(isNew ? b : $"{b}/{c.Id}")}\">{H(c.T("Cancel"))}</a>", true).Replace("class=\"form\"", $"class=\"form\" data-entity=\"{e.Name}\"");
        return new Page(isNew ? "Add " + e.Label.ToLowerInvariant() : row.S("title") is { Length: > 0 } t ? t : e.Label, Help(e.Name) + form) { Crumbs = Crumbs(m, e) };
    }

    private static string Help(string e) => e switch
    {
        "sys_rule" => "<details class=\"more\"><summary>What rules can do</summary><p>Conditions: <code>created()</code>, <code>becomes('status','Paid')</code>, <code>changed('total') and total &gt; 5000</code>.</p><p>Actions, one per line:</p><pre>set status = 'Open'\nadd product.stock -qty\ncreate crm_task name = 'Call ' + customer.title, due = adddays(today(), 1)\nmail customer.email \"Order {title}\" \"We have received your order.\"\nrequire qty > 0 \"Enter a quantity.\"</pre></details>",
        "sys_api" => "<details class=\"more\"><summary>How display templates work</summary><p><code>items</code> is the list found at the path you give. Print a value with double braces and loop with for:</p><pre>&lt;ul&gt;{% for i in items %}\n  &lt;li&gt;{{ i.name }}: {{ i.price }}&lt;/li&gt;\n{% endfor %}&lt;/ul&gt;</pre><p>After saving, show it on a page with a block of the kind API data.</p></details>",
        _ => ""
    };

    private static async Task<string> LineEditor(Ctx c, EntityDef ch, List<Row> rows)
    {
        await c.Store.AddRefTitles(ch, rows); var fs = ch.Fields.Where(f => !f.Has("hidden")).ToList();
        string Line(Row r, string i) => $"<tr>{Join(fs, f => $"<td data-l=\"{H(c.T(f.Label))}\">{Ui.Control(c, f, r, $"L.{ch.Name}.{i}.")}</td>")}<td>{When(r.L("id") > 0, Ui.Hidden($"L.{ch.Name}.{i}.id", r.L("id")))}<button type=\"button\" class=\"icon-btn\" data-remove aria-label=\"{H(c.T("Remove"))}\">{Icon("x")}</button></td></tr>";
        var blank = new Row(); foreach (var f in fs) blank[f.Name] = Default(f, c.Uid);
        return $"<fieldset class=\"lines\" data-lines=\"{ch.Name}\"><legend>{H(c.T(ch.Plural))}</legend>{Ui.Hidden("_lines." + ch.Name, 1)}<div class=\"table-wrap\"><table class=\"table stack\"><thead><tr>{Join(fs, f => $"<th>{H(c.T(f.Label))}</th>")}<th></th></tr></thead><tbody>{Join(rows.Select((r, i) => (r, i)), x => Line(x.r, x.i.ToString()))}</tbody></table></div><template>{Line(blank, "__i__")}</template><button type=\"button\" class=\"btn btn-sm\" data-add>{Icon("plus")} {H(c.T("Add " + ch.Label.ToLowerInvariant()))}</button></fieldset>";
    }

    // ---- one record ------------------------------------------------------------------------------------
    private static async Task<List<AiDef>> AiFor(Ctx c, EntityDef e) => (await c.Site.Enabled()).Values.SelectMany(x => x.Ai).Where(a => a.Entity == e.Name).Append(new AiDef("Summarise", e.Name, "Summarise this record in a few plain sentences and point out anything that needs attention.")).ToList();

    private static async Task<Page?> View(Ctx c)
    {
        var (m, e, b) = await Ent(c);
        if (!c.Can(e, "view") && !(c.CanOwn(e, "view") && await c.Store.Owns(e, c.Id, c.Uid))) throw new Forbidden();
        var r = await c.Store.Load(e.Name, c.Id) ?? throw new NotFound(); await c.Store.AddRefTitles(e, [r]);
        var sb = new StringBuilder(); var canEdit = c.Can(e, "edit");
        if (e.Status is { } st)
            sb.Append($"<div class=\"steps\">{Join(st.Options, o => $"<form method=\"post\" action=\"{c.U($"{b}/{c.Id}/status")}\"><input type=\"hidden\" name=\"_token\" value=\"{c.Token()}\"><input type=\"hidden\" name=\"status\" value=\"{H(o)}\"><button{When(!canEdit || r.S(st.Name) == o, " disabled")}{When(r.S(st.Name) == o, " aria-current=\"step\"")}>{H(c.T(o))}</button></form>")}</div>");
        sb.Append(Ui.Card(c.T("Details"), $"<dl class=\"facts\">{Join(e.Fields.Where(f => !f.Has("hidden") && (r.Has(f.Name) || f.Type == "bool")), f => $"<div class=\"{When(f.Long, "wide")}\"><dt>{H(c.T(f.Label))}</dt><dd>{Ui.Show(c, f, r)}</dd></div>")}</dl>"));
        foreach (var ch in await c.Store.Children(e))
        {
            var ls = await c.Store.Lines(ch.Name, c.Id); await c.Store.AddRefTitles(ch, ls); var fs = ch.Fields.Where(f => !f.Has("hidden")).ToList();
            sb.Append(Ui.Card(c.T(ch.Plural), Ui.Table(fs.Select(f => c.T(f.Label)), ls.Select(l => fs.Select(f => Ui.Show(c, f, l))), c.T("None yet."))));
        }
        if (await Ai.Ready(c.Site, m.Name))
            sb.Append(Ui.Card(c.T("AI help"), $"<div class=\"ai-actions\" data-ai-actions=\"{c.U($"{b}/{c.Id}/ai")}\" data-token=\"{c.Token()}\">{Join((await AiFor(c, e)).Select((a, i) => (a, i)), x => $"<button class=\"btn btn-sm\" data-n=\"{x.i}\">{Icon("spark")} {H(c.T(x.a.Label))}</button>")}<div class=\"ai-log\" aria-live=\"polite\"></div></div>"));
        sb.Append(await Connect.Staff(c, m, e, r));
        // Everything that points at this record: a patient's visits, a customer's invoices, a student's fees.
        var empties = "";
        foreach (var o in (await c.Site.Entities()).Values.Where(o => o.Parent == "" && !o.Has("hidden") && !o.Name.StartsWith("sys_") && c.Can(o, "view")))
            foreach (var f in o.Fields.Where(f => f.Type == "ref" && f.Arg == e.Name))
            {
                var (rows, total) = await c.Store.List(o, new ListQuery { Filters = { [f.Name] = c.Id.ToString() }, Size = 8 });
                var add = c.Can(o, "create") ? $"<a class=\"btn btn-sm\" href=\"{c.U($"app/{m.Name}/{o.Name}/new")}?{f.Name}={c.Id}&amp;back={Url(c.U($"{b}/{c.Id}"))}\">{Icon("plus")} {H(c.T(total == 0 ? o.Label : "Add"))}</a>" : "";
                if (total == 0) { if (o.Module == e.Module || o.Module == m.Name) empties += add; continue; }
                var fs = o.ListFields().Where(x => x != f && x.Name != o.A("title")).Take(5).ToList();
                sb.Append(Ui.Card($"{c.T(o.Plural)} ({total})", Ui.Table(fs.Select(x => c.T(x.Label)).Prepend(""), rows.Select(x => fs.Select(y => Ui.Show(c, y, x)).Prepend($"<a href=\"{c.U($"app/{m.Name}/{o.Name}/{x.L("id")}")}\">{H(x.S("title"))}</a>")), ""), add));
            }
        if (empties != "") sb.Append($"<div class=\"related-empty\"><span>{H(c.T("Add to this record"))}</span>{empties}</div>");
        sb.Append(await Trail.Card(c, e, c.Id, $"{b}/{c.Id}")); if ((await c.Site.Enabled()).GetValueOrDefault(e.Module)?.Features.Contains("clinical") == true) await Trail.Add(c.Site, e.Name, c.Id, c.Uid, "view", "Opened");
        var act = await ActionButtons(c, m, e, r, "btn") + When(Shop.CanPay(e, r), $"<a class=\"btn\" href=\"{c.U($"pay/{e.Name}/{c.Id}")}\">{H(c.T("Take payment"))}</a>") + $"<a class=\"btn\" href=\"{c.U($"{b}/{c.Id}/print")}\" target=\"_blank\">{H(c.T("Print"))}</a>"
            + When(e.Public && canEdit, $"<a class=\"btn\" href=\"{c.U($"{b}/{c.Id}/translate")}\">{H(c.T("Translate"))}</a>") + When(c.Can(e, "delete"), Ui.Button(c, $"{b}/{c.Id}/delete", "Delete", "btn btn-danger", $"Delete this {e.Label.ToLowerInvariant()}? This can't be undone.")) + When(canEdit, $"<a class=\"btn btn-primary\" href=\"{c.U($"{b}/{c.Id}/edit")}\">{H(c.T("Edit"))}</a>");
        return new Page(r.S("title"), sb.ToString()) { Actions = act, Crumbs = Crumbs(m, e) };
    }

    private static async Task<Page?> Print(Ctx c)
    {
        var (m, e, _) = await Ent(c); if (!c.Can(e, "view")) throw new Forbidden();
        var r = await c.Store.Load(e.Name, c.Id) ?? throw new NotFound(); await c.Store.AddRefTitles(e, [r]);
        var totals = e.Fields.Where(f => f.Money && f.Computed || f.Name is "discount" or "paid").ToList();
        var sb = new StringBuilder($"<dl class=\"facts\">{Join(e.Fields.Where(f => !totals.Contains(f) && !f.Has("hidden") && !f.Has("private") && f.Type != "secret" && r.Has(f.Name)), f => $"<div><dt>{H(c.T(f.Label))}</dt><dd>{Ui.Show(c, f, r, false)}</dd></div>")}</dl>");
        foreach (var ch in await c.Store.Children(e))
        {
            var ls = await c.Store.Lines(ch.Name, c.Id); await c.Store.AddRefTitles(ch, ls); var fs = ch.Fields.Where(f => !f.Has("hidden") && !f.Has("private")).ToList();
            if (ls.Count > 0) sb.Append(Ui.Table(fs.Select(f => c.T(f.Label)), ls.Select(l => fs.Select(f => Ui.Show(c, f, l, false))), ""));
        }
        if (totals.Count > 0) sb.Append($"<table class=\"totals\">{Join(totals.Where(f => r.D(f.Name) != 0), f => $"<tr><th>{H(c.T(f.Label))}</th><td>{H(c.BaseMoney(r.D(f.Name)))}</td></tr>")}</table>");
        var gst = await c.Site.Setting("gstin", m.Name); var addr = await c.Site.Var("site_address");
        return new Page("", $"<!DOCTYPE html><html lang=\"{c.Lang}\"><head><meta charset=\"utf-8\"><title>{H(e.Label)} {H(r.S("title"))}</title><link rel=\"stylesheet\" href=\"/theme/_core/karsh.css\"></head><body class=\"print\"><header><div><b>{H(await c.Site.Var("site_name"))}</b><p>{H(addr).Replace("\n", "<br>")}{When(gst != "", $"<br>GSTIN {H(gst)}")}</p></div><h1>{H(c.T(e.A("printtitle", e.Label)))}<small>{H(r.S("title"))}</small></h1></header>{sb}<button class=\"btn no-print\" onclick=\"print()\">{H(c.T("Print"))}</button></body></html>") { Bare = true };
    }

    private static async Task<Page?> Delete(Ctx c)
    {
        var (_, e, b) = await Ent(c); if (!c.Can(e, "delete")) throw new Forbidden();
        await c.Store.Delete(e.Name, c.Id, c.Uid); c.Msg(c.T($"{e.Label} deleted.")); return c.Redirect(b);
    }

    private static async Task<Page?> SetStatus(Ctx c)
    {
        var (_, e, b) = await Ent(c); if (!c.Can(e, "edit")) throw new Forbidden();
        if (e.Status is not { } st || !st.Options.Contains(c.F("status"))) throw new UserError("That status isn't available.");
        await c.Store.Save(e.Name, new Row { [st.Name] = c.F("status") }, c.Id, null, c.Uid);
        if (c.Http.Request.Headers.ContainsKey("X-Token")) { await c.Json(new { ok = true }); return null; }
        c.Msg(c.T("Saved.")); return c.Redirect($"{b}/{c.Id}");
    }
}
