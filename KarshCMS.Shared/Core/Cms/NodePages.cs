namespace KarshCMS.Core.Cms;

/// <summary>Content pages: node/add, node/%, edit, revisions, comments, terms, front page and feeds.</summary>
public static class NodePages
{
    public static void Map()
    {
        Router.Get("node", "access content", c => Front(c));
        Router.Get("node/add", null, AddList);
        Router.Both("node/add/{type}", null, Add);
        Router.Get("node/{id}", null, View);
        Router.Both("node/{id}/edit", null, Edit);
        Router.Both("node/{id}/delete", null, Delete);
        Router.Get("node/{id}/revisions", null, Revisions);
        Router.Get("node/{id}/revisions/{vid}/view", null, Revision);
        Router.Post("node/{id}/revisions/{vid}/revert", "revert revisions", Revert);
        Router.Post("node/{id}/revisions/{vid}/delete", "delete revisions", DropRevision);
        Router.Both("node/{id}/translate", "translate content", Translate);
        Router.Get("node/{id}/track", "access statistics", Track);
        Router.Get("autocomplete/{field}", null, Autocomplete);
        Router.Get("filter/tips", null, Tips);
        Router.Get("rss.xml", null, c => Feed(c, "n.[promote]=1 AND n.[status]=1", null, ""));
        Router.Get("taxonomy/term/{id}", "access content", Term);
        Router.Get("taxonomy/term/{id}/feed", "access content", async c => await Feed(c, $"n.[status]=1 AND n.[id] IN (SELECT [nid] FROM {{taxonomy_index}} WHERE [tid] IN ({string.Join(",", await Taxonomy.Under(c.Site, c.Id))}))", null, ""));
        Router.Post("comment/reply/{id}", "post comments", Comments.Post);
        Router.Get("comment/reply/{id}/{pid}", "post comments", Comments.Reply);
        Router.Both("comment/{id}/edit", null, Comments.Edit);
        Router.Post("comment/{id}/delete", null, Comments.Delete);
        Router.Post("comment/{id}/approve", "administer comments", Comments.Approve);
        Router.Get("comment/{id}", "access comments", async c => { var r = await c.Db.One("SELECT [nid] FROM {comment} WHERE [id]=@id", new { id = c.Id }) ?? throw new NotFound(); c.Http.Response.Redirect(await Paths.Url(c, "node/" + r.L("nid")) + "#comment-" + c.Id); return null; });
    }

    public static async Task<Page> Front(Ctx c)
    {
        var size = (int)Math.Clamp(Val.Lng(await c.Site.Var("default_nodes_main", "10")), 1, 100); var html = c.Can("access content") ? await NodeView.Teasers(c, "n.[promote]=1 AND n.[status]=1", null, "n.[sticky] DESC, n.[created] DESC", size) : "";
        if (html == "" && c.Path == "" && await Pages.Content.ProductFront(c) is { Length: > 0 } products) return new Page("", products) { Full = true };
        if (html != "") return new Page("", $"<div class=\"front-list\">{html}</div>") { Tabs = [], Feed = "rss.xml" };
        var add = (await Nodes.Types(c.Site)).Values.Any(t => Nodes.CanCreate(c, t.Type)) ? $"<p><a class=\"btn btn-primary\" href=\"{c.U("node/add")}\">{H(c.T("Add new content"))}</a></p>" : "";
        return new Page($"{c.T("Welcome to")} {await c.Site.Var("site_name", "KarshCMS")}", $"<p>{H(c.T("No front page content has been created yet."))}</p>{add}");
    }

    public static async Task<List<(string, string)>> Tabs(Ctx c, Node n)
    {
        var l = new List<(string, string)> { ("View", "node/" + n.Id) }; if (Nodes.CanEdit(c, n)) l.Add(("Edit", $"node/{n.Id}/edit"));
        if (n.Type != "" && await c.Site.On("book") && c.Can("administer book outlines")) l.Add(("Outline", $"node/{n.Id}/outline"));
        if (c.Can("view revisions") && Nodes.CanView(c, n) && Val.Lng(await c.Db.Scalar("SELECT COUNT(*) FROM {node_revision} WHERE [nid]=@id", new { id = n.Id })) > 1) l.Add(("Revisions", $"node/{n.Id}/revisions"));
        if (await c.Site.On("translation") && c.Can("translate content")) l.Add(("Translate", $"node/{n.Id}/translate")); if (await c.Site.On("statistics") && c.Can("access statistics")) l.Add(("Track", $"node/{n.Id}/track"));
        if (await Workflows.For(c.Site, n.Type) != null && (Nodes.CanEdit(c, n) || await Workflows.MayOpen(c, n))) l.Add(("Approval", $"node/{n.Id}/workflow"));
        return l.Count > 1 ? l : [];
    }
    private static async Task<Node> Get(Ctx c) => await Nodes.Load(c.Site, c.Id) ?? throw new NotFound();
    private static async Task<Page> Shell(Ctx c, string title, string body, Node? n = null) => new(title, body) { Admin = await c.Site.Var("node_admin_theme", "1") == "1" && c.Can("view the administration theme"), Tabs = n == null ? [] : await Tabs(c, n) };

    private static async Task<Page?> View(Ctx c)
    {
        var n = await Get(c); if ((await Nodes.Resting(c.Site)).Contains(n.Type)) throw new NotFound(); if (!Nodes.CanView(c, n) && !await Workflows.MayOpen(c, n)) { if (!n.Status && c.Can("access content")) throw new NotFound(); throw new Forbidden(); }
        if (c.Multi && n.TnId > 0 && n.Lang != c.Lang && await c.Db.One("SELECT [id] FROM {node} WHERE [tnid]=@t AND [language]=@l AND [status]=1", new { t = n.TnId, l = c.Lang }) is { } tr) { if (c.Path != "") return c.Redirect("node/" + tr.L("id")); n = await Nodes.Load(c.Site, tr.L("id")) ?? n; } // the front page keeps its address
        if (await c.Site.On("statistics") && !c.IsPost) await Extras.CountView(c, n.Id);
        if (c.Uid > 0) c.Site.Aside(async () => { if (await c.Db.Exec("UPDATE {history} SET [seen]=@t WHERE [uid]=@u AND [nid]=@n", new { t = Site.Now, u = c.Uid, n = n.Id }) == 0) await c.Db.Insert("history", new Row { ["uid"] = c.Uid, ["nid"] = n.Id, ["seen"] = Site.Now }); });
        var body = await Workflows.Panel(c, n) + await NodeView.Render(c, n, "full"); if (await c.Site.On("book")) body += await Extras.BookNav(c, n.Id); if (n.Comment > 0 && await c.Site.On("comment")) body += await Comments.Section(c, n);
        var img = n.F.Values.SelectMany(x => x).FirstOrDefault(x => x.Has("fid")); var type = (await Nodes.Types(c.Site)).GetValueOrDefault(n.Type);
        return new Page(n.Title, body) { Tabs = await Tabs(c, n), Description = Plain(n.Text("body", "summary") is { Length: > 0 } s ? s : n.Text(), 155), Image = img == null ? "" : "/files/" + Val.Str(await c.Db.Scalar("SELECT [path] FROM {file_managed} WHERE [id]=@id", new { id = img.L("fid") })), Data = type?.On("hide_title") == true ? new() { ["hide_title"] = true } : [], NodeType = n.Type };
    }

    private static async Task<Page?> AddList(Ctx c)
    {
        var l = (await Nodes.Types(c.Site)).Values.Where(t => Nodes.CanCreate(c, t.Type)).ToList(); if (l.Count == 0) { if (c.Can("administer content types")) return new Page("Add content", $"<p>{H(c.T("You have not created any content types yet."))} <a href=\"{c.U("admin/structure/types/add")}\">{H(c.T("Create one"))}</a></p>") { Admin = true }; throw new Forbidden(); }
        if (l.Count == 1) return c.Redirect("node/add/" + l[0].Type.Replace('_', '-'));
        return await Shell(c, "Add content", $"<dl class=\"admin-list\">{Join(l, t => $"<dt><a href=\"{c.U("node/add/" + t.Type.Replace('_', '-'))}\">{H(c.Say("type", t.Type, "name", t.Name))}</a></dt><dd>{Clean(c.T(t.Description))}</dd>")}</dl>");
    }
    private static async Task<Page?> Add(Ctx c)
    {
        var t = (await Nodes.Types(c.Site)).GetValueOrDefault(c.R["type"].Replace('-', '_')) ?? throw new NotFound(); if (!Nodes.CanCreate(c, t.Type)) throw new Forbidden();
        var n = new Node { Type = t.Type, Uid = c.Uid, Author = c.User.Name, Status = t.On("status", true), Promote = t.On("promote"), Sticky = t.On("sticky"), Comment = (int)Val.Lng(t.Set("comment", "0")), Lang = await c.Site.On("locale") ? c.Lang : "und" };
        if (Val.Lng(c.Query("translation")) is var src and > 0 && await Nodes.Load(c.Site, src) is { } orig && Nodes.CanView(c, orig)) { n.Title = orig.Title; n.F = orig.F; n.TnId = orig.TnId > 0 ? orig.TnId : orig.Id; n.Lang = c.Query("target"); if (orig.TnId == 0) await c.Db.Update("node", orig.Id, new Row { ["tnid"] = orig.Id }); }
        return await Form(c, n, t);
    }
    private static async Task<Page?> Edit(Ctx c) { var n = await Get(c); if (!Nodes.CanEdit(c, n)) throw new Forbidden(); n = await Workflows.Working(c.Site, n); return await Form(c, n, (await Nodes.Types(c.Site)).GetValueOrDefault(n.Type) ?? throw new NotFound()); }

    private static async Task<Page?> Form(Ctx c, Node n, NodeType t)
    {
        var isNew = n.Id == 0; var flow = await Workflows.For(c.Site, n.Type); var admin = c.Can("administer nodes"); var errors = new List<string>(); var preview = ""; var revision = t.On("revision"); var alias = isNew ? "" : await Paths.Alias(c.Site, "node/" + n.Id, n.Lang); var canAlias = await c.Site.On("path") && (c.Can("create url aliases") || c.Can("administer url aliases")); var canMenu = await c.Site.On("menu") && c.Can("administer menu"); var link = isNew ? null : await c.Db.One("SELECT * FROM {menu_links} WHERE [path]=@p AND [module]='menu'", new { p = "node/" + n.Id });
        var book = await c.Site.On("book") && (n.Type == "book" || c.Can("administer book outlines")) ? isNew ? new Row { ["bid"] = Val.Lng(c.Query("bid")), ["parent"] = Val.Lng(c.Query("parent")) } : await c.Db.One("SELECT * FROM {book} WHERE [nid]=@n", new { n = n.Id }) ?? new Row() : null;
        if (c.IsPost)
        {
            if (!isNew && Val.Lng(c.F("_changed")) != n.Changed) errors.Add(c.T("The content on this page has either been modified by another user, or you have already submitted modifications using this form. As a result, your changes cannot be saved."));
            n.Title = c.F("title").Trim(); if (n.Title == "") errors.Add($"{t.TitleLabel} {c.T("field is required.")}"); foreach (var (k, v) in await Fields.Read(c, "node", n.Type, errors)) n.F[k] = v;
            if (c.F("_op") != "" && errors.Count == 0 && c.F("_op") == "preview" || c.F("_op") == "preview") preview = $"<section class=\"preview-box\"><h2>{H(c.T("Preview"))}</h2>{await NodeView.Render(c, n, "full")}</section>";
            n.Log = c.F("log"); if (admin)
            {
                if (flow == null) n.Status = c.Form["status"].LastOrDefault() == "1"; n.Promote = c.Form["promote"].LastOrDefault() == "1"; n.Sticky = c.Form["sticky"].LastOrDefault() == "1"; revision = c.Form["revision"].LastOrDefault() == "1";
                var who = c.F("author").Trim(); if (who == "") n.Uid = 0; else if (await c.Db.One("SELECT [id] FROM {users} WHERE [name]=@n", new { n = who }) is { } u) { n.Uid = u.L("id"); n.Author = who; } else errors.Add($"{c.T("The username does not exist:")} {who}"); if (DateTime.TryParse(c.F("created"), CultureInfo.InvariantCulture, out var at)) n.Created = await ToUnix(c.Site, at);
            }
            if (c.Form.ContainsKey("comment") && (admin || c.Can("administer comments"))) n.Comment = (int)Val.Lng(c.F("comment")); if (c.Form.ContainsKey("language")) n.Lang = c.F("language"); if (c.Form.ContainsKey("alias")) alias = c.F("alias").Trim().Trim('/');
            if (n.Type == "poll" && await c.Site.On("poll")) errors.AddRange(Extras.PollErrors(c)); if (await Workflows.Problem(c, n) is { Length: > 0 } wrong) errors.Add(wrong);
            if (errors.Count == 0 && c.F("_op") != "preview")
            {
                if (alias != "" && await c.Db.One("SELECT [source] FROM {url_alias} WHERE [alias]=@a AND [source]<>@s", new { a = alias, s = "node/" + n.Id }) != null) errors.Add($"{c.T("The alias is already in use:")} {alias}");
                else
                {
                    if (isNew && n.TnId > 0 && await c.Db.One("SELECT [id] FROM {node} WHERE [tnid]=@t AND [language]=@l", new { t = n.TnId, l = n.Lang }) != null) throw new UserError("There is already a translation in that language.");
                    await Nodes.Save(c.Site, n, c.Uid, revision); if (canAlias && (c.Form.ContainsKey("alias"))) await Paths.Set(c.Site, "node/" + n.Id, alias, n.Lang == "" ? "und" : n.Lang); if (alias == "") await Paths.Auto(c.Site, n, t.Set("url_pattern"));
                    if (canMenu)
                    {
                        if (c.Form["menu_on"].LastOrDefault() == "1") { var pp = c.F("menu_parent").Split(':'); var row = new Row { ["menu_name"] = pp[0] == "" ? "main-menu" : pp[0], ["title"] = c.F("menu_title") == "" ? n.Title : c.F("menu_title"), ["path"] = "node/" + n.Id, ["description"] = c.F("menu_description"), ["parent"] = Val.Lng(pp.ElementAtOrDefault(1)), ["weight"] = Val.Lng(c.F("menu_weight")), ["enabled"] = 1, ["expanded"] = link?.L("expanded") ?? 0, ["module"] = "menu" }; if (link == null) await c.Db.Insert("menu_links", row); else await c.Db.Update("menu_links", link.L("id"), row); }
                        else if (link != null) await c.Db.Exec("DELETE FROM {menu_links} WHERE [id]=@id", new { id = link.L("id") });
                    }
                    if (book != null && c.Form.ContainsKey("book")) await Extras.SaveBook(c, n.Id, c.F("book"), Val.Lng(c.F("book_weight"))); if (n.Type == "poll" && await c.Site.On("poll")) await Extras.SavePoll(c, n.Id);
                    c.Site.Invalidate(); if (flow != null && c.F("_wf") != "" && await Nodes.Load(c.Site, n.Id) is { } saved) { var to = await Workflows.Apply(c, saved, c.F("_wf"), c.F("_wf_note")); c.Msg($"{c.T("Approval")}: {c.T(to.Title)}."); }
                    await c.Site.Log("content", $"{t.Name}: {(isNew ? "added" : "updated")} {n.Title}.", c.Uid); c.Msg($"{c.Say("type", t.Type, "name", t.Name)} {n.Title} {c.T(isNew ? "has been created." : "has been updated.")}");
                    if (c.F("_back") is { Length: > 0 }) return c.Back("node/" + n.Id); c.Http.Response.Redirect(c.Multi && n.Lang is not ("" or "und") && (await I18n.Enabled(c.Site)).Any(l => l.S("code") == n.Lang) ? await I18n.Url(c, n.Lang, "node/" + n.Id) : await Paths.Url(c, "node/" + n.Id)); return null;
                }
            }
        }
        var tabs = new List<(string, string, string)>();
        if (canMenu)
        {
            var on = c.IsPost ? c.Form["menu_on"].LastOrDefault() == "1" : link != null; var menus = await Menus.All(c.Site); var links = await Menus.Links(c.Site); var allowed = t.Set("menus", "main-menu").Split(','); var cur = c.IsPost ? c.F("menu_parent") : link == null ? t.Set("menu_parent", "main-menu:0") : $"{link.S("menu_name")}:{link.L("parent")}"; var opts = new List<(string, string)>();
            foreach (var m in menus.Where(m => allowed.Contains(m.S("menu_name")) || link?.S("menu_name") == m.S("menu_name"))) { opts.Add((m.S("menu_name") + ":0", $"<{m.S("title")}>")); void Kids(long p, int d) { if (d > 9) return; foreach (var k in links.Where(k => k.S("menu_name") == m.S("menu_name") && k.L("parent") == p && k.L("id") != link?.L("id"))) { opts.Add(($"{m.S("menu_name")}:{k.L("id")}", new string('-', d * 2) + " " + k.S("title"))); Kids(k.L("id"), d + 1); } } Kids(0, 1); }
            if (opts.Count > 0) tabs.Add(("Menu settings", on ? link?.S("title") ?? "Menu link" : "Not in menu", Ui.Check(c, "menu_on", "Provide a menu link", on) + $"<div class=\"dep\" data-show-when=\"menu_on\">{Ui.Text(c, "menu_title", "Menu link title", c.IsPost ? c.F("menu_title") : link?.S("title"))}{Ui.Area(c, "menu_description", "Description", c.IsPost ? c.F("menu_description") : link?.S("description"), "Shown when hovering over the menu link.", 2)}{Ui.Select(c, "menu_parent", "Parent item", cur, opts)}{Ui.Text(c, "menu_weight", "Weight", c.IsPost ? c.F("menu_weight") : link?.S("weight") ?? "0", "Menu links with smaller weights are displayed before links with larger weights.", "number")}</div>"));
        }
        if (book != null) tabs.Add(("Book outline", "", await Extras.BookFields(c, n.Id, book)));
        if (admin || revision) tabs.Add(("Revision information", revision ? "New revision" : "No revision", (admin ? Ui.Check(c, "revision", "Create new revision", revision) : "") + Ui.Area(c, "log", "Revision log message", c.F("log"), "Provide an explanation of the changes you are making. This will help other authors understand your motivations.", 3)));
        if (canAlias) tabs.Add(("URL path settings", alias == "" ? t.Set("url_pattern") != "" ? "Automatic alias" : "No alias" : "Alias: " + alias, Ui.Text(c, "alias", "URL alias", alias, t.Set("url_pattern") != "" ? $"Leave empty to use the pattern {t.Set("url_pattern")}." : "For example, type about when writing an about page. Use a relative path and don't add a trailing slash.")));
        if (await c.Site.On("comment") && (admin || c.Can("administer comments"))) tabs.Add(("Comment settings", n.Comment switch { 2 => "Open", 1 => "Closed", _ => "Hidden" }, Ui.Radios(c, "comment", "Comments", n.Comment.ToString(), [("2", "Open", "Users with the \"Post comments\" permission can post comments."), ("1", "Closed", "Users cannot post comments, but existing comments will be displayed."), ("0", "Hidden", "Comments are hidden from view.")])));
        if (admin) { tabs.Add(("Authoring information", "By " + (n.Author == "" ? "Anonymous" : n.Author), Ui.Wrap(c, "author", "Authored by", $"<input type=\"text\" id=\"f-author\" name=\"author\" value=\"{H(n.Author)}\" data-autocomplete=\"/autocomplete/_user\" autocomplete=\"off\">", "Leave blank for Anonymous.") + Ui.Text(c, "created", "Authored on", n.Created == 0 ? "" : Dates.Local(await c.Site.Var("date_default_timezone"), n.Created).ToString("yyyy-MM-ddTHH:mm"), "Leave blank to use the time of form submission.", "datetime-local"))); tabs.Add(("Publishing options", (flow != null ? "Follows the approval workflow" : n.Status ? "Published" : "Not published") + (n.Promote ? ", Promoted to front page" : ""), When(flow == null, Ui.Check(c, "status", "Published", n.Status)) + Ui.Check(c, "promote", "Promoted to front page", n.Promote) + Ui.Check(c, "sticky", "Sticky at top of lists", n.Sticky))); }
        var lang = await c.Site.On("locale") && (t.On("multilingual") || c.Multi) ? Ui.Select(c, "language", "Language", n.Lang, (await c.Site.SysRows("sys_language", "[weight],[id]")).Where(l => l.B("enabled")).Select(l => (l.S("code"), l.S("title"))).Prepend(("und", c.T("Language neutral")))) : "";
        var help = t.Help != "" ? $"<div class=\"help\">{Clean(c.T(t.Help))}</div>" : ""; var pv = t.Set("preview", "1");
        var form = Ui.Form(c, Ui.Hidden("_changed", n.Changed) + Ui.Hidden("_back", c.IsPost ? c.F("_back") : c.Query("back")) + Ui.Text(c, "title", t.TitleLabel, n.Title, "", "text", true) + lang + await Fields.Form(c, "node", n.Type, n.F, isNew && !c.IsPost) + (n.Type == "poll" && await c.Site.On("poll") ? await Extras.PollFields(c, n.Id) : "") + Ui.VTabs(c, tabs) + (flow == null ? "" : await Workflows.FormBox(c, n, flow)), "Save", "", When(pv != "0", $"<button class=\"btn\" name=\"_op\" value=\"preview\">{H(c.T("Preview"))}</button>") + When(!isNew && Nodes.CanDelete(c, n), $"<a class=\"btn btn-danger\" href=\"{c.U($"node/{n.Id}/delete")}\">{H(c.T("Delete"))}</a>"), true);
        return await Shell(c, isNew ? $"{c.T("Create")} {c.Say("type", t.Type, "name", t.Name)}" : $"{c.T("Edit")} {c.Say("type", t.Type, "name", t.Name)} {n.Title}", Errors(errors) + preview + help + form, isNew ? null : n);
    }
    public static string Errors(List<string> e) => e.Count == 0 ? "" : $"<div class=\"msg msg-error\" role=\"alert\">{(e.Count == 1 ? H(e[0]) : $"<ul>{Join(e, x => $"<li>{H(x)}</li>")}</ul>")}</div>";
    public static async Task<long> ToUnix(Site s, DateTime local) { var z = await s.Var("date_default_timezone"); return z != "" && TimeZoneInfo.TryFindSystemTimeZoneById(z, out var tz) ? new DateTimeOffset(local, tz.GetUtcOffset(local)).ToUnixTimeSeconds() : new DateTimeOffset(local).ToUnixTimeSeconds(); }

    private static async Task<Page?> Delete(Ctx c)
    {
        var n = await Get(c); if (!Nodes.CanDelete(c, n)) throw new Forbidden(); if (c.IsPost) { await Nodes.Delete(c.Site, n.Id, c.Uid); await c.Site.Log("content", $"Deleted {n.Title}.", c.Uid); c.Msg($"{n.Title} {c.T("has been deleted.")}"); return c.Back(""); }
        return await Shell(c, $"{c.T("Are you sure you want to delete")} {n.Title}?", $"<p>{H(c.T("This action cannot be undone."))}</p>" + Ui.Form(c, Ui.Hidden("_back", c.Query("back")), "Delete", "", $"<a class=\"btn\" href=\"{c.U("node/" + n.Id)}\">{H(c.T("Cancel"))}</a>"), n);
    }

    private static async Task<Page?> Revisions(Ctx c)
    {
        var n = await Get(c); if (!c.Can("view revisions") || !Nodes.CanView(c, n)) throw new Forbidden(); var rows = await c.Db.Query("SELECT r.*, u.[name] AS who FROM {node_revision} r LEFT JOIN {users} u ON u.[id]=r.[uid] WHERE r.[nid]=@id ORDER BY r.[id] DESC", new { id = n.Id }); var t = new List<string[]>(); var waits = await Workflows.For(c.Site, n.Type) is { } flow ? (await Workflows.Of(c.Site, flow, n.Id)).Draft : 0;
        foreach (var r in rows) { var cur = r.L("id") == n.Vid; t.Add([$"<a href=\"{c.U(cur ? $"node/{n.Id}" : $"node/{n.Id}/revisions/{r.L("id")}/view")}\">{H(await Dates.Unix(c.Site, r.L("created"), "short"))}</a> {H(c.T("by"))} {H(r.S("who"))}{When(r.L("id") == waits, $" <span class=\"badge wait\">{H(c.T("waits for approval"))}</span>")}{When(r.Has("log"), $"<p class=\"hint\">{H(r.S("log"))}</p>")}", cur ? $"<em>{H(c.T("current revision"))}</em>" : When(c.Can("revert revisions") && Nodes.CanEdit(c, n), Ui.Button(c, $"node/{n.Id}/revisions/{r.L("id")}/revert", "Revert", "btn btn-sm", "Revert to this revision?")) + " " + When(c.Can("delete revisions") && Nodes.CanDelete(c, n), Ui.Button(c, $"node/{n.Id}/revisions/{r.L("id")}/delete", "Delete", "btn btn-sm", "Delete this revision? This cannot be undone."))]); }
        return await Shell(c, $"{c.T("Revisions for")} {n.Title}", $"<p>{H(c.T("Revisions allow you to track differences between multiple versions of your content, and revert back to older versions."))}</p>" + Ui.Table(new[] { "Revision", "Operations" }.Select(c.T), t, ""), n);
    }
    private static async Task<Page?> Revision(Ctx c) { var n = await Nodes.Load(c.Site, c.Id, Val.Lng(c.R["vid"])) ?? throw new NotFound(); if (!c.Can("view revisions") || !Nodes.CanView(c, n)) throw new Forbidden(); return new Page($"{c.T("Revision of")} {n.Title}", await NodeView.Render(c, n, "full")) { Tabs = await Tabs(c, n) }; }
    private static async Task<Page?> Revert(Ctx c)
    {
        var cur = await Get(c); if (!Nodes.CanEdit(c, cur)) throw new Forbidden(); var old = await Nodes.Load(c.Site, c.Id, Val.Lng(c.R["vid"])) ?? throw new NotFound(); var at = await c.Db.Scalar("SELECT [created] FROM {node_revision} WHERE [id]=@v", new { v = Val.Lng(c.R["vid"]) });
        old.Log = $"{c.T("Copy of the revision from")} {await Dates.Unix(c.Site, Val.Lng(at))}."; await Nodes.Save(c.Site, old, c.Uid, true); c.Msg(c.T("The content has been reverted.")); return c.Redirect($"node/{c.Id}/revisions");
    }
    private static async Task<Page?> DropRevision(Ctx c)
    {
        var n = await Get(c); var v = Val.Lng(c.R["vid"]); if (!Nodes.CanDelete(c, n)) throw new Forbidden(); if (v == n.Vid) throw new UserError("The current revision can't be deleted.");
        await c.Db.Exec("DELETE FROM {node_revision} WHERE [id]=@v AND [nid]=@n", new { v, n = n.Id }); foreach (var i in await Fields.Of(c.Site, "node", n.Type)) await c.Db.Exec($"DELETE FROM {{{i.Field.RevTable}}} WHERE [entity_type]='node' AND [entity_id]=@n AND [revision_id]=@v", new { v, n = n.Id }); c.Msg(c.T("Revision deleted.")); return c.Redirect($"node/{c.Id}/revisions");
    }
    private static async Task<Page?> Translate(Ctx c)
    {
        var n = await Get(c); if (!Nodes.CanView(c, n)) throw new Forbidden(); var langs = await I18n.Enabled(c.Site);
        if (c.IsPost && Nodes.CanEdit(c, n) && n.TnId == 0 && langs.Any(l => l.S("code") == c.F("lang"))) { await c.Db.Update("node", n.Id, new Row { ["language"] = c.F("lang") }); c.Site.Invalidate(); return c.Redirect($"node/{n.Id}/translate"); }
        if (n.Lang is "und" or "") return await Shell(c, $"{c.T("Translations of")} {n.Title}", Ui.Form(c, Ui.Select(c, "lang", "This content was written in", await I18n.Source(c.Site), langs.Select(l => (l.S("code"), l.S("title")))), "Save"), n);
        var set = n.TnId == 0 ? [] : (await c.Db.Query("SELECT [id],[title],[language],[status] FROM {node} WHERE [tnid]=@t", new { t = n.TnId })).ToDictionary(r => r.S("language")); if (n.TnId == 0) set[n.Lang] = new Row { ["id"] = n.Id, ["title"] = n.Title, ["status"] = n.Status };
        return await Shell(c, $"{c.T("Translations of")} {n.Title}", Ui.Table(new[] { "Language", "Title", "Status", "Operations" }.Select(c.T), (await c.Site.SysRows("sys_language", "[weight],[id]")).Where(l => l.B("enabled")).Select(l => set.GetValueOrDefault(l.S("code")) is { } r ? new[] { H(l.S("title")), $"<a href=\"{(langs.Count > 0 ? "/" + l.S("code") + "/node/" + r.L("id") : c.U("node/" + r.L("id")))}\">{H(r.S("title"))}</a>", H(c.T(r.B("status") ? "Published" : "Not published")), $"<a href=\"{c.U($"node/{r.L("id")}/edit")}\">{H(c.T("edit"))}</a>" } : [H(l.S("title")), H(c.T("n/a")), H(c.T("Not translated")), $"<a href=\"{c.U("node/add/" + n.Type.Replace('_', '-'))}?translation={n.Id}&amp;target={H(l.S("code"))}\">{H(c.T("add translation"))}</a>"]), ""), n);
    }
    private static async Task<Page?> Track(Ctx c) { var n = await Get(c); var rows = new List<string[]>(); foreach (var r in await c.Db.Query($"SELECT a.*, u.[name] AS who FROM {{accesslog}} a LEFT JOIN {{users}} u ON u.[id]=a.[uid] WHERE a.[path]=@p ORDER BY a.[id] DESC{c.Db.Limit(100)}", new { p = "node/" + n.Id })) rows.Add([H(await Dates.Unix(c.Site, r.L("created"), "short")), H(r.S("url")), H(r.Has("who") ? r.S("who") : r.S("hostname"))]); return await Shell(c, n.Title, Ui.Table(new[] { "Time", "Referrer", "User" }.Select(c.T), rows, c.T("No statistics available.")), n); }

    private static async Task<Page?> Autocomplete(Ctx c)
    {
        var q = "%" + c.Query("q").Trim().ToLowerInvariant() + "%"; c.NoCache = true; var f = c.R["field"]; List<string> o;
        if (f == "_user") { c.Need("access user profiles"); o = (await c.Db.Query($"SELECT [name] FROM {{users}} WHERE LOWER([name]) LIKE @q ORDER BY [name]{c.Db.Limit(12)}", new { q })).Select(r => r.S("name")).ToList(); }
        else
        {
            var fi = (await Fields.All(c.Site)).GetValueOrDefault(f) ?? throw new NotFound(); c.Need("access content");
            if (fi.Type == "taxonomy_term_reference") { var v = await Taxonomy.Vocab(c.Site, fi.Set("vocabulary")); o = (await c.Db.Query($"SELECT [name] FROM {{taxonomy_term_data}} WHERE [vid]=@v AND LOWER([name]) LIKE @q ORDER BY [name]{c.Db.Limit(12)}", new { v = v?.L("id") ?? 0, q })).Select(r => r.S("name")).ToList(); }
            else if (fi.Type != "entityreference") throw new NotFound();
            else if (fi.Set("target", "node") == "user") { c.Need("access user profiles"); o = (await c.Db.Query($"SELECT [id],[name] FROM {{users}} WHERE LOWER([name]) LIKE @q ORDER BY [name]{c.Db.Limit(12)}", new { q })).Select(r => $"{r.S("name").Replace(",", " ")} ({r.L("id")})").ToList(); }
            else { var b = fi.Set("bundles").Split(',', StringSplitOptions.RemoveEmptyEntries); o = (await c.Db.Query($"SELECT n.[id],n.[title],n.[type] FROM {{node}} n WHERE {Nodes.Listable(c)} AND LOWER(n.[title]) LIKE @q ORDER BY n.[title]{c.Db.Limit(60)}", new { q })).Where(r => b.Length == 0 || b.Contains(r.S("type"))).Take(12).Select(r => $"{r.S("title").Replace(",", " ")} ({r.L("id")})").ToList(); }
        }
        await c.Json(o); return null;
    }
    private static async Task<Page?> Tips(Ctx c)
    {
        var sb = new StringBuilder(); foreach (var f in await Filters.Formats(c.Site)) if (await Filters.CanUse(c, f.S("format"))) sb.Append($"<h2>{H(c.T(f.S("name")))}</h2><ul>{Join((await Filters.Of(c.Site)).Where(x => x.S("format") == f.S("format")), x => $"<li>{H(c.T(Filters.Known.GetValueOrDefault(x.S("name")).Help ?? x.S("name")))}{When(x.S("name") == "filter_html", " <code>" + H(x.S("settings") == "" ? Filters.DefaultTags : x.S("settings")) + "</code>")}</li>")}</ul>"); return new Page(c.T("Compose tips"), sb.ToString());
    }

    private static async Task<Page?> Term(Ctx c)
    {
        var t = await c.Db.One("SELECT t.*, v.[machine_name] FROM {taxonomy_term_data} t JOIN {taxonomy_vocabulary} v ON v.[id]=t.[vid] WHERE t.[id]=@id", new { id = c.Id }) ?? throw new NotFound(); var f = await Fields.Load(c.Site, "taxonomy_term", t.S("machine_name"), c.Id); var ids = string.Join(",", await Taxonomy.Under(c.Site, c.Id));
        var html = await NodeView.Teasers(c, $"n.[status]=1 AND n.[id] IN (SELECT [nid] FROM {{taxonomy_index}} WHERE [tid] IN ({ids}))", null, "n.[sticky] DESC, n.[created] DESC", (int)Math.Clamp(Val.Lng(await c.Site.Var("default_nodes_main", "10")), 1, 100));
        return new Page(c.Say("term", c.Id, "name", t.S("name"), true), When(t.Has("description"), $"<div class=\"term-description\">{await Filters.Apply(c.Site, c.Say("term", c.Id, "description", t.S("description"), true), t.S("format"))}</div>") + await Fields.Render(c, "taxonomy_term", t.S("machine_name"), f, "default") + (html == "" ? $"<p>{H(c.T("There is currently no content classified with this term."))}</p>" : html)) { Feed = $"taxonomy/term/{c.Id}/feed", Tabs = c.Can("administer taxonomy") ? [("View", "taxonomy/term/" + c.Id), ("Edit", $"admin/structure/taxonomy/{t.S("machine_name")}/term/{c.Id}")] : [] };
    }

    public static async Task<Page?> Feed(Ctx c, string where, object? args, string title)
    {
        c.Need("access content"); where = $"({where}){Nodes.Only(c)}"; var n = await Nodes.Many(c.Site, where, args, "n.[created] DESC", (int)Math.Clamp(Val.Lng(await c.Site.Var("feed_default_items", "10")), 1, 50)); var mode = await c.Site.Var("feed_item_length", "fulltext"); var name = await c.Site.Var("site_name"); var sb = new StringBuilder($"<?xml version=\"1.0\" encoding=\"utf-8\"?><rss version=\"2.0\" xmlns:dc=\"http://purl.org/dc/elements/1.1/\"><channel><title>{H(title == "" ? name : title + " | " + name)}</title><link>{H(c.BaseUrl)}</link><description>{H(await c.Site.Var("feed_description"))}</description><language>{c.Lang}</language>");
        foreach (var x in n) { var url = c.BaseUrl + await Paths.Url(c, "node/" + x.Id); var body = mode == "title" ? "" : await Fields.Render(c, "node", x.Type, x.F, mode == "teaser" ? "teaser" : "default"); sb.Append($"<item><title>{H(x.Title)}</title><link>{H(url)}</link><description>{H(body)}</description><pubDate>{DateTimeOffset.FromUnixTimeSeconds(x.Created):r}</pubDate><dc:creator>{H(x.Author)}</dc:creator><guid isPermaLink=\"false\">{x.Id} at {H(c.BaseUrl)}</guid></item>"); }
        c.Http.Response.ContentType = "application/rss+xml; charset=utf-8"; await c.Http.Response.WriteAsync(sb + "</channel></rss>"); return null;
    }
}

public static class Comments
{
    private static async Task<NodeType> Type(Ctx c, string t) => (await Nodes.Types(c.Site)).GetValueOrDefault(t) ?? new NodeType { Type = t };
    public static async Task<string> Section(Ctx c, Node n)
    {
        if (!c.Can("access comments")) return ""; var t = await Type(c, n.Type); var threaded = t.On("comment_threaded", true); var size = (int)Math.Clamp(Val.Lng(t.Set("comment_per_page", "50")), 5, 300); var admin = c.Can("administer comments");
        var all = await c.Db.Query($"SELECT c.*, u.[name] AS author, u.[picture], u.[signature] FROM {{comment}} c LEFT JOIN {{users}} u ON u.[id]=c.[uid] WHERE c.[nid]=@id{When(!admin, " AND c.[status]=1")} ORDER BY c.[id]", new { id = n.Id }); var page = (int)Math.Max(1, Val.Lng(c.Query("page"))); var ids = all.Select(r => r.L("id")).ToHashSet(); var flat = new List<(Row R, int D)>();
        if (threaded) { void Add(long p, int d) { foreach (var r in all.Where(r => (ids.Contains(r.L("pid")) ? r.L("pid") : 0) == p)) { flat.Add((r, d)); Add(r.L("id"), d + 1); } } Add(0, 0); } else flat = all.Select(r => (r, 0)).ToList();
        var sb = new StringBuilder(); foreach (var (r, d) in flat.Skip((page - 1) * size).Take(size)) sb.Append(await One(c, n, r, d, true));
        var form = n.Comment != 2 ? "" : c.Can("post comments") ? When(t.On("comment_form_below", true), $"<div id=\"comment-form\"><h2>{H(c.T("Add new comment"))}</h2>{await Form(c, n, t, 0, new Row())}</div>") : c.Uid == 0 ? $"<p><a href=\"{c.U("user/login")}?back={Url(c.Http.Request.Path)}\">{H(c.T("Log in"))}</a> {H(c.T("to post comments"))}</p>" : "";
        return all.Count == 0 && form == "" ? "" : $"<section class=\"comments\" id=\"comments\">{When(all.Count > 0, $"<h2>{H(c.T("Comments"))}</h2>")}{sb}{Ui.Pager(c, all.Count, page, size)}{form}</section>";
    }
    private static async Task<string> One(Ctx c, Node n, Row r, int depth, bool links)
    {
        var id = r.L("id"); var who = r.L("uid") > 0 ? await NodeView.Who(c, r.L("uid"), r.S("author")) : r.Has("homepage") ? $"<a href=\"{H(r.S("homepage"))}\" rel=\"nofollow\">{H(r.S("name"))}</a>" : H(r.Has("name") ? r.S("name") : await c.Site.Var("anonymous", c.T("Anonymous"))); var own = c.Uid > 0 && r.L("uid") == c.Uid && c.Can("edit own comments"); var admin = c.Can("administer comments");
        var extra = await Fields.Render(c, "comment", n.Type, await Fields.Load(c.Site, "comment", n.Type, id), "default"); var pic = r.Has("picture") && await c.Site.Var("user_pictures", "1") == "1" ? $"<img class=\"face\" src=\"{H(r.S("picture"))}\" alt=\"\">" : "";
        var l = !links ? "" : $"<div class=\"comment-links\">{When(n.Comment == 2 && c.Can("post comments"), $"<a href=\"{c.U($"comment/reply/{n.Id}/{id}")}\">{H(c.T("reply"))}</a>")}{When(own || admin, $"<a href=\"{c.U($"comment/{id}/edit")}\">{H(c.T("edit"))}</a>")}{When(admin, Ui.Button(c, $"comment/{id}/delete", "delete", "linkish", "Delete this comment and all replies to it?"))}{When(admin && !r.B("status"), Ui.Button(c, $"comment/{id}/approve", "approve", "linkish"))}</div>";
        return $"<article class=\"comment{When(!r.B("status"), " unpublished")}\" id=\"comment-{id}\" style=\"--depth:{Math.Min(depth, 6)}\">{pic}<div><h3><a href=\"#comment-{id}\">{H(r.S("subject"))}</a></h3><p class=\"submitted\">{who} {H(await Dates.Unix(c.Site, r.L("created")))}</p><div class=\"content\">{await Filters.Apply(c.Site, r.S("body"), r.S("format"))}{extra}</div>{When(r.Has("signature") && await c.Site.Var("user_signatures", "0") == "1", $"<div class=\"signature\">— {H(r.S("signature"))}</div>")}{l}</div></article>";
    }
    private static async Task<string> Form(Ctx c, Node n, NodeType t, long pid, Row r)
    {
        var contact = t.Set("comment_anonymous", "0"); var guest = r.Has("id") ? r.L("uid") == 0 : c.Uid == 0; var id = r.L("id");
        var top = guest && (contact != "0" || r.Has("id")) ? "<div class=\"fields\">" + Ui.Text(c, "name", "Your name", r.S("name"), "", "text", contact == "2") + Ui.Text(c, "mail", "Email", r.S("mail"), "The content of this field is kept private and will not be shown publicly.", "email", contact == "2") + Ui.Text(c, "homepage", "Homepage", r.S("homepage"), "", "url") + "</div>" : guest ? "" : r.Has("id") ? "" : $"<p>{H(c.T("Your name"))}: <b>{H(c.User.Name)}</b></p>";
        var admin = r.Has("id") && c.Can("administer comments") ? Ui.Radios(c, "status", "Status", r.B("status") ? "1" : "0", [("1", "Published", ""), ("0", "Not published", "")]) : "";
        return Ui.Form(c, top + Ui.Hidden("pid", pid) + When(t.On("comment_subject", true), Ui.Text(c, "subject", "Subject", r.S("subject"))) + Ui.Wrap(c, "comment_body", "Comment", $"<textarea id=\"f-comment_body\" name=\"comment_body\" rows=\"5\" required>{H(r.S("body"))}</textarea>{await Filters.Picker(c, "format", r.S("format"))}", "", true, "wide") + await Fields.Form(c, "comment", n.Type, await Fields.Load(c.Site, "comment", n.Type, id), id == 0) + admin + "<div class=\"trap\" aria-hidden=\"true\"><input name=\"_website\" tabindex=\"-1\" autocomplete=\"off\"></div>", "Save", id > 0 ? "" : c.U("comment/reply/" + n.Id), "", true);
    }
    public static async Task<Page?> Reply(Ctx c)
    {
        var n = await Nodes.Load(c.Site, c.Id) ?? throw new NotFound(); if (!Nodes.CanView(c, n) || n.Comment != 2) throw new Forbidden(); var pid = Val.Lng(c.R["pid"]); var p = await c.Db.One("SELECT c.*, u.[name] AS author, u.[picture], u.[signature] FROM {comment} c LEFT JOIN {users} u ON u.[id]=c.[uid] WHERE c.[id]=@p AND c.[nid]=@n AND c.[status]=1", new { p = pid, n = n.Id }) ?? throw new NotFound();
        return new Page(c.T("Add new comment"), await One(c, n, p, 0, false) + await Form(c, n, await Type(c, n.Type), pid, new Row())) { Crumbs = [(n.Title, "node/" + n.Id)] };
    }
    private static Row Read(Ctx c) { var body = c.F("comment_body").Trim(); if (body == "") throw new UserError("The comment is empty."); var sub = c.F("subject").Trim(); if (sub == "") sub = Plain(body, 29); return new Row { ["subject"] = sub.Length > 64 ? sub[..64] : sub, ["body"] = body, ["format"] = c.F("format") }; }
    public static async Task<Page?> Post(Ctx c)
    {
        var n = await Nodes.Load(c.Site, c.Id) ?? throw new NotFound(); if (!Nodes.CanView(c, n) || n.Comment != 2 || !await c.Site.On("comment")) throw new Forbidden(); if (c.F("_website") != "") return c.Redirect("node/" + n.Id); await Pages.Content.Flood(c, "comment", 40); var t = await Type(c, n.Type);
        var r = Read(c); if (!await Filters.CanUse(c, r.S("format"))) r["format"] = await Filters.Fallback(c.Site); var ok = c.Can("skip comment approval"); var hp = c.F("homepage").Trim(); if (c.Uid == 0 && t.Set("comment_anonymous") == "2" && (c.F("name").Trim() == "" || !c.F("mail").Contains('@'))) throw new UserError("Enter your name and email address.");
        if (Val.Lng(c.F("pid")) is var pid and > 0 && await c.Db.One("SELECT [id] FROM {comment} WHERE [id]=@p AND [nid]=@n", new { p = pid, n = n.Id }) == null) throw new NotFound(); var er = new List<string>(); var fv = await Fields.Read(c, "comment", n.Type, er); if (er.Count > 0) throw new UserError(string.Join(" ", er));
        foreach (var (k, v) in new Row { ["nid"] = n.Id, ["pid"] = Val.Lng(c.F("pid")), ["uid"] = c.Uid, ["hostname"] = c.Ip, ["created"] = Site.Now, ["changed"] = Site.Now, ["status"] = ok, ["name"] = c.Uid > 0 ? c.User.Name : c.F("name").Trim(), ["mail"] = c.F("mail").Trim(), ["homepage"] = Regex.IsMatch(hp, "^https?://") ? hp : "" }) r[k] = v;
        var id = await c.Db.Insert("comment", r); r["id"] = id; await Fields.Store(c.Site, "comment", n.Type, id, id, fv); c.Site.Invalidate(); await Hooks.Fire(c.Site, "comment_insert", r, c.Uid); c.Msg(c.T(ok ? "Your comment has been posted." : "Your comment has been queued for review by site administrators and will be published after approval."));
        c.Http.Response.Redirect(await Paths.Url(c, "node/" + n.Id) + (ok ? "#comment-" + id : "")); return null;
    }
    public static async Task<Page?> Edit(Ctx c)
    {
        var r = await c.Db.One("SELECT * FROM {comment} WHERE [id]=@id", new { id = c.Id }) ?? throw new NotFound(); var admin = c.Can("administer comments"); if (!admin && !(c.Uid > 0 && r.L("uid") == c.Uid && c.Can("edit own comments"))) throw new Forbidden(); var n = await Nodes.Load(c.Site, r.L("nid")) ?? throw new NotFound();
        if (c.IsPost)
        {
            var up = Read(c); if (!await Filters.CanUse(c, up.S("format"))) up["format"] = r.S("format"); up["changed"] = Site.Now; if (admin) { up["status"] = c.F("status") == "1"; if (r.L("uid") == 0) { up["name"] = c.F("name"); up["mail"] = c.F("mail"); } } var er = new List<string>(); var fv = await Fields.Read(c, "comment", n.Type, er); if (er.Count > 0) throw new UserError(string.Join(" ", er));
            await c.Db.Update("comment", c.Id, up); await Fields.Store(c.Site, "comment", n.Type, c.Id, c.Id, fv); c.Site.Invalidate(); await Hooks.Fire(c.Site, "comment_update", new Row(r) { ["body"] = up["body"] }, c.Uid); c.Msg(c.T("Your comment has been posted.")); c.Http.Response.Redirect(await Paths.Url(c, "node/" + n.Id) + "#comment-" + c.Id); return null;
        }
        return new Page($"{c.T("Edit comment")} {r.S("subject")}", await Form(c, n, await Type(c, n.Type), r.L("pid"), r)) { Crumbs = [(n.Title, "node/" + n.Id)] };
    }
    public static async Task Remove(Site s, long id, long uid)
    {
        foreach (var k in await s.Db.Query("SELECT [id] FROM {comment} WHERE [pid]=@id", new { id })) await Remove(s, k.L("id"), uid); if (await s.Db.One("SELECT c.*, n.[type] FROM {comment} c JOIN {node} n ON n.[id]=c.[nid] WHERE c.[id]=@id", new { id }) is not { } r) return;
        await Fields.Erase(s, "comment", r.S("type"), id); await s.Db.Exec("DELETE FROM {comment} WHERE [id]=@id", new { id }); s.Invalidate(); await Hooks.Fire(s, "comment_delete", r, uid);
    }
    public static async Task<Page?> Delete(Ctx c) { c.Need("administer comments"); var r = await c.Db.One("SELECT [nid] FROM {comment} WHERE [id]=@id", new { id = c.Id }) ?? throw new NotFound(); await Remove(c.Site, c.Id, c.Uid); c.Msg(c.T("The comment and all its replies have been deleted.")); return c.Back("node/" + r.L("nid")); }
    public static async Task<Page?> Approve(Ctx c) { var r = await c.Db.One("SELECT [nid] FROM {comment} WHERE [id]=@id", new { id = c.Id }) ?? throw new NotFound(); await c.Db.Update("comment", c.Id, new Row { ["status"] = 1 }); c.Site.Invalidate(); c.Msg(c.T("Comment approved.")); return c.Back("node/" + r.L("nid")); }
}
