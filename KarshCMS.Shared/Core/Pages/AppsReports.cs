namespace KarshCMS.Core.Pages;

/// <summary>Ready-made reports of every product: registers with totals, and summaries grouped by any field, with dates, CSV and print.</summary>
public static partial class Apps
{
    private static async Task<List<(ReportDef R, int N, ModuleDef M)>> ReportsOf(Ctx c, ModuleDef m)
    {
        var l = new List<(ReportDef, int, ModuleDef)>(); var ents = await c.Site.Entities();
        foreach (var d in ModuleLibrary.WithDependencies(c.Site.Library, [m.Name]).Where(d => !d.Core).Reverse()) for (var i = 0; i < d.Reports.Count; i++) if (ents.GetValueOrDefault(d.Reports[i].Entity) is { } e && c.Can(e, "view")) l.Add((d.Reports[i], i, d));
        return l;
    }
    /// <summary>Every report this person may see, for the web editor: address, title and product.</summary>
    public static async Task<List<(string Path, string Title, string App)>> ReportNames(Ctx c)
    {
        var l = new List<(string, string, string)>(); foreach (var m in (await c.Site.Enabled()).Values.Where(m => !m.Core && !m.Hidden && c.Can("use " + m.Name)).OrderBy(m => m.Title)) foreach (var (r, n, src) in await ReportsOf(c, m)) l.Add(($"{m.Name}/{src.Name}/{n}", c.T(r.Title), c.T(m.Title))); return l;
    }
    /// <summary>A product's report inside a block. People without access to the product don't see it.</summary>
    public static async Task<string> ReportHtml(Ctx c, string path)
    {
        var p = path.Split('/'); if (p.Length != 3) throw new UserError("Choose a report."); var old = c.R; c.R = new() { ["module"] = p[0], ["source"] = p[1], ["id"] = p[2] }; try { return (await Report(c))?.Body ?? ""; } finally { c.R = old; }
    }
    private static async Task<Page?> ReportList(Ctx c)
    {
        var m = await Mod(c); var l = await ReportsOf(c, m); return new Page("Reports", l.Count == 0 ? $"<div class=\"empty\">{H(c.T("No reports here for your role."))}</div>" : Join(l.GroupBy(x => x.M.Title), g => $"<h2 class=\"section\">{H(c.T(g.Key))}</h2><div class=\"links\">{Join(g, x => $"<a href=\"{c.U($"app/{m.Name}/reports/{x.M.Name}/{x.N}")}\"><b>{H(c.T(x.R.Title))}</b><span>{H(c.T(x.R.By != "" ? "Summary" : "List with totals"))}</span></a>")}</div>")) { Crumbs = Crumbs(m) };
    }

    private static async Task<Page?> Report(Ctx c)
    {
        var m = await Mod(c); var src = c.Site.Library.GetValueOrDefault(c.R["source"]) ?? throw new NotFound(); if (!(await c.Site.Enabled()).ContainsKey(src.Name)) throw new NotFound(); var n = (int)c.Id; if (n < 0 || n >= src.Reports.Count) throw new NotFound(); var r = src.Reports[n]; var e = await c.Store.Def(r.Entity); if (!c.Can(e, "view")) throw new Forbidden();
        var args = new Row(); var w = EntityStore.Where(e, r.Where, args, c.Uid); var from = c.Query("from"); var to = c.Query("to"); var date = e.F(e.A("date"))?.Name ?? e.Fields.FirstOrDefault(f => f.Type is "date" or "datetime")?.Name; var parent = e.Parent != "" ? await c.Site.Entity(e.Parent) : null; var pdate = parent == null ? null : parent.F(parent.A("date"))?.Name ?? parent.Fields.FirstOrDefault(f => f.Type is "date" or "datetime")?.Name;
        string Range(string col) { var s = ""; if (from != "") { args["from"] = from; s += $" AND [{col}]>=@from"; } if (to != "") { args["to"] = to + "T99"; s += $" AND [{col}]<=@to"; } return s; }
        if (from != "" || to != "") { if (pdate != null) w += $" AND [parent_id] IN (SELECT [id] FROM {parent!.From} WHERE 1=1{Range(pdate)})"; else if (date != null) w += Range(date); }
        var sums = r.Sum.Select(x => e.F(x)).OfType<FieldDef>().ToList(); var head = new List<string>(); var rows = new List<List<(string Html, string Raw)>>(); string Num(FieldDef f, decimal v) => f.Money ? H(c.BaseMoney(v)) : H(v.ToString("#,0.##", CultureInfo.InvariantCulture)); ChartData? chart = null;
        if (r.By != "")
        {
            var g = e.F(r.By) ?? throw new UserError($"{e.Label} has no field {r.By}."); var time = g.Type is "date" or "datetime"; var key = time ? c.Db.Kind == DbKind.SqlServer ? $"LEFT([{g.Name}],10)" : $"SUBSTR([{g.Name}],1,10)" : $"[{g.Name}]"; var data = await c.Db.Query($"SELECT {key} AS g,COUNT(*) AS n{string.Concat(sums.Select((f, i) => $",SUM([{f.Name}]) AS s{i}"))} FROM {e.From} WHERE {w} GROUP BY {key} ORDER BY {(time ? key : sums.Count > 0 ? $"SUM([{sums[0].Name}]) DESC" : "COUNT(*) DESC")}{c.Db.Limit(2000)}", args);
            foreach (var x in data) x[g.Name] = x.Get("g"); if (g.IsRef) await c.Store.AddRefTitles(new EntityDef { Fields = [g] }, data); string Name(Row x) => g.IsRef ? x.S(g.Name + "__title") is { Length: > 0 } t ? t : c.T("Not set") : g.Type == "bool" ? c.T(x.B("g") ? "Yes" : "No") : x.S("g") == "" ? c.T("Not set") : time && DateTime.TryParse(x.S("g"), CultureInfo.InvariantCulture, out var d) ? d.ToString("d MMM yyyy", Locale.Now) : g.Type is "select" or "status" ? c.T(x.S("g")) : x.S("g");
            head.Add(c.T(g.Label)); head.Add(c.T("Count")); head.AddRange(sums.Select(f => c.T(f.Label))); foreach (var x in data) { var nm = Name(x); rows.Add([(H(nm), nm), (x.S("n"), x.S("n")), .. sums.Select((f, i) => (Num(f, x.D("s" + i)), Val.Str(x.D("s" + i))))]); }
            var top = data.Take(12).ToList(); if (time) top = data.TakeLast(31).ToList(); if (top.Count > 1) chart = new(top.Select(Name).ToList(), [sums.Count > 0 ? sums[0].Label : "Count"], [top.Select(x => sums.Count > 0 ? x.D("s0") : x.D("n")).ToList()], sums.Count > 0 && sums[0].Money);
            if (data.Count > 0) rows.Add([(H(c.T("Total")), c.T("Total")), (data.Sum(x => x.L("n")).ToString(), data.Sum(x => x.L("n")).ToString()), .. sums.Select((f, i) => (Num(f, data.Sum(x => x.D("s" + i))), Val.Str(data.Sum(x => x.D("s" + i)))))]);
        }
        else
        {
            var fs = r.Columns.Select(x => e.F(x)).OfType<FieldDef>().ToList(); if (fs.Count == 0) fs = e.ListFields().ToList(); var data = await c.Db.Query($"SELECT * FROM {e.From} WHERE {w} ORDER BY {(date != null ? $"[{date}]," : "")}[id]{c.Db.Limit(5000)}", args); await c.Store.AddRefTitles(e, data); head = fs.Select(f => c.T(f.Label)).ToList();
            foreach (var x in data) rows.Add(fs.Select((f, i) => (i == 0 && e.Parent == "" ? $"<a href=\"{c.U($"app/{m.Name}/{e.Name}/{x.L("id")}")}\">{Ui.Show(c, f, x, false)}</a>" : Ui.Show(c, f, x, false), f.IsRef ? x.S(f.Name + "__title") : x.S(f.Name))).ToList()); if (sums.Count > 0 && data.Count > 0) rows.Add(fs.Select((f, i) => sums.Contains(f) ? (Num(f, data.Sum(x => x.D(f.Name))), Val.Str(data.Sum(x => x.D(f.Name)))) : i == 0 ? (H(c.T("Total")), c.T("Total")) : ("", "")).ToList());
        }
        if (c.Query("csv") == "1")
        {
            static string Q(string s) { if (s.Length > 0 && (s[0] is '=' or '@' or '+' or '-') && !decimal.TryParse(s, NumberStyles.Any, CultureInfo.InvariantCulture, out _)) s = "'" + s; return "\"" + s.Replace("\"", "\"\"") + "\""; } c.Http.Response.ContentType = "text/csv; charset=utf-8"; c.Http.Response.Headers.ContentDisposition = $"attachment; filename=\"{EntityStore.Slug(r.Title)}.csv\""; await c.Http.Response.WriteAsync("\uFEFF" + string.Join(",", head.Select(Q)) + "\r\n" + string.Concat(rows.Select(x => string.Join(",", x.Select(y => Q(y.Raw))) + "\r\n"))); return null;
        }
        string Quick(string l, DateTime a) => $"<a class=\"btn btn-sm\" href=\"?from={a:yyyy-MM-dd}&amp;to={DateTime.Today:yyyy-MM-dd}\">{H(c.T(l))}</a>"; var today = DateTime.Today; var fy = new DateTime(today.Month >= 4 ? today.Year : today.Year - 1, 4, 1); var filter = date == null && pdate == null ? "" : $"<form class=\"filters\"><label>{H(c.T("From"))} <input type=\"date\" name=\"from\" value=\"{H(from)}\"></label><label>{H(c.T("To"))} <input type=\"date\" name=\"to\" value=\"{H(to)}\"></label><button class=\"btn\">{H(c.T("Show"))}</button>{Quick("Today", today)}{Quick("This month", new DateTime(today.Year, today.Month, 1))}{Quick("This financial year", fy)}<a class=\"btn btn-sm\" href=\"?\">{H(c.T("All time"))}</a></form>";
        var table = Ui.Table(head, rows.Select(x => x.Select(y => y.Html)), c.T("Nothing to report for these dates.")); if (rows.Count > 0 && (r.By != "" || sums.Count > 0)) { var at = table.LastIndexOf("<tr>", StringComparison.Ordinal); if (at > 0) table = table[..at] + "<tr class=\"total\">" + table[(at + 4)..]; }
        return new Page(r.Title, filter + (chart == null ? "" : Ui.Card(c.T(r.Title), Charts.Render(c, "Bar", chart, r.Title))) + table) { Crumbs = [.. Crumbs(m), ("Reports", $"app/{m.Name}/reports")], Actions = $"<a class=\"btn\" href=\"?csv=1&amp;from={Url(from)}&amp;to={Url(to)}\">{H(c.T("Download CSV"))}</a><button class=\"btn\" onclick=\"print()\">{H(c.T("Print"))}</button>" };
    }
}
