namespace KarshCMS.Core.Engine;

public sealed record ChartData(List<string> Labels, List<string> Series, List<List<decimal>> Values, bool Money = false, decimal Target = 0, List<(decimal X, decimal Y, string Label)>? Points = null, string XName = "", string YName = "");

/// <summary>Server-rendered SVG charts. Colours come from fixed CSS slots so a series keeps its colour in light and dark.</summary>
public static class Charts
{
    public static readonly string[] Kinds = ["Number", "Column", "Grouped column", "Stacked column", "Bar", "Line", "Area", "Pie", "Donut", "Gauge", "Funnel", "Scatter", "Heatmap", "Table"];
    private const int H0 = 250;
    [ThreadStatic] private static int W; // drawing width, chosen per chart so text stays readable; rendering never leaves the thread
    private static string N(double v) => v.ToString("0.##", CultureInfo.InvariantCulture);
    private static string Slot(int i) => $"var(--s{Math.Min(i, 7) + 1})";

    public static string Render(Ctx c, string kind, ChartData d, string title, long width = 6)
    {
        W = width switch { <= 3 => 300, <= 4 => 360, <= 6 => 480, <= 8 => 640, _ => 900 };
        string Fmt(decimal v) => d.Money ? c.BaseMoney(v) : v.ToString("#,0.##", CultureInfo.InvariantCulture);
        if (d.Points != null ? d.Points.Count == 0 : d.Labels.Count == 0) return $"<div class=\"empty\">{H(c.T("No data matches this yet."))}</div>";
        if (d.Series.Count > 8) d = Fold(d);
        var total = d.Values.Sum(s => s.Sum());
        var first = d.Values.Count > 0 ? d.Values[0] : [];
        var body = kind switch
        {
            "Number" => $"<div class=\"hero-number\">{H(Fmt(total))}{When(d.Target > 0, $"<small>{H(Fmt(Math.Round(total / Math.Max(d.Target, 0.0001m) * 100, 1)))}% {H(c.T("of target"))} {H(Fmt(d.Target))}</small>")}</div>",
            "Table" => Table(c, d, Fmt, false),
            "Bar" => Bars(d, Fmt),
            "Funnel" => Funnel(d, Fmt),
            "Pie" => Pie(d, Fmt, 0),
            "Donut" => Pie(d, Fmt, 0.62),
            "Gauge" => Gauge(total, d.Target > 0 ? d.Target : Math.Max(total, 1), Fmt),
            "Scatter" => Scatter(d, Fmt),
            "Heatmap" => Heat(d, Fmt),
            "Line" or "Area" => Lines(d, Fmt, kind == "Area"),
            _ => Columns(d, Fmt, kind == "Stacked column")
        };
        if (kind is "Number" or "Table") return body;
        var legend = d.Points == null && d.Series.Count > 1 && kind is not ("Heatmap" or "Pie" or "Donut" or "Bar" or "Funnel")
            ? "<div class=\"legend\">" + Join(d.Series.Select((s, i) => (s, i)), x => $"<span><i style=\"background:{Slot(x.i)}\"></i>{H(x.s)}</span>") + "</div>" : "";
        return $"<figure class=\"chart\" aria-label=\"{H(title)}\">{legend}{body}<details><summary>{H(c.T("Show as table"))}</summary>{Table(c, d, Fmt, true)}</details></figure>";
    }

    private static ChartData Fold(ChartData d) => d with
    {
        Series = [.. d.Series.Take(7), "Other"],
        Values = [.. d.Values.Take(7), Enumerable.Range(0, d.Labels.Count).Select(i => d.Values.Skip(7).Sum(v => v[i])).ToList()]
    };

    private static double Nice(double max)
    {
        if (max <= 0) return 1;
        var p = Math.Pow(10, Math.Floor(Math.Log10(max)));
        foreach (var m in new[] { 1, 1.5, 2, 2.5, 3, 4, 5, 6, 8, 10 }) if (m * p >= max) return m * p;
        return 10 * p;
    }
    private static string Short(double v, bool compact) => compact ? Math.Abs(v) >= 1e7 ? N(v / 1e7) + "Cr" : Math.Abs(v) >= 1e5 ? N(v / 1e5) + "L" : Math.Abs(v) >= 1000 ? N(v / 1000) + "K" : N(v) : v.ToString("#,0.##", CultureInfo.InvariantCulture);

    private static (string Svg, Func<double, double> Y, double Left, double Right, double Bottom) Frame(double max, double min, List<string> labels, Func<int, double> x)
    {
        const double L = 56, R = 16, T = 12, B = 34; var h = H0 - T - B;
        double Y(double v) => T + h - (v - min) / (max - min) * h;
        var sb = new StringBuilder($"<svg viewBox=\"0 0 {W} {H0}\" role=\"img\">");
        for (var i = 0; i <= 4; i++)
        {
            var v = min + (max - min) * i / 4;
            sb.Append($"<line class=\"{(Math.Abs(v) < 1e-9 ? "axis" : "grid")}\" x1=\"{L}\" x2=\"{W - R}\" y1=\"{N(Y(v))}\" y2=\"{N(Y(v))}\"/><text x=\"{L - 8}\" y=\"{N(Y(v) + 4)}\" text-anchor=\"end\">{H(Short(v, max >= 10000))}</text>");
        }
        var every = Math.Max(1, (int)Math.Ceiling(labels.Count / (W / 80.0)));
        for (var i = 0; i < labels.Count; i += every) sb.Append($"<text x=\"{N(x(i))}\" y=\"{H0 - 12}\" text-anchor=\"middle\">{H(Cut(labels[i], Math.Max(6, 84 / Math.Max(labels.Count / every, 1))))}</text>");
        return (sb.ToString(), Y, L, W - R, Y(Math.Max(min, 0)));
    }
    private static string Cut(string s, int n) => s.Length > n ? s[..(n - 1)] + "…" : s;

    private static string Target(ChartData d, Func<double, double> y, double max, Func<decimal, string> f) => d.Target > 0 && (double)d.Target <= max
        ? $"<line class=\"target\" x1=\"56\" x2=\"{W - 16}\" y1=\"{N(y((double)d.Target))}\" y2=\"{N(y((double)d.Target))}\"/><text x=\"{W - 18}\" y=\"{N(y((double)d.Target) - 5)}\" text-anchor=\"end\">Target {H(f(d.Target))}</text>" : "";

    private static string Columns(ChartData d, Func<decimal, string> f, bool stacked)
    {
        var n = d.Labels.Count; var band = (W - 72.0) / n;
        var hi = stacked ? Enumerable.Range(0, n).Max((int i) => d.Values.Sum((List<decimal> v) => Math.Max(v[i], 0m))) : d.Values.Max(v => v.Max());
        var lo = Math.Min(0, stacked ? 0 : d.Values.Min(v => v.Min()));
        var max = Nice(Math.Max((double)hi, (double)d.Target)); var min = lo < 0 ? -Nice((double)-lo) : 0;
        var (svg, y, left, _, zero) = Frame(max, min, d.Labels, i => 56 + band * (i + .5));
        var sb = new StringBuilder(svg);
        for (var i = 0; i < n; i++)
        {
            var bars = stacked ? 1 : d.Series.Count; var bw = Math.Min(24, Math.Max(2, (band * .8 - 2 * (bars - 1)) / bars)); var x0 = left + band * (i + .5) - (bw * bars + 2 * (bars - 1)) / 2; var acc = 0d;
            for (var s = 0; s < d.Series.Count; s++)
            {
                var v = (double)d.Values[s][i]; if (v == 0) continue;
                var x = stacked ? x0 : x0 + s * (bw + 2);
                double top = stacked ? y(acc + v) : y(Math.Max(v, 0)), bot = stacked ? y(acc) - (acc > 0 ? 2 : 0) : y(Math.Min(v, 0)); if (stacked) acc += v;
                var ht = Math.Max(bot - top, 1); var r = Math.Min(4, Math.Min(ht, bw / 2)); var last = !stacked || !d.Values.Skip(s + 1).Any(z => z[i] > 0);
                var path = last && v > 0 ? $"M{N(x)} {N(bot)}V{N(top + r)}q0 {N(-r)} {N(r)} {N(-r)}h{N(bw - 2 * r)}q{N(r)} 0 {N(r)} {N(r)}V{N(bot)}z" : $"M{N(x)} {N(top)}h{N(bw)}v{N(ht)}h{N(-bw)}z";
                sb.Append($"<path class=\"mark\" d=\"{path}\" fill=\"{Slot(s)}\" data-tip=\"{H(d.Labels[i])}{When(d.Series.Count > 1, " · " + H(d.Series[s]))}: {H(f(d.Values[s][i]))}\"/>");
            }
        }
        return sb + Target(d, y, max, f) + "</svg>";
    }

    private static string Lines(ChartData d, Func<decimal, string> f, bool area)
    {
        var n = d.Labels.Count; double X(int i) => n == 1 ? W / 2.0 : 66 + (W - 96.0) * i / (n - 1);
        var max = Nice(Math.Max((double)d.Values.Max(v => v.Max()), (double)d.Target)); var lo = (double)d.Values.Min(v => v.Min()); var min = lo < 0 ? -Nice(-lo) : 0;
        var (svg, y, _, _, zero) = Frame(max, min, d.Labels, X);
        var sb = new StringBuilder(svg);
        for (var s = 0; s < d.Series.Count; s++)
        {
            var pts = string.Join(" ", d.Values[s].Select((v, i) => $"{N(X(i))},{N(y((double)v))}"));
            if (area) sb.Append($"<polygon points=\"{N(X(0))},{N(zero)} {pts} {N(X(n - 1))},{N(zero)}\" fill=\"{Slot(s)}\" opacity=\".1\"/>");
            sb.Append($"<polyline points=\"{pts}\" fill=\"none\" stroke=\"{Slot(s)}\" stroke-width=\"2\" stroke-linejoin=\"round\" stroke-linecap=\"round\"/>");
            sb.Append($"<circle class=\"ring\" cx=\"{N(X(n - 1))}\" cy=\"{N(y((double)d.Values[s][n - 1]))}\" r=\"4\" fill=\"{Slot(s)}\"/>");
        }
        sb.Append(Target(d, y, max, f));
        for (var i = 0; i < n; i++)
        {
            var w = (W - 72.0) / n; var tip = H(d.Labels[i]) + ": " + string.Join(" · ", d.Series.Select((s, k) => (d.Series.Count > 1 ? H(s) + " " : "") + H(f(d.Values[k][i]))));
            sb.Append($"<g class=\"cross\" data-tip=\"{tip}\"><rect x=\"{N(X(i) - w / 2)}\" y=\"12\" width=\"{N(w)}\" height=\"{H0 - 46}\" fill=\"transparent\"/><line x1=\"{N(X(i))}\" x2=\"{N(X(i))}\" y1=\"12\" y2=\"{H0 - 34}\"/></g>");
        }
        return sb + "</svg>";
    }

    private static string Bars(ChartData d, Func<decimal, string> f)
    {
        var v = Enumerable.Range(0, d.Labels.Count).Select(i => d.Values.Sum(s => s[i])).ToList(); var max = Math.Max(v.Max(Math.Abs), 0.0001m);
        return "<div class=\"bars\">" + Join(d.Labels.Zip(v), x => $"<div class=\"bar\" data-tip=\"{H(x.First)}: {H(f(x.Second))}\"><span>{H(x.First)}</span><i style=\"--w:{N((double)(Math.Abs(x.Second) / max * 100))}%\"></i><b>{H(f(x.Second))}</b></div>") + "</div>";
    }

    private static string Funnel(ChartData d, Func<decimal, string> f)
    {
        var v = Enumerable.Range(0, d.Labels.Count).Select(i => d.Values.Sum(s => s[i])).ToList(); var max = Math.Max(v.Max(), 0.0001m);
        return "<div class=\"funnel\">" + Join(d.Labels.Zip(v), x => $"<div data-tip=\"{H(x.First)}: {H(f(x.Second))} ({N((double)(x.Second / max * 100))}%)\"><span>{H(x.First)}</span><i style=\"width:{N((double)(x.Second / max * 100))}%\"></i><b>{H(f(x.Second))}</b></div>") + "</div>";
    }

    private static string Pie(ChartData d, Func<decimal, string> f, double hole)
    {
        var items = d.Labels.Select((l, i) => (Label: l, Value: Math.Max(d.Values.Sum(s => s[i]), 0))).Where(x => x.Value > 0).OrderByDescending(x => x.Value).ToList();
        if (items.Count > 6) items = [.. items.Take(5), ("Other", items.Skip(5).Sum(x => x.Value))];
        var total = items.Sum(x => x.Value); if (total == 0) return "<div class=\"empty\">0</div>";
        var a = -Math.PI / 2; var sb = new StringBuilder("<div class=\"pie\"><svg viewBox=\"0 0 200 200\" role=\"img\">");
        for (var i = 0; i < items.Count; i++)
        {
            var share = (double)(items[i].Value / total); var b = a + share * 2 * Math.PI; var tip = $"data-tip=\"{H(items[i].Label)}: {H(f(items[i].Value))} ({N(share * 100)}%)\"";
            if (share > .9999) sb.Append($"<circle class=\"slice\" cx=\"100\" cy=\"100\" r=\"90\" fill=\"{Slot(i)}\" {tip}/>");
            else sb.Append($"<path class=\"slice\" d=\"M100 100L{N(100 + 90 * Math.Cos(a))} {N(100 + 90 * Math.Sin(a))}A90 90 0 {(share > .5 ? 1 : 0)} 1 {N(100 + 90 * Math.Cos(b))} {N(100 + 90 * Math.Sin(b))}z\" fill=\"{Slot(i)}\" {tip}/>");
            a = b;
        }
        if (hole > 0) sb.Append($"<circle cx=\"100\" cy=\"100\" r=\"{N(90 * hole)}\" class=\"hole\"/><text x=\"100\" y=\"106\" text-anchor=\"middle\" class=\"mid\">{H(f(total))}</text>");
        return sb + "</svg><ul>" + Join(items.Select((x, i) => (x, i)), t => $"<li><i style=\"background:{Slot(t.i)}\"></i><span>{H(t.x.Label)}</span><b>{N((double)(t.x.Value / total * 100))}%</b></li>") + "</ul></div>";
    }

    private static string Gauge(decimal v, decimal target, Func<decimal, string> f)
    {
        var p = Math.Clamp((double)(v / target), 0, 1); double A(double t) => Math.PI * (1 - t);
        string Pt(double t) => $"{N(110 + 90 * Math.Cos(A(t)))} {N(110 - 90 * Math.Sin(A(t)))}";
        return $"<div class=\"gauge\"><svg viewBox=\"0 0 220 130\" role=\"img\" data-tip=\"{H(f(v))} / {H(f(target))}\"><path d=\"M{Pt(0)}A90 90 0 0 1 {Pt(1)}\" class=\"track\"/>{When(p > 0, $"<path d=\"M{Pt(0)}A90 90 0 0 1 {Pt(p)}\" stroke=\"var(--s1)\" stroke-width=\"16\" fill=\"none\" stroke-linecap=\"round\"/>")}<text x=\"110\" y=\"104\" text-anchor=\"middle\" class=\"mid\">{N(p * 100)}%</text><text x=\"110\" y=\"124\" text-anchor=\"middle\">{H(f(v))} / {H(f(target))}</text></svg></div>";
    }

    private static string Scatter(ChartData d, Func<decimal, string> f)
    {
        var p = d.Points ?? []; var mx = Nice((double)p.Max(q => q.X)); var my = Nice((double)p.Max(q => q.Y));
        var (svg, y, _, _, _) = Frame(my, 0, Enumerable.Range(0, 5).Select(i => Short(mx * i / 4, mx >= 10000)).ToList(), i => 66 + (W - 96.0) * i / 4);
        return svg + Join(p.Take(800), q => $"<circle class=\"ring\" cx=\"{N(66 + (W - 96.0) * Math.Max((double)q.X, 0) / mx)}\" cy=\"{N(y(Math.Max((double)q.Y, 0)))}\" r=\"5\" fill=\"var(--s1)\" data-tip=\"{H(q.Label)}: {H(Val.Str(q.X))} / {H(Val.Str(q.Y))}\"/>") + $"</svg><div class=\"axis-names\"><span>↑ {H(d.YName)}</span><span>{H(d.XName)} →</span></div>";
    }

    private static string Heat(ChartData d, Func<decimal, string> f)
    {
        var max = Math.Max(d.Values.Max(v => v.Max()), 0.0001m);
        return $"<div class=\"table-wrap\"><table class=\"heat\"><thead><tr><th></th>{Join(d.Labels, l => $"<th>{H(Cut(l, 12))}</th>")}</tr></thead><tbody>{Join(d.Series.Select((s, i) => (s, i)), r => $"<tr><th>{H(r.s)}</th>{Join(d.Values[r.i].Select((v, k) => (v, k)), x => $"<td style=\"--heat:{N((double)(Math.Max(x.v, 0) / max * 100))}%\" data-tip=\"{H(r.s)} · {H(d.Labels[x.k])}: {H(f(x.v))}\"></td>")}</tr>")}</tbody></table></div>";
    }

    private static string Table(Ctx c, ChartData d, Func<decimal, string> f, bool small)
    {
        if (d.Points != null) return Ui.Table([c.T("Record"), d.XName, d.YName], d.Points.Take(500).Select(p => new[] { H(p.Label), H(Val.Str(p.X)), H(Val.Str(p.Y)) }), "");
        var many = d.Series.Count > 1;
        var rows = d.Labels.Select((l, i) => new[] { H(l) }.Concat(d.Values.Select(v => $"<span class=\"num\">{H(f(v[i]))}</span>")).Concat(many ? [$"<b class=\"num\">{H(f(d.Values.Sum(v => v[i])))}</b>"] : [])).ToList();
        rows.Add(new[] { $"<b>{H(c.T("Total"))}</b>" }.Concat(d.Values.Select(v => $"<b class=\"num\">{H(f(v.Sum()))}</b>")).Concat(many ? [$"<b class=\"num\">{H(f(d.Values.Sum(v => v.Sum())))}</b>"] : []));
        return Ui.Table(new[] { "" }.Concat(d.Series).Concat(many ? [c.T("Total")] : []), rows, "");
    }
}

/// <summary>Turns a saved widget (what to count, how to group and split it) into chart data.</summary>
public static class WidgetData
{
    public static async Task<ChartData> Build(Ctx c, Row w, string from = "", string to = "")
    {
        if (w.S("source") == "API feed")
        {
            var api = (await c.Site.SysRows("sys_api")).FirstOrDefault(a => a.S("title").Equals(w.S("api_name"), StringComparison.OrdinalIgnoreCase)) ?? throw new UserError("Choose an API connector for this widget.");
            var items = Connector.Items(api, await Connector.Fetch(c.Site, api)).Take((int)Math.Clamp(w.L("max_items"), 1, 200)).ToList();
            return new(items.Select(i => Val.Str(Template.Walk(i, w.S("group_by")))).ToList(), [w.S("title")], [items.Select(i => Val.Dec(Template.Walk(i, w.S("value_field")))).ToList()], w.B("as_money"), w.D("target"));
        }
        var e = await c.Store.Def(w.S("entity"));
        if (!c.Can(e, "view")) throw new Forbidden();
        FieldDef Field(string n, string what) => e.F(n) ?? throw new UserError($"Choose {what} for this widget.");
        var args = new Row(); var where = EntityStore.Where(e, w.S("filter"), args, c.Uid);
        var df = w.S("date_field"); if (df == "") df = e.Fields.FirstOrDefault(f => f.Type is "date" or "datetime")?.Name ?? "";
        if (e.F(df) != null)
        {
            if (from != "") { args["from"] = from; where += $" AND [{df}]>=@from"; }
            if (to != "") { args["to"] = to + "T99"; where += $" AND [{df}]<=@to"; }
        }
        var measure = w.S("measure"); var vf = measure is "" or "Count" ? null : Field(w.S("value_field"), "a number field");
        var money = w.B("as_money") || vf?.Money == true;
        if (w.S("kind") == "Scatter")
        {
            var x = Field(w.S("group_by"), "a number for the horizontal axis"); var y = Field(w.S("value_field"), "a number for the vertical axis");
            var pts = await c.Db.Query($"SELECT [id],[title],[{x.Name}] AS x,[{y.Name}] AS y FROM {e.From} WHERE {where} ORDER BY [id] DESC{c.Db.Limit(800)}", args);
            return new([], [], [], false, 0, pts.Select(p => (p.D("x"), p.D("y"), p.S("title"))).ToList(), x.Label, y.Label);
        }
        var agg = vf == null ? "COUNT(*) AS n, 0 AS s, 0 AS lo, 0 AS hi" : $"COUNT([{vf.Name}]) AS n, SUM([{vf.Name}]) AS s, MIN([{vf.Name}]) AS lo, MAX([{vf.Name}]) AS hi";
        decimal Pick(IEnumerable<Row> rs)
        {
            var l = rs.ToList(); if (l.Count == 0) return 0;
            return measure switch { "Sum" => l.Sum(r => r.D("s")), "Average" => l.Sum(r => r.D("n")) is var n && n > 0 ? Math.Round(l.Sum(r => r.D("s")) / n, 2) : 0, "Minimum" => l.Min(r => r.D("lo")), "Maximum" => l.Max(r => r.D("hi")), _ => l.Sum(r => r.D("n")) };
        }
        var name = w.Has("title") ? w.S("title") : e.Plural;
        if (w.S("kind") is "Number" or "Gauge" || !w.Has("group_by"))
            return new([name], [name], [[Pick(await c.Db.Query($"SELECT {agg} FROM {e.From} WHERE {where}", args))]], money, w.D("target"));

        (string Sql, FieldDef? F, bool Time) Dim(string n)
        {
            if (n == "created") return ("FLOOR([created]/86400)", null, true);
            var f = Field(n, "how to group it"); var time = f.Type is "date" or "datetime";
            return (time ? c.Db.Kind == DbKind.SqlServer ? $"LEFT([{f.Name}],10)" : $"SUBSTR([{f.Name}],1,10)" : $"[{f.Name}]", f, time);
        }
        var g = Dim(w.S("group_by")); var sp = w.Has("split_by") ? Dim(w.S("split_by")) : ("", null, false);
        if (g.Sql.StartsWith("FLOOR") && c.Db.Kind is DbKind.Sqlite) g.Sql = "[created]/86400";
        var rows = await c.Db.Query($"SELECT {g.Sql} AS g{When(sp.Item1 != "", $",{sp.Item1} AS k")},{agg} FROM {e.From} WHERE {where} GROUP BY {g.Sql}{When(sp.Item1 != "", "," + sp.Item1)}", args);
        var period = w.S("period");
        async Task Name((string Sql, FieldDef? F, bool Time) dim, string col)
        {
            if (dim.F is { IsRef: true } rf)
            {
                foreach (var r in rows) r[rf.Name] = r.Get(col);
                await c.Store.AddRefTitles(new EntityDef { Fields = [rf] }, rows);
                foreach (var r in rows) r[col] = r.S(rf.Name + "__title");
            }
            else if (dim.F?.Type == "bool") foreach (var r in rows) r[col] = r.B(col) ? c.T("Yes") : c.T("No");
            else if (dim.Time) foreach (var r in rows)
                {
                    var s = dim.F == null ? DateTime.UnixEpoch.AddDays((double)r.D(col)).ToString("yyyy-MM-dd") : r.S(col);
                    if (!DateTime.TryParse(s, out var t)) { r[col] = ""; continue; }
                    r[col] = period switch { "Week" => t.AddDays(-(((int)t.DayOfWeek + 6) % 7)).ToString("yyyy-MM-dd"), "Month" => t.ToString("yyyy-MM"), "Quarter" => $"{t.Year} Q{(t.Month + 2) / 3}", "Year" => t.ToString("yyyy"), _ => t.ToString("yyyy-MM-dd") };
                }
        }
        await Name(g, "g"); if (sp.Item1 != "") await Name(sp, "k");
        foreach (var r in rows) foreach (var k in new[] { "g", "k" }) if (r.ContainsKey(k) && !r.Has(k)) r[k] = c.T("Not set");
        var limit = (int)Math.Clamp(w.L("max_items") == 0 ? 12 : w.L("max_items"), 1, 200);
        var groups = rows.GroupBy(r => r.S("g")).ToList();
        var labels = g.Time ? groups.OrderBy(x => x.Key).TakeLast(Math.Max(limit, 12)).Select(x => x.Key).ToList()
            : g.F?.Type is "status" && w.S("kind") is "Funnel" ? groups.OrderBy(x => Array.IndexOf(g.F.Options, x.Key)).Select(x => x.Key).Take(limit).ToList()
            : groups.OrderByDescending(Pick).Take(limit).Select(x => x.Key).ToList();
        var series = sp.Item1 == "" ? [vf?.Label ?? c.T("Count")] : rows.GroupBy(r => r.S("k")).OrderByDescending(Pick).Select(x => x.Key).ToList();
        var look = rows.ToLookup(r => (r.S("g"), sp.Item1 == "" ? "" : r.S("k")));
        var values = series.Select(s => labels.Select(l => Pick(look[(l, sp.Item1 == "" ? "" : s)])).ToList()).ToList();
        string Pretty(string l) => !g.Time ? l : period switch
        {
            "Month" => DateTime.TryParse(l + "-01", out var m) ? m.ToString("MMM yyyy", Locale.Now) : l,
            "Quarter" or "Year" => l,
            _ => DateTime.TryParse(l, out var dd) ? dd.ToString("d MMM", Locale.Now) : l
        };
        return new(labels.Select(Pretty).ToList(), series, values, money, w.D("target"));
    }
}
