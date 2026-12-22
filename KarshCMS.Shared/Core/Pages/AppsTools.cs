namespace KarshCMS.Core.Pages;

/// <summary>Import, export, translation, AI actions, per-app settings and bulk entry.</summary>
public static partial class Apps
{
    private static async Task<Page?> Export(Ctx c)
    {
        var (_, e, _) = await Ent(c); var q = Q(c, e); q.Size = 100000; q.Page = 1; var (rows, _) = await c.Store.List(e, q); var fs = e.Fields.Where(f => f.Type != "secret").ToList();
        static string Cell(string s) { if (s.Length > 0 && "=+-@".Contains(s[0]) && !decimal.TryParse(s, out _)) s = "'" + s; return s.IndexOfAny([',', '"', '\n', '\r']) >= 0 ? "\"" + s.Replace("\"", "\"\"") + "\"" : s; }
        var sb = new StringBuilder("\uFEFFid," + string.Join(",", fs.Select(f => f.Name)) + "\r\n");
        foreach (var r in rows) sb.Append(r.L("id") + "," + string.Join(",", fs.Select(f => Cell(f.IsRef ? r.S(f.Name + "__title") : r.S(f.Name)))) + "\r\n");
        c.Http.Response.ContentType = "text/csv; charset=utf-8"; c.Http.Response.Headers.ContentDisposition = $"attachment; filename=\"{e.Name}-{DateTime.Today:yyyy-MM-dd}.csv\"";
        await c.Http.Response.WriteAsync(sb.ToString()); return null;
    }

    public static List<List<string>> Csv(string text)
    {
        var rows = new List<List<string>>(); var row = new List<string>(); var sb = new StringBuilder(); var q = false; text = text.TrimStart('\uFEFF');
        for (var i = 0; i < text.Length; i++)
        {
            var ch = text[i];
            if (q) { if (ch != '"') sb.Append(ch); else if (i + 1 < text.Length && text[i + 1] == '"') { sb.Append('"'); i++; } else q = false; }
            else if (ch == '"') q = true;
            else if (ch == ',') { row.Add(sb.ToString()); sb.Clear(); }
            else if (ch == '\n') { row.Add(sb.ToString()); sb.Clear(); rows.Add(row); row = []; }
            else if (ch != '\r') sb.Append(ch);
        }
        if (sb.Length > 0 || row.Count > 0) { row.Add(sb.ToString()); rows.Add(row); }
        return rows.Where(r => r.Any(x => x.Trim() != "")).ToList();
    }

    private static async Task<Page?> Import(Ctx c)
    {
        var (m, e, b) = await Ent(c); if (!c.Can(e, "create")) throw new Forbidden();
        if (!c.IsPost) return new Page("Import " + e.Plural.ToLowerInvariant(), Ui.Card(c.T("Choose a CSV file"), $"<p>{H(c.T("The first row must hold these field names. Linked records are matched by name."))}</p><p><code>{H(string.Join(", ", e.Fields.Where(f => !f.Computed && f.Type != "secret").Select(f => f.Name)))}</code></p>" + Ui.Form(c, "<input type=\"file\" name=\"csv\" accept=\".csv\" aria-label=\"CSV\" required>", "Import", "", "", true))) { Crumbs = Crumbs(m, e) };
        var file = c.Form.Files.FirstOrDefault() ?? throw new UserError("Choose a CSV file."); using var rd = new StreamReader(file.OpenReadStream()); var rows = Csv(await rd.ReadToEndAsync());
        if (rows.Count < 2) throw new UserError("That file has no rows to import.");
        var head = rows[0].Select(h => h.Trim().ToLowerInvariant().Replace(' ', '_')).ToList(); var n = 0; var bad = new List<string>();
        var links = new Dictionary<string, Dictionary<string, long>>();
        foreach (var f in head.Select(e.F).OfType<FieldDef>().Where(f => f.Type == "ref" && !f.Computed)) { var map = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase); foreach (var x in await c.Db.Query($"SELECT [id],[title] FROM {{{f.Arg}}}")) map.TryAdd(x.S("title"), x.L("id")); links[f.Name] = map; }
        // Rows are saved a few hundred at a time. A row that fails is undone alone; the rest go in.
        foreach (var part in Enumerable.Range(1, rows.Count - 1).Chunk(300))
            await c.Db.Tx(async () =>
            {
                foreach (var i in part)
                    try
                    {
                        var r = new Row();
                        for (var k = 0; k < head.Count && k < rows[i].Count; k++)
                        {
                            if (e.F(head[k]) is not { Computed: false } f) continue; var v = rows[i][k];
                            r[f.Name] = f.Type == "ref" && v != "" && !long.TryParse(v, out _) ? links[f.Name].TryGetValue(v.Trim(), out var id) ? id : throw new UserError($"no {f.Label.ToLowerInvariant()} called \"{v}\".") : v;
                        }
                        await c.Db.Point(async () => { await c.Store.Save(e.Name, r, 0, null, c.Uid); }); n++;
                    }
                    catch (UserError x) { if (bad.Count < 8) bad.Add($"Row {i + 1}: {x.Message}"); }
            });
        c.Msg($"{n} imported."); if (bad.Count > 0) c.Msg("Not imported. " + string.Join(" ", bad), "error");
        return c.Redirect(b);
    }

    private static async Task<Page?> Translate(Ctx c)
    {
        var (m, e, b) = await Ent(c); if (!c.Can(e, "edit")) throw new Forbidden();
        var r = await c.Store.Load(e.Name, c.Id) ?? throw new NotFound(); var def = await c.Site.Var("lang", "en");
        var langs = (await c.Site.SysRows("sys_language", "[weight],[id]")).Where(l => l.B("enabled") && l.S("code") != def).ToList();
        if (langs.Count == 0) return new Page("Translate", $"<div class=\"empty\"><p>{H(c.T("Turn on a second language first."))}</p><a class=\"btn btn-primary\" href=\"{c.U("app/core/sys_language")}\">{H(c.T("Languages"))}</a></div>") { Crumbs = Crumbs(m, e) };
        var lang = langs.FirstOrDefault(l => l.S("code") == c.Query("to")) ?? langs[0]; var code = lang.S("code");
        var fs = e.Fields.Where(f => f.Type is "text" or "long" or "html" or "code" && !f.Has("private")).Where(f => r.Has(f.Name)).ToList();
        var old = await c.Db.One("SELECT * FROM {entity_tr} WHERE [entity]=@e AND [record_id]=@id AND [lang_code]=@l", new { e = e.Name, id = c.Id, l = code });
        if (c.IsPost)
        {
            var data = fs.ToDictionary(f => f.Name, f => f.Type == "html" ? Clean(c.F(f.Name)) : c.F(f.Name));
            if (c.F("_ai") != "")
                foreach (var f in fs.Where(f => f.Type != "code")) data[f.Name] = Clean(await Ai.Ask(c.Site, m.Name, $"Translate the text to {lang.S("title")}. Keep HTML tags as they are. Return only the translation.", r.S(f.Name), 4000));
            if (old != null) await c.Db.Exec("DELETE FROM {entity_tr} WHERE [id]=@id", new { id = old.L("id") });
            await c.Db.Insert("entity_tr", new Row { ["entity"] = e.Name, ["record_id"] = c.Id, ["lang_code"] = code, ["data"] = JsonSerializer.Serialize(data) });
            c.Site.PageCache.Clear(); c.Msg(c.T("Translation saved.")); return c.Redirect($"{b}/{c.Id}/translate?to={code}");
        }
        var cur = old == null ? new Dictionary<string, string>() : JsonSerializer.Deserialize<Dictionary<string, string>>(old.S("data")) ?? [];
        return new Page("Translate " + r.S("title"), $"<div class=\"tabs\">{Join(langs, l => $"<a href=\"?to={H(l.S("code"))}\"{When(l == lang, " aria-current=\"true\"")}>{H(l.S("title"))}</a>")}</div>"
            + Ui.Form(c, Join(fs, f => f.Long ? Ui.Area(c, f.Name, f.Label, cur.GetValueOrDefault(f.Name), Plain(r.S(f.Name), 200)) : Ui.Text(c, f.Name, f.Label, cur.GetValueOrDefault(f.Name), r.S(f.Name))), "Save translation", "", $"<button class=\"btn\" name=\"_ai\" value=\"1\">{Icon("spark")} {H(c.T("Translate with AI"))}</button>")) { Crumbs = Crumbs(m, e) };
    }

    // ---- AI ----------------------------------------------------------------------------------------------
    private static async Task<string> Dump(Ctx c, EntityDef e, Row r)
    {
        await c.Store.AddRefTitles(e, [r]);
        var sb = new StringBuilder($"{e.Label}:\n" + Join(e.Fields.Where(f => r.Has(f.Name) && f.Type is not ("secret" or "image" or "code")), f => $"- {f.Label}: {(f.IsRef ? r.S(f.Name + "__title") : Plain(r.S(f.Name), 1500))}\n"));
        foreach (var ch in await c.Store.Children(e))
            foreach (var l in (await c.Store.Lines(ch.Name, r.L("id"))).Take(40))
            {
                await c.Store.AddRefTitles(ch, [l]);
                sb.Append($"  * {ch.Label}: {string.Join(", ", ch.Fields.Where(f => l.Has(f.Name)).Select(f => f.Label + " " + (f.IsRef ? l.S(f.Name + "__title") : l.S(f.Name))))}\n");
            }
        return sb.ToString();
    }

    private static async Task<Page?> RunAi(Ctx c)
    {
        var (m, e, _) = await Ent(c); if (!c.Can(e, "view")) throw new Forbidden();
        var r = await c.Store.Load(e.Name, c.Id) ?? throw new NotFound();
        var a = (await AiFor(c, e)).ElementAtOrDefault((int)Val.Lng(c.F("n"))) ?? throw new NotFound(); var all = new StringBuilder(await Dump(c, e, r));
        foreach (var o in (await c.Site.Entities()).Values.Where(o => o.Parent == "" && c.Can(o, "view") && !o.Name.StartsWith("sys_")))
            foreach (var f in o.Fields.Where(f => f.Type == "ref" && f.Arg == e.Name))
                foreach (var x in (await c.Store.List(o, new ListQuery { Filters = { [f.Name] = c.Id.ToString() }, Size = 8 })).Rows) all.Append("\nRelated " + await Dump(c, o, x));
        var clinical = (await c.Site.Enabled()).GetValueOrDefault(e.Module)?.Features.Contains("clinical") == true;
        var sys = Ai.Rules + When(clinical, " A qualified clinician reviews everything you write. Don't state a diagnosis: list possibilities and what to check, and put urgent warning signs first.");
        await c.Json(new { html = Markdown(await Ai.Ask(c.Site, m.Name, sys, $"{a.Prompt}\n\n<records>\n{all}\n</records>")) });
        return null;
    }

    private static async Task<Page?> Ask(Ctx c)
    {
        var m = await Mod(c); var sb = new StringBuilder();
        foreach (var x in ModuleLibrary.WithDependencies(c.Site.Library, [m.Name]).Where(x => !x.Core).Reverse())
        {
            foreach (var k in x.Kpis) if (await c.Site.Entity(k.Entity) is { } ke && c.Can(ke, "view")) sb.Append($"{k.Label}: {Val.Str(await c.Store.Aggregate(k, c.Uid))}\n");
            foreach (var e in x.Entities.Where(e => e.Parent == "" && !e.Has("hidden") && c.Can(e, "view")))
            {
                if (sb.Length > 50000) break;
                var (rows, total) = await c.Store.List(e, new ListQuery { Size = 25 }); if (total == 0) continue;
                var fs = e.Fields.Where(f => !f.Long && f.Type is not ("secret" or "image" or "file")).Take(10).ToList();
                sb.Append($"\n{e.Plural} ({total} in total, latest {rows.Count}):\n{string.Join(" | ", fs.Select(f => f.Label))}\n");
                foreach (var r in rows) sb.Append(string.Join(" | ", fs.Select(f => f.IsRef ? r.S(f.Name + "__title") : r.S(f.Name))) + "\n");
            }
        }
        await c.Json(new { html = Markdown(await Ai.Ask(c.Site, m.Name, Ai.Rules + $" Today is {DateTime.Today:d MMMM yyyy}. The app is {m.Title}.", $"<records>\n{sb}\n</records>\n\nQuestion: {c.F("q")}")) });
        return null;
    }

    // ---- settings and bulk entry ----------------------------------------------------------------------------
    public static readonly (string Key, string Label, string Type, string Group, string Help)[] Fields =
    [
        ("razorpay_key", "Razorpay key ID", "text", "Payments", "From the Razorpay dashboard, under API keys."), ("razorpay_secret", "Razorpay key secret", "password", "Payments", ""), ("razorpay_webhook", "Razorpay webhook secret", "password", "Payments", ""),
        ("smtp_host", "SMTP server", "text", "Email", "For example smtp.gmail.com"), ("smtp_port", "Port", "number", "Email", "Usually 587."), ("smtp_user", "User name", "text", "Email", ""), ("smtp_password", "Password", "password", "Email", ""), ("smtp_from", "Send from", "email", "Email", ""),
        ("ai_provider", "AI service", "select:anthropic=Anthropic|openai=OpenAI or compatible|local=Local model", "AI", ""), ("ai_key", "AI key", "password", "AI", ""), ("ai_model", "Model", "text", "AI", "Leave empty for the default Anthropic model."), ("ai_url", "Service address", "text", "AI", "Only for compatible or local services."),
        ("gstin", "GSTIN", "text", "Business", "Printed on invoices.")
    ];

    public static async Task<string> SettingFields(Ctx c, string prefix, params string[] groups)
    {
        var vars = await c.Site.Vars(); var sb = new StringBuilder();
        string One((string Key, string Label, string Type, string Group, string Help) f)
        {
            var v = vars.GetValueOrDefault(prefix + f.Key, "");
            if (f.Type == "password") return Ui.Text(c, f.Key, f.Label, "", v != "" ? "Saved. Type a new one to replace it, or a single - to remove it." : f.Help, "password");
            if (!f.Type.StartsWith("select:")) return Ui.Text(c, f.Key, f.Label, v, f.Help, f.Type);
            var opts = f.Type[7..].Split('|').Select(o => o.Split('=')).Select(o => (o[0], c.T(o[1]))).ToList(); if (prefix != "") opts.Insert(0, ("", c.T("Same as the site")));
            return Ui.Select(c, f.Key, f.Label, v, opts, f.Help);
        }
        foreach (var g in Fields.Where(f => groups.Length == 0 || groups.Contains(f.Group)).GroupBy(f => f.Group)) sb.Append($"<fieldset><legend>{H(c.T(g.Key))}</legend><div class=\"fields\">{Join(g, One)}</div></fieldset>");
        return sb.ToString();
    }

    public static async Task SaveSettings(Ctx c, string prefix)
    {
        foreach (var f in Fields.Where(f => c.Form.ContainsKey(f.Key)))
        {
            var v = c.F(f.Key).Trim();
            if (f.Type != "password") await c.Site.SetVar(prefix + f.Key, v);
            else if (v != "") await c.Site.SetSecret(prefix + f.Key, v == "-" ? "" : v);
        }
    }

    private static async Task<Page?> Settings(Ctx c)
    {
        var m = await Mod(c); c.Need("administer " + m.Name); var p = $"mod.{m.Name}.";
        if (c.IsPost) { await SaveSettings(c, p); c.Msg(c.T("Settings saved.")); return c.Redirect($"app/{m.Name}/settings"); }
        return new Page("Settings", $"<p class=\"hint\">{H(c.T("These apply to this app only. Anything left empty uses the site's own settings."))}</p>" + Ui.Form(c, await SettingFields(c, p), "Save settings")) { Crumbs = Crumbs(m) };
    }

    private static async Task<Page?> Bulk(Ctx c)
    {
        var m = await Mod(c); var b = m.Bulk.FirstOrDefault(x => x.Entity == c.R["entity"]) ?? throw new NotFound(); var e = await c.Store.Def(b.Entity); var me = await c.Store.Def(b.Member);
        if (!c.Can(e, "create")) throw new Forbidden();
        var gf = me.F(b.Group)!; var link = e.Fields.First(f => f.Type == "ref" && f.Arg == me.Name); var date = e.Fields.First(f => f.Type == "date"); var st = e.Status ?? e.Fields.First(f => f.Type == "select");
        var day = c.IsPost ? c.F("day") : c.Query("day"); if (!DateTime.TryParse(day, out _)) day = DateTime.Today.ToString("yyyy-MM-dd");
        var group = c.IsPost ? c.F("group") : c.Query("group");
        var opts = gf.Type == "ref" ? (await c.Db.Query($"SELECT [id],[title] FROM {{{gf.Arg}}} ORDER BY [title]")).Select(r => (r.S("id"), r.S("title"))).ToList() : gf.Options.Select(o => (o, o)).ToList();
        if (group == "" && opts.Count > 0) group = opts[0].Item1;
        var (members, _) = await c.Store.List(me, new ListQuery { Filters = { [gf.Name] = group }, Size = 500, Sort = "title", Desc = false });
        var have = (await c.Db.Query($"SELECT [id],[{link.Name}] AS m,[{st.Name}] AS s FROM {{{e.Name}}} WHERE [{date.Name}]=@d", new { d = day })).GroupBy(r => r.L("m")).ToDictionary(g => g.Key, g => g.First());
        if (c.IsPost)
        {
            foreach (var r in members)
                if (c.F("m" + r.L("id")) is { Length: > 0 } v && st.Options.Contains(v))
                    await c.Store.Save(e.Name, new Row { [link.Name] = r.L("id"), [date.Name] = day, [st.Name] = v }, have.GetValueOrDefault(r.L("id"))?.L("id") ?? 0, null, c.Uid);
            c.Msg(c.T("Saved.")); return c.Redirect($"app/{m.Name}/bulk/{e.Name}?group={Url(group)}&day={day}");
        }
        string Mark(Row r)
        {
            var v = have.GetValueOrDefault(r.L("id"))?.S("s") ?? st.Options[0];
            return $"<div><b>{H(r.S("title"))}</b><span class=\"seg\">{Join(st.Options, o => $"<label><input type=\"radio\" name=\"m{r.L("id")}\" value=\"{H(o)}\"{When(o == v, " checked")}><span>{H(c.T(o))}</span></label>")}</span></div>";
        }
        var pick = $"<form class=\"filters\"><select name=\"group\" aria-label=\"{H(gf.Label)}\">{Ui.Options(opts, group)}</select><input type=\"date\" name=\"day\" value=\"{day}\" aria-label=\"{H(c.T("Date"))}\"><button class=\"btn\">{H(c.T("Show"))}</button></form>";
        return new Page(b.Label, pick + (members.Count == 0 ? $"<div class=\"empty\">{H(c.T("Nobody in this group yet."))}</div>" : Ui.Form(c, Ui.Hidden("group", group) + Ui.Hidden("day", day) + $"<div class=\"marks\">{Join(members, Mark)}</div>"))) { Crumbs = Crumbs(m) };
    }
}
