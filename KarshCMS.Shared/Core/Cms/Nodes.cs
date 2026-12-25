namespace KarshCMS.Core.Cms;

public sealed class NodeType
{
    public string Type = "", Name = "", Description = "", Help = "", TitleLabel = "Title"; public bool Custom = true, Locked; public Dictionary<string, string> S = [];
    public string Set(string k, string d = "") => S.TryGetValue(k, out var v) && v != "" ? v : d;
    public bool On(string k, bool d = false) => S.TryGetValue(k, out var v) ? v == "1" : d;
}

public sealed class Node
{
    public long Id, Vid, Uid, Created, Changed, TnId; public string Type = "", Lang = "und", Title = "", Log = ""; public bool Status = true, Promote, Sticky; public int Comment;
    /// <summary>For an approval workflow: the state to go to ("=" leaves it alone), and the note that goes with it.</summary>
    public string Goal = "", Note = "";
    public Dictionary<string, List<Row>> F = []; public string Author = "";
    public Node() { }
    public Node(Row r) { Id = r.L("id"); Vid = r.L("vid"); Uid = r.L("uid"); Created = r.L("created"); Changed = r.L("changed"); TnId = r.L("tnid"); Type = r.S("type"); Lang = r.S("language"); Title = r.S("title"); Status = r.B("status"); Promote = r.B("promote"); Sticky = r.B("sticky"); Comment = (int)r.L("comment"); Author = r.S("author"); }
    public string Text(string field = "body", string col = "value") => F.GetValueOrDefault(field)?.FirstOrDefault()?.S(col) ?? "";
}

public static class Nodes
{
    private static readonly string[] Owned = ["blog", "book", "forum", "poll"];
    /// <summary>Content types whose module is turned off, such as polls without the Poll module.</summary>
    public static async Task<List<string>> Resting(Site s) { var on = await s.ModulesOn(); return Owned.Where(t => !on.Contains(t)).ToList(); }
    /// <summary>The same as a condition on node n.</summary>
    public static async Task<string> Shown(Site s) { var l = await Resting(s); return l.Count == 0 ? "" : $" AND n.[type] NOT IN ({string.Join(",", l.Select(t => $"'{t}'"))})"; }
    /// <summary>
    /// A condition on node n: of content in several languages, only the version for this visitor. Without one the original is listed, so nothing disappears.
    /// </summary>
    public static string Only(Ctx c) => !c.Multi || !Regex.IsMatch(c.Lang, "^[a-zA-Z0-9-]+$") ? "" : $" AND (n.[tnid]=0 OR n.[tnid] IS NULL OR n.[language]='{c.Lang}' OR n.[id]=n.[tnid] AND NOT EXISTS (SELECT 1 FROM {{node}} tr WHERE tr.[tnid]=n.[tnid] AND tr.[language]='{c.Lang}' AND tr.[status]=1))";
    public static Task<Dictionary<string, NodeType>> Types(Site s) => s.Cached("node_types_on", async () => { var rest = await Resting(s); return (await AllTypes(s)).Where(t => !rest.Contains(t.Key)).ToDictionary(t => t.Key, t => t.Value); });
    public static Task<Dictionary<string, NodeType>> AllTypes(Site s) => s.Cached("node_types", async () => (await s.Db.Query("SELECT * FROM {node_type} ORDER BY [name]")).ToDictionary(r => r.S("type"), r => new NodeType
    { Type = r.S("type"), Name = r.S("name"), Description = r.S("description"), Help = r.S("help"), TitleLabel = r.S("title_label") is { Length: > 0 } t ? t : "Title", Custom = r.B("custom"), Locked = r.B("locked"), S = r.Has("settings") ? JsonSerializer.Deserialize<Dictionary<string, string>>(r.S("settings")) ?? [] : [] }));

    public static async Task SaveType(Site s, NodeType t, bool body = true)
    {
        if (!Regex.IsMatch(t.Type, "^[a-z][a-z0-9_]{0,31}$")) throw new UserError("The machine name must start with a letter and contain only small letters, numbers and underscores.");
        var row = new Row { ["type"] = t.Type, ["name"] = t.Name, ["description"] = t.Description, ["help"] = t.Help, ["title_label"] = t.TitleLabel, ["custom"] = t.Custom, ["locked"] = t.Locked, ["settings"] = JsonSerializer.Serialize(t.S) };
        if (await s.Db.One("SELECT [id] FROM {node_type} WHERE [type]=@t", new { t = t.Type }) is { } old) { await s.Db.Update("node_type", old.L("id"), row); s.Invalidate(); return; }
        await s.Db.Insert("node_type", row); s.Invalidate(); if (body) await AddBody(s, t.Type);
    }
    public static async Task AddBody(Site s, string type)
    {
        if (!(await Fields.All(s)).ContainsKey("body")) await Fields.Create(s, new FieldInfo { Name = "body", Type = "text_with_summary" });
        await Fields.Attach(s, "body", "node", type, new InstanceData { Label = "Body", Widget = "text_textarea_with_summary", Settings = { ["text_processing"] = "1" }, Display = { ["default"] = new() { Label = "hidden", Type = "text_default" }, ["teaser"] = new() { Label = "hidden", Type = "text_summary_or_trimmed" } } });
    }
    public static async Task DeleteType(Site s, string type)
    {
        foreach (var i in await Fields.Of(s, "node", type)) await Fields.Detach(s, i);
        await s.Db.Exec("DELETE FROM {node_type} WHERE [type]=@t", new { t = type }); s.Invalidate();
    }

    private const string Sel = "SELECT n.*, u.[name] AS author FROM {node} n LEFT JOIN {users} u ON u.[id]=n.[uid] ";
    public static async Task<Node?> Load(Site s, long id, long vid = 0)
    {
        if (await s.Db.One(Sel + "WHERE n.[id]=@id", new { id }) is not { } r) return null; var n = new Node(r);
        if (vid > 0 && vid != n.Vid) { if (await s.Db.One("SELECT * FROM {node_revision} WHERE [id]=@v AND [nid]=@id", new { v = vid, id }) is not { } rv) return null; n.Title = rv.S("title"); n.Vid = vid; n.Log = rv.S("log"); }
        n.F = await Fields.Load(s, "node", n.Type, id, n.Vid); return n;
    }
    public static async Task<List<Node>> Many(Site s, string where, object? args, string order, int size, int page = 1, string join = "")
    {
        var l = (await s.Db.Query($"{Sel}{join} WHERE ({where}){await Shown(s)} ORDER BY {order}{s.Db.Limit(size, (page - 1) * size)}", args)).Select(r => new Node(r)).ToList();
        // The fields of all of them at once: one question for each field, however many pages are listed.
        foreach (var g in l.GroupBy(n => n.Type)) { var f = await Fields.LoadMany(s, "node", g.Key, g.Select(n => n.Id).Distinct().ToList()); foreach (var n in g) n.F = f.GetValueOrDefault(n.Id) ?? []; }
        return l;
    }
    public static async Task<long> Count(Site s, string where, object? args, string join = "") => Val.Lng(await s.Db.Scalar($"SELECT COUNT(*) FROM {{node}} n {join} WHERE ({where}){await Shown(s)}", args));

    public static async Task<long> Save(Site s, Node n, long by, bool revision = false)
    {
        if (n.Title.Trim() == "") throw new UserError("Give it a title."); if (n.Title.Length > 255) n.Title = n.Title[..255]; var flow = await Workflows.Plan(s, n, by); if (flow is { Aside: true }) return await Workflows.SaveDraft(s, n, by, flow); var isNew = n.Id == 0; var now = Site.Now; if (n.Created == 0) n.Created = now; n.Changed = now;
        await s.Db.Tx(async () =>
        {
            var row = new Row { ["type"] = n.Type, ["language"] = n.Lang, ["title"] = n.Title.Trim(), ["uid"] = n.Uid, ["status"] = n.Status, ["created"] = n.Created, ["changed"] = n.Changed, ["comment"] = n.Comment, ["promote"] = n.Promote, ["sticky"] = n.Sticky, ["tnid"] = n.TnId };
            if (isNew) n.Id = await s.Db.Insert("node", row); else await s.Db.Update("node", n.Id, row);
            var rev = new Row { ["nid"] = n.Id, ["uid"] = by, ["title"] = n.Title, ["log"] = n.Log, ["created"] = now, ["status"] = n.Status, ["comment"] = n.Comment, ["promote"] = n.Promote, ["sticky"] = n.Sticky };
            if (isNew || revision) { n.Vid = await s.Db.Insert("node_revision", rev); await s.Db.Update("node", n.Id, new Row { ["vid"] = n.Vid }); } else { rev.Remove("log"); rev.Remove("created"); await s.Db.Update("node_revision", n.Vid, rev); }
            await Fields.Store(s, "node", n.Type, n.Id, n.Vid, n.F, n.Lang);
            await s.Db.Exec("DELETE FROM {taxonomy_index} WHERE [nid]=@id", new { id = n.Id });
            if (n.Status) foreach (var i in (await Fields.Of(s, "node", n.Type)).Where(i => i.Field.Type == "taxonomy_term_reference")) foreach (var t in (n.F.GetValueOrDefault(i.Field.Name) ?? []).Select(x => x.L("tid")).Where(t => t > 0).Distinct()) await s.Db.Insert("taxonomy_index", new Row { ["nid"] = n.Id, ["tid"] = t, ["sticky"] = n.Sticky, ["created"] = n.Created });
            if (flow != null) await Workflows.Settle(s, n, by, flow, 0);
        });
        s.Invalidate(); await Hooks.Fire(s, isNew ? "node_insert" : "node_update", n, by); return n.Id;
    }

    public static async Task Delete(Site s, long id, long by)
    {
        var n = await Load(s, id); if (n == null) return;
        await s.Db.Tx(async () =>
        {
            await Fields.Erase(s, "node", n.Type, id);
            if (await s.On("comment")) foreach (var c in await s.Db.Query("SELECT [id] FROM {comment} WHERE [nid]=@id", new { id })) await Fields.Erase(s, "comment", n.Type, c.L("id"));
            foreach (var (t, k) in new[] { ("node", "id"), ("node_revision", "nid"), ("history", "nid"), ("taxonomy_index", "nid"), ("comment", "nid"), ("workflow_node", "nid"), ("workflow_history", "nid") }) if (await s.Db.Columns(t) != null) await s.Db.Exec($"DELETE FROM {{{t}}} WHERE [{k}]=@id", new { id });
            await s.Db.Exec("DELETE FROM {url_alias} WHERE [source]=@p", new { p = "node/" + id }); await s.Db.Exec("DELETE FROM {menu_links} WHERE [path]=@p", new { p = "node/" + id });
            foreach (var m in new[] { ("book", "book"), ("poll", "poll_choice"), ("poll", "poll_vote"), ("statistics", "node_counter") }) if (await s.On(m.Item1)) await s.Db.Exec($"DELETE FROM {{{m.Item2}}} WHERE [nid]=@id", new { id });
        });
        s.Invalidate(); await Hooks.Fire(s, "node_delete", n, by);
    }

    // ---- access: Drupal's node_access ---------------------------------------------------------------------------------
    public static bool CanView(Ctx c, Node n) => c.Can("bypass node access") || c.Can("access content") && (n.Status || c.Can("administer nodes") || c.Uid > 0 && n.Uid == c.Uid && c.Can("view own unpublished content"));
    public static bool CanCreate(Ctx c, string type) => c.Can("bypass node access") || c.Can($"create {type} content");
    public static bool CanEdit(Ctx c, Node n) => c.Can("bypass node access") || c.Can($"edit any {n.Type} content") || c.Uid > 0 && n.Uid == c.Uid && c.Can($"edit own {n.Type} content");
    public static bool CanDelete(Ctx c, Node n) => c.Can("bypass node access") || c.Can($"delete any {n.Type} content") || c.Uid > 0 && n.Uid == c.Uid && c.Can($"delete own {n.Type} content");
    public static string Listable(Ctx c) => c.Can("bypass node access") || c.Can("administer nodes") ? "1=1" : "n.[status]=1";
    public static IEnumerable<(string, string)> Perms(NodeType t) => [($"create {t.Type} content", $"{t.Name}: Create new content"), ($"edit own {t.Type} content", $"{t.Name}: Edit own content"), ($"edit any {t.Type} content", $"{t.Name}: Edit any content"), ($"delete own {t.Type} content", $"{t.Name}: Delete own content"), ($"delete any {t.Type} content", $"{t.Name}: Delete any content")];
}

/// <summary>Drupal's hooks in C#: features subscribe to events such as node_insert and user_login.</summary>
public static class Hooks
{
    private static readonly Dictionary<string, List<Func<Site, object?, long, Task>>> Map = [];
    public static void On(string hook, Func<Site, object?, long, Task> f) { if (!Map.TryGetValue(hook, out var l)) Map[hook] = l = []; l.Add(f); }
    public static async Task Fire(Site s, string hook, object? what, long uid)
    {
        foreach (var f in Map.GetValueOrDefault(hook) ?? []) await f(s, what, uid);
        await Actions.Trigger(s, hook, what, uid);
    }
}

public static class NodeView
{
    public static async Task<string> Render(Ctx c, Node n, string mode)
    {
        var t = (await Nodes.Types(c.Site)).GetValueOrDefault(n.Type) ?? new NodeType { Type = n.Type, Name = n.Type }; var url = await Paths.Url(c, "node/" + n.Id); var full = mode is "full" or "default"; var before = c.R.GetValueOrDefault("_entity_url"); c.R["_entity_url"] = url;
        var content = await Fields.Render(c, "node", n.Type, n.F, full ? "default" : mode); if (before == null) c.R.Remove("_entity_url"); else c.R["_entity_url"] = before;
        if (n.Type == "poll" && await c.Site.On("poll")) content += await Extras.PollBox(c, n);
        var submitted = t.On("submitted", true) ? $"<p class=\"submitted\">{H(c.T("Submitted by"))} {await Who(c, n.Uid, n.Author)} {H(c.T("on"))} <time>{H(await Dates.Unix(c.Site, n.Created))}</time></p>" : ""; var links = new List<string>();
        if (!full) links.Add($"<a href=\"{url}\">{H(c.T("Read more"))}<span class=\"vh\"> {H(c.T("about"))} {H(n.Title)}</span></a>");
        if (n.Comment > 0 && await c.Site.On("comment") && c.Can("access comments"))
        {
            var count = Val.Lng(await c.Db.Scalar("SELECT COUNT(*) FROM {comment} WHERE [nid]=@id AND [status]=1", new { id = n.Id })); if (!full && count > 0) links.Add($"<a href=\"{url}#comments\">{count} {H(c.T(count == 1 ? "comment" : "comments"))}</a>");
            if (n.Comment == 2) links.Add(c.Can("post comments") ? $"<a href=\"{url}#comment-form\">{H(c.T("Add new comment"))}</a>" : c.Uid == 0 && !full ? $"<a href=\"{c.U("user/login")}?back={Html.Url(url)}\">{H(c.T("Log in to post comments"))}</a>" : "");
        }
        if (n.Type == "blog" && await c.Site.On("blog")) links.Add($"<a href=\"{c.U("blog/" + n.Uid)}\">{H(n.Author)}{H(c.T("'s blog"))}</a>");
        if (full && await c.Site.On("statistics") && c.Can("access statistics") && Val.Lng(await c.Db.Scalar("SELECT [totalcount] FROM {node_counter} WHERE [nid]=@id", new { id = n.Id })) is var reads and > 0) links.Add($"<span>{reads} {H(c.T("reads"))}</span>");
        var ul = links.Any(x => x != "") ? $"<ul class=\"links\">{Join(links.Where(x => x != ""), l => $"<li>{l}</li>")}</ul>" : "";
        var tpl = await Themes.TemplateFile(c.Site, await Themes.Active(c), $"node--{n.Id}", $"node--{n.Type}", "node") ?? "{{{ body }}}";
        var head = full ? "" : $"<h2 class=\"node-title\"><a href=\"{url}\">{H(n.Title)}</a></h2>";
        return Template.Render(tpl, new Dictionary<string, object?> { ["type"] = n.Type + When(!full, " node-teaser") + When(n.Sticky, " sticky") + When(n.Promote, " promoted") + When(!n.Status, " unpublished"), ["type_label"] = c.Say("type", t.Type, "name", t.Name), ["id"] = n.Id, ["title"] = n.Title, ["url"] = url, ["image"] = "", ["fields"] = "", ["content"] = content, ["submitted"] = submitted, ["links"] = ul, ["teaser"] = !full, ["page"] = full, ["body"] = head + submitted + content + ul });
    }
    public static async Task<string> Who(Ctx c, long uid, string name)
    {
        if (uid == 0) return H(name == "" ? await c.Site.Var("anonymous", c.T("Anonymous")) : name); if (name == "") name = Val.Str(await c.Db.Scalar("SELECT [name] FROM {users} WHERE [id]=@id", new { id = uid }));
        return c.Can("access user profiles") ? $"<a href=\"{c.U("user/" + uid)}\">{H(name)}</a>" : H(name);
    }
    public static async Task<string> Teasers(Ctx c, string where, object? args, string order, int size, bool pager = true, string join = "")
    {
        where = $"({where}){Nodes.Only(c)}"; var page = pager ? (int)Math.Max(1, Val.Lng(c.Query("page"))) : 1; var list = await Nodes.Many(c.Site, where, args, order, size, page, join); if (list.Count == 0) return ""; var sb = new StringBuilder();
        foreach (var n in list) sb.Append(await Render(c, n, "teaser")); return sb + (pager ? Ui.Pager(c, await Nodes.Count(c.Site, where, args, join), page, size) : "");
    }
}

/// <summary>Text formats: ordered filters applied when text is shown, never when it is saved.</summary>
public static class Filters
{
    public static readonly Dictionary<string, (string Title, string Help)> Known = new()
    {
        ["filter_html"] = ("Limit allowed HTML tags", "Removes every tag that isn't in the allowed list, and anything that could run code."), ["filter_html_escape"] = ("Display any HTML as plain text", "Shows tags as text instead of using them."), ["filter_markdown"] = ("Markdown", "Turns headings, lists, bold and links written in Markdown into HTML."),
        ["filter_autop"] = ("Convert line breaks into HTML", "A blank line starts a new paragraph."), ["filter_url"] = ("Convert URLs into links", "Web and email addresses become links."), ["filter_htmlcorrector"] = ("Correct faulty and chopped off HTML", "Closes tags that were left open.")
    };
    public static Task<List<Row>> Formats(Site s) => s.Cached("filter_formats", () => s.Db.Query("SELECT * FROM {filter_format} WHERE [status]=1 ORDER BY [weight],[id]"));
    public static Task<List<Row>> Of(Site s) => s.Cached("filters", () => s.Db.Query("SELECT * FROM {filter} WHERE [status]=1 ORDER BY [weight],[id]"));
    public static Task<string> Fallback(Site s) => s.Var("filter_fallback_format", "plain_text");
    public static async Task<bool> CanUse(Ctx c, string f) => f == await Fallback(c.Site) || (await Formats(c.Site)).Any(x => x.S("format") == f) && (c.Can("administer filters") || c.Can("use text format " + f));

    public static async Task<string> Picker(Ctx c, string name, string cur)
    {
        var l = new List<Row>(); foreach (var f in await Formats(c.Site)) if (await CanUse(c, f.S("format"))) l.Add(f); if (cur == "" && l.Count > 0) cur = l[0].S("format");
        return l.Count < 2 ? Ui.Hidden(name, l.FirstOrDefault()?.S("format") ?? cur) : $"<div class=\"format\"><label>{H(c.T("Text format"))} <select name=\"{name}\" data-format>{Ui.Options(l.Select(f => (f.S("format"), c.T(f.S("name")))), cur)}</select></label> <a href=\"{c.U("filter/tips")}\" target=\"_blank\">{H(c.T("More information about text formats"))}</a></div>";
    }

    public static async Task<string> Apply(Site s, string text, string format)
    {
        if (text == "") return ""; if (format == "" || !(await Formats(s)).Any(f => f.S("format") == format)) format = await Fallback(s); text = text.Replace("\r", "");
        foreach (var f in (await Of(s)).Where(f => f.S("format") == format)) text = Run(f.S("name"), f.S("settings"), text); return text;
    }
    private static string Run(string filter, string set, string t) => filter switch
    {
        "filter_html" => Limit(Clean(t), Regex.Matches(set == "" ? DefaultTags : set, @"[a-z0-9]+", RegexOptions.IgnoreCase).Select(m => m.Value.ToLowerInvariant()).ToHashSet()), "filter_html_escape" => H(t), "filter_markdown" => MarkdownHtml(t), "filter_autop" => AutoP(t),
        "filter_url" => Links(t), "filter_htmlcorrector" => t.Contains('<') ? new AngleSharp.Html.Parser.HtmlParser().ParseDocument("<body>" + t + "</body>").Body!.InnerHtml : t, _ => t
    };
    public const string DefaultTags = "<a> <em> <strong> <cite> <blockquote> <code> <ul> <ol> <li> <dl> <dt> <dd> <p> <br> <h2> <h3> <h4> <img> <table> <thead> <tbody> <tr> <th> <td> <b> <i> <u>";
    private static string Limit(string t, HashSet<string> ok)
    {
        if (!t.Contains('<')) return t; var b = new AngleSharp.Html.Parser.HtmlParser().ParseDocument("<body>" + t + "</body>").Body!;
        foreach (var e in b.QuerySelectorAll("*").Reverse().ToList()) { if (!ok.Contains(e.LocalName)) { var p = e.Parent!; while (e.FirstChild is { } k) p.InsertBefore(k, e); p.RemoveChild(e); } else e.RemoveAttribute("style"); } return b.InnerHtml;
    }
    private static readonly Regex Block = new(@"^\s*</?(p|div|ul|ol|li|dl|dt|dd|table|thead|tbody|tr|td|th|h[1-6]|blockquote|pre|section|article|header|footer|figure|form|hr|main|aside|nav|iframe|style|script)\b", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static string AutoP(string t) => Join(Regex.Split(t.Trim(), @"\n\s*\n").Where(p => p.Trim() != ""), p => Block.IsMatch(p) ? p + "\n" : $"<p>{p.Trim().Replace("\n", "<br>\n")}</p>\n");
    private static string Links(string t) { var depth = 0; return Join(Regex.Split(t, "(<[^>]+>)"), x => { if (x.StartsWith('<')) { if (Regex.IsMatch(x, @"^<(a|code|pre|script|style)\b", RegexOptions.IgnoreCase)) depth++; else if (Regex.IsMatch(x, @"^</(a|code|pre|script|style)>", RegexOptions.IgnoreCase)) depth--; return x; } return depth > 0 ? x : Regex.Replace(Regex.Replace(x, @"\bhttps?://[^\s<>""']+[^\s<>""'.,;:!?)]", "<a href=\"$0\">$0</a>"), @"(?<![\w/:@.])[\w.+-]+@[\w-]+\.[\w.-]*\w", "<a href=\"mailto:$0\">$0</a>"); }); }
    private static string MarkdownHtml(string t) => Markdown(t);
}

public static class Taxonomy
{
    public sealed record Term(Row R, int Depth);
    public static Task<List<Row>> Vocabs(Site s) => s.Cached("vocabs", () => s.Db.Query("SELECT * FROM {taxonomy_vocabulary} ORDER BY [weight],[name]"));
    public static async Task<Row?> Vocab(Site s, string machine) => (await Vocabs(s)).FirstOrDefault(v => v.S("machine_name") == machine);
    public static async Task<List<Term>> Tree(Site s, string machine)
    {
        if (await Vocab(s, machine) is not { } v) return []; var all = await s.Db.Query("SELECT * FROM {taxonomy_term_data} WHERE [vid]=@v ORDER BY [weight],[name]", new { v = v.L("id") }); var o = new List<Term>(); var ids = all.Select(r => r.L("id")).ToHashSet();
        void Add(long p, int d) { if (d > 12) return; foreach (var r in all.Where(r => (ids.Contains(r.L("parent")) ? r.L("parent") : 0) == p)) { o.Add(new(r, d)); Add(r.L("id"), d + 1); } } Add(0, 0); return o;
    }
    public static async Task<long> FindOrMake(Site s, string machine, string name)
    {
        var v = await Vocab(s, machine) ?? throw new UserError("That vocabulary no longer exists."); if (name.Length > 255) name = name[..255];
        if (await s.Db.One("SELECT [id] FROM {taxonomy_term_data} WHERE [vid]=@v AND LOWER([name])=@n", new { v = v.L("id"), n = name.ToLowerInvariant() }) is { } r) return r.L("id");
        return await s.Db.Insert("taxonomy_term_data", new Row { ["vid"] = v.L("id"), ["parent"] = 0, ["name"] = name, ["description"] = "", ["format"] = "", ["weight"] = 0 });
    }
    public static async Task<List<long>> Under(Site s, long tid) { var all = await s.Db.Query("SELECT [id],[parent] FROM {taxonomy_term_data}"); var o = new List<long> { tid }; for (var i = 0; i < o.Count; i++) o.AddRange(all.Where(r => r.L("parent") == o[i] && !o.Contains(r.L("id"))).Select(r => r.L("id")).ToList()); return o; }
}

/// <summary>Friendly addresses (url_alias).</summary>
public static class Paths
{
    public static Task<(Dictionary<string, string> ToSource, Dictionary<string, string> ToAlias)> Map(Site s) => s.Cached("aliases", async () =>
    {
        var a = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase); var b = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var r in await s.Db.Query("SELECT * FROM {url_alias} ORDER BY [id]")) { var l = r.S("language") is "" or "und" ? "" : r.S("language") + "|"; a[l + r.S("alias")] = r.S("source"); b[l + r.S("source")] = r.S("alias"); }
        // An address that was made in one language keeps working when the site changes to another.
        foreach (var m in new[] { a, b }) foreach (var (k, v) in m.Where(x => x.Key.Contains('|')).ToList()) m.TryAdd(k[(k.IndexOf('|') + 1)..], v);
        return (a, b);
    });
    public static async Task<string> Source(Ctx c, string path) { if (path == "") return ""; var m = (await Map(c.Site)).ToSource; return m.GetValueOrDefault(c.Lang + "|" + path) ?? m.GetValueOrDefault(path) ?? path; }
    public static async Task<string> Alias(Site s, string source, string lang = "") { var m = (await Map(s)).ToAlias; return m.GetValueOrDefault(lang + "|" + source) ?? m.GetValueOrDefault(source) ?? ""; }
    public static async Task<string> Url(Ctx c, string source)
    {
        if (source is "" or "<front>" or "/") return c.U(""); if (Regex.IsMatch(source, @"^(https?:|mailto:|tel:|#|//)", RegexOptions.IgnoreCase)) return source; source = source.TrimStart('/'); var i = source.IndexOfAny(['?', '#']); var tail = i < 0 ? "" : source[i..]; var p = i < 0 ? source : source[..i];
        return c.U((await Alias(c.Site, p, c.Lang) is { Length: > 0 } a ? a : p) + tail);
    }
    public static async Task Set(Site s, string source, string alias, string lang = "und")
    {
        alias = alias.Trim().Trim('/'); await s.Db.Exec("DELETE FROM {url_alias} WHERE [source]=@p AND [language]=@l", new { p = source, l = lang });
        if (alias != "")
        {
            if (await s.Db.One("SELECT [source] FROM {url_alias} WHERE [alias]=@a AND [language]=@l", new { a = alias, l = lang }) != null) throw new UserError($"The alias \"{alias}\" is already in use.");
            await s.Db.Insert("url_alias", new Row { ["source"] = source, ["alias"] = alias, ["language"] = lang });
        }
        s.Invalidate();
    }
    /// <summary>Builds an alias from a pattern such as articles/[node:title].</summary>
    public static async Task Auto(Site s, Node n, string pattern)
    {
        if (pattern == "" || await Alias(s, "node/" + n.Id, n.Lang) != "") return; var at = Dates.Local(await s.Var("date_default_timezone", ""), n.Created);
        var p = string.Join("/", pattern.Replace("[node:title]", "\u0001").Replace("[node:type]", n.Type).Replace("[node:nid]", n.Id.ToString()).Replace("[node:author]", n.Author).Replace("[date:yyyy]", at.ToString("yyyy")).Replace("[date:mm]", at.ToString("MM")).Split('/').Select(x => x == "\u0001" ? EntityStore.Slug(n.Title) : EntityStore.Slug(x.Replace("\u0001", n.Title))).Where(x => x != "")); if (p == "") return;
        var want = p; for (var i = 1; await s.Db.One("SELECT [id] FROM {url_alias} WHERE [alias]=@a", new { a = want }) != null || Router.Owns(want.Split('/')[0]); i++) want = $"{p}-{i}"; await Set(s, "node/" + n.Id, want, n.Lang is "" ? "und" : n.Lang);
    }
}

public static class Dates
{
    public static readonly Dictionary<string, (string Title, string Format)> Default = new() { ["long"] = ("Long", "l, F j, Y - H:i"), ["medium"] = ("Medium", "D, d/m/Y - H:i"), ["short"] = ("Short", "d/m/Y - H:i"), ["date_only"] = ("Date only", "j F Y") };
    public static DateTime Local(string zone, long unix) { var u = DateTimeOffset.FromUnixTimeSeconds(unix); if (zone != "" && TimeZoneInfo.TryFindSystemTimeZoneById(zone, out var z)) return TimeZoneInfo.ConvertTime(u, z).DateTime; return u.LocalDateTime; }
    public static async Task<string> Unix(Site s, long unix, string name = "medium") => await Format(s, Local(await s.Var("date_default_timezone"), unix), name);
    public static async Task<string> Format(Site s, DateTime d, string name)
    {
        var f = (await s.Cached("date_formats", () => s.Db.Query("SELECT * FROM {date_formats}"))).FirstOrDefault(r => r.S("name") == name)?.S("format"); return Php(d, string.IsNullOrEmpty(f) ? Default.GetValueOrDefault(name, Default["medium"]).Format : f);
    }
    /// <summary>The same format letters as Drupal and PHP: d j D l m n M F y Y a A g G h H i s.</summary>
    public static string Php(DateTime d, string f)
    {
        var sb = new StringBuilder(); var ci = CultureInfo.InvariantCulture; var names = Locale.Now;
        for (var i = 0; i < f.Length; i++)
            sb.Append(f[i] switch
            {
                '\\' => ++i < f.Length ? f[i].ToString() : "", 'd' => d.ToString("dd", ci), 'j' => d.Day.ToString(), 'D' => d.ToString("ddd", names), 'l' => d.ToString("dddd", names), 'S' => d.Day is 1 or 21 or 31 ? "st" : d.Day is 2 or 22 ? "nd" : d.Day is 3 or 23 ? "rd" : "th", 'm' => d.ToString("MM", ci), 'n' => d.Month.ToString(), 'M' => d.ToString("MMM", names), 'F' => d.ToString("MMMM", names),
                'y' => d.ToString("yy", ci), 'Y' => d.ToString("yyyy", ci), 'a' => d.Hour < 12 ? "am" : "pm", 'A' => d.Hour < 12 ? "AM" : "PM", 'g' => (d.Hour % 12 == 0 ? 12 : d.Hour % 12).ToString(), 'G' => d.Hour.ToString(), 'h' => d.ToString("hh", ci), 'H' => d.ToString("HH", ci), 'i' => d.ToString("mm", ci), 's' => d.ToString("ss", ci), 'z' => (d.DayOfYear - 1).ToString(), 'U' => new DateTimeOffset(d).ToUnixTimeSeconds().ToString(), var x => x.ToString()
            });
        return sb.ToString();
    }
}

public static class Menus
{
    public static Task<List<Row>> Links(Site s) => s.Cached("menu_links", async () =>
    {
        // A link to a module that is turned off comes back by itself when the module does.
        var l = new List<Row>(); foreach (var r in await s.Db.Query("SELECT * FROM {menu_links} ORDER BY [weight],[title]")) if (!await s.IsOff(r.S("module") is "menu" or "shortcut" ? "" : r.S("module"), r.S("path"))) l.Add(r); return l;
    });
    public static Task<List<Row>> All(Site s) => s.Cached("menus", () => s.Db.Query("SELECT * FROM {menu_custom} ORDER BY [title]"));
    public static async Task Add(Site s, string menu, string title, string path, int weight = 0, long parent = 0, string module = "menu")
    {
        if (await s.Db.One("SELECT [id] FROM {menu_links} WHERE [menu_name]=@m AND [path]=@p", new { m = menu, p = path }) == null) { await s.Db.Insert("menu_links", new Row { ["menu_name"] = menu, ["title"] = title, ["path"] = path, ["description"] = "", ["parent"] = parent, ["weight"] = weight, ["enabled"] = 1, ["expanded"] = 0, ["module"] = module }); s.Invalidate(); }
    }
    public static bool Allowed(Ctx c, string path) { path = path.Trim('/').Split('?', '#')[0]; if (path is "" or "<front>") return true; if (path == "user/login" || path == "user/register") return c.Uid == 0; if (path is "user/logout" or "user") return c.Uid > 0; return Router.Match("GET", path, out _) is not { Perm: { } p } || c.Can(p); }

    public static async Task<string> Render(Ctx c, string menu, bool full = true, bool whole = false)
    {
        var all = (await Links(c.Site)).Where(m => m.S("menu_name") == menu && m.B("enabled") && Allowed(c, m.S("path"))).ToList(); if (all.Count == 0) return ""; var trail = new HashSet<long>();
        for (var x = all.FirstOrDefault(m => m.S("path").Trim('/') == c.Path || m.S("path") == "<front>" && c.Path == ""); x != null && trail.Add(x.L("id")); x = all.FirstOrDefault(m => m.L("id") == x.L("parent"))) { }
        async Task<string> Item(Row m) { var kids = all.Where(k => k.L("parent") == m.L("id")).ToList(); var open = full || m.B("expanded") || trail.Contains(m.L("id")); return $"<li class=\"{(kids.Count == 0 ? "leaf" : open ? "expanded" : "collapsed")}{When(trail.Contains(m.L("id")), " active-trail")}\"><a href=\"{H(await Paths.Url(c, m.S("path")))}\"{When(m.Has("description"), $" title=\"{H(c.Say("menu", m.L("id"), "description", m.S("description")))}\"")}{When(m.S("path").Trim('/') == c.Path || m.S("path") == "<front>" && c.Path == "", " aria-current=\"page\"")}>{H(c.Say("menu", m.L("id"), "title", m.S("title")))}</a>{(kids.Count > 0 && open ? await Level(m.L("id")) : "")}</li>"; }
        async Task<string> Level(long p) { var sb = new StringBuilder(); foreach (var m in all.Where(m => m.L("parent") == p)) sb.Append(await Item(m)); return sb.Length == 0 ? "" : $"<ul class=\"menu-list\">{sb}</ul>"; }
        var top = all.Where(m => m.L("parent") == 0).ToList(); if (whole || menu != "main-menu" || top.Count <= 9) return await Level(0);
        // A long main menu folds its tail under "More" so the header stays one row.
        var o = new StringBuilder("<ul class=\"menu-list\">"); foreach (var m in top.Take(7)) o.Append(await Item(m)); o.Append($"<li class=\"more-menu\"><a href=\"#\" aria-haspopup=\"true\">{H(c.T("More"))}</a><ul>"); foreach (var m in top.Skip(7)) o.Append(await Item(m)); return o + "</ul></li></ul>";
    }
}
