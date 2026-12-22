namespace KarshCMS.Core.Pages;

/// <summary>Getting a product ready for its first day, notes on records, and changing many records at once.</summary>
public static partial class Apps
{
    private sealed record Step(string Title, string Help, bool Done, string Html);

    /// <summary>The records to fill in first: those that others can't be saved without, in the order they depend on each other.</summary>
    private static List<EntityDef> Masters(Dictionary<string, EntityDef> ents, List<string> mods)
    {
        var mine = ents.Values.Where(e => mods.Contains(e.Module) && e.Parent == "" && !e.Has("hidden")).ToList(); var need = ents.Values.Where(e => mods.Contains(e.Module)).SelectMany(e => e.Fields.Where(f => f.Type == "ref" && f.Required).Select(f => f.Arg)).ToHashSet(); var list = mine.Where(e => need.Contains(e.Name)).ToList(); var done = new List<EntityDef>();
        while (list.Count > 0) { var next = list.FirstOrDefault(e => e.Fields.Where(f => f.Type == "ref" && f.Arg != e.Name).All(f => list.All(x => x.Name != f.Arg))) ?? list[0]; list.Remove(next); done.Add(next); }
        return done;
    }

    private static async Task<List<Step>> Steps(Ctx c, ModuleDef m)
    {
        var l = new List<Step>(); var ents = await c.Site.Entities(); var mods = ModuleLibrary.WithDependencies(c.Site.Library, [m.Name]).Where(x => !x.Core).Select(x => x.Name).ToList(); var mine = ents.Values.Where(e => mods.Contains(e.Module)).ToList(); string A(string p, string t) => $"<a class=\"btn btn-sm\" href=\"{c.U(p)}\">{H(c.T(t))}</a>";
        var addr = await c.Site.Var("site_address"); var gst = await c.Site.Setting("gstin", m.Name); l.Add(new("Business details", "Your name, address and GSTIN are printed on bills, receipts and certificates.", addr != "", $"<p>{H(await c.Site.Var("site_name"))}{When(addr != "", "<br>" + H(addr).Replace("\n", "<br>"))}{When(gst != "", "<br>GSTIN " + H(gst))}</p>" + (c.Can("administer site") ? PostForm(c, Ui.Hidden("_act", "details") + $"<div class=\"fields\">{Ui.Area(c, "address", "Address", addr, "", 3)}{Ui.Text(c, "gstin", "GSTIN", gst, "Leave empty if you aren't registered.")}</div><button class=\"btn\">{H(c.T("Save"))}</button>") : "")));
        var rows = ""; var all = true;
        foreach (var e in Masters(ents, mods)) { if (!c.Can(e, "view")) continue; var n = Val.Lng(await c.Db.Scalar($"SELECT COUNT(*) FROM {e.From}")); if (n == 0) all = false; rows += $"<tr><td>{(n > 0 ? "✓" : "○")} {H(c.T(e.Plural))}</td><td>{n}</td><td>{When(c.Can(e, "create"), A($"app/{m.Name}/{e.Name}/new", "Add") + " " + A($"app/{m.Name}/{e.Name}/import", "Import from a file"))}</td></tr>"; }
        if (rows != "") l.Add(new("Main lists", "Fill these from top to bottom. The rest of the app chooses from them.", all, $"<table class=\"table\"><tbody>{rows}</tbody></table>"));
        if (c.Can("administer users"))
        {
            var roles = await c.Db.Query("SELECT r.[id],r.[name],(SELECT COUNT(*) FROM {users_roles} u WHERE u.[role_id]=r.[id]) AS n FROM {role} r WHERE r.[module]=@m ORDER BY r.[name]", new { m = m.Name }); roles.RemoveAll(r => r.S("name") == m.Title + " admin");
            if (roles.Count > 0) l.Add(new("Staff accounts", "Give each person an account and a role. A role decides which screens and records they see.", roles.Any(r => r.L("n") > 0), Ui.Table(new[] { "Role", "People", "" }.Select(c.T), roles.Select(r => new[] { H(c.T(r.S("name"))), r.S("n"), A($"admin/people/permissions?role={r.L("id")}", "What they can do") }), "") + $"<p>{A("admin/people/create", "Add a person")} {A("admin/people", "People")}</p>"));
        }
        if (mine.Any(e => e.Has("pay"))) l.Add(new("Online payments", "Add your Razorpay keys to take cards, UPI and net banking. Cash and other ways work without this.", await c.Site.Setting("razorpay_key", m.Name) != "", A($"app/{m.Name}/settings", "Payment settings")));
        l.Add(new("Email", "Needed for confirmations, receipts and reminders.", await c.Site.Setting("smtp_host", m.Name) != "", A($"app/{m.Name}/settings", "Email settings")));
        var pub = mine.Where(e => e.Public || e.Has("submit")).ToList(); if (pub.Count > 0) l.Add(new("Public pages and forms", "Share these addresses, or add them to a menu.", true, Ui.Table(new[] { "Page", "Address" }.Select(c.T), pub.SelectMany(e => new[] { e.Public ? (e.Plural, e.Path) : ("", ""), e.Has("submit") ? (e.A("cta", "Send " + e.Label.ToLowerInvariant()), "form/" + e.Name) : ("", "") }).Where(x => x.Item1 != "").Select(x => new[] { H(c.T(x.Item1)), $"<a href=\"{c.U(x.Item2)}\">{H(c.BaseUrl)}/{H(x.Item2)}</a>" }), "")));
        var sample = Val.Lng(await c.Db.Scalar("SELECT COUNT(*) FROM {record_log} WHERE [kind]='sample'")); if (sample > 0 && c.Can("administer site")) l.Add(new("Sample records", "They show how everything works. Remove them before you start for real. Anything you added yourself stays.", false, Act(c, "clear", 0, "", "Remove all sample records", "btn btn-danger", "Remove every sample record from all apps? This can't be undone.")));
        return l;
    }

    private static async Task<Page?> Setup(Ctx c)
    {
        var m = await Mod(c); c.Need("administer " + m.Name);
        if (c.IsPost)
        {
            c.Need("administer site"); if (c.F("_act") == "details") { await c.Site.SetVar("site_address", c.F("address").Replace("\r", "").Trim()); await c.Site.SetVar($"mod.{m.Name}.gstin", c.F("gstin").Trim().ToUpperInvariant()); return Again(c, "Saved."); }
            if (c.F("_act") == "hide") { await c.Site.SetVar($"mod.{m.Name}.setup_done", "1"); return c.Redirect("app/" + m.Name); }
            var gone = 0; var kept = 0;
            foreach (var r in await c.Db.Query("SELECT * FROM {record_log} WHERE [kind]='sample' ORDER BY [id] DESC"))
            {
                if (await c.Site.Entity(r.S("entity")) is { } e && await c.Store.Load(e.Name, r.L("record_id")) != null) { var used = false; foreach (var o in (await c.Site.Entities()).Values.Where(o => o.Sql == "")) foreach (var f in o.Fields.Where(f => f.Type == "ref" && f.Arg == e.Name)) if (!used && await c.Db.Scalar($"SELECT [id] FROM {o.From} WHERE [{f.Name}]=@i", new { i = r.L("record_id") }) != null) used = true; if (used) { kept++; continue; } try { await c.Store.Delete(e.Name, r.L("record_id"), c.Uid); gone++; } catch (UserError) { kept++; continue; } }
                await c.Db.Exec("DELETE FROM {record_log} WHERE [id]=@i", new { i = r.L("id") });
            }
            return Again(c, $"{gone} sample records removed." + When(kept > 0, $" {kept} are used by records you added, so they stay."));
        }
        var steps = await Steps(c, m); var done = steps.Count(s => s.Done);
        return new Page("Set up " + m.Title, $"<div class=\"setup-bar\"><b>{done} / {steps.Count}</b><div class=\"bar-track\"><i style=\"width:{done * 100 / Math.Max(1, steps.Count)}%\"></i></div></div>" + Join(steps, s => $"<details class=\"setup{When(s.Done, " done")}\"{When(!s.Done, " open")}><summary>{(s.Done ? "✓" : "○")} {H(c.T(s.Title))}</summary><p class=\"hint\">{H(c.T(s.Help))}</p>{s.Html}</details>")) { Crumbs = Crumbs(m), Actions = Act(c, "hide", 0, "", "I'm ready, hide this", "btn btn-primary") };
    }

    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, (DateTime Until, string Html)> Banners = new();
    private static async Task<string> SetupBanner(Ctx c, ModuleDef m)
    {
        if (!c.Can("administer " + m.Name) || await c.Site.Var($"mod.{m.Name}.setup_done") == "1") return ""; var key = $"{c.Site.Dir}|{m.Name}|{c.Lang}|{c.Uid}"; if (Banners.TryGetValue(key, out var kept) && kept.Until > DateTime.UtcNow) return kept.Html; var s = await Steps(c, m); var left = s.Count(x => !x.Done); if (left == 0) return "";
        return (Banners[key] = (DateTime.UtcNow.AddMinutes(1), $"<div class=\"msg setup-note\"><b>{H(c.T("Get ready to use this app"))}</b> {H(c.T($"{left} steps left: {string.Join(", ", s.Where(x => !x.Done).Select(x => x.Title.ToLowerInvariant()))}."))} <a class=\"btn btn-sm\" href=\"{c.U($"app/{m.Name}/setup")}\">{H(c.T("Continue"))}</a></div>")).Html;
    }

    private static async Task<Page?> Note(Ctx c)
    {
        var (_, e, b) = await Ent(c); if (!c.Can(e, "view")) throw new Forbidden(); if (await c.Store.Load(e.Name, c.Id) == null) throw new NotFound(); var t = c.F("body").Trim(); if (t != "") await Trail.Add(c.Site, e.Name, c.Id, c.Uid, "note", t); return c.Redirect($"{b}/{c.Id}");
    }

    private static async Task<Page?> Notices(Ctx c)
    {
        if (c.Uid == 0) throw new Forbidden(); c.NoCache = true; var rows = await c.Db.Query($"SELECT * FROM {{notice}} WHERE [uid]=@u ORDER BY [id] DESC{c.Db.Limit(100)}", new { u = c.Uid }); await c.Db.Exec("UPDATE {notice} SET [seen]=1 WHERE [uid]=@u AND [seen]=0", new { u = c.Uid });
        return new Page(c.T("Notifications"), rows.Count == 0 ? None(c, "Nothing new.") : $"<ul class=\"rows\">{Join(rows, r => $"<li><a href=\"{c.U(r.S("path"))}\">{(r.B("seen") ? H(r.S("body")) : $"<b>{H(r.S("body"))}</b>")}</a><small>{Content.Ago(c, r.L("created"))}</small></li>")}</ul>");
    }

    // ---- change: one new value for many records: next class, new prices, yearly raises -----------------------------------
    private static async Task<Page?> Change(Ctx c, ScreenDef s, ModuleDef m)
    {
        var e = await Use(c, s["of"], "edit"); var grp = e.F(s["group"]); var f = Fld(e, s["field"]); var show = Flds(e, s["show"]); var g = c.Query("group"); var opts = grp == null ? [] : await OptsOf(c, e, grp); if (g == "" && opts.Count > 0) g = opts[0].Value; var rows = await All(c, e, s["where"], grp == null ? null : new() { [grp.Name] = g }, "title", false, 2000); var number = f.Numeric;
        decimal New(decimal old) { var by = Val.Dec(c.IsPost ? c.F("by") : c.Query("by")); var how = c.IsPost ? c.F("how") : c.Query("how"); return Math.Round(how switch { "set" => by, "add" => old + by, _ => old * (1 + by / 100) }, 2); }
        if (c.IsPost)
        {
            var pick = c.Form["pick"].Select(Val.Lng).ToHashSet(); var to = c.F(f.Name); if (!number && to == "") throw new UserError($"Choose the new {f.Label.ToLowerInvariant()}."); var n = 0;
            await c.Db.Tx(async () => { foreach (var r in rows.Where(r => pick.Contains(r.L("id")))) { await c.Store.Save(e.Name, new Row { [f.Name] = number ? New(r.D(f.Name)) : to }, r.L("id"), null, c.Uid); n++; } }); return Again(c, $"{n} changed.");
        }
        var bar = grp == null && !number ? "" : Bar(c, (grp == null ? "" : Pick(c, "group", grp.Label, opts, g)) + (number ? $"<label>{H(c.T("Change"))} <select name=\"how\">{Ui.Options([("percent", c.T("by percent")), ("add", c.T("by amount")), ("set", c.T("to"))], c.Query("how"))}</select></label><label><input type=\"number\" step=\"any\" name=\"by\" value=\"{H(c.Query("by"))}\" aria-label=\"{H(c.T("Value"))}\"></label>" : "")); if (rows.Count == 0) return new Page("", bar + None(c, "Nobody in this group yet."));
        var top = number ? Ui.Hidden("how", c.Query("how")) + Ui.Hidden("by", c.Query("by")) : $"<div class=\"fields\">{Content.FieldHtml(c, f, new Row())}</div>"; var ready = !number || c.Query("by") != "";
        return new Page("", bar + PostForm(c, top + $"<div class=\"table-wrap\"><table class=\"table\"><thead><tr><th><input type=\"checkbox\" data-check-all checked aria-label=\"{H(c.T("All"))}\"></th><th>{H(c.T(e.Label))}</th>{Join(show, x => $"<th>{H(c.T(x.Label))}</th>")}<th>{H(c.T(f.Label))}</th>{When(number && ready, $"<th>{H(c.T("New"))}</th>")}</tr></thead><tbody>{Join(rows, r => $"<tr><td><input type=\"checkbox\" name=\"pick\" value=\"{r.L("id")}\" checked aria-label=\"{H(r.S("title"))}\"></td><td>{Rec(c, m, e, r)}</td>{Join(show, x => $"<td>{Ui.Show(c, x, r, false)}</td>")}<td>{Ui.Show(c, f, r, false)}</td>{(number && ready ? $"<td><b>{NumText(c, f, New(r.D(f.Name)))}</b></td>" : "")}</tr>")}</tbody></table></div>{When(ready, $"<div class=\"form-actions\"><button class=\"btn btn-primary\">{H(c.T(s["button"] == "" ? "Change them" : s["button"]))}</button></div>")}", "form"));
    }

    /// <summary>Figures gathered from other records for a batch: "field = count entity.link where …", "sum entity.link.amount", "first entity.link".</summary>
    private static async Task Pull(Ctx c, string spec, Dictionary<long, Row> maps, string month)
    {
        foreach (var one in spec.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var x = Regex.Match(one, @"^(\w+)\s*=\s*(count|sum|first)\s+(\w+)\.(\w+)(?:\.(\w+))?(?:\s+where\s+(.+))?$"); if (!x.Success || await c.Site.Entity(x.Groups[3].Value) is not { } e) continue; var link = Fld(e, x.Groups[4].Value).Name; var args = new Row(); var w = EntityStore.Where(e, x.Groups[6].Value, args); var date = e.F(e.A("date"))?.Name;
            if (month != "" && date != null && x.Groups[2].Value != "first") { args["ma"] = month + "-01"; args["mb"] = month + "-31T99"; w += $" AND [{date}]>=@ma AND [{date}]<=@mb"; }
            var v = x.Groups[2].Value switch { "count" => "COUNT(*)", "sum" => $"SUM([{Fld(e, x.Groups[5].Value).Name}])", _ => "MIN([id])" };
            foreach (var r in await c.Db.Query($"SELECT [{link}] AS k,{v} AS v FROM {e.From} WHERE {w} GROUP BY [{link}]", args)) if (maps.TryGetValue(r.L("k"), out var row)) row[x.Groups[1].Value] = (row.Has(x.Groups[1].Value) && x.Groups[2].Value != "first" ? row.D(x.Groups[1].Value) : 0) + r.D("v");
        }
    }
}
