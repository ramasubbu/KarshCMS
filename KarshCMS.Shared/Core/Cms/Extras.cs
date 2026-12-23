using System.Xml.Linq;

namespace KarshCMS.Core.Cms;

/// <summary>Drupal's optional core modules: blog, book, forum, poll, aggregator, contact, tracker, statistics.</summary>
public static class Extras
{
    private static Handler On(string module, Handler h) => async c => await c.Site.On(module) ? await h(c) : throw new NotFound();
    public static void Map()
    {
        void Get(string m, string p, string? perm, Handler h) => Router.Get(p, perm, On(m, h)); void Post(string m, string p, string? perm, Handler h) => Router.Post(p, perm, On(m, h)); void Both(string m, string p, string? perm, Handler h) { Get(m, p, perm, h); Post(m, p, perm, h); }
        Get("blog", "blog", "access content", c => Blog(c, 0)); Get("blog", "blog/{id}", "access content", c => Blog(c, c.Id)); Get("blog", "blog/{id}/feed", "access content", async c => await NodePages.Feed(c, "n.[type]='blog' AND n.[status]=1 AND n.[uid]=@u", new { u = c.Id }, Val.Str(await c.Db.Scalar("SELECT [name] FROM {users} WHERE [id]=@id", new { id = c.Id }))));
        Get("tracker", "tracker", "access content", c => Tracker(c, 0)); Get("tracker", "user/{id}/track", "access content", c => Tracker(c, c.Id));
        Get("book", "book", "access content", Books); Both("book", "node/{id}/outline", "administer book outlines", Outline); Get("book", "book/export/html/{id}", "access content", PrintBook); Get("book", "admin/content/book", "administer book outlines", AdminBooks); Both("book", "admin/content/book/{id}", "administer book outlines", Reorder);
        Get("forum", "forum", "access content", c => Forum(c, 0)); Get("forum", "forum/{id}", "access content", c => Forum(c, c.Id)); Both("forum", "admin/structure/forum", "administer forums", AdminForums);
        Post("poll", "node/{id}/vote", "vote on polls", Vote); Post("poll", "node/{id}/cancel-vote", "cancel own vote", CancelVote); Get("poll", "poll", "access content", Polls);
        Get("aggregator", "aggregator", "access news feeds", c => News(c, 0)); Get("aggregator", "aggregator/sources/{id}", "access news feeds", c => News(c, c.Id)); Both("aggregator", "admin/config/services/aggregator", "administer news feeds", Feeds); Post("aggregator", "admin/config/services/aggregator/{id}/update", "administer news feeds", async c => { var n = await Refresh(c.Site, await FeedRow(c)); c.Msg($"{n} {c.T("new items")}."); return c.Redirect("admin/config/services/aggregator"); });
        Post("aggregator", "admin/config/services/aggregator/{id}/delete", "administer news feeds", async c => { await c.Db.Exec("DELETE FROM {aggregator_item} WHERE [feed_id]=@id", new { id = c.Id }); await c.Db.Exec("DELETE FROM {aggregator_feed} WHERE [id]=@id", new { id = c.Id }); c.Msg(c.T("Feed deleted.")); return c.Redirect("admin/config/services/aggregator"); });
        Both("contact", "contact", "access site-wide contact form", Contact); Both("contact", "user/{id}/contact", "access user contact forms", ContactUser); Both("contact", "admin/structure/contact", "administer contact forms", Categories); Both("contact", "admin/structure/contact/edit/{id}", "administer contact forms", Categories); Post("contact", "admin/structure/contact/delete/{id}", "administer contact forms", async c => { await c.Db.Exec("DELETE FROM {contact} WHERE [id]=@id", new { id = c.Id }); c.Msg(c.T("Category deleted.")); return c.Redirect("admin/structure/contact"); });
    }
    private static async Task<int> PerPage(Site s) => (int)Math.Clamp(Val.Lng(await s.Var("default_nodes_main", "10")), 1, 100);
    private static string Add(Ctx c, string type, string label, string query = "") => Nodes.CanCreate(c, type) ? $"<p><a class=\"btn btn-sm\" href=\"{c.U("node/add/" + type)}{query}\">{Icon("plus")} {H(c.T(label))}</a></p>" : "";

    /// <summary>What a module sets up the first time it's turned on: content types, vocabularies, menu links.</summary>
    public static async Task Installed(Site s, string module)
    {
        async Task Type(string type, string name, string about, Dictionary<string, string> set, string title = "Title") { if (!(await Nodes.Types(s)).ContainsKey(type)) await Nodes.SaveType(s, new NodeType { Type = type, Name = name, Description = about, TitleLabel = title, Custom = false, S = set }); }
        switch (module)
        {
            case "workflow": await Workflows.Seed(s); break;
            case "blog": await Type("blog", "Blog entry", "Use for multi-user blogs. Every user gets a personal blog.", new() { ["status"] = "1", ["promote"] = "1", ["comment"] = "2", ["submitted"] = "1", ["url_pattern"] = "blog/[node:title]" }); await Menus.Add(s, "navigation", "Blogs", "blog", 0, 0, "blog"); break;
            case "book": await Type("book", "Book page", "Books have a built-in hierarchical navigation. Use for handbooks or tutorials.", new() { ["status"] = "1", ["revision"] = "1", ["submitted"] = "1", ["comment"] = "2" }); await Menus.Add(s, "navigation", "Books", "book", 0, 0, "book"); break;
            case "poll": await Type("poll", "Poll", "A poll is a question with a set of possible responses. A poll automatically provides a simple running count of the number of votes received for each response.", new() { ["status"] = "1", ["promote"] = "1", ["comment"] = "2", ["submitted"] = "1" }, "Question"); await Menus.Add(s, "navigation", "Polls", "poll", 0, 0, "poll"); break;
            case "forum":
                await Type("forum", "Forum topic", "A forum topic starts a new discussion thread within a forum.", new() { ["status"] = "1", ["comment"] = "2", ["submitted"] = "1", ["url_pattern"] = "forum/topic/[node:title]" }, "Subject");
                if (await Taxonomy.Vocab(s, "forums") == null) { var v = await s.Db.Insert("taxonomy_vocabulary", new Row { ["name"] = "Forums", ["machine_name"] = "forums", ["description"] = "Forum navigation vocabulary", ["weight"] = -10 }); await s.Db.Insert("taxonomy_term_data", new Row { ["vid"] = v, ["parent"] = 0, ["name"] = "General discussion", ["description"] = "", ["format"] = "", ["weight"] = 0 }); s.Invalidate(); }
                if (!(await Fields.All(s)).ContainsKey("taxonomy_forums")) { await Fields.Create(s, new FieldInfo { Name = "taxonomy_forums", Type = "taxonomy_term_reference", Settings = { ["vocabulary"] = "forums" } }); await Fields.Attach(s, "taxonomy_forums", "node", "forum", new InstanceData { Label = "Forums", Required = true, Widget = "options_select", Weight = -5 }); }
                await Menus.Add(s, "navigation", "Forums", "forum", 0, 0, "forum"); break;
            case "contact": if (Val.Lng(await s.Db.Scalar("SELECT COUNT(*) FROM {contact}")) == 0) await s.Db.Insert("contact", new Row { ["category"] = "Website feedback", ["recipients"] = await s.Var("site_mail"), ["reply"] = "", ["weight"] = 0, ["selected"] = 1 }); await Menus.Add(s, "main-menu", "Contact", "contact", 50, 0, "contact"); break;
            case "aggregator": await Menus.Add(s, "navigation", "Feed aggregator", "aggregator", 5, 0, "aggregator"); break;
            case "tracker": await Menus.Add(s, "navigation", "Recent content", "tracker", 1, 0, "tracker"); break;
        }
    }

    // ---- blog and tracker ----------------------------------------------------------------------------------------------
    private static async Task<Page?> Blog(Ctx c, long uid)
    {
        var name = uid == 0 ? "" : Val.Str(await c.Db.Scalar("SELECT [name] FROM {users} WHERE [id]=@id", new { id = uid })); if (uid > 0 && name == "") throw new NotFound(); var html = await NodeView.Teasers(c, "n.[type]='blog' AND n.[status]=1" + When(uid > 0, " AND n.[uid]=@u"), uid > 0 ? new { u = uid } : null, "n.[sticky] DESC, n.[created] DESC", await PerPage(c.Site));
        return new Page(uid == 0 ? c.T("Blogs") : name + c.T("'s blog"), When(uid == 0 || uid == c.Uid, Add(c, "blog", "Create new blog entry")) + (html == "" ? $"<p>{H(c.T("No blog entries have been created."))}</p>" : html)) { Feed = uid > 0 ? $"blog/{uid}/feed" : "" };
    }
    private static async Task<Page?> Tracker(Ctx c, long uid)
    {
        var page = (int)Math.Max(1, Val.Lng(c.Query("page"))); var w = Nodes.Listable(c) + When(uid > 0, " AND (n.[uid]=@u OR n.[id] IN (SELECT [nid] FROM {comment} WHERE [uid]=@u AND [status]=1))"); object? a = uid > 0 ? new { u = uid } : null; var types = await Nodes.Types(c.Site);
        var rows = await c.Db.Query($"SELECT n.[id],n.[title],n.[type],n.[uid],n.[changed],u.[name] AS author,(SELECT COUNT(*) FROM {{comment}} k WHERE k.[nid]=n.[id] AND k.[status]=1) AS replies,(SELECT MAX(k.[created]) FROM {{comment}} k WHERE k.[nid]=n.[id] AND k.[status]=1) AS last FROM {{node}} n LEFT JOIN {{users}} u ON u.[id]=n.[uid] WHERE {w}{await Nodes.Shown(c.Site)} ORDER BY n.[changed] DESC{c.Db.Limit(25, (page - 1) * 25)}", a); var seen = c.Uid == 0 ? [] : (await c.Db.Query("SELECT [nid],[seen] FROM {history} WHERE [uid]=@u", new { u = c.Uid })).GroupBy(r => r.L("nid")).ToDictionary(g => g.Key, g => g.Max(r => r.L("seen"))); var t = new List<string[]>();
        foreach (var r in rows) { var last = Math.Max(r.L("changed"), r.L("last")); t.Add([H(c.T(types.GetValueOrDefault(r.S("type"))?.Name ?? r.S("type"))), $"<a href=\"{await Paths.Url(c, "node/" + r.L("id"))}\">{H(r.S("title"))}</a>{When(c.Uid > 0 && seen.GetValueOrDefault(r.L("id")) < last, $" <span class=\"badge wait\">{H(c.T("new"))}</span>")}", await NodeView.Who(c, r.L("uid"), r.S("author")), r.S("replies"), $"{Pages.Content.Ago(c, last)}"]); }
        return new Page(uid > 0 ? c.T("Track") : c.T("Recent content"), Ui.Table(new[] { "Type", "Title", "Author", "Replies", "Last updated" }.Select(c.T), t, c.T("No content available.")) + Ui.Pager(c, await Nodes.Count(c.Site, w, a), page, 25)) { Tabs = uid > 0 ? await UserPages.Tabs(c, uid) : [] };
    }

    // ---- book --------------------------------------------------------------------------------------------------------------
    private static Task<List<Row>> Pages_(Site s, long bid) => s.Db.Query("SELECT b.*, n.[title], n.[status] FROM {book} b JOIN {node} n ON n.[id]=b.[nid] WHERE b.[bid]=@b ORDER BY b.[weight],n.[title]", new { b = bid });
    private static List<(Row R, int D)> Order(List<Row> all) { var o = new List<(Row, int)>(); void Add(long p, int d) { if (d > 9) return; foreach (var r in all.Where(r => r.L("parent") == p)) { o.Add((r, d)); Add(r.L("nid"), d + 1); } } Add(0, 0); return o; }
    private static async Task<Page?> Books(Ctx c)
    {
        var rows = await c.Db.Query($"SELECT n.[id],n.[title] FROM {{book}} b JOIN {{node}} n ON n.[id]=b.[nid] WHERE b.[nid]=b.[bid] AND {Nodes.Listable(c)} ORDER BY n.[title]"); var sb = new StringBuilder("<ul class=\"menu-list\">"); foreach (var r in rows) sb.Append($"<li><a href=\"{await Paths.Url(c, "node/" + r.L("id"))}\">{H(r.S("title"))}</a></li>"); return new Page(c.T("Books"), Add(c, "book", "Create a book page") + (rows.Count == 0 ? $"<p>{H(c.T("No books available."))}</p>" : sb + "</ul>"));
    }
    public static async Task<string> BookFields(Ctx c, long nid, Row b)
    {
        var opts = new List<(string, string)> { ("", $"<{c.T("none")}>"), ("new", $"<{c.T("create a new book")}>") }; var books = await c.Db.Query("SELECT n.[id],n.[title] FROM {book} b JOIN {node} n ON n.[id]=b.[nid] WHERE b.[nid]=b.[bid] ORDER BY n.[title]"); var allowed = c.Can("add content to books") || c.Can("administer book outlines");
        if (allowed) foreach (var k in books) foreach (var (r, d) in Order(await Pages_(c.Site, k.L("id")))) if (r.L("nid") != nid) opts.Add((r.S("nid"), new string('-', d * 2) + " " + r.S("title")));
        var cur = nid > 0 && b.L("bid") == nid ? "new" : b.L("parent") > 0 ? b.S("parent") : b.L("bid") > 0 ? b.S("bid") : ""; return Ui.Select(c, "book", "Book and parent page", cur, opts, "Your page will be placed under the one you choose.") + Ui.Text(c, "book_weight", "Weight", b.S("weight") == "" ? "0" : b.S("weight"), "Pages at a given level are ordered first by weight and then by title.", "number");
    }
    public static async Task SaveBook(Ctx c, long nid, string to, long weight)
    {
        if (to == "") { if (await c.Db.One("SELECT [bid] FROM {book} WHERE [nid]=@n", new { n = nid }) is { } was && was.L("bid") != nid) await c.Db.Exec("DELETE FROM {book} WHERE [nid]=@n", new { n = nid }); return; }
        long bid = nid, parent = 0; if (to != "new") { parent = Val.Lng(to); bid = (await c.Db.One("SELECT [bid] FROM {book} WHERE [nid]=@p", new { p = parent }) ?? throw new UserError("That book page no longer exists.")).L("bid"); for (var p = parent; p > 0; p = Val.Lng(await c.Db.Scalar("SELECT [parent] FROM {book} WHERE [nid]=@p", new { p }))) if (p == nid) throw new UserError("A book page can't be placed under itself."); }
        var row = new Row { ["nid"] = nid, ["bid"] = bid, ["parent"] = parent, ["weight"] = weight }; if (await c.Db.One("SELECT [id] FROM {book} WHERE [nid]=@n", new { n = nid }) is { } o) await c.Db.Update("book", o.L("id"), row); else await c.Db.Insert("book", row);
        // Pages below move with their parent when it goes to another book.
        var q = new Queue<long>([nid]); while (q.Count > 0) { var x = q.Dequeue(); foreach (var k in await c.Db.Query("SELECT [nid] FROM {book} WHERE [parent]=@x", new { x })) { await c.Db.Exec("UPDATE {book} SET [bid]=@b WHERE [nid]=@n", new { b = bid, n = k.L("nid") }); q.Enqueue(k.L("nid")); } }
    }
    public static async Task<string> BookNav(Ctx c, long nid)
    {
        if (await c.Db.One("SELECT * FROM {book} WHERE [nid]=@n", new { n = nid }) is not { } me) return ""; var all = Order((await Pages_(c.Site, me.L("bid"))).Where(r => r.B("status")).ToList()); var i = all.FindIndex(x => x.R.L("nid") == nid); if (i < 0) return ""; async Task<string> L(Row r, string cls, string pre, string post) => $"<a class=\"{cls}\" href=\"{await Paths.Url(c, "node/" + r.L("nid"))}\">{pre}{H(r.S("title"))}{post}</a>"; var kids = new StringBuilder();
        foreach (var k in all.Where(x => x.R.L("parent") == nid)) kids.Append($"<li>{await L(k.R, "", "", "")}</li>"); var up = all.FirstOrDefault(x => x.R.L("nid") == me.L("parent")).R;
        return $"<nav class=\"book-nav\" aria-label=\"{H(c.T("Book navigation"))}\">{When(kids.Length > 0, $"<ul>{kids}</ul>")}<div class=\"book-links\">{(i > 0 ? await L(all[i - 1].R, "prev", "‹ ", "") : "<span></span>")}{(up != null ? $"<a href=\"{await Paths.Url(c, "node/" + up.L("nid"))}\">{H(c.T("up"))}</a>" : "")}{(i + 1 < all.Count ? await L(all[i + 1].R, "next", "", " ›") : "<span></span>")}</div></nav>"
            + $"<p>{When(c.Can("add content to books") && Nodes.CanCreate(c, "book"), $"<a href=\"{c.U("node/add/book")}?parent={nid}&amp;bid={me.L("bid")}\">{H(c.T("Add child page"))}</a> · ")}<a href=\"{c.U("book/export/html/" + nid)}\">{H(c.T("Printer-friendly version"))}</a></p>";
    }
    private static async Task<Page?> Outline(Ctx c)
    {
        var n = await Nodes.Load(c.Site, c.Id) ?? throw new NotFound(); if (c.IsPost) { await SaveBook(c, n.Id, c.F("book"), Val.Lng(c.F("book_weight"))); c.Msg(c.T("The book outline has been updated.")); return c.Redirect($"node/{n.Id}"); }
        return new Page($"{c.T("Outline")}: {n.Title}", Ui.Form(c, await BookFields(c, n.Id, await c.Db.One("SELECT * FROM {book} WHERE [nid]=@n", new { n = n.Id }) ?? new Row()), "Update book outline")) { Admin = true, Tabs = await NodePages.Tabs(c, n) };
    }
    private static async Task<Page?> PrintBook(Ctx c)
    {
        var me = await c.Db.One("SELECT * FROM {book} WHERE [nid]=@n", new { n = c.Id }) ?? throw new NotFound(); var all = Order(await Pages_(c.Site, me.L("bid"))); var i = all.FindIndex(x => x.R.L("nid") == c.Id); var sb = new StringBuilder(); var top = all[i].D;
        for (; i < all.Count && (all[i].R.L("nid") == c.Id || all[i].D > top); i++) if (await Nodes.Load(c.Site, all[i].R.L("nid")) is { } n && Nodes.CanView(c, n)) sb.Append($"<h{Math.Min(all[i].D - top + 1, 6)}>{H(n.Title)}</h{Math.Min(all[i].D - top + 1, 6)}>{await Fields.Render(c, "node", n.Type, n.F, "default")}");
        return new Page("", $"<!DOCTYPE html><html lang=\"{c.Lang}\"><head><meta charset=\"utf-8\"><title>{H(all[0].R.S("title"))}</title><link rel=\"stylesheet\" href=\"/theme/_core/karsh.css\"></head><body class=\"print\">{sb}</body></html>") { Bare = true };
    }
    private static async Task<Page?> AdminBooks(Ctx c) { var rows = await c.Db.Query("SELECT n.[id],n.[title],(SELECT COUNT(*) FROM {book} k WHERE k.[bid]=b.[bid]) AS n FROM {book} b JOIN {node} n ON n.[id]=b.[nid] WHERE b.[nid]=b.[bid] ORDER BY n.[title]"); return new Page("Books", Ui.Table(new[] { "Book", "Pages", "Operations" }.Select(c.T), rows.Select(r => new[] { $"<a href=\"{c.U("node/" + r.L("id"))}\">{H(r.S("title"))}</a>", r.S("n"), $"<a href=\"{c.U("admin/content/book/" + r.L("id"))}\">{H(c.T("edit order and titles"))}</a>" }), c.T("No books available."))) { Tabs = await AdminPages.ContentTabs(c) }; }
    private static async Task<Page?> Reorder(Ctx c)
    {
        var all = Order(await Pages_(c.Site, c.Id)); if (all.Count == 0) throw new NotFound();
        if (c.IsPost) { foreach (var (r, _) in all) { var n = r.L("nid"); await c.Db.Update("book", r.L("id"), new Row { ["weight"] = Val.Lng(c.F("w" + n)) }); if (c.F("t" + n).Trim() is { Length: > 0 } t && t != r.S("title")) { await c.Db.Update("node", n, new Row { ["title"] = t }); await c.Db.Exec("UPDATE {node_revision} SET [title]=@t WHERE [id]=(SELECT [vid] FROM {node} WHERE [id]=@n)", new { t, n }); } } c.Site.Invalidate(); c.Msg(c.T("The book order has been saved.")); return c.Redirect("admin/content/book/" + c.Id); }
        return new Page(all[0].R.S("title"), Ui.Form(c, Ui.Table(new[] { "Title", "Weight" }.Select(c.T), all.Select(x => new[] { $"<span style=\"--depth:{x.D}\" class=\"indent\"><input name=\"t{x.R.L("nid")}\" value=\"{H(x.R.S("title"))}\" aria-label=\"{H(c.T("Title"))}\"></span>", $"<input class=\"w\" type=\"number\" name=\"w{x.R.L("nid")}\" value=\"{x.R.L("weight")}\" aria-label=\"{H(c.T("Weight"))}\">" }), ""), "Save book pages")) { Crumbs = [("Content", "admin/content"), ("Books", "admin/content/book")] };
    }

    // ---- forum --------------------------------------------------------------------------------------------------------------
    private static async Task<Page?> Forum(Ctx c, long tid)
    {
        var tree = await Taxonomy.Tree(c.Site, "forums"); var me = tid == 0 ? null : tree.FirstOrDefault(t => t.R.L("id") == tid)?.R ?? throw new NotFound(); var rows = new List<string[]>();
        foreach (var t in tree.Where(t => tid == 0 || t.R.L("parent") == tid))
        {
            var ids = string.Join(",", await Taxonomy.Under(c.Site, t.R.L("id"))); if (t.R.S("format") == "container") { rows.Add([$"<b style=\"--depth:{t.Depth}\" class=\"indent\">{H(t.R.S("name"))}</b>", "", "", ""]); continue; }
            var s = await c.Db.One($"SELECT COUNT(*) AS topics FROM {{node}} n WHERE n.[status]=1 AND n.[id] IN (SELECT [nid] FROM {{taxonomy_index}} WHERE [tid] IN ({ids}))"); var posts = Val.Lng(await c.Db.Scalar($"SELECT COUNT(*) FROM {{comment}} WHERE [status]=1 AND [nid] IN (SELECT [nid] FROM {{taxonomy_index}} WHERE [tid] IN ({ids}))")) + s!.L("topics");
            var last = await c.Db.One($"SELECT n.[id],n.[title],n.[changed],n.[uid],u.[name] AS author FROM {{node}} n LEFT JOIN {{users}} u ON u.[id]=n.[uid] WHERE n.[status]=1 AND n.[id] IN (SELECT [nid] FROM {{taxonomy_index}} WHERE [tid] IN ({ids})) ORDER BY n.[changed] DESC{c.Db.Limit(1)}");
            rows.Add([$"<div style=\"--depth:{t.Depth}\" class=\"indent\"><a href=\"{c.U("forum/" + t.R.L("id"))}\"><b>{H(t.R.S("name"))}</b></a><br><small>{H(t.R.S("description"))}</small></div>", s.S("topics"), posts.ToString(), last == null ? "n/a" : $"{Pages.Content.Ago(c, last.L("changed"))} {H(c.T("by"))} {await NodeView.Who(c, last.L("uid"), last.S("author"))}"]);
        }
        var html = tid > 0 ? Add(c, "forum", "Add new Forum topic") : ""; if (rows.Count > 0) html += Ui.Table(new[] { "Forum", "Topics", "Posts", "Last post" }.Select(c.T), rows, "");
        if (tid > 0)
        {
            var page = (int)Math.Max(1, Val.Lng(c.Query("page"))); const string w = "n.[status]=1 AND n.[id] IN (SELECT [nid] FROM {taxonomy_index} WHERE [tid]=@t)"; var size = (int)Math.Clamp(Val.Lng(await c.Site.Var("forum_per_page", "25")), 5, 100); var topics = new List<string[]>();
            foreach (var n in await c.Db.Query($"SELECT n.[id],n.[title],n.[uid],n.[created],n.[changed],n.[sticky],u.[name] AS author,(SELECT COUNT(*) FROM {{comment}} k WHERE k.[nid]=n.[id] AND k.[status]=1) AS replies,(SELECT MAX(k.[created]) FROM {{comment}} k WHERE k.[nid]=n.[id] AND k.[status]=1) AS last FROM {{node}} n LEFT JOIN {{users}} u ON u.[id]=n.[uid] WHERE {w} ORDER BY n.[sticky] DESC,n.[changed] DESC{c.Db.Limit(size, (page - 1) * size)}", new { t = tid }))
                topics.Add([$"{When(n.B("sticky"), $"<span class=\"badge\">{H(c.T("Sticky"))}</span> ")}<a href=\"{await Paths.Url(c, "node/" + n.L("id"))}\">{H(n.S("title"))}</a><br><small>{H(c.T("By"))} {await NodeView.Who(c, n.L("uid"), n.S("author"))} {Pages.Content.Ago(c, n.L("created"))}</small>", n.S("replies"), n.L("last") == 0 ? "n/a" : Pages.Content.Ago(c, n.L("last"))]);
            html += Ui.Table(new[] { "Topic", "Replies", "Last reply" }.Select(c.T), topics, c.T("There are no topics in this forum yet.")) + Ui.Pager(c, await Nodes.Count(c.Site, w, new { t = tid }), page, size);
        }
        return new Page(me?.S("name") ?? c.T("Forums"), html == "" ? $"<p>{H(c.T("No forums defined"))}</p>" : html) { Crumbs = tid > 0 ? [("Forums", "forum")] : [], Description = me?.S("description") ?? "" };
    }
    private static async Task<Page?> AdminForums(Ctx c)
    {
        var v = await Taxonomy.Vocab(c.Site, "forums") ?? throw new UserError("The Forums vocabulary is missing. Uninstall the Forum module and install it again."); var id = Val.Lng(c.Query("edit")); var cur = id > 0 ? await c.Db.One("SELECT * FROM {taxonomy_term_data} WHERE [id]=@id AND [vid]=@v", new { id, v = v.L("id") }) ?? throw new NotFound() : new Row();
        if (c.IsPost)
        {
            if (c.F("_del") != "") { await StructurePages.DropTerm(c, Val.Lng(c.F("_del"))); c.Msg(c.T("Forum deleted.")); return c.Redirect("admin/structure/forum"); } if (c.F("_set") != "") { await c.Site.SetVar("forum_per_page", c.F("forum_per_page")); c.Msg(c.T("The configuration options have been saved.")); return c.Redirect("admin/structure/forum"); }
            if (c.F("name").Trim() == "") throw new UserError("Name the forum."); if (id > 0 && Val.Lng(c.F("parent")) == id) throw new UserError("A forum can't be inside itself."); var row = new Row { ["vid"] = v.L("id"), ["name"] = c.F("name").Trim(), ["description"] = c.F("description"), ["parent"] = Val.Lng(c.F("parent")), ["weight"] = Val.Lng(c.F("weight")), ["format"] = c.F("kind") == "container" ? "container" : "" };
            if (id > 0) await c.Db.Update("taxonomy_term_data", id, row); else await c.Db.Insert("taxonomy_term_data", row); c.Site.Invalidate(); c.Msg(c.T("Forum saved.")); return c.Redirect("admin/structure/forum");
        }
        var tree = await Taxonomy.Tree(c.Site, "forums");
        return new Page("Forums", $"<p>{H(c.T("Forums contain forum topics. Use containers to group related forums."))}</p>" + Ui.Table(new[] { "Name", "Operations" }.Select(c.T), tree.Select(t => new[] { $"<span style=\"--depth:{t.Depth}\" class=\"indent\">{H(t.R.S("name"))}{When(t.R.S("format") == "container", $" <small>({H(c.T("container"))})</small>")}</span>", $"<a href=\"?edit={t.R.L("id")}\">{H(c.T("edit"))}</a> {Ui.Button(c, "admin/structure/forum", "delete", "linkish", "Delete this forum? Its topics stay, without a forum.", Ui.Hidden("_del", t.R.L("id")))}" }), c.T("There are no existing containers or forums."))
            + Ui.Card(c.T(id > 0 ? "Edit forum" : "Add forum or container"), Ui.Form(c, "<div class=\"fields\">" + Ui.Text(c, "name", "Name", cur.S("name"), "", "text", true) + Ui.Select(c, "kind", "Kind", cur.S("format"), [("", c.T("Forum")), ("container", c.T("Container"))]) + Ui.Select(c, "parent", "Parent", cur.S("parent"), tree.Where(t => t.R.L("id") != id).Select(t => (t.R.S("id"), new string('-', t.Depth) + t.R.S("name"))).Prepend(("0", "<root>"))) + Ui.Text(c, "weight", "Weight", cur.L("weight"), "", "number") + "</div>" + Ui.Area(c, "description", "Description", cur.S("description"), "", 2))) + Ui.Card(c.T("Settings"), Ui.Form(c, Ui.Hidden("_set", 1) + Ui.Select(c, "forum_per_page", "Topics per page", await c.Site.Var("forum_per_page", "25"), new[] { "10", "25", "50", "75", "100" }.Select(x => (x, x))), "Save configuration"))) { Crumbs = [("Structure", "admin/structure")] };
    }

    // ---- poll --------------------------------------------------------------------------------------------------------------------
    public static List<string> PollErrors(Ctx c) => c.Form.Keys.Where(k => k.StartsWith("choice.")).Count(k => c.F(k).Trim() != "") < 2 ? [c.T("You must fill in at least two choices.")] : [];
    public static async Task<string> PollFields(Ctx c, long nid)
    {
        var ch = nid == 0 ? [] : await c.Db.Query("SELECT * FROM {poll_choice} WHERE [nid]=@n ORDER BY [weight],[id]", new { n = nid }); var i = 0; string One(string key, string label) => $"<div class=\"multi-item\"><span class=\"handle\" aria-hidden=\"true\">⠿</span><div><input name=\"choice.{key}\" value=\"{H(label)}\" aria-label=\"{H(c.T("Choice"))}\" maxlength=\"200\"></div></div>"; var body = Join(ch, r => One("e" + r.L("id"), r.S("label"))); for (i = ch.Count; i < Math.Max(2, ch.Count); i++) body += One("n" + i, c.F("choice.n" + i));
        return $"<div class=\"field wide\"><label>{H(c.T("Choices"))}</label><div class=\"multi\" data-multi=\"choice\"><div class=\"multi-items\">{body}</div><template>{One("n__k__", "")}</template><button type=\"button\" class=\"btn btn-sm\" data-another>{H(c.T("Add another choice"))}</button></div></div>";
    }
    public static async Task SavePoll(Ctx c, long nid)
    {
        var w = 0; var keep = new HashSet<long>(); var had = (await c.Db.Query("SELECT [id] FROM {poll_choice} WHERE [nid]=@n", new { n = nid })).Select(r => r.L("id")).ToHashSet();
        foreach (var k in c.Form.Keys.Where(k => k.StartsWith("choice."))) { var v = c.F(k).Trim(); if (v == "") continue; var row = new Row { ["nid"] = nid, ["label"] = v, ["weight"] = w++ }; if (k.StartsWith("choice.e") && long.TryParse(k[8..], out var id) && had.Contains(id)) { await c.Db.Update("poll_choice", id, row); keep.Add(id); } else { row["votes"] = 0; keep.Add(await c.Db.Insert("poll_choice", row)); } }
        foreach (var id in had.Except(keep)) { await c.Db.Exec("DELETE FROM {poll_vote} WHERE [choice]=@id", new { id }); await c.Db.Exec("DELETE FROM {poll_choice} WHERE [id]=@id", new { id }); }
    }
    private static (string, Row) Me(Ctx c, long nid) => c.Uid > 0 ? ("[nid]=@n AND [uid]=@u", new Row { ["n"] = nid, ["u"] = c.Uid }) : ("[nid]=@n AND [uid]=0 AND [hostname]=@h", new Row { ["n"] = nid, ["h"] = c.Ip });
    public static async Task<string> PollBox(Ctx c, Node n)
    {
        var (w, a) = Me(c, n.Id); c.NoCache = true; var mine = await c.Db.One("SELECT * FROM {poll_vote} WHERE " + w, a); var ch = await c.Db.Query("SELECT p.*,(SELECT COUNT(*) FROM {poll_vote} v WHERE v.[choice]=p.[id]) AS n FROM {poll_choice} p WHERE p.[nid]=@n ORDER BY p.[weight],p.[id]", new { n = n.Id });
        if (mine == null && c.Can("vote on polls")) return Ui.Form(c, $"<div class=\"poll-choices\">{Join(ch, r => $"<label><input type=\"radio\" name=\"choice\" value=\"{r.L("id")}\" required> {H(r.S("label"))}</label>")}</div>", "Vote", c.U($"node/{n.Id}/vote"));
        var sum = ch.Sum(r => r.L("n")); return Ui.Bars(c, ch.Select(r => (r.S("label"), (decimal)r.L("n"))).ToList(), false) + $"<p>{H(c.T("Total votes"))}: {sum}</p>" + When(mine != null && c.Can("cancel own vote"), Ui.Button(c, $"node/{n.Id}/cancel-vote", "Cancel your vote", "btn btn-sm"));
    }
    private static async Task<Page?> Vote(Ctx c)
    {
        var (w, a) = Me(c, c.Id); if (await c.Db.One("SELECT [id] FROM {poll_vote} WHERE " + w, a) != null) throw new UserError("You have already voted."); if (await Nodes.Load(c.Site, c.Id) is not { } n || !Nodes.CanView(c, n)) throw new NotFound(); if (await c.Db.One("SELECT [id] FROM {poll_choice} WHERE [id]=@id AND [nid]=@n", new { id = Val.Lng(c.F("choice")), n = c.Id }) == null) throw new UserError("Choose an answer.");
        await c.Db.Insert("poll_vote", new Row { ["nid"] = c.Id, ["choice"] = Val.Lng(c.F("choice")), ["uid"] = c.Uid, ["hostname"] = c.Ip, ["created"] = Site.Now }); c.Msg(c.T("Your vote was recorded.")); return c.Redirect("node/" + c.Id);
    }
    private static async Task<Page?> CancelVote(Ctx c) { var (w, a) = Me(c, c.Id); await c.Db.Exec("DELETE FROM {poll_vote} WHERE " + w, a); c.Msg(c.T("Your vote was cancelled.")); return c.Redirect("node/" + c.Id); }
    private static async Task<Page?> Polls(Ctx c) { var h = await NodeView.Teasers(c, "n.[type]='poll' AND n.[status]=1", null, "n.[created] DESC", await PerPage(c.Site)); return new Page(c.T("Polls"), Add(c, "poll", "Create a poll") + (h == "" ? $"<p>{H(c.T("No polls yet."))}</p>" : h)); }

    // ---- aggregator ------------------------------------------------------------------------------------------------------------------
    private static async Task<Row> FeedRow(Ctx c) => await c.Db.One("SELECT * FROM {aggregator_feed} WHERE [id]=@id", new { id = c.Id }) ?? throw new NotFound();
    private static async Task<Page?> News(Ctx c, long feed)
    {
        var page = (int)Math.Max(1, Val.Lng(c.Query("page"))); var w = feed > 0 ? "WHERE i.[feed_id]=@f" : ""; object? a = feed > 0 ? new { f = feed } : null; var rows = await c.Db.Query($"SELECT i.*, f.[title] AS source FROM {{aggregator_item}} i JOIN {{aggregator_feed}} f ON f.[id]=i.[feed_id] {w} ORDER BY i.[created] DESC{c.Db.Limit(20, (page - 1) * 20)}", a); var total = Val.Lng(await c.Db.Scalar($"SELECT COUNT(*) FROM {{aggregator_item}} i {w}", a));
        return new Page(feed > 0 ? (await FeedRow(c)).S("title") : c.T("Feed aggregator"), rows.Count == 0 ? $"<p>{H(c.T("No news yet."))}</p>" : Join(rows, r => $"<article class=\"feed-item\"><h3><a href=\"{H(r.S("link"))}\" rel=\"noopener\">{H(r.S("title"))}</a></h3><p class=\"submitted\"><a href=\"{c.U("aggregator/sources/" + r.L("feed_id"))}\">{H(r.S("source"))}</a> · {Pages.Content.Ago(c, r.L("created"))}</p><div>{Clean(r.S("description"))}</div></article>") + Ui.Pager(c, total, page, 20));
    }
    private static async Task<Page?> Feeds(Ctx c)
    {
        if (c.IsPost)
        {
            var url = c.F("url").Trim(); if (c.F("title").Trim() == "" || !Regex.IsMatch(url, "^https?://")) throw new UserError("Enter a title and a full address starting with http:// or https://."); if (await c.Db.One("SELECT [id] FROM {aggregator_feed} WHERE [url]=@u", new { u = url }) != null) throw new UserError("That feed is already in the list.");
            await c.Db.Insert("aggregator_feed", new Row { ["title"] = c.F("title").Trim(), ["url"] = url, ["refresh"] = Val.Lng(c.F("refresh")), ["checked"] = 0, ["link"] = "", ["description"] = "" }); c.Msg(c.T("The feed has been added.")); return c.Redirect("admin/config/services/aggregator");
        }
        var rows = await c.Db.Query("SELECT f.*,(SELECT COUNT(*) FROM {aggregator_item} i WHERE i.[feed_id]=f.[id]) AS n FROM {aggregator_feed} f ORDER BY f.[title]");
        return new Page("Feed aggregator", Ui.Table(new[] { "Title", "Items", "Last update", "Operations" }.Select(c.T), rows.Select(r => new[] { $"<a href=\"{c.U("aggregator/sources/" + r.L("id"))}\">{H(r.S("title"))}</a>", r.S("n"), r.L("checked") == 0 ? H(c.T("never")) : Pages.Content.Ago(c, r.L("checked")), Ui.Button(c, $"admin/config/services/aggregator/{r.L("id")}/update", "update items", "linkish") + " " + Ui.Button(c, $"admin/config/services/aggregator/{r.L("id")}/delete", "delete", "linkish", "Delete this feed and its items?") }), c.T("No feeds available."))
            + Ui.Card(c.T("Add feed"), Ui.Form(c, "<div class=\"fields\">" + Ui.Text(c, "title", "Title", "", "", "text", true) + Ui.Text(c, "url", "URL", "", "The fully-qualified URL of the feed.", "url", true) + Ui.Select(c, "refresh", "Update interval", "3600", [("900", "15 min"), ("1800", "30 min"), ("3600", "1 hour"), ("21600", "6 hours"), ("86400", "1 day"), ("604800", "1 week")]) + "</div>"))) { Crumbs = [("Configuration", "admin/config")] };
    }
    public static async Task<int> Refresh(Site s, Row feed)
    {
        XDocument x; try { using var st = await s.Manager.Clients.CreateClient("api").GetStreamAsync(feed.S("url")); x = await XDocument.LoadAsync(st, LoadOptions.None, default); } catch (Exception e) when (e is HttpRequestException or System.Xml.XmlException or TaskCanceledException) { await s.Log("aggregator", $"The feed from {feed.S("title")} couldn't be read: {e.Message}", 0, "warning"); throw new UserError($"The feed from {feed.S("title")} couldn't be read."); }
        var n = 0; static string V(XElement e, params string[] names) => names.Select(k => e.Elements().FirstOrDefault(y => y.Name.LocalName == k)?.Value).FirstOrDefault(v => !string.IsNullOrWhiteSpace(v))?.Trim() ?? "";
        foreach (var i in x.Descendants().Where(e => e.Name.LocalName is "item" or "entry").Take(100))
        {
            var link = V(i, "link"); if (link == "") link = i.Elements().FirstOrDefault(e => e.Name.LocalName == "link")?.Attribute("href")?.Value ?? ""; if (!Regex.IsMatch(link, "^https?://")) link = ""; var guid = V(i, "guid", "id"); if (guid == "") guid = link; if (guid.Length > 250) guid = guid[..250]; if (guid == "" || await s.Db.One("SELECT [id] FROM {aggregator_item} WHERE [feed_id]=@f AND [guid]=@g", new { f = feed.L("id"), g = guid }) != null) continue;
            var title = Plain(V(i, "title"), 240); await s.Db.Insert("aggregator_item", new Row { ["feed_id"] = feed.L("id"), ["title"] = title == "" ? link : title, ["link"] = link.Length > 255 ? "" : link, ["author"] = Plain(V(i, "creator", "author"), 200), ["description"] = V(i, "description", "summary", "encoded", "content"), ["created"] = DateTimeOffset.TryParse(V(i, "pubDate", "published", "updated", "date"), CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var d) ? d.ToUnixTimeSeconds() : Site.Now, ["guid"] = guid }); n++;
        }
        await s.Db.Update("aggregator_feed", feed.L("id"), new Row { ["checked"] = Site.Now }); return n;
    }

    // ---- contact ------------------------------------------------------------------------------------------------------------------------
    private static string ContactFields(Ctx c, string more) => (c.Uid > 0 ? "" : Ui.Text(c, "name", "Your name", c.F("name"), "", "text", true) + Ui.Text(c, "mail", "Your e-mail address", c.F("mail"), "", "email", true)) + Ui.Text(c, "subject", "Subject", c.F("subject"), "", "text", true) + more + Ui.Area(c, "message", "Message", c.F("message"), "", 7) + (c.Uid > 0 ? Ui.Check(c, "copy", "Send yourself a copy.", false) : "") + "<div class=\"trap\" aria-hidden=\"true\"><input name=\"_website\" tabindex=\"-1\" autocomplete=\"off\"></div>";
    private static async Task<(string From, string Body, string Subject)> Letter(Ctx c)
    {
        var name = c.Uid > 0 ? c.User.Name : c.F("name").Trim(); var mail = c.Uid > 0 ? c.User.Email : c.F("mail").Trim(); if (name == "" || !Regex.IsMatch(mail, @"^[^@\s]+@[^@\s]+\.[^@\s]+$")) throw new UserError("Enter your name and a valid email address."); var subject = Regex.Replace(c.F("subject"), @"[\r\n]+", " ").Trim(); if (subject == "" || c.F("message").Trim() == "") throw new UserError("Fill in the subject and the message.");
        await Pages.Content.Flood(c, "contact", (int)Val.Lng(await c.Site.Var("contact_threshold_limit", "5"))); return (mail, $"{name} ({mail}) sent a message using the contact form at {c.BaseUrl}/contact.\n\n{c.F("message")}", subject);
    }
    private static async Task<Page?> Contact(Ctx c)
    {
        var cats = await c.Db.Query("SELECT * FROM {contact} ORDER BY [weight],[category]"); if (cats.Count == 0) throw new UserError("The contact form has not been configured.");
        if (c.IsPost)
        {
            if (c.F("_website") != "") return c.Redirect(""); var cat = cats.Count == 1 ? cats[0] : cats.FirstOrDefault(x => x.S("id") == c.F("cid")) ?? throw new UserError("You must select a valid category."); var (from, body, sub) = await Letter(c); foreach (var to in cat.S("recipients").Split(',', '\n').Select(x => x.Trim()).Where(x => x != "")) await Mail.Queue(c.Site, to, $"[{cat.S("category")}] {sub}", body);
            if (c.Form["copy"].LastOrDefault() == "1") await Mail.Queue(c.Site, from, $"[{cat.S("category")}] {sub}", body); if (cat.Has("reply")) await Mail.Queue(c.Site, from, $"[{cat.S("category")}] {sub}", cat.S("reply")); await c.Site.Log("mail", $"{from} sent an e-mail regarding {cat.S("category")}.", c.Uid); c.Msg(c.T("Your message has been sent.")); return c.Redirect("");
        }
        var sel = cats.Count == 1 ? "" : Ui.Select(c, "cid", "Category", cats.FirstOrDefault(x => x.B("selected"))?.S("id") ?? "", cats.Select(x => (x.S("id"), c.T(x.S("category")))).Prepend(("", c.T("- Please choose -"))), "", true); return new Page(c.T("Contact"), Ui.Form(c, ContactFields(c, sel), "Send message"));
    }
    private static async Task<Page?> ContactUser(Ctx c)
    {
        var u = await c.Site.LoadUser(c.Id); if (u.Id == 0 || u.Id == c.Uid || await c.Site.Var("user_contact_" + u.Id, await c.Site.Var("contact_default_status", "1")) != "1") throw new NotFound();
        if (c.IsPost) { if (c.F("_website") != "") return c.Redirect(""); var (from, body, sub) = await Letter(c); await Mail.Queue(c.Site, u.Email, $"[{await c.Site.Var("site_name")}] {sub}", body); if (c.Form["copy"].LastOrDefault() == "1") await Mail.Queue(c.Site, from, sub, body); c.Msg(c.T("Your message has been sent.")); return c.Redirect("user/" + u.Id); }
        return new Page($"{c.T("Contact")} {u.Name}", Ui.Form(c, ContactFields(c, ""), "Send message")) { Tabs = await UserPages.Tabs(c, u.Id) };
    }
    private static async Task<Page?> Categories(Ctx c)
    {
        var r = c.Id > 0 ? await c.Db.One("SELECT * FROM {contact} WHERE [id]=@id", new { id = c.Id }) ?? throw new NotFound() : new Row();
        if (c.IsPost)
        {
            var to = c.F("recipients").Split(',', '\n').Select(x => x.Trim()).Where(x => x != "").ToList(); if (c.F("category").Trim() == "" || to.Count == 0 || to.Any(x => !x.Contains('@'))) throw new UserError("Enter a category name and at least one valid email address."); var sel = c.Form["selected"].LastOrDefault() == "1"; if (sel) await c.Db.Exec("UPDATE {contact} SET [selected]=0");
            var row = new Row { ["category"] = c.F("category").Trim(), ["recipients"] = string.Join(", ", to), ["reply"] = c.F("reply"), ["weight"] = Val.Lng(c.F("weight")), ["selected"] = sel }; if (c.Id > 0) await c.Db.Update("contact", c.Id, row); else await c.Db.Insert("contact", row); c.Msg(c.T("Category saved.")); return c.Redirect("admin/structure/contact");
        }
        var rows = await c.Db.Query("SELECT * FROM {contact} ORDER BY [weight],[category]");
        return new Page(c.Id > 0 ? "Edit contact category" : "Contact form", When(c.Id == 0, Ui.Table(new[] { "Category", "Recipients", "Selected", "Operations" }.Select(c.T), rows.Select(x => new[] { H(x.S("category")), H(x.S("recipients")), H(c.T(x.B("selected") ? "Yes" : "No")), $"<a href=\"{c.U("admin/structure/contact/edit/" + x.L("id"))}\">{H(c.T("edit"))}</a> {Ui.Button(c, "admin/structure/contact/delete/" + x.L("id"), "delete", "linkish", "Delete this category?")}" }), c.T("No categories available.")))
            + Ui.Card(c.T(c.Id > 0 ? "Category" : "Add category"), Ui.Form(c, Ui.Text(c, "category", "Category", r.S("category"), "Example: 'website feedback' or 'product information'.", "text", true) + Ui.Area(c, "recipients", "Recipients", r.S("recipients"), "Separate multiple recipients with a comma.", 2) + Ui.Area(c, "reply", "Auto-reply", r.S("reply"), "Optional auto-reply. Leave empty if you do not want to send the user an auto-reply message.", 4) + Ui.Text(c, "weight", "Weight", r.L("weight"), "", "number") + Ui.Check(c, "selected", "Selected by default", r.B("selected")))))
        { Crumbs = [("Structure", "admin/structure"), .. c.Id > 0 ? new[] { ("Contact form", "admin/structure/contact") } : []] };
    }

    // ---- statistics --------------------------------------------------------------------------------------------------------------------------
    public static async Task CountView(Ctx c, long nid)
    {
        if (await c.Site.Var("statistics_count_content_views", "1") != "1" || c.Http.Request.Method == "HEAD") return; c.NoCache = true;
        if (await c.Db.Exec("UPDATE {node_counter} SET [totalcount]=[totalcount]+1,[daycount]=[daycount]+1,[seen]=@t WHERE [nid]=@n", new { t = Site.Now, n = nid }) == 0) await c.Db.Insert("node_counter", new Row { ["nid"] = nid, ["totalcount"] = 1, ["daycount"] = 1, ["seen"] = Site.Now });
    }
    public static async Task Access(Ctx c, long ms)
    {
        if (!await c.Site.On("statistics") || await c.Site.Var("statistics_enable_access_log", "0") != "1") return; var rf = c.Http.Request.Headers.Referer.ToString();
        try { await c.Db.Insert("accesslog", new Row { ["sid"] = "", ["title"] = "", ["path"] = c.Path.Length > 250 ? c.Path[..250] : c.Path, ["url"] = rf.Length > 250 ? rf[..250] : rf, ["hostname"] = c.Ip, ["uid"] = c.Uid, ["timer"] = ms, ["created"] = Site.Now }); } catch (System.Data.Common.DbException) { /* never break a page for a statistic */ }
    }
}

/// <summary>Drupal's actions and triggers: when an event happens, run the actions assigned to it.</summary>
public static class Actions
{
    public static readonly Dictionary<string, (string Title, string Group)> Events = new()
    {
        ["node_insert"] = ("After saving new content", "Content"), ["node_update"] = ("After saving updated content", "Content"), ["node_delete"] = ("After deleting content", "Content"), ["comment_insert"] = ("After saving a new comment", "Comment"), ["comment_update"] = ("After saving an updated comment", "Comment"), ["comment_delete"] = ("After deleting a comment", "Comment"),
        ["user_insert"] = ("After creating a new user account", "User"), ["user_update"] = ("After updating a user account", "User"), ["user_delete"] = ("After a user has been deleted", "User"), ["user_login"] = ("After a user has logged in", "User"), ["user_logout"] = ("After a user has logged out", "User"), ["webform_submit"] = ("After a form has been submitted", "Forms"), ["cron"] = ("When cron runs", "System")
    };
    public static readonly Dictionary<string, (string Title, string On, bool Advanced)> Known = new()
    {
        ["publish"] = ("Publish content", "Content", false), ["unpublish"] = ("Unpublish content", "Content", false), ["sticky"] = ("Make content sticky", "Content", false), ["unsticky"] = ("Make content unsticky", "Content", false), ["promote"] = ("Promote content to front page", "Content", false), ["demote"] = ("Remove content from front page", "Content", false), ["author"] = ("Change the author of content", "Content", true), ["unpublish_words"] = ("Unpublish content containing keyword(s)", "Content", true),
        ["comment_publish"] = ("Publish comment", "Comment", false), ["comment_unpublish"] = ("Unpublish comment", "Comment", false), ["user_block"] = ("Block current user", "", false), ["ip_ban"] = ("Ban IP address of commenter", "Comment", false), ["mail"] = ("Send e-mail", "", true), ["log"] = ("Write to the log", "", true), ["webhook"] = ("Send the details to a web address", "", true)
    };
    public static async Task Trigger(Site s, string hook, object? what, long uid)
    {
        if (!await s.On("trigger")) return; var list = await s.Cached("trigger:" + hook, () => s.Db.Query("SELECT a.* FROM {trigger_assignments} t JOIN {actions} a ON a.[id]=t.[aid] WHERE t.[hook]=@h ORDER BY t.[weight],t.[id]", new { h = hook }));
        foreach (var a in list) try { await Run(s, a, what, uid, hook); } catch (Exception e) when (e is UserError or HttpRequestException or System.Data.Common.DbException) { await s.Log("actions", $"{a.S("label")}: {e.Message}", uid, "error"); }
    }
    private static async Task<string> Tokens(Site s, string t, object? what, long uid)
    {
        var u = await s.LoadUser(uid); t = t.Replace("[site:name]", await s.Var("site_name")).Replace("[user:name]", u.Name).Replace("[user:mail]", u.Email).Replace("[date]", await Dates.Unix(s, Site.Now));
        if (what is Node n) t = t.Replace("[node:title]", n.Title).Replace("[node:type]", n.Type).Replace("[node:nid]", n.Id.ToString()).Replace("[node:url]", $"{await s.Var("site_url")}/node/{n.Id}").Replace("[node:author]", n.Author); if (what is Row r) t = Regex.Replace(t, @"\[(?:comment|account|submission):(\w+)\]", m => r.S(m.Groups[1].Value)); return t;
    }
    public static async Task Run(Site s, Row a, object? what, long uid, string hook = "")
    {
        var p = a.Has("params") ? JsonSerializer.Deserialize<Dictionary<string, string>>(a.S("params")) ?? [] : []; string P(string k) => p.GetValueOrDefault(k, ""); var n = what as Node; var r = what as Row; async Task Set(string col, long v) { if (n == null) return; if (col == "status" && v == 1 && await Workflows.For(s, n.Type) != null) { await s.Log("actions", $"{n.Title} wasn't published: it follows an approval workflow.", uid, "warning"); return; } await s.Db.Update("node", n.Id, new Row { [col] = v }); s.Invalidate(); }
        switch (a.S("type"))
        {
            case "publish": await Set("status", 1); break; case "unpublish": await Set("status", 0); break; case "sticky": await Set("sticky", 1); break; case "unsticky": await Set("sticky", 0); break; case "promote": await Set("promote", 1); break; case "demote": await Set("promote", 0); break;
            case "author": if (await s.Db.One("SELECT [id] FROM {users} WHERE [name]=@n", new { n = P("author") }) is { } u) await Set("uid", u.L("id")); break;
            case "unpublish_words": if (n != null && P("keywords").Split(',').Select(w => w.Trim()).Any(w => w != "" && (n.Title + " " + n.Text()).Contains(w, StringComparison.OrdinalIgnoreCase))) await Set("status", 0); break;
            case "comment_publish" or "comment_unpublish": if (r != null && r.ContainsKey("nid")) { await s.Db.Update("comment", r.L("id"), new Row { ["status"] = a.S("type") == "comment_publish" }); s.Invalidate(); } break;
            case "user_block": if (uid > 1) await s.Db.Update("users", uid, new Row { ["active"] = 0, ["stamp"] = Passwords.Random(8) }); break;
            case "ip_ban": if (r?.S("hostname") is { Length: > 0 } ip && await s.Db.One("SELECT [id] FROM {blocked_ips} WHERE [ip]=@ip", new { ip }) == null) { await s.Db.Insert("blocked_ips", new Row { ["ip"] = ip }); s.Invalidate(); } break;
            case "mail": { var to = P("recipient") == "[author]" && n != null ? (await s.LoadUser(n.Uid)).Email : await Tokens(s, P("recipient"), what, uid); if (to != "") await Mail.Queue(s, to, await Tokens(s, P("subject"), what, uid), await Tokens(s, P("message"), what, uid)); break; }
            case "log": await s.Log("actions", await Tokens(s, P("message"), what, uid), uid); break;
            case "webhook": if (Regex.IsMatch(P("url"), "^https?://")) { object body = n != null ? new { hook, id = n.Id, type = n.Type, title = n.Title } : new { hook, data = r?.Where(k => k.Key is not ("pass" or "stamp")).ToDictionary(k => k.Key, k => Val.Str(k.Value)) }; using var x = await s.Manager.Clients.CreateClient("api").PostAsync(P("url"), new StringContent(JsonSerializer.Serialize(body), Encoding.UTF8, "application/json")); } break;
        }
    }
}
