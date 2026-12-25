namespace KarshCMS.Core.Pages;

/// <summary>
/// The working screens of each product, described in its .module file with "screen" lines: registers, mark sheets, timetables, floor maps,
/// live queues, appointment books, collection desks, issue and return, batch runs, charts of one person, statements, planners and more.
/// </summary>
public static partial class Apps
{
    private static readonly Dictionary<string, Func<Ctx, ScreenDef, ModuleDef, Task<Page?>>> Kinds = new()
    {
        ["register"] = Register, ["marks"] = Marks, ["timetable"] = Timetable, ["map"] = FloorMap, ["flow"] = Flow, ["schedule"] = Schedule, ["desk"] = Desk, ["lend"] = Lend, ["run"] = BatchRun, ["profile"] = Profile,
        ["pivot"] = Pivot, ["tool"] = Tool, ["pipeline"] = Pipeline, ["gantt"] = Gantt, ["statement"] = Statement, ["labels"] = Labels, ["rank"] = Rank, ["find"] = Find, ["match"] = Match, ["todo"] = Todo, ["letter"] = Letter, ["change"] = Change
    };
    public static bool KnownKind(string k) => Kinds.ContainsKey(k);

    private static async Task<Page?> Screen(Ctx c)
    {
        var m = await Mod(c); var s = ModuleLibrary.WithDependencies(c.Site.Library, [m.Name]).Where(x => !x.Core).Reverse().SelectMany(x => x.Screens).FirstOrDefault(x => x.Slug == c.R["screen"]) ?? throw new NotFound();
        var p = await Kinds[s.Kind](c, s, m); if (p == null) return null; if (p.Bare) return p;
        return p with { Title = s.Title, Body = When(s["help"] != "", $"<p class=\"hint\">{H(c.T(s["help"]))}</p>") + p.Body, Crumbs = Crumbs(m), Actions = p.Actions + $"<button type=\"button\" class=\"btn\" onclick=\"print()\">{H(c.T("Print"))}</button>" };
    }

    /// <summary>Screens this person may open, because they may see the records behind them.</summary>
    public static async Task<List<ScreenDef>> ScreensFor(Ctx c, ModuleDef m)
    {
        var ents = await c.Site.Entities(); return m.Screens.Where(s => s["of"] == "" || ents.GetValueOrDefault(s["of"]) is { } e && c.Can(e, "view") && (s["into"] == "" || ents.GetValueOrDefault(s["into"]) is { } i && c.Can(i, "view")) && (s["make"] == "" || ents.GetValueOrDefault(s["make"]) is { } k && c.Can(k, "create"))).ToList();
    }

    // ---- shared pieces ---------------------------------------------------------------------------------------
    private static async Task<EntityDef> Use(Ctx c, string name, string op = "view") { var e = await c.Store.Def(name); if (!c.Can(e, op)) throw new Forbidden(); return e; }
    private static FieldDef Fld(EntityDef e, string n) => e.F(n) ?? throw new UserError($"{e.Label} has no field {n}.");
    private static List<FieldDef> Flds(EntityDef e, string list) => list.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(e.F).OfType<FieldDef>().ToList();
    private static async Task<List<Row>> All(Ctx c, EntityDef e, string where = "", Dictionary<string, string>? filters = null, string sort = "title", bool desc = false, int size = 1000)
    {
        var q = new ListQuery { Where = where, Size = size, Sort = sort, Desc = desc }; foreach (var (k, v) in filters ?? []) q.Filters[k] = v; return (await c.Store.List(e, q)).Rows;
    }
    private static async Task<List<(string Value, string Label)>> Opts(Ctx c, FieldDef f) => f.Type == "ref"
        ? (await c.Db.Query($"SELECT [id],[title] FROM {{{f.Arg}}} ORDER BY [title]{c.Db.Limit(1000)}")).Select(r => (r.S("id"), r.S("title"))).ToList()
        : f.Type == "user" ? (await c.Db.Query($"SELECT [id],[name] FROM {{users}} WHERE [active]=1 ORDER BY [name]{c.Db.Limit(1000)}")).Select(r => (r.S("id"), r.S("name"))).ToList()
        : f.Type is "select" or "status" ? f.Options.Select(o => (o, c.T(o))).ToList()
        : [];
    private static async Task<List<(string Value, string Label)>> OptsOf(Ctx c, EntityDef e, FieldDef f) => f.IsRef || f.Type is "select" or "status" ? await Opts(c, f) : (await c.Db.Query($"SELECT DISTINCT [{f.Name}] AS v FROM {e.From} WHERE [{f.Name}]<>'' ORDER BY [{f.Name}]{c.Db.Limit(300)}")).Select(r => (r.S("v"), r.S("v"))).ToList();
    private static string Pick(Ctx c, string name, string label, List<(string, string)> opts, string v, string all = "") => $"<label>{H(c.T(label))} <select name=\"{name}\" data-auto>{When(all != "", $"<option value=\"\">{H(c.T(all))}</option>")}{Ui.Options(opts, v)}</select></label>";
    private static string DayPick(Ctx c, string day, string name = "day", string label = "Date") => $"<label>{H(c.T(label))} <input type=\"date\" name=\"{name}\" value=\"{H(day)}\" data-auto></label>";
    private static string Bar(Ctx c, string inner) => $"<form class=\"filters noprint\">{inner}<button class=\"btn\">{H(c.T("Show"))}</button></form>";
    private static string Day(Ctx c, string k = "day") => DateTime.TryParse(c.Query(k), CultureInfo.InvariantCulture, out var d) ? d.ToString("yyyy-MM-dd") : DateTime.Today.ToString("yyyy-MM-dd");
    private static string PostForm(Ctx c, string inner, string cls = "") => $"<form method=\"post\" class=\"{cls}\"><input type=\"hidden\" name=\"_token\" value=\"{c.Token()}\">{inner}</form>";
    private static string Act(Ctx c, string act, long id, string to, string label, string cls = "btn btn-sm", string confirm = "") => $"<form method=\"post\" class=\"inline\"{When(confirm != "", $" data-confirm=\"{H(c.T(confirm))}\"")}><input type=\"hidden\" name=\"_token\" value=\"{c.Token()}\">{Ui.Hidden("_act", act)}{Ui.Hidden("id", id)}{Ui.Hidden("to", to)}<button class=\"{cls}\">{H(c.T(label))}</button></form>";
    private static Page? Again(Ctx c, string msg = "") { if (msg != "") c.Msg(c.T(msg)); return c.Redirect(c.Path + c.Http.Request.QueryString); }
    private static string None(Ctx c, string t) => $"<div class=\"empty\">{H(c.T(t))}</div>";
    private static string Rec(Ctx c, ModuleDef m, EntityDef e, Row r) => $"<a href=\"{c.U($"app/{m.Name}/{e.Name}/{r.L("id")}")}\">{H(r.S("title"))}</a>";
    private static string Bits(Ctx c, List<FieldDef> fs, Row r) => Join(fs.Where(f => r.Has(f.Name)), f => $"<small><i>{H(c.T(f.Label))}</i> {(f.Type == "html" ? H(Html.Plain(r.S(f.Name), 180)) : Ui.Show(c, f, r, false))}</small>");
    private static string Tone(string status) => Ui.BadgeClass(status) is { Length: > 0 } b ? b : "plain";
    private static string NumText(Ctx c, FieldDef? f, decimal v) => H(f?.Money == true ? c.BaseMoney(v) : v.ToString("#,0.##", CultureInfo.InvariantCulture));
    private static string Tiles(Ctx c, params (string Label, string Html)[] t) => $"<div class=\"kpis\">{Join(t, x => $"<div class=\"kpi\"><span>{H(c.T(x.Label))}</span><b>{x.Html}</b></div>")}</div>";
    private static string NewUrl(Ctx c, ModuleDef m, string entity, params (string K, string V)[] set) => c.U($"app/{m.Name}/{entity}/new") + "?" + string.Join("&amp;", set.Select(x => Url(x.K) + "=" + Url(x.V)).Append("back=" + Url(c.U(c.Path + c.Http.Request.QueryString))));

    /// <summary>Moves a record to another status, after checking the person may and the status exists.</summary>
    private static async Task Move(Ctx c, EntityDef e, string stamp = "")
    {
        if (!c.Can(e, "edit")) throw new Forbidden(); var st = e.Status ?? throw new UserError($"{e.Label} has no status."); var to = c.F("to"); if (!st.Options.Contains(to)) throw new UserError("That status isn't available.");
        var row = new Row { [st.Name] = to }; if (e.F(stamp) is { } sf) row[sf.Name] = DateTime.Now.ToString(sf.Type == "date" ? "yyyy-MM-dd" : "yyyy-MM-ddTHH:mm"); await c.Store.Save(e.Name, row, Val.Lng(c.F("id")), null, c.Uid);
    }

    // ---- buttons on a record that make the next document ---------------------------------------------------------
    public static async Task<string> ActionButtons(Ctx c, ModuleDef m, EntityDef e, Row r, string cls = "btn btn-sm")
    {
        var sb = new StringBuilder(); var ents = await c.Site.Entities();
        foreach (var (a, i) in await ActionsOn(c, e)) if (ents.GetValueOrDefault(a["make"]) is { } to && c.Can(to, "create") && (a["when"] == "" || Val.Bool(await c.Store.Eval(e, r, a["when"])))) sb.Append(Ui.Button(c, $"app/{m.Name}/{e.Name}/{r.L("id")}/make/{i}", a.Title, cls));
        return sb.ToString();
    }
    private static async Task<List<(ScreenDef A, int N)>> ActionsOn(Ctx c, EntityDef e) => (await c.Site.Enabled()).Values.OrderBy(m => m.Name).SelectMany(m => m.Actions).Where(a => a["on"] == e.Name).Select((a, i) => (a, i)).ToList();

    private static async Task<Page?> MakeNext(Ctx c)
    {
        var (m, e, b) = await Ent(c); if (!c.Can(e, "view")) throw new Forbidden(); var list = await ActionsOn(c, e); var n = (int)Val.Lng(c.R["n"]); if (n < 0 || n >= list.Count) throw new NotFound(); var a = list[n].A; var to = await Use(c, a["make"], "create");
        var r = await c.Store.Load(e.Name, c.Id) ?? throw new NotFound(); if (a["when"] != "" && !Val.Bool(await c.Store.Eval(e, r, a["when"]))) throw new UserError("That was already done, or it can't be done now.");
        var link = to.Fields.FirstOrDefault(f => f.Type == "ref" && f.Arg == e.Name); if (a["once"] != "" && link != null && await c.Store.Find(to.Name, link.Name, c.Id) is { } old) { c.Msg(c.T("This was already made.")); return c.Redirect($"app/{m.Name}/{to.Name}/{old.L("id")}"); }
        // The new document opens filled in. Nothing is saved, and the first record doesn't move on, until the person saves it.
        var lines = new Dictionary<string, List<Row>>();
        foreach (var spec in a["lines"].Split('|', StringSplitOptions.RemoveEmptyEntries))
        {
            // child>newchild: field = value; field = value. With one name, a single line is made from the record itself.
            var at = spec.IndexOf(':'); var names = spec[..at].Split('>'); var target = names[^1].Trim(); var l = lines.TryGetValue(target, out var have) ? have : lines[target] = [];
            if (names.Length == 1) { l.Add(await c.Store.Map(e, r, spec[(at + 1)..])); continue; }
            var child = await c.Store.Def(names[0].Trim()); foreach (var x in await c.Store.Lines(child.Name, c.Id)) l.Add(await c.Store.Map(child, x, spec[(at + 1)..]));
        }
        var row = await c.Store.Map(e, r, a["set"]); foreach (var f in to.Fields) if (!row.Has(f.Name)) row[f.Name] = Default(f, c.Uid);
        c.Msg(c.T("Check the details, then save.")); return await EditForm(c, m, to, $"app/{m.Name}/{to.Name}", row, lines, true, "", $"{e.Name}:{c.Id}:{n}");
    }

    /// <summary>After the new document is saved, moves the first record on, such as an enquiry to "Enrolled".</summary>
    private static async Task Finished(Ctx c, EntityDef made, long id)
    {
        var p = c.F("_from").Split(':'); if (p.Length != 3 || await c.Site.Entity(p[0]) is not { } e || !c.Can(e, "edit")) return; var a = (await ActionsOn(c, e)).ElementAtOrDefault((int)Val.Lng(p[2])).A; if (a == null || a["make"] != made.Name || a["then"] == "" && a["back"] == "") return;
        var r = await c.Store.Load(e.Name, Val.Lng(p[1])); if (r == null) return; var change = await c.Store.Map(e, r, a["then"]); if (e.F(a["back"]) != null) change[a["back"]] = id; await c.Store.Save(e.Name, change, r.L("id"), null, c.Uid);
    }

    // ---- register: one mark or a few numbers for everyone in a group ------------------------------------------------
    private static async Task<Page?> Register(Ctx c, ScreenDef s, ModuleDef m)
    {
        var of = await Use(c, s["of"]); var into = await Use(c, s["into"]); var link = Fld(into, s["link"]); var date = into.F(s["date"]); var mark = into.F(s["mark"]); var cells = Flds(into, s["cells"]); var by = into.F(s["by"]); var grp = of.F(s["group"]);
        var day = Day(c); var group = c.Query("group"); var gOpts = grp == null ? [] : await OptsOf(c, of, grp); if (group == "" && gOpts.Count > 0) group = gOpts[0].Value; var bOpts = by == null ? [] : await Opts(c, by); var byV = c.Query("by"); if (byV == "" && bOpts.Count > 0) byV = bOpts[0].Value;
        var rows = await All(c, of, s["where"], grp == null ? null : new() { [grp.Name] = group }, "title", false, 600); var ids = rows.Select(r => r.L("id")).ToHashSet(); var month = c.Query("view") == "month";
        var tabs = mark == null || date == null ? "" : $"<div class=\"tabs noprint\"><a href=\"?group={Url(group)}&amp;by={Url(byV)}&amp;day={day}\"{When(!month, " aria-current=\"true\"")}>{H(c.T("Day"))}</a><a href=\"?view=month&amp;group={Url(group)}&amp;by={Url(byV)}&amp;day={day}\"{When(month, " aria-current=\"true\"")}>{H(c.T("Month sheet"))}</a></div>";
        var bar = Bar(c, When(month, Ui.Hidden("view", "month")) + When(grp != null, Pick(c, "group", grp?.Label ?? "", gOpts, group)) + When(by != null, Pick(c, "by", by?.Label ?? "", bOpts, byV)) + When(date != null, DayPick(c, day)));
        var args = new Row(); var w = "1=1"; if (by != null) { args["b"] = by.IsRef ? Val.Lng(byV) : byV; w += $" AND [{by.Name}]=@b"; }
        if (month && mark != null && date != null)
        {
            var first = DateTime.Parse(day[..7] + "-01", CultureInfo.InvariantCulture); var days = DateTime.DaysInMonth(first.Year, first.Month); args["f"] = day[..7]; args["t"] = day[..7] + "-99";
            var got = (await c.Db.Query($"SELECT [{link.Name}] AS m,[{date.Name}] AS d,[{mark.Name}] AS v FROM {into.From} WHERE {w} AND [{date.Name}]>=@f AND [{date.Name}]<=@t", args)).Where(x => ids.Contains(x.L("m")) && x.S("d").Length >= 10).GroupBy(x => (x.L("m"), int.Parse(x.S("d")[8..10]))).ToDictionary(g => g.Key, g => g.Last().S("v")); string[] here = [mark.Options[0], "Late", "On duty"];
            string Line(Row r)
            {
                var v = Enumerable.Range(1, days).Select(d => got.GetValueOrDefault((r.L("id"), d), "")).ToList(); var full = v.Count(x => x != ""); var on = v.Count(x => here.Contains(x)) + v.Count(x => x == "Half day") * 0.5m;
                return $"<tr><th>{H(r.S("title"))}</th>{Join(v, x => $"<td class=\"{(x == "" ? "" : Tone(x))}\" title=\"{H(x)}\">{(x == "" ? "·" : H(x[..1]))}</td>")}<td><b>{Val.Str(on)}/{full}</b></td><td>{(full == 0 ? "–" : (on * 100 / full).ToString("0", CultureInfo.InvariantCulture) + "%")}</td></tr>";
            }
            return new Page("", tabs + bar + (rows.Count == 0 ? None(c, "Nobody in this group yet.") : $"<div class=\"table-wrap\"><table class=\"table sheet\"><thead><tr><th>{first:MMMM yyyy}</th>{Join(Enumerable.Range(1, days), d => $"<th>{d}</th>")}<th>{H(c.T("Days"))}</th><th>%</th></tr></thead><tbody>{Join(rows, Line)}</tbody></table></div>"));
        }
        if (date != null) { args["d"] = day; args["d2"] = day + "T99"; w += $" AND [{date.Name}]>=@d AND [{date.Name}]<=@d2"; }
        var old = (await c.Db.Query($"SELECT * FROM {into.From} WHERE {w}", args)).Where(x => ids.Contains(x.L(link.Name))).GroupBy(x => x.L(link.Name)).ToDictionary(g => g.Key, g => g.Last());
        if (c.IsPost)
        {
            if (!c.Can(into, "create")) throw new Forbidden(); var n = 0;
            await c.Db.Tx(async () =>
            {
                foreach (var r in rows)
                {
                    var id = r.L("id"); var row = new Row(); if (mark != null && c.F("m" + id) is { Length: > 0 } v && mark.Options.Contains(v)) row[mark.Name] = v; foreach (var f in cells) if (c.F($"c{id}.{f.Name}") is { Length: > 0 } x) row[f.Name] = x;
                    if (row.Count == 0) continue; row[link.Name] = id; if (date != null) row[date.Name] = day + When(date.Type == "datetime", "T" + DateTime.Now.ToString("HH:mm")); if (by != null) row[by.Name] = byV; if (s["set"] != "" && !old.ContainsKey(id)) foreach (var (k, y) in await c.Store.Map(of, r, s["set"])) row[k] = y;
                    await c.Store.Save(into.Name, row, old.GetValueOrDefault(id)?.L("id") ?? 0, null, c.Uid); n++;
                }
            });
            return Again(c, $"{n} saved.");
        }
        if (rows.Count == 0) return new Page("", tabs + bar + None(c, "Nobody in this group yet.")); var show = Flds(of, s["show"]);
        string Input(Row r) { var o = old.GetValueOrDefault(r.L("id")); return (mark == null ? "" : $"<td><span class=\"seg\">{Join(mark.Options, x => $"<label><input type=\"radio\" name=\"m{r.L("id")}\" value=\"{H(x)}\"{When((o?.S(mark.Name) ?? mark.Options[0]) == x, " checked")}><span>{H(c.T(x))}</span></label>")}</span></td>") + Join(cells, f => $"<td data-l=\"{H(c.T(f.Label))}\">{Ui.Control(c, f, o ?? new Row(), $"c{r.L("id")}.")}</td>"); }
        var sum = mark == null || old.Count == 0 ? "" : Tiles(c, mark.Options.Select(o => (o, old.Values.Count(x => x.S(mark.Name) == o).ToString())).ToArray());
        var set = mark == null ? "" : $"<div class=\"btn-row noprint\">{Join(mark.Options, o => $"<button type=\"button\" class=\"btn btn-sm\" data-all=\"{H(o)}\">{H(c.T("All"))}: {H(c.T(o))}</button>")}</div>";
        return new Page("", tabs + bar + sum + PostForm(c, set + $"<div class=\"table-wrap\"><table class=\"table stack\"><thead><tr><th>{H(c.T(of.Label))}</th>{Join(show, f => $"<th>{H(c.T(f.Label))}</th>")}{When(mark != null, $"<th>{H(c.T(mark?.Label ?? ""))}</th>")}{Join(cells, f => $"<th>{H(c.T(f.Label))}</th>")}</tr></thead><tbody>{Join(rows, r => $"<tr><td><b>{H(r.S("title"))}</b></td>{Join(show, f => $"<td data-l=\"{H(c.T(f.Label))}\">{Ui.Show(c, f, r, false)}</td>")}{Input(r)}</tr>")}</tbody></table></div><div class=\"form-actions\"><button class=\"btn btn-primary\">{H(c.T(old.Count > 0 ? "Save changes" : "Save"))}</button></div>"));
    }

    // ---- marks: a class's marks in one subject, kept as lines of each student's result ------------------------------------
    private static async Task<Page?> Marks(Ctx c, ScreenDef s, ModuleDef m)
    {
        var of = await Use(c, s["of"]); var doc = await Use(c, s["into"]); var child = await c.Store.Def(s["child"]); var link = Fld(doc, s["link"]); var by = Fld(doc, s["by"]); var grp = Fld(of, s["group"]); var key = Fld(child, s["key"]); var cells = Flds(child, s["cells"]); var common = Flds(child, s["common"]);
        var gOpts = await OptsOf(c, of, grp); var group = c.Query("group") == "" && gOpts.Count > 0 ? gOpts[0].Value : c.Query("group"); var bOpts = await Opts(c, by); var byV = c.Query("by") == "" && bOpts.Count > 0 ? bOpts[0].Value : c.Query("by"); var kOpts = await Opts(c, key); var keyV = c.Query("key") == "" && kOpts.Count > 0 ? kOpts[0].Value : c.Query("key").Trim();
        var bar = Bar(c, Pick(c, "group", grp.Label, gOpts, group) + (bOpts.Count > 0 ? Pick(c, "by", by.Label, bOpts, byV) : $"<label>{H(c.T(by.Label))} <input name=\"by\" value=\"{H(byV)}\"></label>") + (kOpts.Count > 0 ? Pick(c, "key", key.Label, kOpts, keyV) : $"<label>{H(c.T(key.Label))} <input name=\"key\" value=\"{H(keyV)}\" required placeholder=\"{H(c.T("For example Maths"))}\"></label>"));
        if (byV == "" || keyV == "") return new Page("", bar + None(c, bOpts.Count == 0 && by.IsRef ? $"Add {by.Label.ToLowerInvariant()} first." : "Choose what to enter marks for."));
        var rows = await All(c, of, s["where"], new() { [grp.Name] = group }, "title", false, 600); var docs = (await c.Db.Query($"SELECT * FROM {doc.From} WHERE [{by.Name}]=@b", new { b = by.IsRef ? Val.Lng(byV) : (object)byV })).GroupBy(r => r.L(link.Name)).ToDictionary(g => g.Key, g => g.Last()); var have = new Dictionary<long, (Row Doc, List<Row> Lines, Row? Line)>();
        foreach (var r in rows) if (docs.TryGetValue(r.L("id"), out var d)) { var ls = await c.Store.Lines(child.Name, d.L("id")); have[r.L("id")] = (d, ls, ls.FirstOrDefault(x => x.S(key.Name).Equals(keyV, StringComparison.OrdinalIgnoreCase))); }
        if (c.IsPost)
        {
            if (!c.Can(doc, "edit") || !c.Can(doc, "create")) throw new Forbidden(); var n = 0;
            await c.Db.Tx(async () =>
            {
                foreach (var r in rows)
                {
                    var id = r.L("id"); if (!cells.Any(f => c.F($"c{id}.{f.Name}") != "")) continue; var known = have.TryGetValue(id, out var h); var lines = known ? h.Lines : new List<Row>(); var line = known ? h.Line : null; if (line == null) { line = new Row { [key.Name] = keyV }; lines.Add(line); }
                    foreach (var f in cells) line[f.Name] = c.F($"c{id}.{f.Name}"); foreach (var f in common) line[f.Name] = c.F("x." + f.Name);
                    await c.Store.Save(doc.Name, new Row { [link.Name] = id, [by.Name] = byV }, known ? h.Doc.L("id") : 0, new() { [child.Name] = lines }, c.Uid); n++;
                }
            });
            return Again(c, $"{n} saved.");
        }
        if (rows.Count == 0) return new Page("", bar + None(c, "Nobody in this group yet.")); var sample = have.Values.Select(h => h.Line).FirstOrDefault(l => l != null) ?? new Row(); foreach (var f in common) if (!sample.Has(f.Name)) sample[f.Name] = f.A("default");
        var top = common.Count == 0 ? "" : $"<div class=\"fields\">{Join(common, f => Ui.Wrap(c, "x." + f.Name, f.Label, Ui.Control(c, f, sample, "x.")))}</div>"; var marks = have.Values.Where(h => h.Line != null).Select(h => cells.Sum(f => h.Line!.D(f.Name))).ToList();
        return new Page("", bar + When(marks.Count > 0, Tiles(c, ("Entered", $"{marks.Count} / {rows.Count}"), ("Average", marks.Count == 0 ? "–" : marks.Average().ToString("0.#", CultureInfo.InvariantCulture)), ("Highest", marks.Count == 0 ? "–" : Val.Str(marks.Max())), ("Lowest", marks.Count == 0 ? "–" : Val.Str(marks.Min())))) + PostForm(c, top + $"<div class=\"table-wrap\"><table class=\"table stack\"><thead><tr><th>{H(c.T(of.Label))}</th>{Join(cells, f => $"<th>{H(c.T(f.Label))}</th>")}<th></th></tr></thead><tbody>{Join(rows, r => $"<tr><td><b>{H(r.S("title"))}</b></td>{Join(cells, f => $"<td data-l=\"{H(c.T(f.Label))}\">{Ui.Control(c, f, have.TryGetValue(r.L("id"), out var h) && h.Line != null ? h.Line : new Row(), $"c{r.L("id")}.").Replace(" required", "")}</td>")}<td>{(have.TryGetValue(r.L("id"), out var k) ? $"<a href=\"{c.U($"app/{m.Name}/{doc.Name}/{k.Doc.L("id")}")}\">{H(c.T("Full result"))}</a>" : "")}</td></tr>")}</tbody></table></div><div class=\"form-actions\"><button class=\"btn btn-primary\">{H(c.T("Save"))}</button></div>"));
    }

    // ---- timetable: a week, with clashes found -----------------------------------------------------------------------
    private static async Task<Page?> Timetable(Ctx c, ScreenDef s, ModuleDef m)
    {
        var e = await Use(c, s["of"]); var grp = Fld(e, s["group"]); var dayF = Fld(e, s["day"]); var slot = Fld(e, s["slot"]); var show = Flds(e, s["show"]); var opts = await OptsOf(c, e, grp); var group = c.Query("group") == "" && opts.Count > 0 ? opts[0].Value : c.Query("group");
        var every = await All(c, e, "", null, slot.Name); var rows = every.Where(r => r.S(grp.Name) == group).ToList(); var slots = every.Select(r => r.S(slot.Name)).Where(x => x != "").Distinct().OrderBy(x => slot.Numeric ? Val.Dec(x) : 0).ThenBy(x => x).ToList(); if (slot.Type == "int") slots = slots.Union(Enumerable.Range(1, 8).Select(i => i.ToString())).OrderBy(Val.Dec).ToList(); if (slots.Count == 0) slots = ["09:00", "10:00", "11:00", "12:00", "14:00", "15:00"];
        var clash = Flds(e, s["clash"]).SelectMany(f => every.Where(r => r.Has(f.Name)).GroupBy(r => (r.S(dayF.Name), r.S(slot.Name), r.S(f.Name))).Where(g => g.Count() > 1).Select(g => (Ids: g.Select(r => r.L("id")).ToList(), Text: $"{(f.IsRef ? g.First().S(f.Name + "__title") : g.Key.Item3)}: {g.Key.Item1} {g.Key.Item2}"))).ToList(); var bad = clash.SelectMany(x => x.Ids).ToHashSet(); var add = c.Can(e, "create");
        string Cell(string d, string t) => $"<td>{Join(rows.Where(r => r.S(dayF.Name) == d && r.S(slot.Name) == t), r => $"<a class=\"slot{When(bad.Contains(r.L("id")), " bad")}\" href=\"{c.U($"app/{m.Name}/{e.Name}/{r.L("id")}/edit")}?back={Url(c.U(c.Path + c.Http.Request.QueryString))}\"><b>{H(r.S("title"))}</b>{Join(show.Where(f => r.Has(f.Name)), f => $"<small>{Ui.Show(c, f, r, false)}</small>")}</a>")}{When(add, $"<a class=\"add noprint\" href=\"{NewUrl(c, m, e.Name, (grp.Name, group), (dayF.Name, d), (slot.Name, t))}\" aria-label=\"{H(c.T("Add"))}\">+</a>")}</td>";
        return new Page("", Bar(c, Pick(c, "group", grp.Label, opts, group)) + When(clash.Count > 0, $"<div class=\"msg msg-error\">{H(c.T("Double booked"))}: {H(string.Join("; ", clash.Select(x => x.Text).Distinct().Take(8)))}</div>") + $"<div class=\"table-wrap\"><table class=\"table week\"><thead><tr><th></th>{Join(dayF.Options, d => $"<th>{H(c.T(d))}</th>")}</tr></thead><tbody>{Join(slots, t => $"<tr><th>{H(t)}</th>{Join(dayF.Options, d => Cell(d, t))}</tr>")}</tbody></table></div>");
    }

    // ---- floor map: beds, tables, rooms, flats as tiles ---------------------------------------------------------------
    private static async Task<Page?> FloorMap(Ctx c, ScreenDef s, ModuleDef m)
    {
        var e = await Use(c, s["of"]); var st = e.Status ?? throw new UserError($"{e.Label} has no status."); if (c.IsPost) { await Move(c, e); return Again(c); }
        var grp = e.F(s["group"]); var show = Flds(e, s["show"]); var rows = await All(c, e, s["where"]); var inUse = new Dictionary<long, Row>(); EntityDef? occ = null; List<FieldDef> os = [];
        if (s["who"].Split('.') is { Length: 2 } wp && await c.Site.Entity(wp[0]) is { } oe && c.Can(oe, "view")) { occ = oe; os = Flds(oe, s["whoshow"]); foreach (var r in await All(c, oe, s["whowhen"], null, "id")) if (r.L(wp[1]) > 0) inUse[r.L(wp[1])] = r; }
        var add = s["new"].Split('.'); var canAdd = add.Length == 2 && await c.Site.Entity(add[0]) is { } ae && c.Can(ae, "create"); var edit = c.Can(e, "edit");
        string Tile(Row r)
        {
            var id = r.L("id"); var v = r.S(st.Name); var o = inUse.GetValueOrDefault(id);
            return $"<article class=\"spot {Tone(v)}\"><header>{Rec(c, m, e, r)}{Ui.Badge(c, v)}</header>{Bits(c, show, r)}{(o == null || occ == null ? "" : $"<p>{Rec(c, m, occ, o)}</p>{Bits(c, os, o)}")}<footer class=\"noprint\">{When(canAdd && v == st.Options[0], $"<a class=\"btn btn-sm btn-primary\" href=\"{NewUrl(c, m, add[0], (add[^1], id.ToString()))}\">{H(c.T(s["newlabel"] == "" ? "Use" : s["newlabel"]))}</a>")}{When(edit, $"<details><summary>{H(c.T("Change"))}</summary>{Join(st.Options.Where(x => x != v), x => Act(c, "move", id, x, x))}</details>")}</footer></article>";
        }
        var groups = grp == null ? [("", rows)] : rows.GroupBy(r => grp.IsRef ? r.S(grp.Name + "__title") : r.S(grp.Name)).OrderBy(g => g.Key).Select(g => (g.Key == "" ? c.T("Other") : g.Key, g.ToList())).ToList(); var free = rows.Count(r => r.S(st.Name) == st.Options[0]);
        return new Page("", Tiles(c, st.Options.Select(o => (o, rows.Count(r => r.S(st.Name) == o).ToString())).Append(("In use", rows.Count == 0 ? "–" : ((rows.Count - free) * 100m / rows.Count).ToString("0", CultureInfo.InvariantCulture) + "%")).ToArray()) + (rows.Count == 0 ? None(c, "None yet.") : Join(groups, g => When(g.Item1 != "", $"<h2 class=\"section\">{H(g.Item1)} <small>{g.Item2.Count}</small></h2>") + $"<div class=\"spots\">{Join(g.Item2, Tile)}</div>"))) { Actions = When(c.Can(e, "create"), $"<a class=\"btn btn-primary\" href=\"{NewUrl(c, m, e.Name)}\">{H(c.T("Add " + e.Label.ToLowerInvariant()))}</a>"), Data = { ["refresh"] = 30 } };
    }

    // ---- flow: a live board that moves work along: waiting rooms, kitchens, packing, labs -----------------------------------
    private static async Task<Page?> Flow(Ctx c, ScreenDef s, ModuleDef m)
    {
        var e = await Use(c, s["of"]); var st = e.Status ?? throw new UserError($"{e.Label} has no status."); if (c.IsPost) { await Move(c, e, s["stamp"]); if (c.Http.Request.Headers.ContainsKey("X-Token")) { await c.Json(new { ok = true }); return null; } return Again(c); }
        var steps = s["states"] == "" ? st.Options : s["states"].Split('>', StringSplitOptions.TrimEntries); var skip = s["skip"].Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries); var date = e.F(s["date"]); var by = e.F(s["by"]); var day = Day(c); var byV = c.Query("by"); var show = Flds(e, s["show"]); var filters = new Dictionary<string, string>(); if (date != null) filters[date.Name] = $"{day}..{day}"; if (by != null && byV != "") filters[by.Name] = byV;
        var rows = await All(c, e, s["where"], filters, date?.Name ?? "id"); var child = s["lines"] == "" ? null : await c.Store.Def(s["lines"]); var lines = new Dictionary<long, List<Row>>(); var cf = child == null ? [] : child.Fields.Where(f => !f.Has("hidden") && !f.Money).Take(3).ToList(); var ids = rows.Where(r => steps.Contains(r.S(st.Name)) && r.S(st.Name) != steps[^1]).Select(r => r.L("id")).ToList();
        if (child != null && ids.Count > 0) { var ls = await c.Db.Query($"SELECT * FROM {child.From} WHERE [parent_id] IN ({string.Join(",", ids.Take(300))}) ORDER BY [id]"); await c.Store.AddRefTitles(child, ls); lines = ls.GroupBy(l => l.L("parent_id")).ToDictionary(g => g.Key, g => g.ToList()); }
        var edit = c.Can(e, "edit"); var sb = new StringBuilder(); var n = 0;
        foreach (var step in steps)
        {
            var here = rows.Where(r => r.S(st.Name) == step).ToList(); var at = Array.IndexOf(steps, step); var last = at == steps.Length - 1; if (last) here = here.OrderByDescending(r => r.L("changed")).Take(15).ToList(); sb.Append($"<section class=\"lane\"><h3>{H(c.T(step))} <small>{rows.Count(r => r.S(st.Name) == step)}</small></h3>");
            foreach (var r in here)
            {
                n++; var id = r.L("id"); var mins = (Site.Now - r.L(last ? "changed" : "created")) / 60; var time = date?.Type == "datetime" && r.S(date.Name).Length > 15 ? r.S(date.Name)[11..16] : ""; var acts = last ? "" : await ActionButtons(c, m, e, r);
                sb.Append($"<article class=\"job{When(!last && date == null && mins > 30, " late")}\"><header>{When(time != "", $"<b>{time}</b> ")}{Rec(c, m, e, r)}{When(date == null && !last, $"<time>{(mins < 90 ? mins + " min" : mins < 2880 ? mins / 60 + " h" : mins / 1440 + " d")}</time>")}</header>{Bits(c, show, r)}{(lines.TryGetValue(id, out var ls) ? $"<ul>{Join(ls, l => $"<li>{Join(cf.Where(f => l.Has(f.Name)), f => $"<span>{Ui.Show(c, f, l, false)}</span> ")}</li>")}</ul>" : "")}<footer class=\"noprint\">{When(edit && !last, Act(c, "move", id, steps[Math.Min(at + 1, steps.Length - 1)], last ? "" : steps[at + 1], "btn btn-sm btn-primary"))}{acts}{When(edit && !last, Join(skip.Where(st.Options.Contains), x => Act(c, "move", id, x, x)))}</footer></article>");
            }
            if (here.Count == 0) sb.Append($"<p class=\"hint\">{H(c.T("Nothing here."))}</p>"); sb.Append("</section>");
        }
        var bar = date == null && by == null ? "" : Bar(c, When(date != null, DayPick(c, day)) + (by == null ? "" : Pick(c, "by", by.Label, await OptsOf(c, e, by), byV, "All")));
        return new Page("", bar + $"<div class=\"lanes\">{sb}</div>") { Actions = When(c.Can(e, "create"), $"<a class=\"btn btn-primary\" href=\"{NewUrl(c, m, e.Name)}\">{H(c.T("Add " + e.Label.ToLowerInvariant()))}</a>"), Data = { ["refresh"] = 20 } };
    }

    // ---- schedule: a day in columns, one per doctor, stylist, room or channel -------------------------------------------------
    private static async Task<Page?> Schedule(Ctx c, ScreenDef s, ModuleDef m)
    {
        var e = await Use(c, s["of"]); var time = Fld(e, s["time"]); var by = Fld(e, s["by"]); var show = Flds(e, s["show"]); var day = Day(c); var len = e.F(s["minutes"]); var fix = Math.Max(15, (int)Val.Lng(s["minutes"])); var from = s["from"] == "" ? 8 : (int)Val.Lng(s["from"]); var to = s["to"] == "" ? 20 : (int)Val.Lng(s["to"]); var cols = await OptsOf(c, e, by);
        var rows = await All(c, e, s["where"], new() { [time.Name] = $"{day}..{day}" }, time.Name); if (rows.Any(r => !r.Has(by.Name))) cols.Add(("", c.T("Not assigned"))); if (cols.Count == 0) return new Page("", None(c, $"Add {by.Label.ToLowerInvariant()} first.")); var slots = (to - from) * 2; var add = c.Can(e, "create"); var sb = new StringBuilder(); var clash = 0;
        for (var i = 0; i < slots; i++) sb.Append($"<span class=\"hour\" style=\"grid-row:{i + 2};grid-column:1\">{(i % 2 == 0 ? $"{from + i / 2:00}:00" : "")}</span>");
        for (var k = 0; k < cols.Count; k++)
        {
            sb.Append($"<b class=\"who\" style=\"grid-column:{k + 2};grid-row:1\">{H(cols[k].Label)}</b>"); if (add) for (var i = 0; i < slots; i++) sb.Append($"<a class=\"gap\" style=\"grid-column:{k + 2};grid-row:{i + 2}\" href=\"{NewUrl(c, m, e.Name, (by.Name, cols[k].Value), (time.Name, $"{day}T{from + i / 2:00}:{(i % 2 == 0 ? "00" : "30")}"))}\" aria-label=\"{H(c.T("Add"))} {from + i / 2:00}:{(i % 2 == 0 ? "00" : "30")}\"></a>"); var end = -1;
            foreach (var r in rows.Where(r => r.S(by.Name) == cols[k].Value))
            {
                var t = r.S(time.Name); if (t.Length < 16) continue; var start = Math.Clamp(((int)Val.Lng(t[11..13]) - from) * 2 + (Val.Lng(t[14..16]) >= 30 ? 1 : 0), 0, slots - 1); var minutes = len != null && r.L(len.Name) > 0 ? r.L(len.Name) : fix; var span = Math.Clamp((int)Math.Ceiling(minutes / 30m), 1, slots - start); var twice = start < end && Tone(r.S(e.Status?.Name ?? "")) != "bad"; if (twice) clash++; end = Math.Max(end, start + span);
                sb.Append($"<a class=\"booked {Tone(r.S(e.Status?.Name ?? ""))}{When(twice, " clash")}\" style=\"grid-column:{k + 2};grid-row:{start + 2}/span {span}\" href=\"{c.U($"app/{m.Name}/{e.Name}/{r.L("id")}")}\"><b>{H(t[11..16])} {H(r.S("title"))}</b>{Join(show.Where(f => r.Has(f.Name)), f => $"<small>{Ui.Show(c, f, r, false)}</small>")}</a>");
            }
        }
        var d = DateTime.Parse(day, CultureInfo.InvariantCulture); string Go(int x, string l) => $"<a class=\"btn btn-sm\" href=\"?day={d.AddDays(x):yyyy-MM-dd}\">{l}</a>";
        return new Page("", Bar(c, Go(-1, "←") + DayPick(c, day) + Go(1, "→") + $"<b>{d:dddd}</b>") + When(clash > 0, $"<div class=\"msg msg-error\">{H(c.T($"{clash} overlap with another booking."))}</div>") + $"<div class=\"day-book-wrap\"><div class=\"day-book\" style=\"--cols:{cols.Count};--slots:{slots}\">{sb}</div></div>");
    }

    // ---- desk: find a person, see what they owe, take the money ---------------------------------------------------------------
    private static async Task<Page?> Desk(Ctx c, ScreenDef s, ModuleDef m)
    {
        var of = await Use(c, s["of"]); var items = await Use(c, s["into"]); var link = Fld(items, s["link"]); var amount = Fld(items, s["amount"]); var show = Flds(of, s["show"]); var ishow = Flds(items, s["columns"]); var id = Val.Lng(c.Query("id")); var q = c.Query("q").Trim();
        var bar = Bar(c, $"<input type=\"search\" name=\"q\" value=\"{H(q)}\" placeholder=\"{H(c.T("Name, number or phone"))}\" aria-label=\"{H(c.T("Search"))}\" autofocus>");
        if (id == 0)
        {
            var due = (await c.Db.Query($"SELECT [{link.Name}] AS p,COUNT(*) AS n,SUM([{amount.Name}]) AS a FROM {items.From} WHERE {EntityStore.Where(items, s["where"], new Row())} GROUP BY [{link.Name}]", WhereArgs(items, s["where"]))).ToDictionary(r => r.L("p"), r => (N: r.L("n"), A: r.D("a")));
            var found = q == "" ? [] : (await c.Store.List(of, new ListQuery { Search = q, Size = 25, Sort = "title", Desc = false })).Rows; if (q == "" && due.Count > 0) { var top = due.Where(x => x.Key > 0).OrderByDescending(x => x.Value.A).Take(25).Select(x => x.Key).ToList(); if (top.Count > 0) { found = await c.Db.Query($"SELECT * FROM {of.From} WHERE [id] IN ({string.Join(",", top)})"); await c.Store.AddRefTitles(of, found); found = found.OrderByDescending(r => due[r.L("id")].A).ToList(); } }
            return new Page("", Tiles(c, ("Still to collect", NumText(c, amount, due.Values.Sum(x => x.A))), ("People", due.Count.ToString())) + bar + When(q == "" && found.Count > 0, $"<h2 class=\"section\">{H(c.T("Owing the most"))}</h2>") + Ui.Table(new[] { of.Label }.Concat(show.Select(f => f.Label)).Append("Due").Select(c.T), found.Select(r => new[] { $"<a href=\"?id={r.L("id")}\"><b>{H(r.S("title"))}</b></a>" }.Concat(show.Select(f => Ui.Show(c, f, r, false))).Append(due.TryGetValue(r.L("id"), out var d) ? $"<b>{NumText(c, amount, d.A)}</b> <small>({d.N})</small>" : "–")), q == "" ? "Nothing is due." : "Nobody found."));
        }
        var who = await c.Store.Load(of.Name, id) ?? throw new NotFound(); await c.Store.AddRefTitles(of, [who]); var open = await All(c, items, s["where"], new() { [link.Name] = id.ToString() }, items.A("date") == "" ? "id" : items.A("date"));
        if (c.IsPost)
        {
            if (!c.Can(items, "edit")) throw new Forbidden(); var picked = c.Form["pick"].Select(Val.Lng).ToHashSet(); var take = open.Where(r => picked.Contains(r.L("id"))).ToList(); if (take.Count == 0) throw new UserError("Tick what is being paid.");
            await c.Db.Tx(async () => { foreach (var r in take) await c.Store.Save(items.Name, await c.Store.Map(items, r, s["set"]), r.L("id"), null, c.Uid); });
            var sum = take.Sum(r => r.D(amount.Name)); await c.Site.Log("payment", $"{c.BaseMoney(sum)} by {c.F("how")} from {who.S("title")} ({string.Join(", ", take.Select(r => r.S("title")))})", c.Uid); c.Msg($"{c.T("Received")} {c.BaseMoney(sum)}."); return c.Redirect($"{c.Path}?id={id}&paid={string.Join(",", take.Select(r => r.L("id")))}");
        }
        var paidIds = c.Query("paid").Split(',').Select(Val.Lng).Where(x => x > 0).ToHashSet(); var all = await All(c, items, "", new() { [link.Name] = id.ToString() }, "changed", true, 30); var done = all.Where(r => open.All(o => o.L("id") != r.L("id"))).ToList(); var slip = all.Where(r => paidIds.Contains(r.L("id"))).ToList();
        var receipt = slip.Count == 0 ? "" : $"<section class=\"card receipt\"><header><h2>{H(c.T("Receipt"))}</h2><button type=\"button\" class=\"btn btn-sm noprint\" onclick=\"print()\">{H(c.T("Print receipt"))}</button></header><div class=\"card-body\"><p><b>{H(await c.Site.Var("site_name"))}</b><br>{DateTime.Now:d MMM yyyy, h:mm tt}<br>{H(c.T("Received from"))} <b>{H(who.S("title"))}</b></p>{Ui.Table(new[] { "For", "Amount" }.Select(c.T), slip.Select(r => new[] { H(r.S("title")) + " " + Join(ishow, f => Ui.Show(c, f, r, false) + " "), NumText(c, amount, r.D(amount.Name) == 0 ? r.D("amount") : r.D(amount.Name)) }), "")}<p>{H(c.T("Total"))}: <b>{NumText(c, amount, slip.Sum(r => r.D(amount.Name) == 0 ? r.D("amount") : r.D(amount.Name)))}</b></p></div></section>";
        var body = open.Count == 0 ? None(c, "Nothing is due.") : PostForm(c, $"<div class=\"table-wrap\"><table class=\"table\"><thead><tr><th></th><th>{H(c.T(items.Label))}</th>{Join(ishow, f => $"<th>{H(c.T(f.Label))}</th>")}<th>{H(c.T(amount.Label))}</th></tr></thead><tbody>{Join(open, r => $"<tr><td><input type=\"checkbox\" name=\"pick\" value=\"{r.L("id")}\" data-sum=\"{Val.Str(r.D(amount.Name))}\" checked aria-label=\"{H(r.S("title"))}\"></td><td>{Rec(c, m, items, r)}</td>{Join(ishow, f => $"<td>{Ui.Show(c, f, r, false)}</td>")}<td>{NumText(c, amount, r.D(amount.Name))}</td></tr>")}</tbody></table></div><div class=\"take\"><span>{H(c.T("To receive"))} <b data-sum-out>{Val.Str(open.Sum(r => r.D(amount.Name)))}</b></span><label>{H(c.T("Paid by"))} <select name=\"how\"><option>Cash</option><option>UPI</option><option>Card</option><option>Bank transfer</option><option>Cheque</option></select></label><button class=\"btn btn-primary\">{H(c.T("Receive payment"))}</button></div>");
        return new Page("", bar + receipt + Ui.Card(who.S("title"), $"<dl class=\"facts\">{Join(show.Where(f => who.Has(f.Name)), f => $"<div><dt>{H(c.T(f.Label))}</dt><dd>{Ui.Show(c, f, who)}</dd></div>")}</dl>", $"<a class=\"btn btn-sm\" href=\"{c.U($"app/{m.Name}/{of.Name}/{id}")}\">{H(c.T("Open"))}</a>") + Ui.Card(c.T("Due now"), body, When(c.Can(items, "create"), $"<a class=\"btn btn-sm\" href=\"{NewUrl(c, m, items.Name, (link.Name, id.ToString()))}\">{H(c.T("Add " + items.Label.ToLowerInvariant()))}</a>")) + Ui.Card(c.T("Paid before"), Ui.Table(new[] { items.Label }.Concat(ishow.Select(f => f.Label)).Select(c.T), done.Take(12).Select(r => new[] { Rec(c, m, items, r) }.Concat(ishow.Select(f => Ui.Show(c, f, r, false)))), c.T("None yet."))));
    }
    private static Row WhereArgs(EntityDef e, string where) { var a = new Row(); EntityStore.Where(e, where, a); return a; }

    // ---- lend: give out and take back, with fines ----------------------------------------------------------------------------------
    private static async Task<Page?> Lend(Ctx c, ScreenDef s, ModuleDef m)
    {
        var e = await Use(c, s["of"]); var item = Fld(e, s["item"]); var who = Fld(e, s["who"]); var taken = Fld(e, s["taken"]); var due = Fld(e, s["due"]); var st = e.Status ?? throw new UserError($"{e.Label} has no status."); var fine = e.F(s["fine"]); var rate = Val.Dec(s["rate"]); var days = s["days"] == "" ? 14 : (int)Val.Lng(s["days"]); var today = DateTime.Today;
        decimal Late(Row r) => DateTime.TryParse(r.S(due.Name), CultureInfo.InvariantCulture, out var d) && d < today ? (today - d).Days : 0;
        if (c.IsPost)
        {
            if (c.F("_act") == "back")
            {
                if (!c.Can(e, "edit")) throw new Forbidden(); var r = await c.Store.Load(e.Name, Val.Lng(c.F("id"))) ?? throw new NotFound(); var row = new Row { [st.Name] = s["back"] }; if (fine != null) row[fine.Name] = Late(r) * rate; await c.Store.Save(e.Name, row, r.L("id"), null, c.Uid); return Again(c, fine != null && Late(r) > 0 ? $"Returned. Fine to collect: {c.BaseMoney(Late(r) * rate)}" : "Returned.");
            }
            if (!c.Can(e, "create")) throw new Forbidden(); await c.Store.Save(e.Name, new Row { [item.Name] = c.F(item.Name), [who.Name] = c.F(who.Name), [taken.Name] = today.ToString("yyyy-MM-dd"), [due.Name] = c.F(due.Name), [st.Name] = s["out"] }, 0, null, c.Uid); return Again(c, "Given out.");
        }
        var q = c.Query("q"); var rows = (await c.Store.List(e, new ListQuery { Where = $"{st.Name} = '{s["out"]}'", Search = q, Sort = due.Name, Desc = false, Size = 300 })).Rows; var late = rows.Count(r => Late(r) > 0);
        return new Page("", Tiles(c, ("Out now", rows.Count.ToString()), ("Overdue", late.ToString()), ("Fines building up", H(c.BaseMoney(rows.Sum(r => Late(r) * rate))))) + When(c.Can(e, "create"), Ui.Card(c.T("Give out"), PostForm(c, $"<div class=\"fields\">{Content.FieldHtml(c, item, new Row())}{Content.FieldHtml(c, who, new Row())}{Content.FieldHtml(c, due, new Row { [due.Name] = today.AddDays(days).ToString("yyyy-MM-dd") })}</div><div class=\"form-actions\"><button class=\"btn btn-primary\">{H(c.T("Give out"))}</button></div>", "form")))
            + $"<h2 class=\"section\">{H(c.T("Take back"))}</h2>" + Bar(c, $"<input type=\"search\" name=\"q\" value=\"{H(q)}\" placeholder=\"{H(c.T("Search"))}\" aria-label=\"{H(c.T("Search"))}\">") + Ui.Table(new[] { item.Label, who.Label, taken.Label, due.Label, "Late", "" }.Select(c.T), rows.Select(r => new[] { Ui.Show(c, item, r), Ui.Show(c, who, r), Ui.Show(c, taken, r), Ui.Show(c, due, r), Late(r) > 0 ? $"<span class=\"badge bad\">{Late(r)} {H(c.T("days"))}</span> {H(rate > 0 ? c.BaseMoney(Late(r) * rate) : "")}" : "", c.Can(e, "edit") ? Act(c, "back", r.L("id"), "", "Returned") : "" }), c.T("Nothing is out.")));
    }

    // ---- run: make one record for each of many, or one document from many ------------------------------------------------------------
    private static async Task<Page?> BatchRun(Ctx c, ScreenDef s, ModuleDef m)
    {
        var of = await Use(c, s["of"]); var make = await Use(c, s["make"], "create"); var link = make.F(s["link"]); var ask = Flds(make, s["ask"]); var once = Flds(make, s["once"]); var grp = of.F(s["group"]); var show = Flds(of, s["show"]); var child = s["lines"] == "" ? null : await c.Store.Def(s["lines"]); var target = child ?? make; var edit = target.F(s["edit"]); var group = c.Query("group");
        var rows = await All(c, of, s["where"], grp == null || group == "" ? null : new() { [grp.Name] = group }, "title", false, 1000); var maps = new Dictionary<long, Row>(); foreach (var r in rows) maps[r.L("id")] = await c.Store.Map(of, r, s["set"]);
        var month = s["month"] == "" ? "" : Regex.IsMatch(c.Query("month"), @"^\d{4}-\d{2}$") ? c.Query("month") : DateTime.Today.ToString("yyyy-MM"); if (s["pull"] != "") await Pull(c, s["pull"], maps, month);
        if (c.IsPost)
        {
            var picked = c.Form["pick"].Select(Val.Lng).ToHashSet(); var take = rows.Where(r => picked.Contains(r.L("id"))).ToList(); if (take.Count == 0) throw new UserError("Tick at least one."); var given = new Row(); foreach (var f in ask) { given[f.Name] = c.F(f.Name); if (f.Required && c.F(f.Name) == "") throw new UserError($"{f.Label} is required."); } var made = 0; var had = 0; long doc = 0;
            void Edit(Row row, long id) { if (edit != null && c.F("e" + id) != "") row[edit.Name] = c.F("e" + id); }
            await c.Db.Tx(async () =>
            {
                if (child != null) { var ls = new List<Row>(); foreach (var r in take) { var l = new Row(maps[r.L("id")]); Edit(l, r.L("id")); ls.Add(l); } doc = await c.Store.Save(make.Name, given, 0, new() { [child.Name] = ls }, c.Uid); return; }
                foreach (var r in take)
                {
                    var row = new Row(maps[r.L("id")]); foreach (var (k, v) in given) if (Val.Str(v) != "") row[k] = v; if (link != null) row[link.Name] = r.L("id"); Edit(row, r.L("id"));
                    if (once.Count > 0 && link != null) { var a = new Row { ["p"] = r.L("id") }; var w = $"[{link.Name}]=@p"; foreach (var f in once) { a["o" + f.Name] = make.F(f.Name) is { } of2 ? c.Store.Normalise(of2, row.Get(f.Name)) : row.Get(f.Name); w += $" AND [{f.Name}]=@o{f.Name}"; } if (await c.Db.Scalar($"SELECT [id] FROM {make.From} WHERE {w}", a) != null) { had++; continue; } }
                    await c.Store.Save(make.Name, row, 0, null, c.Uid); made++;
                }
            });
            if (child != null) { c.Msg(c.T($"{make.Label} made.")); return c.Redirect($"app/{m.Name}/{make.Name}/{doc}"); } c.Msg($"{made} {make.Plural.ToLowerInvariant()} made." + When(had > 0, $" {had} already had one.")); return c.Redirect($"app/{m.Name}/{make.Name}");
        }
        var bar = grp == null && month == "" ? "" : Bar(c, (grp == null ? "" : Pick(c, "group", grp.Label, await OptsOf(c, of, grp), group, "All")) + When(month != "", $"<label>{H(c.T("Month"))} <input type=\"month\" name=\"month\" value=\"{month}\"></label>")); if (rows.Count == 0) return new Page("", bar + None(c, "Nothing to do now.")); var start = new Row(); foreach (var f in ask) start[f.Name] = f.Name.StartsWith("month") ? (month == "" ? DateTime.Today : DateTime.Parse(month + "-01", CultureInfo.InvariantCulture)).ToString("MMMM yyyy", CultureInfo.InvariantCulture) : Default(f, c.Uid); var nums = target.Fields.Where(f => f != edit && maps.Values.Any(x => x.ContainsKey(f.Name)) && f.Numeric).ToList();
        return new Page("", bar + PostForm(c, When(ask.Count > 0, $"<div class=\"fields\">{Join(ask, f => Content.FieldHtml(c, f, start))}</div>") + $"<div class=\"table-wrap\"><table class=\"table\"><thead><tr><th><input type=\"checkbox\" data-check-all checked aria-label=\"{H(c.T("All"))}\"></th><th>{H(c.T(of.Label))}</th>{Join(show, f => $"<th>{H(c.T(f.Label))}</th>")}{Join(nums, f => $"<th>{H(c.T(f.Label))}</th>")}{(edit == null ? "" : $"<th>{H(c.T(edit.Label))}</th>")}</tr></thead><tbody>{Join(rows, r => $"<tr><td><input type=\"checkbox\" name=\"pick\" value=\"{r.L("id")}\" checked aria-label=\"{H(r.S("title"))}\"></td><td>{Rec(c, m, of, r)}</td>{Join(show, f => $"<td>{Ui.Show(c, f, r, false)}</td>")}{Join(nums, f => $"<td>{NumText(c, f, maps[r.L("id")].D(f.Name))}</td>")}{(edit == null ? "" : $"<td><input type=\"number\" step=\"any\" min=\"0\" name=\"e{r.L("id")}\" value=\"{Val.Str(maps[r.L("id")].D(edit.Name))}\" aria-label=\"{H(c.T(edit.Label))}\"></td>")}</tr>")}</tbody></table></div><div class=\"form-actions\"><button class=\"btn btn-primary\">{H(c.T(s["button"] == "" ? "Make them" : s["button"]))}</button></div>", "form"));
    }

    // ---- profile: everything about one person or thing, in time order ----------------------------------------------------------------------
    private static async Task<Page?> Profile(Ctx c, ScreenDef s, ModuleDef m)
    {
        var e = await Use(c, s["of"]); var id = Val.Lng(c.Query("id")); var q = c.Query("q").Trim(); var bar = Bar(c, $"<input type=\"search\" name=\"q\" value=\"{H(q)}\" placeholder=\"{H(c.T("Name, number or phone"))}\" aria-label=\"{H(c.T("Search"))}\" autofocus>"); var show = Flds(e, s["show"]);
        if (id == 0) { var (found, total) = await c.Store.List(e, new ListQuery { Search = q, Size = 30, Sort = q == "" ? "changed" : "title", Desc = q == "" }); return new Page("", bar + When(q == "", $"<h2 class=\"section\">{H(c.T("Recent"))}</h2>") + Ui.Table(show.Select(f => f.Label).Prepend(e.Label).Select(c.T), found.Select(r => show.Select(f => Ui.Show(c, f, r, false)).Prepend($"<a href=\"?id={r.L("id")}\"><b>{H(r.S("title"))}</b></a>")), total == 0 && q == "" ? "None yet." : "Nobody found.")) { Actions = When(c.Can(e, "create"), $"<a class=\"btn btn-primary\" href=\"{NewUrl(c, m, e.Name)}\">{H(c.T("Add " + e.Label.ToLowerInvariant()))}</a>") }; }
        var r0 = await c.Store.Load(e.Name, id) ?? throw new NotFound(); await c.Store.AddRefTitles(e, [r0]); var alert = Flds(e, s["alert"]).Where(f => r0.Has(f.Name)).ToList(); var photo = e.Fields.FirstOrDefault(f => f.Type == "image" && r0.Has(f.Name)); var items = new List<(string When, string Kind, string Html)>(); var adds = ""; var counts = new List<(string, string)>();
        foreach (var o in (await c.Site.Entities()).Values.Where(o => o.Sql == "" && o.Parent == "" && !o.Has("hidden") && !o.Name.StartsWith("sys_") && c.Can(o, "view"))) foreach (var f in o.Fields.Where(f => f.Type == "ref" && f.Arg == e.Name).Take(1))
        {
            if (c.Can(o, "create")) adds += $"<a class=\"btn btn-sm\" href=\"{NewUrl(c, m, o.Name, (f.Name, id.ToString()))}\">{Icon("plus")} {H(c.T(o.Label))}</a>"; var rows = await All(c, o, "", new() { [f.Name] = id.ToString() }, "id", true, 60); if (rows.Count == 0) continue; counts.Add((o.Plural, rows.Count.ToString())); var date = o.F(o.A("date")) ?? o.Fields.FirstOrDefault(x => x.Type is "date" or "datetime"); var fs = o.Fields.Where(x => x != f && x != date && x.Type is not ("secret" or "image" or "file" or "status") && !x.Has("hidden") && x.Name != o.A("title")).ToList(); var st = o.Status;
            foreach (var r in rows) items.Add((date != null && r.Has(date.Name) ? r.S(date.Name) : DateTimeOffset.FromUnixTimeSeconds(r.L("created")).ToLocalTime().ToString("yyyy-MM-ddTHH:mm"), o.Plural, $"<b>{H(c.T(o.Label))}</b> {Rec(c, m, o, r)} {(st != null ? Ui.Badge(c, r.S(st.Name)) : "")}<p>{Bits(c, fs.Where(x => r.Has(x.Name)).Take(6).ToList(), r)}</p>"));
        }
        var trend = "";
        if (s["trend"].Split(':') is { Length: 2 } tp && tp[0].Split('.') is { Length: 3 } src && await c.Site.Entity(src[0]) is { } te && c.Can(te, "view"))
        {
            var tf = Flds(te, tp[1]); var data = (await All(c, te, "", new() { [src[1]] = id.ToString() }, src[2], true, 20)).AsEnumerable().Reverse().Where(r => tf.Any(f => r.D(f.Name) != 0)).ToList();
            if (data.Count > 1) trend = Ui.Card(c.T("Over time"), Charts.Render(c, "Line", new ChartData(data.Select(r => DateTime.TryParse(r.S(src[2]), CultureInfo.InvariantCulture, out var d) ? d.ToString("d MMM", Locale.Now) : "").ToList(), tf.Select(f => c.T(f.Label)).ToList(), tf.Select(f => data.Select(r => r.D(f.Name)).ToList()).ToList()), "Over time"));
        }
        var kind = c.Query("kind"); var shown = items.Where(i => kind == "" || i.Kind == kind).OrderByDescending(i => i.When).Take(150).ToList();
        return new Page("", bar + $"<section class=\"person\">{(photo == null ? "" : $"<img src=\"{H(r0.S(photo.Name))}\" alt=\"\">")}<div><h2>{H(r0.S("title"))}</h2><div class=\"bits\">{Bits(c, show, r0)}</div>{Join(alert, f => $"<p class=\"alert\"><b>{H(c.T(f.Label))}:</b> {Ui.Show(c, f, r0, false)}</p>")}</div><a class=\"btn btn-sm noprint\" href=\"{c.U($"app/{m.Name}/{e.Name}/{id}")}\">{H(c.T("Open"))}</a></section><div class=\"btn-row noprint\">{await ActionButtons(c, m, e, r0)}{adds}</div>" + When(counts.Count > 0, $"<div class=\"chips noprint\"><a href=\"?id={id}\"{When(kind == "", " aria-current=\"true\"")}>{H(c.T("Everything"))}</a>{Join(counts, x => $"<a href=\"?id={id}&amp;kind={Url(x.Item1)}\"{When(kind == x.Item1, " aria-current=\"true\"")}>{H(c.T(x.Item1))} {x.Item2}</a>")}</div>") + trend + (shown.Count == 0 ? None(c, "Nothing recorded yet.") : $"<ol class=\"timeline\">{Join(shown, i => $"<li><time>{(DateTime.TryParse(i.When, CultureInfo.InvariantCulture, out var d) ? d.ToString(i.When.Length > 10 ? "d MMM yyyy, h:mm tt" : "d MMM yyyy") : H(i.When))}</time><div>{i.Html}</div></li>")}</ol>"));
    }

    // ---- pivot: rows across months or choices -------------------------------------------------------------------------------------------------
    private static async Task<Page?> Pivot(Ctx c, ScreenDef s, ModuleDef m)
    {
        var e = await Use(c, s["of"]); var rf = Fld(e, s["rows"]); var cf = Fld(e, s["cols"]); var sum = e.F(s["sum"]); var time = cf.Type is "date" or "datetime"; var year = Val.Lng(c.Query("year")) is var y and > 1990 and < 2200 ? (int)y : DateTime.Today.Month >= 4 ? DateTime.Today.Year : DateTime.Today.Year - 1; var args = new Row(); var w = EntityStore.Where(e, s["where"], args, c.Uid); if (time) { args["a"] = $"{year}-04-01"; args["b"] = $"{year + 1}-03-31T99"; w += $" AND [{cf.Name}]>=@a AND [{cf.Name}]<=@b"; }
        var key = time ? c.Db.Kind == DbKind.SqlServer ? $"LEFT([{cf.Name}],7)" : $"SUBSTR([{cf.Name}],1,7)" : $"[{cf.Name}]"; var data = await c.Db.Query($"SELECT [{rf.Name}],{key} AS k,{(sum == null ? "COUNT(*)" : $"SUM([{sum.Name}])")} AS v FROM {e.From} WHERE {w} GROUP BY [{rf.Name}],{key}", args); await c.Store.AddRefTitles(new EntityDef { Fields = [rf] }, data); if (cf.IsRef) { foreach (var r in data) r[cf.Name] = r.Get("k"); await c.Store.AddRefTitles(new EntityDef { Fields = [cf] }, data); }
        string RowName(Row r) => rf.IsRef ? r.S(rf.Name + "__title") : r.S(rf.Name); var cols = time ? Enumerable.Range(0, 12).Select(i => new DateTime(year, 4, 1).AddMonths(i)).Select(d => (K: d.ToString("yyyy-MM"), L: d.ToString("MMM", Locale.Now))).ToList() : cf.Type is "select" or "status" ? cf.Options.Select(o => (K: o, L: c.T(o))).ToList() : data.Select(r => (K: r.S("k"), L: cf.IsRef ? r.S(cf.Name + "__title") : r.S("k"))).Distinct().Take(40).ToList();
        var rows = data.GroupBy(RowName).Select(g => (Name: g.Key == "" ? c.T("Not set") : g.Key, V: g.GroupBy(r => r.S("k")).ToDictionary(x => x.Key, x => x.Sum(r => r.D("v"))))).OrderByDescending(r => r.V.Values.Sum()).ToList(); var max = Math.Max(1, data.Select(r => Math.Abs(r.D("v"))).DefaultIfEmpty(0).Max());
        string Cell(decimal v) => v == 0 ? "<td class=\"nil\">–</td>" : $"<td class=\"heat\" style=\"--h:{(Math.Abs(v) / max * 55).ToString("0", CultureInfo.InvariantCulture)}%\">{NumText(c, sum, v)}</td>";
        return new Page("", When(time, Bar(c, $"<label>{H(c.T("Financial year from April"))} <input type=\"number\" name=\"year\" value=\"{year}\" min=\"2000\" max=\"2100\" data-auto></label>")) + (rows.Count == 0 ? None(c, "Nothing to show yet.") : $"<div class=\"table-wrap\"><table class=\"table pivot\"><thead><tr><th>{H(c.T(rf.Label))}</th>{Join(cols, x => $"<th>{H(x.L)}</th>")}<th>{H(c.T("Total"))}</th></tr></thead><tbody>{Join(rows, r => $"<tr><th>{H(r.Name)}</th>{Join(cols, x => Cell(r.V.GetValueOrDefault(x.K)))}<td><b>{NumText(c, sum, r.V.Values.Sum())}</b></td></tr>")}<tr class=\"total\"><td>{H(c.T("Total"))}</td>{Join(cols, x => $"<td>{NumText(c, sum, rows.Sum(r => r.V.GetValueOrDefault(x.K)))}</td>")}<td>{NumText(c, sum, rows.Sum(r => r.V.Values.Sum()))}</td></tr></tbody></table></div>"));
    }

    // ---- tools: small calculators staff reach for -------------------------------------------------------------------------------------------------
    private static async Task<Page?> Tool(Ctx c, ScreenDef s, ModuleDef m)
    {
        decimal N(string k, decimal d) => c.Query(k) == "" ? d : Val.Dec(c.Query(k)); string In(string k, string label, decimal v, string step = "any") => $"<label>{H(c.T(label))} <input type=\"number\" step=\"{step}\" min=\"0\" name=\"{k}\" value=\"{Val.Str(v)}\"></label>"; string M(decimal v) => H(c.BaseMoney(v)); await Task.CompletedTask;
        switch (s["name"])
        {
            case "emi":
            {
                var p = N("p", 2500000); var rate = Math.Clamp(N("r", 8.5m), 0, 60); var years = Math.Clamp(N("y", 20), 0.1m, 40); var n = (int)Math.Max(1, Math.Round(years * 12)); var i = rate / 1200; var f = (decimal)Math.Pow((double)(1 + i), n); var emi = i == 0 ? p / n : p * i * f / (f - 1); var bal = p; var by = new List<(int Y, decimal P, decimal I, decimal B)>(); decimal yp = 0, yi = 0;
                for (var k = 1; k <= n; k++) { var it = bal * i; var pr = Math.Min(bal, emi - it); bal -= pr; yp += pr; yi += it; if (k % 12 == 0 || k == n) { by.Add(((k + 11) / 12, yp, yi, Math.Max(0, bal))); yp = yi = 0; } }
                return new Page("", Bar(c, In("p", "Loan amount", p) + In("r", "Interest % a year", rate) + In("y", "Years", years)) + Tiles(c, ("Monthly instalment", M(emi)), ("Total interest", M(emi * n - p)), ("Total to pay", M(emi * n))) + Ui.Table(new[] { "Year", "Principal", "Interest", "Left to pay" }.Select(c.T), by.Select(x => new[] { x.Y.ToString(), M(x.P), M(x.I), M(x.B) }), ""));
            }
            case "gold":
            {
                var rates = await c.Site.Entity("jw_rate") == null ? [] : await c.Db.Query($"SELECT * FROM {{jw_rate}} ORDER BY [day] DESC,[id] DESC{c.Db.Limit(50)}"); var latest = rates.GroupBy(r => r.S("metal")).Select(g => g.First()).ToList(); var gross = N("g", 10); var stone = N("s", 0); var rate = N("rate", latest.FirstOrDefault(r => r.S("metal") == "Gold 22K")?.D("rate") ?? 0); var waste = N("w", 8); var making = N("m", 500); var sv = N("sv", 0); var net = Math.Max(0, gross - stone); var gold = net * rate; var wv = gold * waste / 100; var mk = net * making; var sub = gold + wv + mk + sv; var gst = Math.Round(sub * 0.03m, 2); var old = N("old", 0) * N("or", rate);
                return new Page("", When(latest.Count > 0, Tiles(c, latest.Select(r => (r.S("metal"), M(r.D("rate")))).ToArray())) + Bar(c, In("g", "Gross weight (g)", gross) + In("s", "Stone weight (g)", stone) + In("rate", "Rate per gram", rate) + In("w", "Wastage %", waste) + In("m", "Making per gram", making) + In("sv", "Stone value", sv) + In("old", "Old gold (g)", N("old", 0)) + In("or", "Old gold rate", N("or", rate))) + $"<table class=\"totals\">{Join(new[] { ($"Metal, {Val.Str(net)} g", gold), ("Wastage", wv), ("Making charges", mk), ("Stones", sv), ("GST 3%", gst), ("Old gold exchange", -old), ("To pay", sub + gst - old) }, x => $"<tr><th>{H(c.T(x.Item1))}</th><td>{M(x.Item2)}</td></tr>")}</table>");
            }
            case "gst":
            {
                var a = N("a", 1000); var r = N("r", 18); var incl = c.Query("t") == "incl"; var bas = incl ? a * 100 / (100 + r) : a; var tax = bas * r / 100;
                return new Page("", Bar(c, In("a", "Amount", a) + $"<label>{H(c.T("GST rate"))} <select name=\"r\">{Ui.Options(new[] { "0", "0.25", "3", "5", "12", "18", "28", "40" }.Select(x => (x, x + "%")), Val.Str(r))}</select></label><label>{H(c.T("The amount"))} <select name=\"t\">{Ui.Options([("excl", c.T("is before tax")), ("incl", c.T("includes tax"))], incl ? "incl" : "excl")}</select></label>") + Tiles(c, ("Before tax", M(bas)), ("CGST", M(tax / 2)), ("SGST", M(tax / 2)), ("IGST, other state", M(tax)), ("With tax", M(bas + tax))));
            }
            case "land":
            {
                var v = N("v", 1); var units = new[] { ("Acre", 4046.8564224m), ("Hectare", 10000m), ("Square metre", 1m), ("Square foot", 0.09290304m), ("Square yard (gaj)", 0.83612736m), ("Cent", 40.468564224m), ("Guntha", 101.17141056m), ("Ground (Tamil Nadu)", 222.967296m) }; var u = c.Query("u"); var from = units.FirstOrDefault(x => x.Item1 == u); if (from.Item1 == null) from = units[0]; var sqm = v * from.Item2; var seed = N("seed", 0); var acres = sqm / 4046.8564224m;
                return new Page("", Bar(c, In("v", "Area", v) + $"<label>{H(c.T("Unit"))} <select name=\"u\">{Ui.Options(units.Select(x => (x.Item1, c.T(x.Item1))), from.Item1)}</select></label>" + In("seed", "Seed or input per acre", seed)) + Tiles(c, units.Select(x => (x.Item1, H((sqm / x.Item2).ToString("#,0.####", CultureInfo.InvariantCulture)))).ToArray()) + When(seed > 0, Tiles(c, ("Needed for this area", H((seed * acres).ToString("#,0.##", CultureInfo.InvariantCulture))))));
            }
            default:
            {
                var bill = N("b", 1000); var people = Math.Max(1, N("n", 4)); var tip = N("t", 0); var all = bill * (1 + tip / 100); return new Page("", Bar(c, In("b", "Bill", bill) + In("n", "People", people, "1") + In("t", "Tip %", tip)) + Tiles(c, ("Total", M(all)), ("Each pays", M(all / people))));
            }
        }
    }

    // ---- pipeline: a board with money on it --------------------------------------------------------------------------------------------------------
    private static async Task<Page?> Pipeline(Ctx c, ScreenDef s, ModuleDef m)
    {
        var e = await Use(c, s["of"]); var st = e.Status ?? throw new UserError($"{e.Label} has no status."); var sum = e.F(s["sum"]); var show = Flds(e, s["show"]); var who = e.F(s["by"]); var v = c.Query("by"); var rows = await All(c, e, s["where"], who == null || v == "" ? null : new() { [who.Name] = v }, "id", true, 500); var win = s["won"] == "" ? st.Options[^1] : s["won"]; var lost = s["lost"]; var closed = rows.Count(r => r.S(st.Name) == win || r.S(st.Name) == lost); decimal T(IEnumerable<Row> l) => sum == null ? l.Count() : l.Sum(r => r.D(sum.Name)); var open = rows.Where(r => r.S(st.Name) != win && r.S(st.Name) != lost).ToList();
        string Lane(string o) { var l = rows.Where(r => r.S(st.Name) == o).ToList(); return $"<section data-status=\"{H(o)}\"><h3>{H(c.T(o))} <small>{l.Count}</small></h3>{When(sum != null, $"<p class=\"lane-sum\">{NumText(c, sum, T(l))}</p>")}{Join(l.Take(60), r => $"<a class=\"card-mini\" draggable=\"true\" data-id=\"{r.L("id")}\" href=\"{c.U($"app/{m.Name}/{e.Name}/{r.L("id")}")}\"><b>{H(r.S("title"))}</b>{(sum == null ? "" : $"<small>{NumText(c, sum, r.D(sum.Name))}</small>")}{Join(show.Where(f => r.Has(f.Name)), f => $"<small>{Ui.Show(c, f, r, false)}</small>")}</a>")}</section>"; }
        return new Page("", (who == null ? "" : Bar(c, Pick(c, "by", who.Label, await OptsOf(c, e, who), v, "Everyone"))) + Tiles(c, ("Open", open.Count.ToString()), (sum == null ? "Open records" : "Open value", NumText(c, sum, T(open))), (win, NumText(c, sum, T(rows.Where(r => r.S(st.Name) == win)))), ("Success rate", closed == 0 ? "–" : (rows.Count(r => r.S(st.Name) == win) * 100m / closed).ToString("0", CultureInfo.InvariantCulture) + "%")) + $"<div class=\"board\" data-board=\"{c.U($"app/{m.Name}/{e.Name}")}\" data-token=\"{c.Token()}\">{Join(st.Options, Lane)}</div>") { Actions = When(c.Can(e, "create"), $"<a class=\"btn btn-primary\" href=\"{NewUrl(c, m, e.Name)}\">{H(c.T("Add " + e.Label.ToLowerInvariant()))}</a>") };
    }

    // ---- gantt: what runs when ---------------------------------------------------------------------------------------------------------------------------
    private static async Task<Page?> Gantt(Ctx c, ScreenDef s, ModuleDef m)
    {
        var e = await Use(c, s["of"]); var a = Fld(e, s["start"]); var b = e.F(s["end"]); var by = e.F(s["by"]); var months = s["months"] == "" ? 3 : (int)Val.Lng(s["months"]); var from = DateTime.TryParse(c.Query("from"), CultureInfo.InvariantCulture, out var x) ? new DateTime(x.Year, x.Month, 1) : new DateTime(DateTime.Today.Year, DateTime.Today.Month, 1); var to = from.AddMonths(months); var days = (to - from).Days;
        DateTime? D(Row r, FieldDef? f) => f != null && DateTime.TryParse(r.S(f.Name), CultureInfo.InvariantCulture, out var d) ? d.Date : null; string P(double v) => (v * 100 / days).ToString("0.##", CultureInfo.InvariantCulture); var rows = (await All(c, e, s["where"], null, a.Name)).Where(r => D(r, a) is { } d && d < to && (D(r, b) ?? d) >= from).ToList();
        string One(Row r) { var d1 = D(r, a)!.Value; var d2 = D(r, b) ?? d1; if (d2 < d1) d2 = d1; var l = Math.Max(0, (d1 - from).Days); var w = Math.Max(1, Math.Min(days, (d2 - from).Days + 1) - l); return $"<div class=\"gline\"><span>{Rec(c, m, e, r)}</span><div><a class=\"gbar {Tone(r.S(e.Status?.Name ?? ""))}\" style=\"left:{P(l)}%;width:{P(w)}%\" href=\"{c.U($"app/{m.Name}/{e.Name}/{r.L("id")}")}\" title=\"{H(r.S("title"))}: {d1:d MMM} – {d2:d MMM}\"></a></div></div>"; }
        var groups = rows.GroupBy(r => by == null ? "" : by.IsRef ? r.S(by.Name + "__title") : r.S(by.Name)).OrderBy(g => g.Key); var now = (DateTime.Today - from).Days;
        return new Page("", $"<div class=\"cal-head noprint\"><a class=\"btn btn-sm\" href=\"?from={from.AddMonths(-1):yyyy-MM-dd}\">←</a><b>{from:MMM yyyy} – {to.AddDays(-1):MMM yyyy}</b><a class=\"btn btn-sm\" href=\"?from={from.AddMonths(1):yyyy-MM-dd}\">→</a></div>" + (rows.Count == 0 ? None(c, "Nothing in these months.") : $"<div class=\"gantt\"><div class=\"gline ghead\"><span></span><div>{Join(Enumerable.Range(0, months), i => $"<b style=\"left:{P((from.AddMonths(i) - from).Days)}%\">{from.AddMonths(i):MMM}</b>")}{When(now >= 0 && now < days, $"<i class=\"today\" style=\"left:{P(now)}%\"></i>")}</div></div>{Join(groups, g => When(by != null, $"<h3>{H(g.Key == "" ? c.T("Not set") : g.Key)}</h3>") + Join(g, One))}</div>")) { Actions = When(c.Can(e, "create"), $"<a class=\"btn btn-primary\" href=\"{NewUrl(c, m, e.Name)}\">{H(c.T("Add " + e.Label.ToLowerInvariant()))}</a>") };
    }

    // ---- statement: an account with a running balance -------------------------------------------------------------------------------------------------------
    private static async Task<Page?> Statement(Ctx c, ScreenDef s, ModuleDef m)
    {
        var e = await Use(c, s["of"]); var id = Val.Lng(c.Query("id")); var opts = (await c.Db.Query($"SELECT [id],[title] FROM {e.From} ORDER BY [title]{c.Db.Limit(2000)}")).Select(r => (r.S("id"), r.S("title"))).ToList(); if (id == 0 && opts.Count > 0) id = Val.Lng(opts[0].Item1); var fy = new DateTime(DateTime.Today.Month >= 4 ? DateTime.Today.Year : DateTime.Today.Year - 1, 4, 1).ToString("yyyy-MM-dd"); var from = c.Query("from") == "" ? fy : c.Query("from"); var to = c.Query("to") == "" ? DateTime.Today.ToString("yyyy-MM-dd") : c.Query("to"); var bar = Bar(c, Pick(c, "id", e.Label, opts, id.ToString()) + DayPick(c, from, "from", "From") + DayPick(c, to, "to", "To")); if (id == 0) return new Page("", bar + None(c, "None yet."));
        var all = new List<(string Day, string What, string Html, decimal Up, decimal Down)>();
        foreach (var (side, spec) in new[] { ("plus", s["plus"]), ("minus", s["minus"]) }) foreach (var one in spec.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            // entity.link.amount.date [where condition]
            var cut = one.IndexOf(" where ", StringComparison.Ordinal); var p = (cut < 0 ? one : one[..cut]).Split('.'); if (await c.Site.Entity(p[0]) is not { } o || !c.Can(o, "view")) continue; var date = o.F(p[3])?.Name ?? (EntityDef.Reserved.Contains(p[3]) ? p[3] : throw new UserError($"{o.Label} has no field {p[3]}.")); string Day(Row r) => date is "created" or "changed" ? DateTimeOffset.FromUnixTimeSeconds(r.L(date)).ToLocalTime().ToString("yyyy-MM-dd") : r.S(date) is { Length: >= 10 } d ? d[..10] : "";
            foreach (var r in await All(c, o, cut < 0 ? "" : one[(cut + 7)..], new() { [p[1]] = id.ToString() }, date, false, 5000)) { var v = r.D(p[2]); all.Add((Day(r), o.Label, Rec(c, m, o, r), side == "plus" ? v : 0, side == "minus" ? v : 0)); }
        }
        var open = all.Where(x => string.CompareOrdinal(x.Day, from) < 0).Sum(x => x.Up - x.Down); var run = open; var rows = new List<string[]> { new[] { "", H(c.T("Brought forward")), "", "", $"<b>{H(c.BaseMoney(open))}</b>" } }; var now = all.Where(x => string.CompareOrdinal(x.Day, from) >= 0 && string.CompareOrdinal(x.Day, to) <= 0).OrderBy(x => x.Day, StringComparer.Ordinal).ToList(); string M(decimal v) => v == 0 ? "" : H(c.BaseMoney(v));
        foreach (var x in now) { run += x.Up - x.Down; rows.Add([DateTime.TryParse(x.Day, CultureInfo.InvariantCulture, out var d) ? d.ToString("d MMM yyyy", Locale.Now) : "", $"{H(c.T(x.What))} {x.Html}", M(x.Up), M(x.Down), H(c.BaseMoney(run))]); } var name = opts.FirstOrDefault(o => o.Item1 == id.ToString()).Item2;
        return new Page("", bar + $"<h2 class=\"section\">{H(name)}</h2>" + Tiles(c, (s["up"] == "" ? "Billed" : s["up"], H(c.BaseMoney(now.Sum(x => x.Up)))), (s["down"] == "" ? "Paid" : s["down"], H(c.BaseMoney(now.Sum(x => x.Down)))), ("Balance", H(c.BaseMoney(run)))) + Ui.Table(new[] { "Date", "Details", s["up"] == "" ? "Billed" : s["up"], s["down"] == "" ? "Paid" : s["down"], "Balance" }.Select(c.T), rows, ""));
    }

    // ---- labels: identity cards, price tags, shelf labels, with a bar code ------------------------------------------------------------------------------------------
    private static async Task<Page?> Labels(Ctx c, ScreenDef s, ModuleDef m)
    {
        var e = await Use(c, s["of"]); var grp = e.F(s["group"]); var g = c.Query("group"); var opts = grp == null ? [] : await OptsOf(c, e, grp); if (g == "" && opts.Count > 0) g = opts[0].Value; var show = Flds(e, s["show"]); var code = e.F(s["code"]); var img = e.Fields.FirstOrDefault(f => f.Type == "image"); var site = await c.Site.Var("site_name"); var copies = Math.Clamp((int)Math.Max(1, Val.Lng(c.Query("n"))), 1, 50);
        var rows = await All(c, e, s["where"], grp == null ? null : new() { [grp.Name] = g }, "title", false, 300);
        string One(Row r) => $"<article class=\"label-card {H(s["look"])}\"><header>{H(site)}</header>{(s["look"] == "id" && img != null && r.Has(img.Name) ? $"<img src=\"{H(r.S(img.Name))}\" alt=\"\">" : "")}<b>{H(r.S("title"))}</b>{Bits(c, show, r)}{(code != null && r.Has(code.Name) ? Barcode(r.S(code.Name)) : "")}</article>";
        return new Page("", Bar(c, (grp == null ? "" : Pick(c, "group", grp.Label, opts, g)) + $"<label>{H(c.T("Copies of each"))} <input type=\"number\" name=\"n\" min=\"1\" max=\"50\" value=\"{copies}\"></label>") + (rows.Count == 0 ? None(c, "None yet.") : $"<div class=\"label-sheet\">{Join(rows.SelectMany(r => Enumerable.Repeat(r, copies)), One)}</div>"));
    }

    private const string Code39Chars = "0123456789ABCDEFGHIJKLMNOPQRSTUVWXYZ-. *";
    private static readonly string[] Code39 = ["nnnwwnwnn", "wnnwnnnnw", "nnwwnnnnw", "wnwwnnnnn", "nnnwwnnnw", "wnnwwnnnn", "nnwwwnnnn", "nnnwnnwnw", "wnnwnnwnn", "nnwwnnwnn", "wnnnnwnnw", "nnwnnwnnw", "wnwnnwnnn", "nnnnwwnnw", "wnnnwwnnn", "nnwnwwnnn", "nnnnnwwnw", "wnnnnwwnn", "nnwnnwwnn", "nnnnwwwnn", "wnnnnnnww", "nnwnnnnww", "wnwnnnnwn", "nnnnwnnww", "wnnnwnnwn", "nnwnwnnwn", "nnnnnnwww", "wnnnnnwwn", "nnwnnnwwn", "nnnnwnwwn", "wwnnnnnnw", "nwwnnnnnw", "wwwnnnnnn", "nwnnwnnnw", "wwnnwnnnn", "nwwnwnnnn", "nwnnnnwnw", "wwnnnnwnn", "nwwnnnwnn", "nwnnwnwnn"];
    /// <summary>A Code 39 bar code, which any scanner reads.</summary>
    private static string Barcode(string text)
    {
        var t = Regex.Replace(text.ToUpperInvariant(), @"[^0-9A-Z\-. ]", ""); if (t == "") return ""; var x = 0; var sb = new StringBuilder();
        foreach (var ch in "*" + t + "*") { var p = Code39[Code39Chars.IndexOf(ch)]; for (var i = 0; i < 9; i++) { var w = p[i] == 'w' ? 3 : 1; if (i % 2 == 0) sb.Append($"<rect x=\"{x}\" width=\"{w}\" height=\"30\"/>"); x += w; } x++; }
        return $"<svg class=\"barcode\" viewBox=\"-10 0 {x + 20} 40\" role=\"img\" aria-label=\"{H(text)}\">{sb}<text x=\"{x / 2}\" y=\"39\" text-anchor=\"middle\" font-size=\"9\">{H(text)}</text></svg>";
    }

    // ---- rank: merit lists and leader boards -----------------------------------------------------------------------------------------------------------------------------
    private static async Task<Page?> Rank(Ctx c, ScreenDef s, ModuleDef m)
    {
        var e = await Use(c, s["of"]); var value = Fld(e, s["value"]); var name = Fld(e, s["name"]); var grp = e.F(s["group"]); var opts = grp == null ? [] : await OptsOf(c, e, grp); var g = c.Query("group") == "" && opts.Count > 0 ? opts[0].Value : c.Query("group"); var show = Flds(e, s["show"]); var pass = Val.Dec(s["pass"]); var rows = await All(c, e, s["where"], grp == null ? null : new() { [grp.Name] = g }, value.Name, true, 1000); var place = 0; var last = decimal.MinValue; var list = new List<string[]>(); var i = 0;
        foreach (var r in rows) { i++; var v = r.D(value.Name); if (v != last) { place = i; last = v; } list.Add([$"<b class=\"place p{Math.Min(place, 4)}\">{place}</b>", Ui.Show(c, name, r), .. show.Select(f => Ui.Show(c, f, r, false)), $"<b>{NumText(c, value, v)}{When(value.Type == "percent" || value.Name == "percent", "%")}</b>", pass > 0 ? Ui.Badge(c, v >= pass ? "Passed" : "Failed") : ""]); } var vals = rows.Select(r => r.D(value.Name)).ToList();
        return new Page("", When(grp != null, Bar(c, Pick(c, "group", grp?.Label ?? "", opts, g))) + When(vals.Count > 0, Tiles(c, ("Highest", NumText(c, value, vals.DefaultIfEmpty(0).Max())), ("Average", NumText(c, value, vals.DefaultIfEmpty(0).Average())), pass > 0 ? ("Passed", $"{vals.Count(v => v >= pass)} / {vals.Count}") : ("Count", vals.Count.ToString()))) + Ui.Table(new[] { "Place", name.Label }.Concat(show.Select(f => f.Label)).Concat(new[] { value.Label, "" }).Select(c.T), list, c.T("Nothing to show yet.")));
    }

    // ---- find: search with filters and ranges ---------------------------------------------------------------------------------------------------------------------------------
    private static async Task<Page?> Find(Ctx c, ScreenDef s, ModuleDef m)
    {
        var e = await Use(c, s["of"]); var facets = Flds(e, s["facets"]); var ranges = Flds(e, s["range"]); var show = Flds(e, s["show"]); var img = e.Fields.FirstOrDefault(f => f.Type == "image"); var q = c.Query("q"); var where = s["where"]; var bar = new StringBuilder($"<input type=\"search\" name=\"q\" value=\"{H(q)}\" placeholder=\"{H(c.T("Search"))}\" aria-label=\"{H(c.T("Search"))}\">"); var filters = new Dictionary<string, string>();
        foreach (var f in facets) { var v = c.Query(f.Name); if (v != "") filters[f.Name] = v; bar.Append(Pick(c, f.Name, f.Label, await OptsOf(c, e, f), v, "Any")); } foreach (var f in ranges) { var a = c.Query(f.Name + "_from"); var b = c.Query(f.Name + "_to"); if (a != "") where += $"{When(where != "", " and ")}{f.Name} >= {Val.Str(Val.Dec(a))}"; if (b != "") where += $"{When(where != "", " and ")}{f.Name} <= {Val.Str(Val.Dec(b))}"; bar.Append($"<label>{H(c.T(f.Label))} <span class=\"pair\"><input type=\"number\" name=\"{f.Name}_from\" value=\"{H(a)}\" placeholder=\"{H(c.T("from"))}\" aria-label=\"{H(c.T(f.Label))} {H(c.T("from"))}\"><input type=\"number\" name=\"{f.Name}_to\" value=\"{H(b)}\" placeholder=\"{H(c.T("to"))}\" aria-label=\"{H(c.T(f.Label))} {H(c.T("to"))}\"></span></label>"); }
        var lq = new ListQuery { Search = q, Where = where, Size = 60, Sort = c.Query("sort") == "" ? "id" : c.Query("sort"), Desc = c.Query("sort") == "" }; foreach (var (k, v) in filters) lq.Filters[k] = v; var (rows, total) = await c.Store.List(e, lq); bar.Append(Pick(c, "sort", "Order", ranges.Select(f => (f.Name, c.T(f.Label))).ToList(), c.Query("sort"), "Newest first"));
        return new Page("", Bar(c, bar.ToString()) + $"<p class=\"hint\">{total} {H(c.T("found"))}</p>" + (rows.Count == 0 ? None(c, "Nothing matches. Clear a filter to see more.") : $"<div class=\"cards\">{Join(rows, r => $"<a class=\"tile\" href=\"{c.U($"app/{m.Name}/{e.Name}/{r.L("id")}")}\">{(img != null && r.Has(img.Name) ? $"<img src=\"{H(r.S(img.Name))}\" alt=\"\" loading=\"lazy\">" : "")}<b>{H(r.S("title"))}</b><span class=\"bits\">{Regex.Replace(Bits(c, show, r), "</?a[^>]*>", "")}</span>{(e.Status == null ? "" : Ui.Badge(c, r.S(e.Status.Name)))}</a>")}</div>"));
    }

    // ---- match: what people want against what there is ------------------------------------------------------------------------------------------------------------------------------
    private static async Task<Page?> Match(Ctx c, ScreenDef s, ModuleDef m)
    {
        var e = await Use(c, s["of"]); var w = await Use(c, s["with"]); var same = s["same"].Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(p => p.Split('=')).Select(p => (A: Fld(e, p[0]), B: Fld(w, p[^1]))).ToList(); var tags = s["tags"].Split('=') is { Length: 2 } tp ? (A: tp[0], B: tp[1]) : (A: "", B: ""); var max = s["max"].Split('=') is { Length: 2 } mp ? (A: mp[0], B: mp[1]) : (A: "", B: ""); var need = await All(c, e, s["where"], null, "id", true, 60); var have = await All(c, w, s["withwhere"], null, "id", true, 1500); var show = Flds(w, s["show"]); var eshow = Flds(e, s["needshow"]);
        HashSet<string> Words(string t) => t.ToLowerInvariant().Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToHashSet(); decimal Score(Row a, Row b)
        {
            decimal got = 0, of = 0; foreach (var (x, y) in same) { if (!a.Has(x.Name)) continue; of += 1; if (a.S(x.Name).Equals(b.S(y.Name), StringComparison.OrdinalIgnoreCase)) got += 1; } if (max.A != "" && a.D(max.A) > 0) { of += 1; if (b.D(max.B) <= a.D(max.A)) got += 1; else if (b.D(max.B) <= a.D(max.A) * 1.1m) got += 0.5m; } if (tags.A != "" && a.Has(tags.A)) { var t = Words(a.S(tags.A)); of += 2; got += 2m * t.Intersect(Words(b.S(tags.B))).Count() / Math.Max(1, t.Count); } return of == 0 ? 0 : got * 100 / of;
        }
        return new Page("", need.Count == 0 ? None(c, "Nothing is waiting for a match.") : Join(need, n => { var best = have.Select(h => (R: h, S: Score(n, h))).Where(x => x.S >= 50).OrderByDescending(x => x.S).Take(5).ToList(); return Ui.Card(n.S("title"), $"<div class=\"bits\">{Bits(c, eshow, n)}</div>" + Ui.Table(show.Select(f => c.T(f.Label)).Prepend(c.T("Match")).Append(c.T(w.Label)), best.Select(x => show.Select(f => Ui.Show(c, f, x.R, false)).Prepend($"<span class=\"badge {(x.S >= 80 ? "good" : "wait")}\">{x.S:0}%</span>").Append(Rec(c, m, w, x.R))), c.T("Nothing suitable yet.")), $"<a class=\"btn btn-sm\" href=\"{c.U($"app/{m.Name}/{e.Name}/{n.L("id")}")}\">{H(c.T("Open"))}</a>"); }));
    }

    // ---- todo: what needs doing now -------------------------------------------------------------------------------------------------------------------------------------------------------
    private static async Task<Page?> Todo(Ctx c, ScreenDef s, ModuleDef m) { var h = await TodoHtml(c, s, m, 25); return new Page("", h == "" ? None(c, "All done. Nothing needs you now.") : h); }
    public static async Task<string> TodoHtml(Ctx c, ScreenDef s, ModuleDef m, int size)
    {
        var sb = new StringBuilder();
        foreach (var one in s["items"].Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            // Label: entity where condition
            var at = one.IndexOf(':'); var rest = one[(at + 1)..].Trim(); var cut = rest.IndexOf(" where ", StringComparison.Ordinal); var name = cut < 0 ? rest : rest[..cut]; var where = cut < 0 ? "" : rest[(cut + 7)..]; if (await c.Site.Entity(name) is not { } e || !c.Can(e, "view")) continue; var (rows, total) = await c.Store.List(e, new ListQuery { Where = where, Size = size, Sort = e.A("date") == "" ? "id" : e.A("date"), Desc = false, Owner = null }); if (total == 0) continue; var date = e.F(e.A("date"));
            sb.Append(Ui.Card($"{c.T(one[..at])} ({total})", $"<ul class=\"rows\">{Join(rows, r => $"<li>{Rec(c, m, e, r)}{(date != null && r.Has(date.Name) ? $"<small>{Ui.Show(c, date, r, false)}</small>" : "")}</li>")}</ul>", total > size ? $"<a class=\"btn btn-sm\" href=\"{c.U($"app/{m.Name}/{e.Name}")}?where={Url(where)}\">{H(c.T("All"))}</a>" : ""));
        }
        return sb.Length == 0 ? "" : $"<div class=\"cols\">{sb}</div>";
    }

    // ---- letter: certificates, offers and slips filled from a record --------------------------------------------------------------------------------------------------------------------------------
    private static async Task<Page?> Letter(Ctx c, ScreenDef s, ModuleDef m)
    {
        var e = await Use(c, s["of"]); var rows = await c.Db.Query($"SELECT [id],[title] FROM {e.From} WHERE {EntityStore.Where(e, s["where"], new Row())} ORDER BY [title]{c.Db.Limit(2000)}", WhereArgs(e, s["where"])); var id = Val.Lng(c.Query("id")); var bar = Bar(c, Pick(c, "id", e.Label, rows.Select(r => (r.S("id"), r.S("title"))).ToList(), id.ToString(), "Choose")); if (id == 0) return new Page("", bar + None(c, "Choose who it is for.")); var r0 = await c.Store.Load(e.Name, id) ?? throw new NotFound(); await c.Store.AddRefTitles(e, [r0]);
        var text = s["body"].Replace("\\n", "\n"); var html = new Dictionary<string, string>(); foreach (Match x in Regex.Matches(text, @"\{([\w.]+)\}")) { var k = x.Groups[1].Value; var rich = e.F(k) is { Type: "html" }; if (rich) { html[$"\u0001{html.Count}\u0001"] = r0.S(k); text = text.Replace(x.Value, $"\u0001{html.Count - 1}\u0001"); continue; } var v = k == "today" ? DateTime.Today.ToString("d MMMM yyyy", Locale.Now) : k == "site" ? await c.Site.Var("site_name") : e.F(k) is { } f ? Html.Plain(Ui.Show(c, f, r0, false)) : Val.Str(await c.Store.Eval(e, r0, k)); text = text.Replace(x.Value, v); }
        return new Page("", bar + $"<article class=\"letter\"><header><b>{H(await c.Site.Var("site_name"))}</b><p>{H(await c.Site.Var("site_address"))}</p></header><h2>{H(c.T(s["heading"] == "" ? s.Title : s["heading"]))}</h2><p class=\"right\">{DateTime.Today:d MMMM yyyy}</p>{Join(text.Split('\n'), p => { var line = H(p); foreach (var (k, v) in html) line = line.Replace(k, v).Replace(H(k), v); return $"<div class=\"line\" contenteditable=\"true\">{line}</div>"; })}<footer><span>{H(c.T("Signature"))}</span></footer></article>");
    }
}
