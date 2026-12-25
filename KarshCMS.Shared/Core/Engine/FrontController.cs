using KarshCMS.Core.Pages;

namespace KarshCMS.Core.Engine;

/// <summary>Drupal's index.php: finds the site, checks the request, runs the page, renders the theme.</summary>
public static class FrontController
{
    // Pages say "not found" or "not allowed" with an exception that is answered below; a debugger needn't stop for it.
    [System.Diagnostics.DebuggerDisableUserUnhandledExceptions]
    public static async Task Handle(HttpContext h, SiteManager sites, ILogger log)
    {
        var site = sites.Resolve(h.Request); if (site != null && await site.Gone()) { log.LogWarning("The tables of {Site} aren't in its database any more", site.Config.Host); sites.Lost(site); site = sites.Resolve(h.Request); } if (sites.Waiting(h.Request) is { } next) { site = await SiteSetup.Now(sites, next, log); if (site == null) { h.Response.StatusCode = 503; h.Response.ContentType = "text/plain; charset=utf-8"; await h.Response.WriteAsync($"The site {next.Name} couldn't be created. The reason is in setup.log in the folder sites/{next.Host}."); return; } } var path = (h.Request.Path ?? "/").Trim('/');
        h.Response.Headers.XContentTypeOptions = "nosniff"; h.Response.Headers.XFrameOptions = "SAMEORIGIN"; h.Response.Headers["Referrer-Policy"] = "strict-origin-when-cross-origin";
        if (site is not { Config.Installed: true }) { await InstallPage.Handle(h, sites); return; }

        if (path.StartsWith("theme/"))
        {
            var p = path.Split('/', 3);
            if (p.Length < 3 || !Regex.IsMatch(p[1], @"^\w+$") || p[2].EndsWith(".info") || p[2].StartsWith("templates/")) { h.Response.StatusCode = 404; return; }
            await Themes.Serve(h, (await Themes.Map(site)).GetValueOrDefault(p[1])?.Dir ?? Path.Combine(sites.ThemesDir, p[1]), p[2]); return;
        }
        if (path.StartsWith("modules/")) { await ModuleFiles.Serve(h, site, path[8..]); return; }
        if (path.StartsWith("styles/")) { await ConfigPages.ServeStyle(h, site, path[7..]); return; }
        if (path.StartsWith("files/")) { await Themes.Serve(h, site.FilesDir, path[6..], true); return; }
        if (path is "components.css" or "components.js") { h.Response.ContentType = path.EndsWith("css") ? "text/css; charset=utf-8" : "text/javascript; charset=utf-8"; h.Response.Headers.CacheControl = "public,max-age=" + (h.Request.Query.ContainsKey("v") ? "31536000,immutable" : "0"); await h.Response.WriteAsync(path.EndsWith("css") ? await Components.Css(site) : await Components.Script(site)); return; }
        if (path == "manifest.webmanifest") { await Manifest(h, site); return; }
        if (path == "sw.js") { await Themes.Serve(h, Path.Combine(sites.ThemesDir, "_core"), "sw.js"); return; }
        if (path == "locale.js")
        {
            // Pages of the CMS say which language they are in. The complete applications ask for the language of the person.
            var l = h.Request.Query["l"].ToString(); var code = l != "" && Locale.Get(l) is { } known ? known.Code : l != "" && (await site.SysRows("sys_language", "[weight],[id]")).Any(x => x.S("code") == l) ? l : "";
            h.Response.ContentType = "text/javascript; charset=utf-8"; h.Response.Headers.CacheControl = l != "" && h.Request.Query.ContainsKey("v") ? "public,max-age=31536000,immutable" : "no-store"; await h.Response.WriteAsync(code != "" ? await Locale.Script(site, code) : await Locale.AppScript(site, await Locale.For(site, await Ctx.Visitor(site, h), h.Request.Cookies[Locale.Cookie] ?? "", h.Request.Headers.AcceptLanguage.ToString()))); return;
        }
        if (path == "favicon.ico") { if (await site.Var("app_icon") is { Length: > 0 } own) h.Response.Redirect(own); else await Themes.Serve(h, Path.Combine(sites.ThemesDir, "_core"), "favicon.ico"); return; }
        if (path is "app-icon.svg" or "app-splash.svg") { await Tinted(h, site, Path.Combine(sites.ThemesDir, "_core", path == "app-icon.svg" ? "icon.svg" : "splash.svg")); return; }
        if (path == "robots.txt" && await site.Var("robots_txt") is { Length: > 0 } robots) { await h.Response.WriteAsync(robots); return; }
        if (path == "robots.txt") { await h.Response.WriteAsync($"User-agent: *\nDisallow: /admin\nDisallow: /app\nDisallow: /user\nSitemap: {h.Request.Scheme}://{h.Request.Host}/sitemap.xml\n"); return; }

        await using var work = path == "ws" ? null : site.Db.Share(); await site.Upgrade(log); var watch = System.Diagnostics.Stopwatch.StartNew(); var c = new Ctx(h, site);
        try { await site.Cached("blocked_ips", async () => (await site.Db.Query("SELECT [ip] FROM {blocked_ips}")).Select(r => r.S("ip")).ToHashSet()); }
        catch (System.Data.Common.DbException) when (site.Config.Installed) { if (!await site.Gone(true)) throw; sites.Lost(site); h.Response.Redirect(h.Request.Path == "/" ? "/install" : "/"); return; }
        if ((await site.Cached("blocked_ips", async () => (await site.Db.Query("SELECT [ip] FROM {blocked_ips}")).Select(r => r.S("ip")).ToHashSet())).Contains(c.Ip)) { h.Response.StatusCode = 403; await h.Response.WriteAsync("Sorry, this address has been blocked."); return; }
        if (h.Request.Method == "GET" && !h.Request.Cookies.ContainsKey("kc_auth") && !h.Request.Cookies.ContainsKey("kc_msg") && site.PageCache.TryGetValue(Themes.CacheKey(c), out var hit) && hit.Until > DateTime.UtcNow)
        {
            h.Response.ContentType = "text/html; charset=utf-8"; h.Response.Headers["X-Karsh-Cache"] = "HIT"; await h.Response.WriteAsync(hit.Html); return;
        }
        if (site.PageCache.Count > 5000) site.PageCache.Clear();

        var api = path.StartsWith("api/"); var hook = path.StartsWith("pay/webhook");
        try
        {
            await c.Init(); CultureInfo.CurrentUICulture = Locale.Culture(c.Lang); // names of months and days
            // The complete applications have one address for all languages. A link such as /hi/apps/... opens them in Hindi.
            if (c.Path.StartsWith("apps/") && !path.StartsWith("apps/")) { h.Response.Cookies.Append(Locale.Cookie, $"{c.Lang}.{Site.Now}", new CookieOptions { MaxAge = TimeSpan.FromDays(365) }); h.Response.Redirect("/" + c.Path + h.Request.QueryString); return; }
            if (path == "sitemap.xml") { await Sitemap(c); return; }
            if (c.Uid > 0 && site.Seen.GetValueOrDefault(c.Uid) < Site.Now - 180) { site.Seen[c.Uid] = Site.Now; var who = c.Uid; site.Aside(() => site.Db.Update("users", who, new Row { ["access"] = Site.Now })); }
            if (!api && !hook && await site.Var("maintenance_mode") == "1" && !c.Can("access site in maintenance mode") && !c.Path.StartsWith("user"))
            {
                h.Response.StatusCode = 503; h.Response.Headers.RetryAfter = "600"; h.Response.ContentType = "text/html; charset=utf-8";
                await h.Response.WriteAsync($"<!DOCTYPE html><html lang=\"{c.Lang}\"><head><meta charset=\"utf-8\"><meta name=\"viewport\" content=\"width=device-width\"><title>{H(c.T("Site under maintenance"))}</title><link rel=\"stylesheet\" href=\"/theme/_core/karsh.css\"><link rel=\"stylesheet\" href=\"/theme/_core/admin.css\"></head><body class=\"installer\"><main><h1>{H(await site.Var("site_name"))}</h1><p>{H(await site.Var("maintenance_mode_message", "This site is currently under maintenance. We should be back shortly. Thank you for your patience."))}</p></main></body></html>"); return;
            }
            if (path == "ws") { if (h.IsWebSocket) await Talk.Socket(c); else h.Response.StatusCode = 400; return; }
            if (api) { c.User = await site.LoadUser(0); await RestApi.Authenticate(c); }
            else if (h.Request.Method is not ("GET" or "HEAD") && !hook && !c.TokenOk()) throw new UserError("This page was open too long. Please try again.");
            Page? page;
            if (Router.Match(h.Request.Method, c.Path, out var values) is { } r) { c.R = values; if (values.TryGetValue("entity", out var ent) && ent.Length > 0 && ent[0] != '_' && !values.ContainsKey("module") && !c.Path.StartsWith("admin") && await site.Entity(ent) == null) throw new NotFound(); if (r.Perm != null) c.Need(r.Perm); page = await r.Run(c); }
            else if (h.Request.Method is "GET" or "HEAD") page = await Content.Resolve(c);
            else throw new NotFound();
            if (page != null) { if (h.Ip is "127.0.0.1" or "::1" or "" || c.User.Super) c.Cost = work?.Cost ?? default; await Themes.Render(c, page); }
            if (!api) await Extras.Access(c, watch.ElapsedMilliseconds);
        }
        catch (Exception e) when (!h.Response.HasStarted) { await Fail(c, log, e, api || hook); }
    }

    // The first visit to a page after a start is slow, because the program is still being prepared for the processor. These are visited quietly beforehand.
    private static readonly string[] Common = ["admin", "admin/dashboard", "admin/content", "node/add", "node/add/page", "node/add/article", "admin/structure", "admin/structure/block", "admin/structure/types", "admin/structure/menu", "admin/structure/taxonomy", "admin/structure/forms", "admin/structure/views", "admin/appearance", "admin/people", "admin/people/permissions", "admin/people/roles", "admin/modules", "admin/config", "admin/config/system/site-information", "admin/reports", "admin/reports/dblog", "admin/reports/status", "user/1", "user/login"];
    public static async Task Warm(Site site, ILogger log, CancellationToken stop)
    {
        await using var work = site.Db.Share(); await site.Upgrade(log); var paths = Common.ToList();
        foreach (var m in (await site.Enabled()).Values.Where(m => !m.Core && !m.Hidden).Take(12)) { paths.Add("app/" + m.Name); if (m.Entities.FirstOrDefault(e => e.Parent == "") is { } e) { paths.Add($"app/{m.Name}/{e.Name}"); paths.Add($"app/{m.Name}/{e.Name}/new"); } }
        paths.Insert(3, "");
        foreach (var p in paths)
        {
            if (stop.IsCancellationRequested) return;
            try
            {
                var h = new HttpContext(); h.Request.Path = "/" + p; var c = new Ctx(h, site) { NoCache = true }; await c.Init(); if (p is not ("" or "user/login")) c.User = await site.LoadUser(1);
                if (Router.Match("GET", c.Path, out var v) is not { } r) continue; c.R = v; if (await r.Run(c) is { } page) await Themes.Render(c, page);
            }
            catch (Exception) { /* a page that isn't there on this site */ }
            await Task.Delay(15, stop);
        }
    }

    private static async Task Fail(Ctx c, ILogger log, Exception e, bool json)
    {
        var h = c.Http;
        var (code, title, text) = e switch
        {
            Forbidden => (403, "Access denied", c.Uid == 0 ? "Sign in to see this page." : "Your account doesn't have access to this. An administrator can change your role."),
            NotFound => (404, "Page not found", "This page doesn't exist or has moved."),
            UserError => (400, "That didn't work", e.Message),
            _ => (500, "Something went wrong", "The problem has been recorded. Please try again.")
        };
        if (code == 500) { log.LogError(e, "Failed: {Path}", h.Request.Path); await c.Site.Log("error", $"{h.Request.Method} {h.Request.Path}: {e.GetType().Name}: {e.Message}\n{e.StackTrace}", c.Uid, "error"); }
        if (json || h.Request.Headers.ContainsKey("X-Token")) { await c.Json(new { error = c.T(text) }, code == 403 && c.Uid == 0 ? 401 : code); return; }
        if (code == 403 && c.Uid == 0 && h.Request.Method == "GET") { h.Response.Redirect(c.U("user/login") + "?back=" + Url(h.Request.Path + h.Request.QueryString)); return; }
        if (code == 400 && c.IsPost && Uri.TryCreate(h.Request.Headers.Referer.ToString(), UriKind.Absolute, out var from) && from.Authority == h.Request.Host.Value) { c.Msg(c.T(text), "error"); h.Response.Redirect(from.PathAndQuery); return; }
        c.NoCache = true;
        if (code is 403 or 404)
        {
            var (kind, at, who, full, ip) = (code == 403 ? "access denied" : "page not found", c.Path, c.Uid, c.BaseUrl + h.Request.Path, c.Ip); c.Site.Aside(() => c.Site.Log(kind, at, who, "warning", full, ip));
            var own = await c.Site.Var("site_" + code); if (own != "" && own != c.Path && Router.Match("GET", own, out var rv) is { } custom && (custom.Perm == null || c.Can(custom.Perm))) try { c.R = rv; if (await custom.Run(c) is { } pg) { pg.Tabs = []; await Themes.Render(c, pg, code); return; } } catch (Exception ex) when (ex is Forbidden or NotFound or UserError) { /* fall back to the built-in page */ }
        }
        try { await Themes.Render(c, new Page(c.T(title), $"<div class=\"empty\"><p>{H(c.T(text))}</p><a class=\"btn\" href=\"{c.U("")}\">{H(c.T("Go to the home page"))}</a></div>"), code); }
        catch (Exception again) { log.LogError(again, "The error page failed too"); h.Response.StatusCode = 500; await h.Response.WriteAsync("Something went wrong. The details are in the server log."); }
    }

    private const string Green = "#0b6e4f";
    /// <summary>The icon or the opening picture in the site's own colour.</summary>
    private static async Task Tinted(HttpContext h, Site s, string file)
    {
        var color = await s.Var("app_color", Green); var svg = await File.ReadAllTextAsync(file); if (Regex.IsMatch(color, "^#[0-9a-fA-F]{6}$")) svg = svg.Replace(Green, color);
        h.Response.ContentType = "image/svg+xml"; h.Response.Headers.CacheControl = "public,max-age=3600"; await h.Response.WriteAsync(svg);
    }

    private static async Task Manifest(HttpContext h, Site s)
    {
        var icon = await s.Var("app_icon"); var name = await s.Var("app_name", await s.Var("site_name", "KarshCMS"));
        object[] icons = icon == "" ? [new { src = "/app-icon.svg", sizes = "any", type = "image/svg+xml", purpose = "any" }, .. (await s.Var("app_color", Green) is Green or "" ? new object[] { new { src = "/theme/_core/icon-192.png", sizes = "192x192", type = "image/png", purpose = "any" }, new { src = "/theme/_core/icon-512.png", sizes = "512x512", type = "image/png", purpose = "any" }, new { src = "/theme/_core/icon-maskable.png", sizes = "512x512", type = "image/png", purpose = "maskable" } } : [])] : [new { src = icon, sizes = "512x512", type = "image/png" }, new { src = icon, sizes = "192x192", type = "image/png" }];
        h.Response.ContentType = "application/manifest+json";
        await h.Response.WriteAsync(JsonSerializer.Serialize(new { name, short_name = name.Length > 12 ? name[..12] : name, start_url = await s.Var("app_start", "/"), scope = "/", display = "standalone", background_color = await s.Var("app_color", Green), theme_color = await s.Var("app_color", "#0b6e4f"), icons }));
    }

    private static async Task Sitemap(Ctx c)
    {
        var sb = new StringBuilder($"<?xml version=\"1.0\" encoding=\"UTF-8\"?><urlset xmlns=\"http://www.sitemaps.org/schemas/sitemap/0.9\"><url><loc>{H(c.BaseUrl)}/</loc></url>"); var guest = await c.Site.LoadUser(0);
        if (guest.Can("access content")) foreach (var n in await c.Db.Query($"SELECT n.[id],n.[changed] FROM {{node}} n WHERE n.[status]=1{await Nodes.Shown(c.Site)} ORDER BY [id] DESC{c.Db.Limit(20000)}")) sb.Append($"<url><loc>{H(c.BaseUrl + await Paths.Url(c, "node/" + n.L("id")))}</loc><lastmod>{DateTimeOffset.FromUnixTimeSeconds(n.L("changed")):yyyy-MM-dd}</lastmod></url>");
        foreach (var e in (await c.Site.Entities()).Values.Where(e => e.Public && guest.Can("view " + e.Name)))
        {
            var (rows, _) = await c.Store.List(e, new ListQuery { PublishedOnly = true, Where = e.A("publicwhere"), Size = 5000 });
            foreach (var r in rows) sb.Append($"<url><loc>{H(c.BaseUrl)}/{e.Path}/{Url(r.S("alias"))}</loc><lastmod>{DateTimeOffset.FromUnixTimeSeconds(r.L("changed")):yyyy-MM-dd}</lastmod></url>");
        }
        c.Http.Response.ContentType = "application/xml"; await c.Http.Response.WriteAsync(sb + "</urlset>");
    }
}
