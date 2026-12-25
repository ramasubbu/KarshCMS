using System.Collections.Concurrent;

namespace KarshCMS.Core.Pages;

/// <summary>The step-by-step installer: profile, language, requirements, database, schema, site details, done.</summary>
public static class InstallPage
{
    private static readonly SemaphoreSlim Gate = new(1, 1);
    private sealed class State { public string Profile = "standard", Lang = "en"; public bool Picked; public Site? Site; public Taken? Found; public int At; public List<(string Key, string Title)> Jobs = []; public int Tables; public string DbLabel = ""; public DateTime Seen = DateTime.UtcNow; }
    /// <summary>A KarshCMS site that already lives in the database and prefix that were entered.</summary>
    private sealed class Taken(Site site, string name, long users, long pages, string since, string free) : Exception("This database already holds a KarshCMS site. Use another database or a table prefix.") { public Site Site => site; public string Name => name; public long Users => users; public long Pages => pages; public string Since => since; public string Free => free; }
    private static readonly ConcurrentDictionary<string, State> States = new();
    private static readonly (string Key, string Title)[] Steps = [("profile", "Choose profile"), ("language", "Choose language"), ("requirements", "Verify requirements"), ("database", "Set up database"), ("install", "Install profile"), ("configure", "Configure site"), ("done", "Finished")];
    private static IEnumerable<(string, string)> Langs => Locale.All.OrderBy(l => l.Popular == 0 ? 999 : l.Popular).ThenBy(l => l.Name).Select(l => (l.Code, l.Label));

    public static async Task Handle(HttpContext h, SiteManager m)
    {
        var path = (h.Request.Path ?? "").Trim('/'); if (path.StartsWith("theme/_core/")) { await Themes.Serve(h, Path.Combine(m.ThemesDir, "_core"), path[12..]); return; } if (path == "favicon.ico") { await Themes.Serve(h, Path.Combine(m.ThemesDir, "_core"), "favicon.ico"); return; } if (path != "install") { h.Response.Redirect("/install"); return; }
        foreach (var old in States.Where(s => s.Value.Seen < DateTime.UtcNow.AddHours(-3)).ToList()) States.TryRemove(old.Key, out _);
        var id = h.Request.Cookies["kc_install"] ?? ""; if (!States.TryGetValue(id, out var st)) { id = Passwords.Random(16); st = States[id] = new(); h.Response.Cookies.Append("kc_install", id, new CookieOptions { HttpOnly = true, SameSite = SameSiteMode.Strict }); } st.Seen = DateTime.UtcNow;
        var form = h.Request.HasFormContentType ? h.Request.Form : FormCollection.Empty; string G(string k) => form[k].LastOrDefault()?.Trim() ?? ""; var step = h.Request.Query["step"].ToString(); if (!Steps.Any(s => s.Key == step)) step = "profile"; var err = ""; var good = ""; Taken? taken = null;
        if (h.Request.Method == "POST")
        {
            await Gate.WaitAsync();
            try
            {
                var origin = h.Request.Headers.Origin.ToString(); if (origin != "" && (!Uri.TryCreate(origin, UriKind.Absolute, out var u) || u.Authority != h.Request.Host.Value)) throw new UserError("Open the installer on this address and try again."); if (m.Get("default") is { Config.Installed: true }) { h.Response.Redirect("/"); return; }
                switch (step)
                {
                    case "profile": st.Profile = G("profile") == "minimal" ? "minimal" : "standard"; Go("language"); return;
                    case "language": st.Lang = Locale.Get(G("lang"))?.Code ?? "en"; st.Picked = true; await Locale.Fetch(st.Lang, 8); Go("requirements"); return;
                    case "requirements": Go("database"); return;
                    case "database" when G("try") == "1": good = await Test(m, form); break;
                    case "database" when G("existing") == "use":
                    {
                        if (st.Found is not { } f) throw new UserError("Enter the database details again."); await Adopt(m, f.Site); States.TryRemove(id, out _); h.Response.Cookies.Delete("kc_install");
                        new Ctx(h, f.Site).Msg($"{f.Name} is connected again. Log in with the username and password of that site."); h.Response.Redirect("/user/login"); return;
                    }
                    case "database" when G("existing") == "new": if (st.Found is not { } had) throw new UserError("Enter the database details again."); st.Site = await Fresh(m, new SiteConfig { Host = "default", Kind = had.Site.Config.Kind, Connection = had.Site.Config.Connection, Prefix = had.Free }); st.Found = null; Begin(); return;
                    case "database": st.Site = await Connect(m, "default", form); st.Found = null; Begin(); return;
                    case "install":
                    {
                        if (st.Site == null) throw new UserError("Set up the database first."); var made = new List<string>(); var title = ""; do { if (st.At >= st.Jobs.Count) break; var j = st.Jobs[st.At]; title = j.Title; made.AddRange(await Installer.Job(st.Site, j.Key, st.Profile)); st.At++; } while (G("all") == "1"); st.Tables += made.Count; if (G("all") == "1") { Go("configure"); return; }
                        await h.Response.WriteAsJsonAsync(new { done = st.At, total = st.Jobs.Count, title = Locale.Pack(st.Lang).GetValueOrDefault(title, title), tables = made.Select(t => st.Site.Db.Prefix + t), count = st.Tables }); return;
                    }
                    case "configure":
                        if (st.Site == null || st.At < st.Jobs.Count) { Go("database"); return; } if (form["admin_password"].ToString() != form["admin_password2"].ToString()) throw new UserError("The specified passwords do not match.");
                        await Installer.Finish(st.Site, new InstallRequest(G("site_name"), G("admin_name"), G("admin_email"), form["admin_password"].ToString(), form["m"].OfType<string>().Where(x => x != "").ToList(), G("currency") == "" ? "INR" : G("currency"), st.Lang, G("demo") == "1", "meridian", st.Profile, G("zone"), G("country") == "" ? "IN" : G("country"), G("site_mail"), true, Person(form))); States.TryRemove(id, out _);
                        var c = new Ctx(h, st.Site); c.SignIn(1, (await st.Site.LoadUser(1)).Stamp); h.Response.Cookies.Delete("kc_install"); c.Msg($"Congratulations, you installed KarshCMS! {st.Tables} database tables were created."); h.Response.Redirect(st.Lang == "en" ? "/" : "/admin/config/regional/translate?lang=" + Url(st.Lang)); return;
                }
            }
            catch (Taken t) { st.Found = t; taken = t; }
            catch (UserError e) { err = e.Message; }
            catch (System.Data.Common.DbException e) { err = Explain(e, G("db_server"), G("db_port"), G("db_name")); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { err = "A file couldn't be written: " + e.Message; }
            finally { Gate.Release(); }
            if (step is "install" or "database" && h.Request.Headers.ContainsKey("X-Install")) { h.Response.StatusCode = err == "" ? 200 : 400; await h.Response.WriteAsJsonAsync(new { error = Locale.Pack(st.Lang).GetValueOrDefault(err, err), good }); return; }
        }
        if (step is "install" or "configure" && st.Site == null) { h.Response.Redirect("/install?step=database"); return; } if (step == "configure" && st.At < st.Jobs.Count) { h.Response.Redirect("/install?step=install"); return; } if (step == "done") { h.Response.Redirect("/"); return; }
        var lang = Locale.Get(st.Lang)!; var ctx = new Ctx(new HttpContext(), null!) { Lang = st.Lang, Strings = Locale.Pack(st.Lang) }; var body = step switch { "language" => Language(st.Picked ? st.Lang : Locale.Browser(h.Request.Headers.AcceptLanguage.ToString())), "requirements" => Verify(m), "database" => $"<p>KarshCMS keeps everything in one database. SQLite needs nothing else. For the others, fill in the details your database administrator or web host gave you.</p>{DbFields(ctx, G)}", "install" => Progress(st), "configure" => Configure(ctx, m, st, G, form["m"].OfType<string>().ToHashSet()), _ => Profile(st) }; var now = Array.FindIndex(Steps, s => s.Key == step);
        var button = step switch { "install" => "", "requirements" when Requirements(m).Any(r => r.Bad) => "<a class=\"btn btn-primary\" href=\"/install?step=requirements\">Try again</a>", "configure" => "<button class=\"btn btn-primary\">Save and continue</button>", "database" => "<button class=\"btn btn-primary\">Save and continue</button> <button class=\"btn\" name=\"try\" value=\"1\" data-test-db>Test connection</button>", _ => "<button class=\"btn btn-primary\">Save and continue</button>" };
        h.Response.ContentType = "text/html; charset=utf-8"; h.Response.Headers.CacheControl = "no-store";
        await h.Response.WriteAsync(Locale.Html($"""
<!DOCTYPE html><html lang="{st.Lang}" dir="{(lang.Rtl ? "rtl" : "ltr")}"><head><meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1"><title>{H(Steps[now].Title)} | KarshCMS</title><link rel="icon" href="/theme/_core/icon.svg" type="image/svg+xml"><link rel="alternate icon" href="/favicon.ico" sizes="48x48"><link rel="apple-touch-icon" href="/theme/_core/apple-touch-icon.png"><meta name="theme-color" content="#0b6e4f"><link rel="stylesheet" href="/theme/_core/karsh.css"><link rel="stylesheet" href="/theme/_core/admin.css"></head>
<body class="installer steps-install"><div class="install-grid"><aside><img src="/theme/_core/splash.svg" alt="KarshCMS"><ol>{Join(Steps.Select((s, i) => (s, i)), x => $"<li class=\"{(x.i < now ? "done" : x.i == now ? "now" : "")}\"{When(x.i == now, " aria-current=\"step\"")}>{H(x.s.Title)}</li>")}</ol></aside>
<main><h1>{H(step == "profile" ? "Select an installation profile" : Steps[now].Title)}</h1>{When(err != "", $"<div class=\"msg msg-error\" role=\"alert\">{H(err)}</div>")}{When(good != "", $"<div class=\"msg msg-ok\" role=\"status\">{H(good)}</div>")}{(taken == null ? "" : Choice(taken))}<form method="post" class="form" action="/install?step={step}">{body}{When(button != "", $"<div class=\"form-actions\">{button}</div>")}</form></main></div><script src="/theme/_core/karsh.js" defer></script></body></html>
""", Locale.PackPageWords(st.Lang))); return;
        void Go(string s) => h.Response.Redirect("/install?step=" + s);
        void Begin() { st.DbLabel = NameOf(st.Site!.Config.Kind); st.Jobs = Installer.Jobs(st.Profile); st.At = 0; st.Tables = 0; Go("install"); }
    }

    private static string Profile(State st)
    {
        string R(string v, string t, string d) => $"<label class=\"profile\"><input type=\"radio\" name=\"profile\" value=\"{v}\"{When(st.Profile == v, " checked")}><span><b>{t}</b><small>{d}</small></span></label>"; return R("standard", "Standard", "Install with commonly used features pre-configured: articles, basic pages, comments, tags, images, search, forms, menus and blocks.") + R("minimal", "Minimal", "Start with only a few modules enabled. For people who want to build everything themselves.") + "<p class=\"hint\">Both give you a plain content management system. Shops, schools, hospitals and the other business apps are optional modules you can add at the end or at any time later.</p>";
    }
    /// <summary>Every language, the most spoken ones first. Each is written in its own language too, so people find theirs.</summary>
    private static string Language(string now)
    {
        string One(Language l) => $"<label class=\"lang\" translate=\"no\" data-find=\"{H($"{l.Name} {l.Native} {l.Code}".ToLowerInvariant())}\"><input type=\"radio\" name=\"lang\" value=\"{H(l.Code)}\"{When(l.Code == now, " checked")}><span><b lang=\"{H(l.Code)}\" dir=\"auto\">{H(l.Native)}</b><small>{H(l.Name)}</small></span></label>";
        var top = Locale.All.Where(l => l.Popular > 0).OrderBy(l => l.Popular).ToList(); if (Locale.Get(now) is { Popular: 0 } own) top.Insert(0, own);
        return "<p>The whole site uses this language: menus, pages, forms and messages. You can add more later.</p><div class=\"field\"><label for=\"lang-find\">Search languages</label><input type=\"search\" id=\"lang-find\" autocomplete=\"off\"></div>"
            + $"<fieldset class=\"langs\" data-langs-top><legend>Most spoken languages</legend><div>{Join(top, One)}</div></fieldset><fieldset class=\"langs\"><legend>All languages</legend><div>{Join(Locale.All.Except(top), One)}</div></fieldset>"
            + "<script>document.getElementById('lang-find').addEventListener('input',e=>{const q=e.target.value.trim().toLowerCase();document.querySelectorAll('.lang').forEach(l=>l.hidden=!l.dataset.find.includes(q));document.querySelectorAll('.langs').forEach(f=>f.hidden=!f.querySelector('.lang:not([hidden])'))})</script>";
    }

    private static List<(string What, string Value, bool Bad, string Help)> Requirements(SiteManager m)
    {
        var l = new List<(string, string, bool, string)> { (".NET", Environment.Version.ToString(), false, ""), ("Operating system", Environment.OSVersion.ToString(), false, "") }; bool Write(string dir) { try { Directory.CreateDirectory(dir); var f = Path.Combine(dir, ".write"); File.WriteAllText(f, ""); File.Delete(f); return true; } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return false; } }
        var ok = Write(m.SitesDir); l.Add(("Sites folder", ok ? "Writable" : "Not writable", !ok, ok ? "" : "Let the web server account change the sites folder, then try again.")); l.Add(("Database support", Db.SqlServer == null ? "SQLite, MySQL or MariaDB, PostgreSQL" : "SQLite, SQL Server, MySQL or MariaDB, PostgreSQL", false, "")); var lib = ModuleLibrary.Load(m.ModulesDir); l.Add(("Module files", ModuleLibrary.Errors.Count == 0 ? $"{CoreModules.All.Count} core modules, {lib.Count - 1} optional app modules" : string.Join(" ", ModuleLibrary.Errors), ModuleLibrary.Errors.Count > 0, "")); l.Add(("Themes", File.Exists(Path.Combine(m.ThemesDir, "meridian", "theme.info")) ? "Found" : "The meridian theme is missing", !File.Exists(Path.Combine(m.ThemesDir, "meridian", "theme.info")), "")); return l;
    }
    private static string Verify(SiteManager m) => $"<table class=\"table status\">{Join(Requirements(m), r => $"<tr class=\"{(r.Bad ? "bad" : "ok")}\"><th>{H(r.What)}</th><td>{H(r.Value)}{When(r.Help != "", $"<br><small>{H(r.Help)}</small>")}</td></tr>")}</table>";

    private static string DbFields(Ctx c, Func<string, string> get)
    {
        string V(string k, string d = "") => get(k) == "" ? d : get(k); var (my, ms, pg) = Found(); string Seen(bool yes, string what) => yes ? $"{what} is running on this computer." : $"{what} isn't running on this computer. Start it first, or enter the address of another server.";
        return Ui.Radios(c, "db_kind", "Database type", V("db_kind", "Sqlite"), [("Sqlite", "SQLite", "A file inside the site's folder. Nothing to set up."), .. (Db.SqlServer == null ? Array.Empty<(string, string, string)>() : [("SqlServer", "Microsoft SQL Server", Seen(ms, "SQL Server"))]), ("MySql", "MySQL, MariaDB, or equivalent", Seen(my, "MySQL or MariaDB")), ("Postgres", "PostgreSQL", Seen(pg, "PostgreSQL"))]) + "<div class=\"fields\" data-hide-when=\"db_kind=Sqlite\">" + Ui.Text(c, "db_name", "Database name", V("db_name", "karshcms"), "It is created if it doesn't exist yet.") + Ui.Text(c, "db_user", "Database username", V("db_user"), "SQL Server: leave empty to use your Windows account.") + Ui.Text(c, "db_password", "Database password", "", "", "password") + Ui.Text(c, "db_server", "Database host", V("db_server", "localhost"), "Use localhost for a server on this computer. SQL Server Express is .\\SQLEXPRESS.") + Ui.Text(c, "db_port", "Database port", V("db_port"), "Leave empty for the usual one: MySQL 3306, SQL Server 1433, PostgreSQL 5432.") + "</div>" + Ui.Text(c, "db_prefix", "Table prefix", V("db_prefix"), "If more than one application will share this database, a table prefix such as cms_ will prevent collisions.");
    }
    private static string Progress(State st) => $"<div class=\"progress\" data-install data-total=\"{st.Jobs.Count}\"><p><b data-install-title>Starting…</b></p><div class=\"bar-track\" role=\"progressbar\" aria-valuemin=\"0\" aria-valuemax=\"100\"><i></i></div><p><span data-install-count>0</span> tables created in {H(st.DbLabel)}.</p><details open class=\"more\"><summary>Database schema</summary><ul class=\"schema-log\" data-install-log aria-live=\"polite\"></ul></details><p data-install-next hidden><a class=\"btn btn-primary\" href=\"/install?step=configure\">Continue</a></p></div><noscript><input type=\"hidden\" name=\"all\" value=\"1\"><button class=\"btn btn-primary\">Create the tables</button></noscript>";

    private static string Configure(Ctx c, SiteManager m, State st, Func<string, string> get, HashSet<string> picked)
    {
        string V(string k, string d = "") => get(k) == "" ? d : get(k); return "<fieldset><legend>Site information</legend>" + Ui.Text(c, "site_name", "Site name", V("site_name"), "", "text", true) + Ui.Text(c, "site_mail", "Site e-mail address", V("site_mail"), "Automated e-mails, such as registration information, will be sent from this address. Leave empty to use the one below.", "email") + "</fieldset><fieldset><legend>Site maintenance account</legend>" + Ui.Text(c, "admin_name", "Username", V("admin_name"), "Spaces are allowed; punctuation is not allowed except for periods, hyphens, and underscores.", "text", true) + Ui.Text(c, "admin_email", "E-mail address", V("admin_email"), "", "email", true) + Ui.Text(c, "admin_password", "Password", "", "At least 8 characters.", "password", true) + Ui.Text(c, "admin_password2", "Confirm password", "", "", "password", true) + "</fieldset>" + Person(c, V)
            + "<fieldset><legend>Server settings</legend><div class=\"fields\">" + Ui.Text(c, "country", "Default country", V("country", "IN"), "Two-letter code.") + Ui.Select(c, "zone", "Default time zone", V("zone", "Asia/Kolkata"), ConfigPages.Zones().Any(z => z.Item1 == "Asia/Kolkata") ? ConfigPages.Zones() : ConfigPages.Zones().Prepend(("Asia/Kolkata", "India Standard Time"))) + Ui.Select(c, "currency", "Main currency", V("currency", "INR"), new[] { "INR", "USD", "EUR", "GBP", "AED", "SGD" }.Select(x => (x, x))) + "</div></fieldset>" + Apps(m.ModulesDir, c, picked, false);
    }
    /// <summary>Details of the person that the products use, asked once.</summary>
    private static string Person(Ctx c, Func<string, string, string> v) => "<fieldset><legend>About you</legend><p class=\"hint\">Every product uses this one account, so these details are asked only here. You can change them later under My account.</p><div class=\"fields\">" + Join(Installer.Person, f => f.Type switch
    {
        "list_text" => Ui.Select(c, "p_" + f.Name, f.Label, v("p_" + f.Name, ""), f.Options.Split('\n').Select(o => (o, o)).Prepend(("", "- None -"))),
        "date" => Ui.Text(c, "p_" + f.Name, f.Label, v("p_" + f.Name, ""), "", "date"),
        _ => Ui.Text(c, "p_" + f.Name, f.Label, v("p_" + f.Name, ""), f.Help, f.Name == "field_mobile" ? "tel" : "text", f.Name is "field_full_name" or "field_mobile")
    }) + "</div></fieldset>";
    private static Dictionary<string, string> Person(FormCollection f) => Installer.Person.ToDictionary(p => p.Name, p => f["p_" + p.Name].LastOrDefault()?.Trim() ?? "");

    private static string Apps(string dir, Ctx c, HashSet<string> picked, bool open) => $"<details class=\"more\"{When(open || picked.Count > 0, " open")}><summary>Optional: add business apps</summary><p class=\"hint\">Leave these empty for a normal website. You can turn any of them on later under Modules.</p><div class=\"pick\">{Join(ModuleLibrary.Load(dir, Path.Combine(dir, "..", "sites", "default", "modules")).Values.Where(m => !m.Core && !m.Hidden).OrderBy(m => m.Package).ThenBy(m => m.Title), m => $"<label><input type=\"checkbox\" name=\"m\" value=\"{m.Name}\"{When(picked.Contains(m.Name), " checked")}>{AdminShell.Mono(m)}<span><b>{H(m.Title)}</b><small>{H(m.Description)}</small></span></label>")}</div>{Ui.Check(c, "demo", "Add sample records to the apps I picked", true)}</details>";

    /// <summary>The same questions on one page, for adding a further site from the administration pages.</summary>
    public static string Fields(Dictionary<string, ModuleDef> lib, Func<string, string> get, HashSet<string> picked, string dir)
    {
        var c = new Ctx(new HttpContext(), null!); string V(string k, string d = "") => get(k) == "" ? d : get(k); return Ui.Select(c, "profile", "Installation profile", V("profile", "standard"), [("standard", "Standard"), ("minimal", "Minimal")]) + Ui.Select(c, "lang", "Language", V("lang", "en"), Langs) + "<fieldset><legend>Site information</legend>" + Ui.Text(c, "site_name", "Site name", V("site_name"), "", "text", true) + Ui.Select(c, "currency", "Main currency", V("currency", "INR"), new[] { "INR", "USD", "EUR", "GBP", "AED", "SGD" }.Select(x => (x, x))) + "</fieldset><fieldset><legend>Site maintenance account</legend>" + Ui.Text(c, "admin_name", "Username", V("admin_name"), "", "text", true) + Ui.Text(c, "admin_email", "E-mail address", V("admin_email"), "", "email", true) + Ui.Text(c, "admin_password", "Password", "", "At least 8 characters.", "password", true) + $"</fieldset><fieldset><legend>Database</legend>{DbFields(c, get)}</fieldset>" + Apps(dir, c, picked, false);
    }

    /// <summary>Which database servers answer on this computer. Checked once every few seconds.</summary>
    private static (bool My, bool Ms, bool Pg) Found()
    {
        if (DateTime.UtcNow - _seen.At < TimeSpan.FromSeconds(5)) return _seen.What; var t = new[] { Open("127.0.0.1", 3306, 300), Open("127.0.0.1", 1433, 300), Open("127.0.0.1", 5432, 300) }; Task.WaitAll(t.Cast<Task>().ToArray(), 1500); bool Yes(int i) => t[i].IsCompletedSuccessfully && t[i].Result; _seen = (DateTime.UtcNow, (Yes(0), Yes(1) || Pipes().Any(p => p.EndsWith(@"sql\query", StringComparison.OrdinalIgnoreCase)), Yes(2))); return _seen.What;
    }
    private static (DateTime At, (bool My, bool Ms, bool Pg) What) _seen;
    private static string[] Pipes() { if (!OperatingSystem.IsWindows()) return []; try { return Directory.GetFiles(@"\\.\pipe\"); } catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException) { return []; } }
    private static async Task<bool> Open(string server, int port, int ms)
    {
        using var s = new System.Net.Sockets.TcpClient(); using var stop = new CancellationTokenSource(ms); try { await s.ConnectAsync(server, port, stop.Token).ConfigureAwait(false); return true; } catch (Exception e) when (e is System.Net.Sockets.SocketException or OperationCanceledException or ArgumentException) { return false; }
    }

    private static string NameOf(DbKind k) => k switch { DbKind.MySql => "MySQL", DbKind.SqlServer => "SQL Server", DbKind.Postgres => "PostgreSQL", _ => "SQLite" };

    /// <summary>Checks the server and creates the database. Gives back the connection string.</summary>
    private static async Task<string> Reach(FormCollection f, DbKind kind)
    {
        string G(string k) => f[k].LastOrDefault()?.Trim() ?? ""; var pw = f["db_password"].ToString(); var server = G("db_server") == "" ? "localhost" : G("db_server"); var port = G("db_port"); var name = G("db_name"); if (name == "") throw new UserError("Enter a database name."); if (port != "" && !(int.TryParse(port, out var n) && n is > 0 and < 65536)) throw new UserError("The database port must be a number, for example 3306."); if (kind != DbKind.SqlServer && G("db_user") == "") throw new UserError("Enter the database username.");
        var here = server.ToLowerInvariant() is "localhost" or "127.0.0.1" or "::1" or "." or "(local)";
        if (kind == DbKind.SqlServer) { if (here && port == "" && !await Open("127.0.0.1", 1433, 1500)) { var pipes = Pipes(); if (!pipes.Any(p => p.EndsWith(@"pipe\sql\query", StringComparison.OrdinalIgnoreCase)) && pipes.Select(p => Regex.Match(p, @"MSSQL\$(\w+)\\sql\\query$", RegexOptions.IgnoreCase)).FirstOrDefault(m => m.Success) is { } inst) server = ".\\" + inst.Groups[1].Value; } }
        else
        {
            var at = port != "" ? int.Parse(port) : kind == DbKind.MySql ? 3306 : 5432;
            if (!await Open(server, at, 4000)) throw new UserError(here ? $"{NameOf(kind)} isn't running on this computer, or it doesn't use port {at}. Start it (Windows: open Services and start {(kind == DbKind.MySql ? "MySQL80 or MariaDB, or press Start beside MySQL in XAMPP" : "postgresql")}), then try again. If you don't have {NameOf(kind)}, choose SQLite: it needs no server." : $"No answer from {server} on port {at}. Check the host and port, and that the server's firewall lets this computer in.");
        }
        try { await Db.CreateDatabase(kind, server, port, name, G("db_user"), pw); }
        catch (System.Data.Common.DbException e)
        {
            // The account may be allowed to use a database that already exists, but not to create one.
            try { await using var o = await new Db(kind, Db.Build(kind, server, port, name, G("db_user"), pw), "").OpenAsync(); } catch (System.Data.Common.DbException) { throw new UserError(Explain(e, server, port, name)); }
        }
        return Db.Build(kind, server, port, name, G("db_user"), pw);
    }
    private static async Task<string> Test(SiteManager m, FormCollection f)
    {
        try { await Connect(m, "default", f); return "The connection works. Continue to create the tables."; }
        catch (Taken t) { return $"The connection works. This database and prefix already hold the site \"{t.Name}\". When you continue, you can choose to use it or to install a new one."; }
    }

    /// <summary>The question that is asked when the database and prefix are already in use.</summary>
    private static string Choice(Taken t)
    {
        var prefix = t.Site.Config.Prefix; string Pick(string v, string label, string cls) => $"<form method=\"post\" action=\"/install?step=database\"><button class=\"{cls}\" name=\"existing\" value=\"{v}\">{H(label)}</button></form>";
        return $"<section class=\"taken\" role=\"alert\"><h2>These database details are already in use</h2><p>This {H(NameOf(t.Site.Config.Kind))} database {(prefix == "" ? "without a table prefix" : $"with the table prefix <b>{H(prefix)}</b>")} already holds the KarshCMS site <b>{H(t.Name)}</b>{When(t.Since != "", $", installed on {H(t.Since)}")} ({t.Users} {(t.Users == 1 ? "user" : "users")}, {t.Pages} {(t.Pages == 1 ? "page" : "pages")}). Do you want to continue with it?</p>"
            + $"<div class=\"taken-row\"><div><b>Continue with the existing site</b><small>All its content, users and settings stay. You log in with that site's username and password.</small></div>{Pick("use", "Use the existing site", "btn btn-primary")}</div>"
            + When(t.Free != "", $"<div class=\"taken-row\"><div><b>Install a new site beside it</b><small>Uses the same database with the prefix <b>{H(t.Free)}</b>. The existing site isn't changed.</small></div>{Pick("new", "Install with " + t.Free, "btn")}</div>")
            + "<div class=\"taken-row\"><div><b>Use other details</b><small>Change the database or the table prefix below, enter the password again, then save.</small></div></div></section>";
    }

    /// <summary>Looks into the database before anything is created. An unfinished installation is simply carried on.</summary>
    private static async Task<Site> Fresh(SiteManager m, SiteConfig cfg)
    {
        var s = m.Create(cfg); await using (await s.Db.OpenAsync()) { } if (await s.Db.Columns("users") is null) return s;
        if (await s.Db.Columns("variable") is not { } v || !v.Contains("val") || await s.Db.Columns("module") == null) throw new UserError("Another application already uses these table names in this database. Enter a table prefix such as cms_, or use another database.");
        var users = Val.Lng(await s.Db.Scalar("SELECT COUNT(*) FROM {users}")); if (users == 0) return s;
        var free = ""; if (cfg.Kind != DbKind.Sqlite) { var stem = cfg.Prefix == "" ? "cms" : cfg.Prefix.TrimEnd('_').TrimEnd('0', '1', '2', '3', '4', '5', '6', '7', '8', '9'); if (stem == "") stem = "cms"; if (stem.Length > 14) stem = stem[..14]; for (var i = 2; i < 100 && free == ""; i++) if (await new Db(cfg.Kind, s.Db.Text, $"{stem}{i}_").Columns("users") == null) free = $"{stem}{i}_"; }
        var pages = await s.Db.Columns("node") == null ? 0 : Val.Lng(await s.Db.Scalar("SELECT COUNT(*) FROM {node}")); var at = Val.Lng(await s.Var("install_time")); var name = await s.Var("site_name");
        throw new Taken(s, name == "" ? "KarshCMS" : name, users, pages, at == 0 ? "" : DateTimeOffset.FromUnixTimeSeconds(at).ToLocalTime().ToString("d MMMM yyyy", Locale.Now), free);
    }

    /// <summary>Connects this installation to a site that is already in the database. New tables are added on its next start; nothing is removed.</summary>
    private static async Task Adopt(SiteManager m, Site s)
    {
        if (await s.Db.One("SELECT [id] FROM {users} WHERE [id]=1") == null) throw new UserError("The existing site has no administrator account, so nobody could log in to manage it. Use another prefix.");
        // The uploads of a site that was set aside come back with it.
        var old = Path.Combine(m.SitesDir, "_old");
        if (s.Config.Kind != DbKind.Sqlite && Directory.Exists(old))
            foreach (var dir in Directory.GetDirectories(old).OrderDescending())
            {
                try
                {
                    var f = Path.Combine(dir, "settings.json"); if (!File.Exists(f) || JsonSerializer.Deserialize<SiteConfig>(await File.ReadAllTextAsync(f)) is not { } c || c.Kind != s.Config.Kind || c.Prefix != s.Config.Prefix) continue;
                    if (Where(c.Connection.StartsWith("enc:") ? s.Protector.Unprotect(c.Connection[4..]) : c.Connection) != Where(s.Db.Text)) continue; var from = Path.Combine(dir, "files"); if (!Directory.Exists(from)) continue;
                    foreach (var x in Directory.EnumerateFiles(from, "*", SearchOption.AllDirectories)) { var to = Path.Combine(s.FilesDir, Path.GetRelativePath(from, x)); if (File.Exists(to)) continue; Directory.CreateDirectory(Path.GetDirectoryName(to)!); File.Copy(x, to); }
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException or System.Security.Cryptography.CryptographicException or FormatException or ArgumentException) { /* the site works without them */ }
            }
        s.Config.Installed = true; s.Config.Version = SiteConfig.Current; m.Save(s); s.Invalidate(); await s.Log("system", "The site was connected again by the installer.");
    }
    /// <summary>Server and database of a connection string, to recognise the same database with another password.</summary>
    private static string Where(string connection)
    {
        var b = new System.Data.Common.DbConnectionStringBuilder { ConnectionString = connection }; string One(params string[] keys) => keys.Select(k => b.TryGetValue(k, out var v) ? v?.ToString() ?? "" : "").FirstOrDefault(v => v != "") ?? ""; var server = One("Server", "Host", "Data Source").ToLowerInvariant();
        return $"{(server is "127.0.0.1" or "::1" or "." or "(local)" ? "localhost" : server)}|{One("Port")}|{One("Database", "Initial Catalog").ToLowerInvariant()}";
    }

    /// <summary>Turns a driver's message into what happened and what to do.</summary>
    private static string Explain(System.Data.Common.DbException e, string server, string port, string name)
    {
        var code = e.SqlState is { Length: > 0 } s && s != "HY000" ? s : ""; var num = e.GetType().GetProperty("Number")?.GetValue(e) is { } x ? Convert.ToInt32(x) : 0; var at = port == "" ? server : $"{server}, port {port}";
        if (code is "28P01" or "28000" || num is 1045 or 18456 or 1698) return "The username or password is wrong. Check both and try again. (" + e.Message + ")";
        if (code is "42501" || num is 1044 or 262 or 4060) return $"This user isn't allowed to create or open the database {name}. Create it on the server and give the user full rights to it, then try again.";
        if (code is "3D000" || num == 1049) return $"There's no database named {name} on the server, and this user can't create one. Create it first.";
        if (num is 1042 or 53 or 2 or -1 or 26 or 10061 or 258 || e.InnerException is System.Net.Sockets.SocketException or TimeoutException) return $"No answer from the database server at {at}. Check that it is running, and that the host and port are right. SQLite needs no server.";
        return "The database said: " + e.Message;
    }

    private static async Task<Site> Connect(SiteManager m, string host, FormCollection f)
    {
        string G(string k) => f[k].LastOrDefault()?.Trim() ?? ""; if (!Enum.TryParse<DbKind>(G("db_kind"), out var kind)) kind = DbKind.Sqlite; if (!Regex.IsMatch(G("db_prefix"), @"^[a-z0-9_]{0,20}$")) throw new UserError("The table prefix can only use small letters, numbers and _."); var con = "Data Source={site}/karsh.db;Default Timeout=30"; 
        if (kind != DbKind.Sqlite) con = await Reach(f, kind);
        return await Fresh(m, new SiteConfig { Host = host, Kind = kind, Connection = con, Prefix = G("db_prefix") });
    }
    public static async Task Run(SiteManager m, string host, FormCollection f)
    {
        string G(string k) => f[k].LastOrDefault()?.Trim() ?? ""; Site s; try { s = await Connect(m, host, f); } catch (Taken t) { throw new UserError(t.Message); }
        await Installer.Install(s, new InstallRequest(G("site_name"), G("admin_name"), G("admin_email"), f["admin_password"].ToString(), f["m"].OfType<string>().Where(x => x != "").ToList(), G("currency") == "" ? "INR" : G("currency"), G("lang") == "" ? "en" : G("lang"), G("demo") == "1", "meridian", G("profile") == "minimal" ? "minimal" : "standard", "Asia/Kolkata", Person: Person(f)));
    }
}
