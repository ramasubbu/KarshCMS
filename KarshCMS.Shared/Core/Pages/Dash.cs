namespace KarshCMS.Core.Pages;

/// <summary>Dashboards and reports people build themselves by mapping record types or API feeds to graphics.</summary>
public static class Dash
{
    public static void Map()
    {
        Router.Get("admin/reports/dashboards", "access admin", List);
        Router.Post("admin/reports/dashboards", "administer site", async c => { var id = await c.Store.Save("sys_dashboard", new Row { ["title"] = c.F("title"), ["description"] = c.F("description"), ["app"] = c.F("app"), ["shared"] = c.Form["shared"].LastOrDefault() }, 0, null, c.Uid); return c.Redirect("admin/reports/dashboards/" + id); });
        Router.Get("admin/reports/dashboards/{id}", "access admin", Show);
        Router.Post("admin/reports/dashboards/{id}/delete", "administer site", async c => { foreach (var w in (await c.Site.SysRows("sys_widget")).Where(w => w.L("dashboard") == c.Id).ToList()) await c.Store.Delete("sys_widget", w.L("id"), c.Uid); await c.Store.Delete("sys_dashboard", c.Id, c.Uid); c.Msg(c.T("Dashboard deleted.")); return c.Redirect("admin/reports/dashboards"); });
        Router.Post("admin/reports/dashboards/{id}/order", "administer site", async c => { var i = 0; foreach (var x in (await c.Body())!.AsArray()) await c.Db.Exec("UPDATE {sys_widget} SET [weight]=@w WHERE [id]=@id AND [dashboard]=@d", new { w = i++, id = Val.Lng(x!.ToString()), d = c.Id }); c.Site.Invalidate(); await c.Json(new { ok = true }); return null; });
        Router.Both("admin/reports/dashboards/{id}/widget", "administer site", Widget);
        Router.Post("admin/reports/dashboards/{id}/widget/{w}/delete", "administer site", async c => { await c.Store.Delete("sys_widget", Val.Lng(c.R["w"]), c.Uid); return c.Redirect($"admin/reports/dashboards/{c.Id}?edit=1"); });
        Router.Post("admin/reports/dashboards/preview", "administer site", async c => { var r = Read(c); string h; try { h = Charts.Render(c, r.S("kind"), await WidgetData.Build(c, r), r.S("title")); } catch (UserError e) { h = $"<div class=\"empty\">{H(c.T(e.Message))}</div>"; } await c.Json(new { html = h }); return null; });
        Router.Get("admin/reports/dashboards/fields/{entity}", "administer site", async c => { var e = await c.Store.Def(c.R["entity"]); await c.Json(new { group = e.Fields.Where(f => !f.Long && f.Type is not ("secret" or "image" or "file" or "tags")).Select(f => new { v = f.Name, l = c.T(f.Label), n = f.Numeric, d = f.Type is "date" or "datetime" }).Append(new { v = "created", l = c.T("Date added"), n = false, d = true }) }); return null; });
        Router.Get("admin/reports/dashboards/{id}/csv/{w}", "access admin", Csv);
        Router.Post("admin/reports/dashboards/from/{module}", "administer site", FromApp);
    }

    private static async Task<Page?> List(Ctx c)
    {
        var (off, _) = await c.Site.Off(); var rows = (await c.Site.SysRows("sys_dashboard")).Where(d => (d.B("shared") || c.Can("administer site")) && !off.Contains(d.S("app"))).ToList(); var n = (await c.Site.SysRows("sys_widget")).ToLookup(w => w.L("dashboard")); var apps = (await c.Site.Enabled()).Values.Where(m => !m.Core && !m.Hidden).Select(m => (m.Name, c.T(m.Title)));
        return new Page("Dashboards", (rows.Count == 0 ? $"<div class=\"empty\"><p>{H(c.T("Build charts and reports from any records in your apps, or from another service."))}</p></div>" : $"<div class=\"links\">{Join(rows, d => $"<a href=\"{c.U("admin/reports/dashboards/" + d.L("id"))}\"><b>{H(d.S("title"))}</b><span>{H(d.S("description"))} {n[d.L("id")].Count()} {H(c.T("graphics"))}</span></a>")}</div>")
            + When(c.Can("administer site"), Ui.Card(c.T("New dashboard"), Ui.Form(c, "<div class=\"fields\">" + Ui.Text(c, "title", "Name", "", "", "text", true) + Ui.Text(c, "description", "Description", "") + Ui.Select(c, "app", "Also show inside an app", "", apps.Prepend(("", c.T("No")))) + Ui.Check(c, "shared", "Everyone who can open the admin may see it", true) + "</div>", "Create dashboard"))));
    }

    public static async Task<string> Grid(Ctx c, long id, bool edit)
    {
        var from = c.Query("from"); var to = c.Query("to"); var sb = new StringBuilder($"<div class=\"dash\"{When(edit, $" data-dash=\"{c.U($"admin/reports/dashboards/{id}/order")}\" data-token=\"{c.Token()}\"")}>");
        foreach (var w in (await c.Site.SysRows("sys_widget", "[weight],[id]")).Where(w => w.L("dashboard") == id))
        {
            if (!edit && w.S("source") == "Records" && await c.Site.Entity(w.S("entity")) == null) continue; // its module is turned off
            string h; try { h = Charts.Render(c, w.S("kind"), await WidgetData.Build(c, w, from, to), w.S("title"), w.L("width")); } catch (UserError e) { h = $"<div class=\"empty\">{H(c.T(e.Message))}</div>"; } catch (Forbidden) { h = $"<div class=\"empty\">{H(c.T("You don't have access to these records."))}</div>"; }
            var tools = edit ? $"<a class=\"btn btn-sm\" href=\"{c.U($"admin/reports/dashboards/{id}/widget?w={w.L("id")}")}\">{H(c.T("Edit"))}</a>" + Ui.Button(c, $"admin/reports/dashboards/{id}/widget/{w.L("id")}/delete", "Remove", "btn btn-sm", "Remove this graphic?") : $"<a class=\"dl\" href=\"{c.U($"admin/reports/dashboards/{id}/csv/{w.L("id")}")}?from={Url(from)}&amp;to={Url(to)}\">CSV</a>";
            sb.Append($"<section class=\"card widget\" data-id=\"{w.L("id")}\"{When(edit, " draggable=\"true\"")} style=\"--span:{Math.Clamp(w.L("width"), 3, 12)}\"><header><h2>{H(c.T(w.S("title")))}</h2>{tools}</header><div class=\"card-body\">{h}</div></section>");
        }
        return sb + "</div>";
    }

    private static async Task<Page?> Show(Ctx c)
    {
        var d = await c.Store.Load("sys_dashboard", c.Id) ?? throw new NotFound(); if (!d.B("shared") && !c.Can("administer site")) throw new Forbidden(); var edit = c.Query("edit") == "1" && c.Can("administer site");
        var any = (await c.Site.SysRows("sys_widget")).Any(w => w.L("dashboard") == c.Id); string R(string l, DateTime a) => $"<a class=\"btn btn-sm\" href=\"?from={a:yyyy-MM-dd}&amp;to={DateTime.Today:yyyy-MM-dd}\">{H(c.T(l))}</a>";
        var range = $"<form class=\"filters\"><input type=\"date\" name=\"from\" value=\"{H(c.Query("from"))}\" aria-label=\"{H(c.T("From"))}\"><input type=\"date\" name=\"to\" value=\"{H(c.Query("to"))}\" aria-label=\"{H(c.T("To"))}\"><button class=\"btn\">{H(c.T("Show"))}</button>{R("7 days", DateTime.Today.AddDays(-6))}{R("30 days", DateTime.Today.AddDays(-29))}{R("This year", new DateTime(DateTime.Today.Year, 1, 1))}<a class=\"btn btn-sm\" href=\"?\">{H(c.T("All time"))}</a></form>";
        return new Page(d.S("title"), When(!edit && any, range) + (any ? await Grid(c, c.Id, edit) : $"<div class=\"empty\"><p>{H(c.T("Add a graphic to start."))}</p></div>"))
        { Crumbs = [("Reports", "admin/reports"), ("Dashboards", "admin/reports/dashboards")], Actions = "<button class=\"btn\" onclick=\"print()\">" + H(c.T("Print")) + "</button>" + When(c.Can("administer site"), (edit ? $"<a class=\"btn\" href=\"?\">{H(c.T("Done"))}</a>{Ui.Button(c, $"admin/reports/dashboards/{c.Id}/delete", "Delete", "btn btn-danger", "Delete this dashboard?")}" : $"<a class=\"btn\" href=\"?edit=1\">{H(c.T("Arrange"))}</a>") + $"<a class=\"btn btn-primary\" href=\"{c.U($"admin/reports/dashboards/{c.Id}/widget")}\">{Icon("plus")} {H(c.T("Add graphic"))}</a>") };
    }

    private static Row Read(Ctx c)
    {
        var r = new Row(); foreach (var k in new[] { "title", "kind", "source", "entity", "api_name", "measure", "value_field", "group_by", "period", "split_by", "filter", "date_field", "target", "max_items", "as_money", "width" }) r[k] = c.Form[k].LastOrDefault() ?? ""; return r;
    }
    private static async Task<Page?> Widget(Ctx c)
    {
        var wid = Val.Lng(c.Query("w")); var w = wid > 0 ? await c.Store.Load("sys_widget", wid) ?? throw new NotFound() : new Row { ["kind"] = "Column", ["measure"] = "Count", ["period"] = "Month", ["max_items"] = 12, ["width"] = 6, ["source"] = "Records" }; var err = "";
        if (c.IsPost)
        {
            var r = Read(c); r["dashboard"] = c.Id; if (wid == 0) r["weight"] = 1000;
            try { if (r.S("source") == "Records") EntityStore.Where(await c.Store.Def(r.S("entity")), r.S("filter"), new Row()); await c.Store.Save("sys_widget", r, wid, null, c.Uid); return c.Redirect($"admin/reports/dashboards/{c.Id}?edit=1"); } catch (UserError e) { err = $"<div class=\"msg msg-error\">{H(e.Message)}</div>"; w = r; }
        }
        var ents = (await c.Site.Entities()).Values.Where(e => !e.Name.StartsWith("sys_")).OrderBy(e => e.Label).Select(e => (e.Name, c.T(e.Plural))).Prepend(("", c.T("Choose"))); var apis = (await c.Site.SysRows("sys_api")).Select(a => (a.S("title"), a.S("title"))).Prepend(("", c.T("Choose"))); string[] ms = ["Count", "Sum", "Average", "Minimum", "Maximum"], ps = ["Day", "Week", "Month", "Quarter", "Year"];
        string Map(string n, string label, string help = "") => Ui.Wrap(c, n, label, $"<select id=\"f-{n}\" name=\"{n}\" data-map data-val=\"{H(w.S(n))}\"><option value=\"{H(w.S(n))}\">{H(w.S(n))}</option></select>", help); IEnumerable<(string, string)> L(string[] a) => a.Select(x => (x, c.T(x)));
        var kinds = $"<div class=\"kinds\" role=\"radiogroup\" aria-label=\"{H(c.T("Type of graphic"))}\">{Join(Charts.Kinds, k => $"<label><input type=\"radio\" name=\"kind\" value=\"{k}\"{When(w.S("kind") == k, " checked")}><span>{H(c.T(k))}</span></label>")}</div>";
        return new Page(wid > 0 ? "Edit graphic" : "Add graphic", err + $"<div class=\"builder\" data-builder=\"{c.U("admin/reports/dashboards/preview")}\" data-fields=\"{c.U("admin/reports/dashboards/fields/")}\">" + Ui.Form(c, Ui.Text(c, "title", "Title", w.S("title"), "", "text", true) + kinds + "<div class=\"fields\">" + Ui.Select(c, "source", "Data comes from", w.S("source"), [("Records", c.T("Records")), ("API feed", c.T("Another service (API connector)"))]) + "<div class=\"src-records\">" + Ui.Select(c, "entity", "Records", w.S("entity"), ents) + "</div><div class=\"src-api\">" + Ui.Select(c, "api_name", "API connector", w.S("api_name"), apis) + "</div>" + Ui.Select(c, "measure", "Measure", w.S("measure"), L(ms)) + Map("value_field", "Number to measure") + Map("group_by", "Group by") + Ui.Select(c, "period", "Date steps", w.S("period"), L(ps)) + Map("split_by", "Split into series by") + "</div>"
            + $"<details class=\"more\"{When(w.Has("filter") || w.Has("target"), " open")}><summary>{H(c.T("Filter, target and size"))}</summary><div class=\"fields\">" + Ui.Text(c, "filter", "Only records where", w.S("filter"), "For example: status = 'Paid' and total > 1000") + Map("date_field", "Date used by the date range") + Ui.Text(c, "target", "Target", w.S("target"), "", "number") + Ui.Text(c, "max_items", "How many groups", w.S("max_items"), "", "number") + Ui.Select(c, "width", "Width", w.S("width"), [("3", c.T("Quarter")), ("4", c.T("Third")), ("6", c.T("Half")), ("8", c.T("Two thirds")), ("12", c.T("Full"))]) + Ui.Check(c, "as_money", "Show as money", w.B("as_money")) + "</div></details>", "Save graphic") + $"<section class=\"card preview\"><header><h2>{H(c.T("Preview"))}</h2></header><div class=\"card-body\" data-preview><div class=\"empty\">{H(c.T("Choose the records to see a preview."))}</div></div></section></div>") { Crumbs = [("Dashboards", "admin/reports/dashboards"), ((await c.Store.Load("sys_dashboard", c.Id))?.S("title") ?? "", "admin/reports/dashboards/" + c.Id)] };
    }

    private static async Task<Page?> Csv(Ctx c)
    {
        var w = await c.Store.Load("sys_widget", Val.Lng(c.R["w"])) ?? throw new NotFound(); var ds = await c.Store.Load("sys_dashboard", w.L("dashboard")); if (ds?.B("shared") != true && !c.Can("administer site")) throw new Forbidden(); var d = await WidgetData.Build(c, w, c.Query("from"), c.Query("to")); static string Q(string s) => "\"" + s.Replace("\"", "\"\"") + "\"";
        var sb = new StringBuilder("\uFEFF"); if (d.Points != null) { sb.AppendLine($"Record,{Q(d.XName)},{Q(d.YName)}"); foreach (var p in d.Points) sb.AppendLine($"{Q(p.Label)},{Val.Str(p.X)},{Val.Str(p.Y)}"); }
        else { sb.AppendLine("Group," + string.Join(",", d.Series.Select(Q))); for (var i = 0; i < d.Labels.Count; i++) sb.AppendLine(Q(d.Labels[i]) + "," + string.Join(",", d.Values.Select(v => Val.Str(v[i])))); }
        c.Http.Response.ContentType = "text/csv; charset=utf-8"; c.Http.Response.Headers.ContentDisposition = $"attachment; filename=\"{(EntityStore.Slug(w.S("title")) is var s && s.All(char.IsAscii) && s != "" ? s : "report")}.csv\""; await c.Http.Response.WriteAsync(sb.ToString()); return null;
    }

    /// <summary>Copies an app's built-in numbers and charts into a dashboard the person can edit.</summary>
    private static async Task<Page?> FromApp(Ctx c)
    {
        var m = (await c.Site.Enabled()).GetValueOrDefault(c.R["module"]) ?? throw new NotFound(); var id = await c.Store.Save("sys_dashboard", new Row { ["title"] = m.Title, ["shared"] = 1, ["description"] = m.Tagline }, 0, null, c.Uid); var i = 0;
        async Task Add(Row r) { r["dashboard"] = id; r["weight"] = i++; r["source"] = "Records"; await c.Store.Save("sys_widget", r, 0, null, c.Uid); }
        foreach (var k in m.Kpis.Take(8)) await Add(new Row { ["title"] = k.Label, ["kind"] = "Number", ["entity"] = k.Entity, ["measure"] = k.Fn == "count" ? "Count" : k.Fn == "sum" ? "Sum" : "Average", ["value_field"] = k.Field, ["filter"] = k.Where, ["width"] = "3" });
        foreach (var ch in m.Charts) { var f = (await c.Site.Entity(ch.Entity))?.F(ch.By); await Add(new Row { ["title"] = ch.Label, ["kind"] = f?.Type is "date" or "datetime" ? "Area" : f?.Type == "status" ? "Donut" : "Bar", ["entity"] = ch.Entity, ["group_by"] = ch.By, ["period"] = "Day", ["measure"] = ch.Sum == "" ? "Count" : "Sum", ["value_field"] = ch.Sum, ["width"] = "6", ["max_items"] = 14 }); }
        c.Msg(c.T("Dashboard made. Add, change or move anything on it.")); return c.Redirect($"admin/reports/dashboards/{id}?edit=1");
    }
}
