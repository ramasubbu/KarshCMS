namespace KarshCMS.Core.Pages;

/// <summary>Search across records, the module builder, extra sites, device apps, API keys and translation files.</summary>
public static class Admin
{
    private const string P = "administer site";
    public static void Map()
    {
        Router.Get("admin/find", "access admin", Find);
        Router.Both("admin/modules/build", P, Builder);
        Router.Post("admin/config/test-mail", P, TestMail);
        Router.Post("admin/config/translate", P, AiTranslate);
        Router.Get("admin/config/translations", P, ExportTr);
        Router.Post("admin/config/translations", P, ImportTr);
        Router.Get("admin/sites", P, Sites);
        Router.Both("admin/sites/new", P, NewSite); Router.Get("sites", null, Choose); Router.Get("sites/open/{name}", null, OpenSite);
        Router.Both("admin/config/user-interface/device", P, Device);
        Router.Post("admin/keys", P, NewKey);
        Router.Post("admin/keys/{id}/delete", P, async c => { await c.Db.Exec("DELETE FROM {api_key} WHERE [id]=@id", new { id = c.Id }); c.Msg("Key removed."); return c.Redirect("admin/config/services/rest"); });
    }
    private static async Task<Page?> Find(Ctx c)
    {
        var q = c.Query("q"); var sb = new StringBuilder();
        if (q.Trim() != "")
            foreach (var e in (await c.Site.Entities()).Values.Where(e => e.Parent == "" && !e.Has("hidden") && c.Can(e, "view")))
            {
                var (rows, total) = await c.Store.List(e, new ListQuery { Search = q, Size = 6 });
                if (total > 0) sb.Append(Ui.Card($"{c.T(e.Plural)} ({total})", $"<ul class=\"rows\">{Join(rows, r => $"<li><a href=\"{c.U($"record/{e.Name}/{r.L("id")}")}\">{H(r.S("title"))}</a></li>")}</ul>"));
            }
        return new Page(q == "" ? "Search" : $"Results for \"{q}\"", sb.Length == 0 ? $"<div class=\"empty\">{H(c.T("No results. Try fewer or different words."))}</div>" : $"<div class=\"cols\">{sb}</div>");
    }

    private static async Task<Page?> Builder(Ctx c)
    {
        const string sample = "name: Library\npackage: My apps\ndescription: Lend books to members.\ntagline: Books, members and loans in one place.\n\nentity lib_member \"Member\"\n  name text \"Name\" required\n  phone phone \"Phone\"\n\nentity lib_book \"Book\" public path=books\n  name text \"Title\" required\n  author text \"Author\"\n  copies int \"Copies on the shelf\" default=1\n\nentity lib_loan \"Loan\"\n  book ref(lib_book) \"Book\" required\n  member ref(lib_member) \"Member\" required\n  due date \"Due back\" required\n  status status(Out|Returned)\n\nrule \"Take from shelf\" on lib_loan when created() do require book.copies > 0 \"No copies left.\" ; add book.copies -1\nrule \"Put back\" on lib_loan when becomes('status','Returned') do add book.copies 1\n\nkpi \"Books out\" count lib_loan where status = 'Out'\nchart \"Loans by state\" lib_loan by status\n";
        var text = sample; var err = "";
        if (c.IsPost)
        {
            text = c.F("text").Replace("\r", "");
            if (c.F("_ai") != "")
            {
                var guide = Path.Combine(c.Site.Manager.Root, "docs", "MODULES.md");
                text = await Ai.Ask(c.Site, null, "You write KarshCMS .module files. Reply with the file only, no code fences, no commentary. Prefix every entity name with a short code for the app. Follow this format exactly:\n\n" + (File.Exists(guide) ? await File.ReadAllTextAsync(guide) : sample), "Write a module for: " + c.F("idea"), 6000);
                text = Regex.Replace(text.Trim(), @"^```\w*\n|\n```$", "");
                try { ModuleDef.Parse("draft", text); err = $"<div class=\"msg msg-ok\">{H(c.T("Here's a draft. Check it, then install it."))}</div>"; } catch (UserError x) { err = $"<div class=\"msg msg-error\">{H(x.Message)}</div>"; }
            }
            else
                try
                {
                    if (c.Form.Files.FirstOrDefault(f => f.Length > 0) is { } up) { using var r = new StreamReader(up.OpenReadStream()); text = await r.ReadToEndAsync(); }
                    var title = Regex.Match(text, @"^name:\s*(.+)$", RegexOptions.Multiline).Groups[1].Value.Trim(); var name = Regex.Replace(title.ToLowerInvariant(), "[^a-z0-9]+", "_").Trim('_'); if (name == "") throw new UserError("Start the file with a line like name: Library");
                    var d = ModuleDef.Parse(name, text); if (d.Package == "Core") throw new UserError("Choose a package other than Core.");
                    if (c.Site.Library.TryGetValue(name, out var ex) && !ex.File.StartsWith(c.Site.Dir)) throw new UserError("A built-in app already uses that name.");
                    foreach (var e in d.Entities) if (await c.Site.Entity(e.Name) is { } o && o.Module != name) throw new UserError($"{e.Name} is already used by {o.Module}.");
                    var dir = Path.Combine(c.Site.Dir, "modules"); Directory.CreateDirectory(dir); await File.WriteAllTextAsync(Path.Combine(dir, name + ".module"), text); c.Site.ReloadLibrary();
                    if ((await c.Site.Enabled()).ContainsKey(name)) await Installer.Update(c.Site); else await Installer.Enable(c.Site, [name], c.Uid);
                    c.Msg($"{d.Title} installed."); return c.Redirect("app/" + name);
                }
                catch (UserError x) { err = $"<div class=\"msg msg-error\">{H(x.Message)}</div>"; }
        }
        else if (c.Query("m") is { Length: > 0 } m && c.Site.Library.GetValueOrDefault(m) is { } mine) text = mine.Text;
        return new Page("Build an app", err + Ui.Card(c.T("Describe it and let AI draft it"), Ui.Form(c, Ui.Hidden("text", text) + Ui.Text(c, "idea", "What should the app do?", c.F("idea"), "For example: track gym members, their plans, payments and check-ins.") + Ui.Hidden("_ai", 1), "Draft with AI"))
            + Ui.Card(c.T("Or write it yourself"), $"<p>{H(c.T("An app is one text file: record types, rules, numbers for the dashboard and roles. Installing it creates the tables and screens."))}</p>" + Ui.Form(c, Ui.Area(c, "text", "App definition", text, "", 26, true) + Ui.Wrap(c, "file", "Or upload a .module file", "<input type=\"file\" id=\"f-file\" name=\"file\" accept=\".module,.txt\">"), "Install app", "", "", true))) { Crumbs = [("Modules", "admin/modules")] };
    }

    private static async Task<Page?> NewKey(Ctx c)
    {
        var k = "kc_" + Passwords.Random(24); await c.Db.Insert("api_key", new Row { ["title"] = c.F("title"), ["hash"] = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(Encoding.UTF8.GetBytes(k))), ["uid"] = c.Uid, ["created"] = Site.Now, ["last_used"] = 0 });
        return new Page("Your new API key", Ui.Card(c.T("Copy it now"), $"<p>{H(c.T("This is the only time it's shown."))}</p><pre>{k}</pre><p>{H(c.T("Send it with each request as"))} <code>Authorization: Bearer …</code></p><a class=\"btn\" href=\"{c.U("admin/config/services/rest")}\">{H(c.T("Done"))}</a>"));
    }
    private static async Task<Page?> TestMail(Ctx c)
    {
        try { await Mail.Send(c.Site, c.F("to"), "Test from " + await c.Site.Var("site_name"), "Email is working."); c.Msg(c.T("Test email sent.")); }
        catch (Exception e) when (e is System.Net.Mail.SmtpException or FormatException or InvalidOperationException) { c.Msg("The mail server didn't accept it: " + (e.InnerException?.Message ?? e.Message), "error"); }
        return c.Redirect("admin/config/system/mail");
    }
    private static async Task<Page?> AiTranslate(Ctx c)
    {
        await CronService.Run(c.Site, false); var n = 0; var only = c.F("lang");
        foreach (var l in (await c.Site.SysRows("sys_language", "[weight],[id]")).Where(l => l.B("enabled") && l.S("code") != "en" && (only == "" || l.S("code") == only)))
        {
            await Locale.Prepare(c.Site, l.S("code"));
            foreach (var chunk in (await c.Db.Query($"SELECT [id],[source] FROM {{sys_translation}} WHERE [lang_code]=@l AND ([target]='' OR [target] IS NULL) ORDER BY [id]{c.Db.Limit(400)}", new { l = l.S("code") })).Chunk(80))
            {
                var ans = await Ai.Ask(c.Site, null, $"Translate interface text to {l.S("title")}. You get a JSON object of id to English text. Reply with only a JSON object of id to translation. Keep {{placeholders}}.", JsonSerializer.Serialize(chunk.ToDictionary(r => r.S("id"), r => r.S("source"))), 8000);
                var m = Regex.Match(ans, @"\{.*\}", RegexOptions.Singleline); if (!m.Success) continue;
                try { foreach (var kv in JsonNode.Parse(m.Value)!.AsObject()) if (long.TryParse(kv.Key, out var id) && kv.Value != null) { await c.Db.Exec("UPDATE {sys_translation} SET [target]=@t WHERE [id]=@id", new { t = kv.Value.ToString(), id }); n++; } } catch (JsonException) { /* skip a malformed batch; it stays untranslated */ }
            }
        }
        c.Site.Invalidate(); c.Msg(n == 0 ? c.T("Nothing to translate. Turn on another language and browse a few pages first.") : $"{n} texts translated."); return c.Redirect("admin/config/regional/translate");
    }
    private static async Task<Page?> ExportTr(Ctx c)
    {
        var d = (await c.Db.Query("SELECT * FROM {sys_translation}")).GroupBy(r => r.S("lang_code")).ToDictionary(g => g.Key, g => g.GroupBy(r => r.S("source")).ToDictionary(x => x.Key, x => x.First().S("target")));
        c.Http.Response.Headers.ContentDisposition = "attachment; filename=\"translations.json\""; await c.Json(d); return null;
    }
    private static async Task<Page?> ImportTr(Ctx c)
    {
        var f = c.Form.Files.FirstOrDefault() ?? throw new UserError("Choose a file."); Dictionary<string, Dictionary<string, string>>? d; try { d = await JsonSerializer.DeserializeAsync<Dictionary<string, Dictionary<string, string>>>(f.OpenReadStream()); } catch (JsonException) { throw new UserError("That isn't a translations file."); }
        var n = 0; await c.Db.Tx(async () => { foreach (var (l, words) in d ?? []) foreach (var (s, t) in words) { if (await c.Db.Exec("UPDATE {sys_translation} SET [target]=@t WHERE [lang_code]=@l AND [source]=@s", new { t, l, s }) == 0) await c.Db.Insert("sys_translation", new Row { ["title"] = s.Length > 250 ? s[..250] : s, ["source"] = s, ["target"] = t, ["lang_code"] = l, ["published"] = 1, ["created"] = Site.Now }); n++; } });
        c.Site.Invalidate(); c.Msg($"{n} texts imported."); return c.Redirect("admin/config/regional/translate");
    }

    // ---- sites, devices, reports --------------------------------------------------------------------------------
    private static async Task<Page?> Sites(Ctx c)
    {
        if (c.Site.Config.Host != "default") return new Page("Sites", $"<div class=\"empty\">{H(c.T("Other sites are managed from the main site."))}</div>");
        var rows = new List<string[]>(); foreach (var s in c.Site.Manager.All) { var host = s.Config.Host; string name; try { name = await s.Var("site_name"); } catch (Exception) { name = "Can't connect"; } rows.Add([$"<b>{H(name)}</b>", host == "default" ? H(c.T("Main site: answers every other address")) : $"<a href=\"{H(At(c, host))}\"{When(!c.Site.Manager.OnDevice, " target=\"_blank\"")}>{H(host)}</a>" + Join(c.Site.Manager.Domains(host), d => $"<br><a href=\"https://{H(d)}/\" target=\"_blank\">{H(d)}</a>"), H(s.Config.Kind.ToString()), H(s.Config.Prefix)]); }
        foreach (var d in c.Site.Manager.Defined.Where(x => c.Site.Manager.Get(x.Host) == null)) rows.Add([$"<b>{H(d.Name)}</b>", $"<a href=\"{H(At(c, d.Host))}\">{H(d.Host)}</a>", H(c.T("Created when it is first opened")), H(d.Prefix)]);
        return new Page("Sites", $"<p class=\"hint\">{H(c.T("Each site has its own database, theme, apps, people, files and settings, and all run on this one installation."))}</p>" + Ui.Table(new[] { "Name", "Address", "Database", "Prefix" }.Select(c.T), rows, "")) { Actions = $"<a class=\"btn btn-primary\" href=\"{c.U("admin/sites/new")}\">{Icon("plus")} {H(c.T("Add site"))}</a>" };
    }
    /// <summary>The address of a site from where the person is now. In an app the site is chosen, on the web it has its own address.</summary>
    private static string At(Ctx c, string host) => c.Site.Manager.OnDevice ? "/sites/open/" + Url(host) : $"{c.Http.Request.Scheme}://{host}{(host.EndsWith(".localhost") && !host.Contains(':') && Regex.Match(c.Http.Request.Host.Value, @":\d+$") is { Success: true } p ? p.Value : "")}/";
    /// <summary>The list of sites. In an app everybody may choose; on the web only administrators of the main site see who else is here.</summary>
    private static async Task<Page?> Choose(Ctx c)
    {
        var m = c.Site.Manager; if (!m.OnDevice && (c.Site.Config.Host != "default" || !c.Can("administer site configuration"))) throw new NotFound(); c.NoCache = true;
        var l = new List<(string Host, string Name, string Color)>(); foreach (var s in m.All.Where(x => x.Config.Installed)) l.Add((s.Config.Host, await s.Var("site_name", s.Config.Host), await s.Var("app_color", "#0b6e4f"))); foreach (var d in m.Defined.Where(x => m.Get(x.Host) == null)) l.Add((d.Host, d.Name, d.Color == "" ? "#0b6e4f" : d.Color));
        if (m.OnDevice && c.Query("first") == "1" && (l.Count < 2 || c.Http.Request.Cookies["kc_site"] is { Length: > 0 })) return c.Redirect("");
        return new Page("Choose a site", $"<div class=\"doors site-doors\">{Join(l, s => $"<a class=\"tile\" href=\"{H(s.Host == "default" && !m.OnDevice ? "/" : At(c, s.Host))}\"{When(s.Host == c.Site.Config.Host, " aria-current=\"true\"")}><i style=\"display:grid;place-items:center;width:52px;height:52px;border-radius:14px;font:700 1.4rem/1 var(--font);color:#fff;background:{(Regex.IsMatch(s.Color, "^#[0-9a-fA-F]{6}$") ? s.Color : "#0b6e4f")}\">{H(s.Name[..Math.Min(1, s.Name.Length)].ToUpperInvariant())}</i><b>{H(s.Name)}</b><small>{H(s.Host == "default" ? c.T("Main site") : s.Host)}</small></a>")}</div>");
    }
    private static Task<Page?> OpenSite(Ctx c)
    {
        var m = c.Site.Manager; var name = c.R["name"].ToLowerInvariant(); if (!m.OnDevice) throw new NotFound(); var found = m.Defined.FirstOrDefault(x => x.Key == name); if (found != null) name = found.Host; if (m.Get(name) == null && !m.Defined.Any(x => x.Host == name)) throw new NotFound();
        c.Http.Response.Cookies.Append("kc_site", name, new CookieOptions { HttpOnly = true, SameSite = SameSiteMode.Lax, MaxAge = TimeSpan.FromDays(400), IsEssential = true }); return Task.FromResult(c.Redirect(""));
    }
    private static async Task<Page?> NewSite(Ctx c)
    {
        if (c.Site.Config.Host != "default") throw new NotFound(); var err = "";
        if (c.IsPost)
            try
            {
                var host = Regex.Replace(c.F("host").Trim().ToLowerInvariant(), "^https?://|/.*$", ""); if (host is "" or "default" || c.Site.Manager.Get(host) != null) throw new UserError("Enter an address that isn't used yet.");
                await InstallPage.Run(c.Site.Manager, host, c.Form); c.Msg($"{host} is ready. Point its domain name at this server."); return c.Redirect("admin/sites");
            }
            catch (Exception x) when (x is UserError or System.Data.Common.DbException) { err = $"<div class=\"msg msg-error\">{H(x.Message)}</div>"; }
        return new Page("Add site", err + Ui.Form(c, Ui.Text(c, "host", "Address", c.F("host"), "For example shop.example.com. To try it on this computer use shop.localhost with the port, such as shop.localhost:5263.", "text", true) + InstallPage.Fields(c.Site.Library, k => c.F(k), c.Form["m"].OfType<string>().ToHashSet(), c.Site.Manager.ModulesDir), "Create site")) { Crumbs = [("Sites", "admin/sites")] };
    }

    private static async Task<Page?> Device(Ctx c)
    {
        if (c.IsPost)
        {
            foreach (var k in new[] { "app_name", "app_color", "app_start", "app_splash" }) await c.Site.SetVar(k, c.F(k).Trim());
            if (c.Form.Files.FirstOrDefault(f => f.Length > 0) is { } i) { if (!i.FileName.EndsWith(".png", StringComparison.OrdinalIgnoreCase)) throw new UserError("Use a square PNG for the icon."); await c.Site.SetVar("app_icon", await Ui.SaveUpload(c, i)); }
            c.Msg(c.T("Saved.")); return c.Redirect("admin/config/user-interface/device");
        }
        var url = await c.Site.Var("site_url", c.BaseUrl); var name = await c.Site.Var("app_name", await c.Site.Var("site_name"));
        return new Page("Desktop and mobile", Ui.Card(c.T("App identity"), Ui.Form(c, "<div class=\"fields\">" + Ui.Text(c, "app_name", "App name", name) + Ui.Text(c, "app_start", "Opens at", await c.Site.Var("app_start", "/"), "A path, for example /shop or /pos.") + Ui.Text(c, "app_color", "Colour", await c.Site.Var("app_color", "#0b6e4f"), "Used for the icon, the opening screen and the browser bar.", "color") + Ui.Select(c, "app_splash", "Animated opening screen", await c.Site.Var("app_splash", "app"), [("app", "When opened as an app"), ("always", "On every first visit, also in a browser"), ("off", "Never")]) + Ui.Wrap(c, "icon", "Icon", "<input type=\"file\" id=\"f-icon\" name=\"icon\" accept=\"image/png\">", "Square PNG, 512 pixels or larger.") + "</div>", "Save", "", "", true))
            + Ui.Card(c.T("Install from the browser"), $"<p>{H(c.T("On a phone, tablet or computer, open the site and choose Install or Add to Home Screen. It then opens in its own window. This needs an https address, except on localhost."))}</p>")
            + Ui.Card(c.T("Build store apps"), $"<p>{H(c.T("The KarshCMS project in the solution builds native apps for Windows, Android, iOS and Mac. The app carries this whole CMS and keeps its own data on the device, so it opens without asking for an address. To make it show this site and its data instead, save this as Resources/Raw/karsh.json in that project, then publish it from Visual Studio."))}</p><pre>{H(JsonSerializer.Serialize(new { name, server = url, start = await c.Site.Var("app_start", "/") }, new JsonSerializerOptions { WriteIndented = true }))}</pre>"));
    }

}
