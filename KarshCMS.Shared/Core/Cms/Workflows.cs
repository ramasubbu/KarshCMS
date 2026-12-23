namespace KarshCMS.Core.Cms;

/// <summary>One step content can be in, such as Draft or Published.</summary>
public sealed class FlowState { public string Key { get; set; } = ""; public string Title { get; set; } = ""; public bool Published { get; set; } public string Color { get; set; } = ""; }
/// <summary>A button that moves content from one state to another, and who may press it.</summary>
public sealed class FlowMove { public string Key { get; set; } = ""; public string Label { get; set; } = ""; public List<string> From { get; set; } = []; public string To { get; set; } = ""; public List<long> Roles { get; set; } = []; public bool Author { get; set; } public bool Note { get; set; } }
public sealed class FlowConfig { public List<FlowState> States { get; set; } = []; public List<FlowMove> Moves { get; set; } = []; public bool Hide { get; set; } public bool Self { get; set; } public bool Email { get; set; } }
public sealed class Flow
{
    public long Id; public string Name = "", Title = "", Description = ""; public bool Enabled = true; public FlowConfig C = new();
    public FlowState? State(string key) => C.States.FirstOrDefault(x => x.Key == key);
    public FlowState First => C.States[0];
    public bool Ready => Enabled && C.States.Count > 1 && !C.States[0].Published && C.States.Any(x => x.Published);
}
/// <summary>Where a piece of content is. Draft is the revision that waits while the published one stays online.</summary>
public sealed record Place(Flow W, FlowState State, long Draft, bool Live);
public sealed record FlowStep(Flow W, Place? Was, FlowState To, bool Aside);

/// <summary>
/// Approval of content. The rules are applied inside Nodes.Save, so the edit page, the web editor, the REST API and the bulk
/// operations all follow them. A content type uses a workflow when its setting "workflow" names one.
/// </summary>
public static class Workflows
{
    public const string Bypass = "bypass content workflow", Admin = "administer content workflows";

    public static Task<List<Flow>> All(Site s) => s.Cached("workflows", async () =>
    {
        if (!await s.On("workflow")) return new List<Flow>();
        return (await s.Db.Query("SELECT * FROM {workflow} ORDER BY [title]")).Select(r => new Flow { Id = r.L("id"), Name = r.S("name"), Title = r.S("title"), Description = r.S("description"), Enabled = r.B("enabled"), C = r.Has("config") ? JsonSerializer.Deserialize<FlowConfig>(r.S("config")) ?? new() : new() }).ToList();
    });
    /// <summary>The workflow a content type follows, or null.</summary>
    public static async Task<Flow?> For(Site s, string type)
    {
        var all = await All(s); if (all.Count == 0) return null; var name = (await Nodes.AllTypes(s)).GetValueOrDefault(type)?.Set("workflow") ?? "";
        return name == "" ? null : all.FirstOrDefault(w => w.Name == name && w.Ready);
    }

    public static async Task<Place> Of(Site s, Flow w, long nid)
    {
        var live = Val.Bool(await s.Db.Scalar("SELECT [status] FROM {node} WHERE [id]=@id", new { id = nid })); var row = await s.Db.One("SELECT * FROM {workflow_node} WHERE [nid]=@id", new { id = nid }); var draft = row?.L("vid") ?? 0;
        if (draft > 0 && (!live || await s.Db.One("SELECT [id] FROM {node_revision} WHERE [id]=@v AND [nid]=@id", new { v = draft, id = nid }) == null)) draft = 0; var st = row == null ? null : w.State(row.S("state"));
        // Content from before the workflow, or published and hidden in another way, is where its status says it is.
        if (draft > 0) st = st is { Published: false } ? st : w.First; else if (st == null || st.Published != live) st = live ? w.C.States.First(x => x.Published) : w.First;
        return new Place(w, st, draft, live);
    }

    /// <summary>The newest version: the one that waits for approval when there is one, else the one online.</summary>
    public static async Task<Node> Working(Site s, Node n)
    {
        if (n.Id == 0 || await For(s, n.Type) is not { } w) return n; var v = (await Of(s, w, n.Id)).Draft; if (v == 0 || await Nodes.Load(s, n.Id, v) is not { } d) return n;
        if (await s.Db.One("SELECT * FROM {node_revision} WHERE [id]=@v", new { v }) is { } r) { d.Changed = r.L("created"); d.Promote = r.B("promote"); d.Sticky = r.B("sticky"); d.Comment = (int)r.L("comment"); d.Log = ""; }
        return d;
    }

    // ---- who may do what ---------------------------------------------------------------------------------------------------
    private static bool May(Flow w, FlowMove m, string from, User u, long author)
    {
        if (u.Id == 0) return false; if (u.Can(Bypass) || m.Author && u.Id == author) return true; if (!m.Roles.Any(u.Roles.Contains)) return false;
        // Nobody approves their own work, unless the workflow allows it. Taking content offline or back to the start isn't an approval.
        return w.C.Self || u.Id != author || m.To == w.First.Key || w.State(from)?.Published == true;
    }
    /// <summary>Saving keeps the state only for people who could have put it there. Otherwise the content starts again from the first state.</summary>
    private static bool Keeps(Flow w, FlowState st, User u, long author) => st.Key == w.First.Key || u.Can(Bypass) || w.C.Moves.Any(m => m.To == st.Key && m.From.Any(f => May(w, m, f, u, author)));

    public static List<(string Value, string Label, bool Note)> Choices(Ctx c, Flow w, FlowState at, long author)
    {
        var l = w.C.Moves.Where(m => m.From.Contains(at.Key) && w.State(m.To) != null && May(w, m, at.Key, c.User, author)).Select(m => ("t:" + m.Key, c.T(m.Label), m.Note)).ToList(); if (!c.Can(Bypass)) return l;
        var reach = w.C.Moves.Where(m => m.From.Contains(at.Key)).Select(m => m.To).ToHashSet(); foreach (var x in w.C.States.Where(x => x.Key != at.Key && !reach.Contains(x.Key))) l.Add(("s:" + x.Key, $"{c.T("Set to")}: {c.T(x.Title)}", false)); return l;
    }
    private static FlowState? Target(Flow w, string choice) => choice.StartsWith("s:") ? w.State(choice[2..]) : choice.StartsWith("t:") && w.C.Moves.FirstOrDefault(m => m.Key == choice[2..]) is { } m2 ? w.State(m2.To) : null;

    /// <summary>People who take part in the approval may open content that isn't published yet.</summary>
    public static async Task<bool> MayOpen(Ctx c, Node n) => c.Uid > 0 && await For(c.Site, n.Type) is { } w && (n.Uid == c.Uid || c.Can(Bypass) || Choices(c, w, (await Of(c.Site, w, n.Id)).State, n.Uid).Count > 0);

    // ---- saving --------------------------------------------------------------------------------------------------------------
    /// <summary>Called by Nodes.Save before anything is written. Decides the state, and with it whether the content is online.</summary>
    public static async Task<FlowStep?> Plan(Site s, Node n, long by)
    {
        if (await For(s, n.Type) is not { } w) return null; if (n.Id == 0) { var start = w.State(n.Goal) ?? w.First; n.Status = start.Published; return new(w, null, start, false); }
        var at = await Of(s, w, n.Id); if (n.Goal == "=") { n.Status = at.Live; return null; }
        if (w.State(n.Goal) is { } goal) { n.Status = goal.Published; return new(w, at, goal, false); }
        var to = Keeps(w, at.State, await s.LoadUser(by), n.Uid) ? at.State : w.First; if (at.Draft > 0) return new(w, at, to, true);
        if (at.Live && !to.Published && !w.C.Hide) return new(w, at, to, true); n.Status = to.Published; return new(w, at, to, false);
    }

    /// <summary>Keeps the new version as a revision. What visitors see doesn't change.</summary>
    public static async Task<long> SaveDraft(Site s, Node n, long by, FlowStep step)
    {
        await s.Db.Tx(async () =>
        {
            n.Vid = await s.Db.Insert("node_revision", new Row { ["nid"] = n.Id, ["uid"] = by, ["title"] = n.Title.Trim(), ["log"] = n.Log, ["created"] = Site.Now, ["status"] = 0, ["comment"] = n.Comment, ["promote"] = n.Promote, ["sticky"] = n.Sticky });
            await Fields.Store(s, "node", n.Type, n.Id, n.Vid, n.F, n.Lang, false); await Settle(s, n, by, step, n.Vid);
        });
        n.Status = true; s.Invalidate(); return n.Id;
    }

    /// <summary>Writes down the new state, its history, and tells the people concerned.</summary>
    public static async Task Settle(Site s, Node n, long by, FlowStep step, long draft)
    {
        var row = new Row { ["nid"] = n.Id, ["wf"] = step.W.Name, ["state"] = step.To.Key, ["vid"] = draft, ["uid"] = by, ["changed"] = Site.Now };
        if (await s.Db.One("SELECT [id] FROM {workflow_node} WHERE [nid]=@id", new { id = n.Id }) is { } old) await s.Db.Update("workflow_node", old.L("id"), row); else await s.Db.Insert("workflow_node", row);
        if (step.Was?.State.Key == step.To.Key) return; await History(s, n.Id, step.Was?.State.Key ?? "", step.To.Key, by, n.Note); await Tell(s, n, step, by);
    }
    private static Task History(Site s, long nid, string from, string to, long by, string note) => s.Db.Insert("workflow_history", new Row { ["nid"] = nid, ["source"] = from, ["target"] = to, ["uid"] = by, ["note"] = note.Length > 4000 ? note[..4000] : note, ["created"] = Site.Now });

    private static async Task Tell(Site s, Node n, FlowStep step, long by)
    {
        var who = new HashSet<long>(); var w = step.W; var to = step.To; var note = n.Note == "" ? "" : " " + n.Note;
        if (!to.Published && to.Key != w.First.Key)
        {
            var admin = await s.AdminRole(); var roles = w.C.Moves.Where(m => m.From.Contains(to.Key)).SelectMany(m => m.Roles).Distinct().ToList(); if (roles.Count == 0) { who.Add(1); if (admin > 0) roles.Add(admin); }
            if (roles.Count > 0) foreach (var r in await s.Db.Query($"SELECT DISTINCT r.[uid] FROM {{users_roles}} r JOIN {{users}} u ON u.[id]=r.[uid] WHERE u.[active]=1 AND r.[role_id] IN ({string.Join(",", roles)}) ORDER BY r.[uid]{s.Db.Limit(100)}")) who.Add(r.L("uid"));
        }
        if (step.Was != null && n.Uid > 0) who.Add(n.Uid); who.Remove(by); var site = (await s.Var("site_url")).TrimEnd('/');
        foreach (var uid in who)
        {
            var text = uid == n.Uid ? $"\"{n.Title}\" is now: {to.Title}.{note}" : $"\"{n.Title}\" waits for you: {to.Title}.{note}"; await Trail.Notify(s, uid, text, "node/" + n.Id);
            if (w.C.Email && (await s.LoadUser(uid)).Email is { Length: > 0 } mail) await Mail.Queue(s, mail, $"{to.Title}: {n.Title}", text + When(site != "", $"\n\n{site}/node/{n.Id}"));
        }
    }

    /// <summary>Moves content to a state. Publishing a waiting version puts it online in place of the old one.</summary>
    private static async Task Go(Site s, Node n, FlowState to, long by, string note)
    {
        var w = await For(s, n.Type) ?? throw new NotFound(); var at = await Of(s, w, n.Id); n.Note = note.Trim(); var made = Val.Str(await s.Db.Scalar("SELECT [log] FROM {node_revision} WHERE [id]=@v", new { v = n.Vid }));
        if (at.Draft > 0 && to.Published) { var d = await Working(s, n); d.Goal = to.Key; d.Note = n.Note; d.Log = n.Note == "" ? to.Title : $"{to.Title}: {n.Note}"; await Nodes.Save(s, d, by, true); }
        else if (at.Draft == 0 && at.Live != to.Published) { n.Goal = to.Key; await Nodes.Save(s, n, by); }
        else { await s.Db.Tx(() => Settle(s, n, by, new(w, at, to, at.Draft > 0), at.Draft)); s.Invalidate(); }
        // A page from the web editor gets its menu link when it goes online, not before.
        if (to.Published && made == "New page from the web editor menu") await Menus.Add(s, "main-menu", n.Title, "node/" + n.Id, 50);
        await s.Log("content", $"{n.Title}: {at.State.Title} → {to.Title}.", by);
    }

    /// <summary>What was chosen on the edit page or the approval box.</summary>
    public static async Task<FlowState> Apply(Ctx c, Node n, string choice, string note)
    {
        var w = await For(c.Site, n.Type) ?? throw new NotFound(); var at = await Of(c.Site, w, n.Id); var pick = Choices(c, w, at.State, n.Uid).FirstOrDefault(x => x.Value == choice); var to = Target(w, choice);
        if (pick.Value == null || to == null) throw new UserError("That step isn't possible any more. Somebody may have moved this content in the meantime."); if (pick.Note && note.Trim() == "") throw new UserError("Write a note first, so the author knows why.");
        await Go(c.Site, n, to, c.Uid, note); return to;
    }
    /// <summary>Publishes or unpublishes in one go when this person may. Used by the content list and the web editor.</summary>
    public static async Task<bool> Force(Ctx c, Node n, bool publish)
    {
        var w = await For(c.Site, n.Type); if (w == null) return false; var at = await Of(c.Site, w, n.Id); if (at.Live == publish && at.Draft == 0) return true;
        foreach (var x in Choices(c, w, at.State, n.Uid).Where(x => !x.Note)) if (Target(w, x.Value) is { } to && to.Published == publish) { await Go(c.Site, n, to, c.Uid, ""); return true; }
        return false;
    }

    // ---- on the edit page --------------------------------------------------------------------------------------------------
    private static async Task<FlowState> After(Ctx c, Flow w, Node n) { if (n.Id == 0) return w.First; var at = (await Of(c.Site, w, n.Id)).State; return Keeps(w, at, c.User, n.Uid) ? at : w.First; }
    public static async Task<string> Problem(Ctx c, Node n)
    {
        var x = c.F("_wf"); if (x == "" || await For(c.Site, n.Type) is not { } w) return ""; var pick = Choices(c, w, await After(c, w, n), n.Uid).FirstOrDefault(y => y.Value == x);
        return pick.Value == null ? c.T("That step isn't possible any more. Somebody may have moved this content in the meantime.") : pick.Note && c.F("_wf_note").Trim() == "" ? c.T("Write a note first, so the author knows why.") : "";
    }
    public static async Task<string> FormBox(Ctx c, Node n, Flow w)
    {
        var at = n.Id == 0 ? null : await Of(c.Site, w, n.Id); var next = await After(c, w, n); var l = Choices(c, w, next, n.Uid); var said = at == null ? "" : at.Draft > 0 ? c.T("You are editing the version that waits for approval. Visitors still see the published one.") : at.Live && !next.Published ? c.T(w.C.Hide ? "Your changes take this page offline until they are approved." : "Visitors keep seeing the present version until your changes are approved.") : "";
        return $"<fieldset class=\"set wf-box\"><legend>{H(c.T("Approval"))}</legend><p>{When(at != null, H(c.T("Now")) + ": " + Badge(c, at?.State ?? next) + " ")}{H(said)}</p>{Ui.Select(c, "_wf", "When you save", c.F("_wf"), l.Select(x => (x.Value, x.Label + When(x.Note, $" ({c.T("needs a note")})"))).Prepend(("", $"{c.T("Save as")}: {c.T(next.Title)}")))}{When(l.Count > 0, Ui.Area(c, "_wf_note", "Note for the next person", c.F("_wf_note"), "", 2))}</fieldset>";
    }

    public static string Badge(Ctx c, FlowState x) => $"<span class=\"badge {H(x.Color == "" ? x.Published ? "good" : Ui.BadgeClass(x.Title) : x.Color)}\">{H(c.T(x.Title))}</span>";
    /// <summary>The states of a page of the content list.</summary>
    public static async Task<Dictionary<long, string>> Badges(Ctx c, IEnumerable<Node> nodes)
    {
        var d = new Dictionary<long, string>(); if ((await All(c.Site)).Count == 0) return d;
        foreach (var n in nodes) if (await For(c.Site, n.Type) is { } w) { var at = await Of(c.Site, w, n.Id); d[n.Id] = Badge(c, at.State) + When(at.Draft > 0, $" <small>{H(c.T("published version online"))}</small>"); }
        return d;
    }

    /// <summary>The box above content, for the author and for the people who approve it.</summary>
    public static async Task<string> Panel(Ctx c, Node n, bool draft = false)
    {
        if (c.Uid == 0 || await For(c.Site, n.Type) is not { } w) return ""; var at = await Of(c.Site, w, n.Id); var l = Choices(c, w, at.State, n.Uid); if (l.Count == 0 && n.Uid != c.Uid && !Nodes.CanEdit(c, n)) return ""; if (at.State.Published && at.Draft == 0 && !c.Can(Bypass) && l.Count == 0) return "";
        var last = await c.Db.One($"SELECT h.*,u.[name] AS who FROM {{workflow_history}} h LEFT JOIN {{users}} u ON u.[id]=h.[uid] WHERE h.[nid]=@id ORDER BY h.[id] DESC{c.Db.Limit(1)}", new { id = n.Id });
        var text = at.Draft > 0 ? draft ? $"<p>{H(c.T("This version isn't online yet."))} <a href=\"{c.U("node/" + n.Id)}\">{H(c.T("See the published version"))}</a></p>" : $"<p>{H(c.T("Visitors see the version below. A newer one waits for approval."))} <a href=\"{c.U($"node/{n.Id}/draft")}\">{H(c.T("See the newer version"))}</a></p>" : at.State.Published ? "" : $"<p>{H(c.T("Visitors can't see this content yet."))}</p>";
        var form = l.Count == 0 ? $"<p class=\"hint\">{H(c.T("It waits for somebody who may approve it."))}</p>" : $"<form method=\"post\" action=\"{c.U($"node/{n.Id}/workflow")}\"><input type=\"hidden\" name=\"_token\" value=\"{c.Token()}\"><textarea name=\"note\" rows=\"2\" aria-label=\"{H(c.T("Note"))}\" placeholder=\"{H(c.T(l.Any(x => x.Note) ? "Note. Needed when you send content back." : "Note (optional)"))}\"></textarea><div class=\"wf-go\">{Join(l.Select((x, i) => (x, i)), x => $"<button class=\"btn{When(x.i == 0 && x.x.Value[0] == 't', " btn-primary")}\" name=\"to\" value=\"{H(x.x.Value)}\">{H(x.x.Label)}</button>")}</div></form>";
        return $"<aside class=\"wf-panel\" aria-label=\"{H(c.T("Approval"))}\"><header>{Badge(c, at.State)}{(last == null ? "" : $"<small>{H(last.S("who"))}, {Pages.Content.Ago(c, last.L("created"))}</small>")}<a href=\"{c.U($"node/{n.Id}/workflow")}\">{H(c.T("History"))}</a></header>{text}{When(last?.Has("note") == true, $"<blockquote>{H(last?.S("note")).Replace("\n", "<br>")}</blockquote>")}{form}</aside>";
    }

    // ---- pages ---------------------------------------------------------------------------------------------------------------
    private const string Base = "admin/config/workflow/approval";
    private static readonly List<(string, string)> Crumb = [("Configuration", "admin/config"), ("Approval workflows", Base)];
    public static void Map()
    {
        static Handler On(Handler h) => async c => { if (!await c.Site.On("workflow")) throw new NotFound(); return await h(c); };
        Router.Get("node/{id}/workflow", null, On(HistoryPage)); Router.Post("node/{id}/workflow", null, On(Act)); Router.Get("node/{id}/draft", null, On(DraftPage)); Router.Post("node/{id}/workflow/discard", null, On(Discard)); Router.Get("admin/content/approval", null, On(Queue));
        Router.Get(Base, Admin, On(List)); Router.Both(Base + "/add", Admin, On(AddPage)); Router.Both(Base + "/{flow}", Admin, On(Edit)); Router.Post(Base + "/{flow}/delete", Admin, On(Drop));
        Router.Both(Base + "/{flow}/state/{key}", Admin, On(StatePage)); Router.Post(Base + "/{flow}/state/{key}/delete", Admin, On(DropState)); Router.Both(Base + "/{flow}/step/{key}", Admin, On(MovePage)); Router.Post(Base + "/{flow}/step/{key}/delete", Admin, On(DropMove));
    }
    private static async Task<(Node N, Flow W, Place At)> Open(Ctx c) { var n = await Nodes.Load(c.Site, c.Id) ?? throw new NotFound(); var w = await For(c.Site, n.Type) ?? throw new NotFound(); if (!await MayOpen(c, n) && !Nodes.CanEdit(c, n)) throw new Forbidden(); return (n, w, await Of(c.Site, w, n.Id)); }
    private static async Task<Page?> Act(Ctx c) { var (n, _, _) = await Open(c); var to = await Apply(c, n, c.F("to"), c.F("note")); c.Msg($"{n.Title}: {c.T(to.Title)}."); return c.Redirect("node/" + n.Id); }
    private static async Task<Page?> DraftPage(Ctx c) { var (n, _, at) = await Open(c); if (at.Draft == 0) return c.Redirect("node/" + n.Id); var d = await Working(c.Site, n); return new Page(d.Title, await Panel(c, n, true) + await NodeView.Render(c, d, "full")) { Tabs = await NodePages.Tabs(c, n), NodeType = n.Type }; }
    private static async Task<Page?> Discard(Ctx c)
    {
        var (n, w, at) = await Open(c); if (!Nodes.CanEdit(c, n)) throw new Forbidden(); if (at.Draft > 0) { var live = w.C.States.First(x => x.Published); n.Note = c.T("The changes were set aside. They are still in the list of revisions."); await c.Db.Tx(() => Settle(c.Site, n, c.Uid, new(w, at, live, false), 0)); c.Site.Invalidate(); c.Msg(c.T("The published version stays. Your changes are kept as a revision.")); }
        return c.Redirect("node/" + n.Id);
    }
    private static async Task<Page?> HistoryPage(Ctx c)
    {
        var (n, w, at) = await Open(c); var rows = await c.Db.Query("SELECT h.*,u.[name] AS who FROM {workflow_history} h LEFT JOIN {users} u ON u.[id]=h.[uid] WHERE h.[nid]=@id ORDER BY h.[id] DESC", new { id = n.Id }); string St(string k) => k == "" ? "" : w.State(k) is { } x ? Badge(c, x) : H(k); var t = new List<string[]>();
        foreach (var r in rows) t.Add([H(await Dates.Unix(c.Site, r.L("created"), "short")), H(r.Has("who") ? r.S("who") : c.T("System")), When(r.Has("source"), St(r.S("source")) + " → ") + St(r.S("target")), H(r.S("note")).Replace("\n", "<br>")]);
        return new Page($"{c.T("Approval of")} {n.Title}", await Panel(c, n) + When(at.Draft > 0 && Nodes.CanEdit(c, n), $"<p>{Ui.Button(c, $"node/{n.Id}/workflow/discard", "Discard the waiting changes", "btn", "Keep the published version and stop asking for approval of the changes?")}</p>") + Ui.Table(new[] { "Date", "Who", "Step", "Note" }.Select(c.T), t, c.T("Nothing has happened yet."))) { Tabs = await NodePages.Tabs(c, n) };
    }
    private static async Task<Page?> Queue(Ctx c)
    {
        var flows = (await All(c.Site)).Where(w => w.Ready).ToList(); var over = c.Can("access content overview"); if (c.Uid == 0 || !c.Can(Bypass) && !over && !flows.Any(w => w.C.Moves.Any(m => m.Roles.Any(c.User.Roles.Contains)))) throw new Forbidden(); var all = over && c.Query("show") == "all"; var types = await Nodes.Types(c.Site); var t = new List<string[]>();
        foreach (var r in await c.Db.Query($"SELECT n.*,u.[name] AS author,w.[changed] AS moved FROM {{workflow_node}} w JOIN {{node}} n ON n.[id]=w.[nid] LEFT JOIN {{users}} u ON u.[id]=n.[uid] WHERE n.[status]=0 OR w.[vid]>0 ORDER BY w.[changed] DESC{c.Db.Limit(1000)}"))
        {
            var n = new Node(r); if (t.Count >= 200 || !types.ContainsKey(n.Type) || await For(c.Site, n.Type) is not { } w) continue; var at = await Of(c.Site, w, n.Id); var l = Choices(c, w, at.State, n.Uid); if (!all && (l.Count == 0 || at.State.Key == w.First.Key && n.Uid != c.Uid)) continue;
            t.Add([$"<a href=\"{c.U(at.Draft > 0 ? $"node/{n.Id}/draft" : "node/" + n.Id)}\">{H(n.Title)}</a>", H(c.T(types[n.Type].Name)), H(n.Author), Badge(c, at.State) + When(at.Draft > 0, $" <small>{H(c.T("change to a published page"))}</small>"), H(await Dates.Unix(c.Site, r.L("moved"), "short")), H(string.Join(", ", l.Where(x => x.Value[0] == 't').Select(x => x.Label)))]);
        }
        var tabs = $"<div class=\"subtabs\"><a href=\"{c.U("admin/content/approval")}\"{When(!all, " aria-current=\"true\"")}>{H(c.T("Waiting for me"))}</a>{When(over, $"<a href=\"{c.U("admin/content/approval")}?show=all\"{When(all, " aria-current=\"true\"")}>{H(c.T("Everything in progress"))}</a>")}</div>";
        return new Page("Content", tabs + Ui.Table(new[] { "Title", "Type", "Author", "State", "Since", "What you can do" }.Select(c.T), t, c.T(all ? "No content is in progress." : "Nothing waits for you."))) { Tabs = over ? await AdminPages.ContentTabs(c) : [], Admin = c.Can("view the administration theme") };
    }

    // ---- configuration -------------------------------------------------------------------------------------------------------
    private static async Task<Flow> Get(Ctx c) => (await All(c.Site)).FirstOrDefault(w => w.Name == c.R["flow"]) ?? throw new NotFound();
    private static async Task Save(Site s, Flow w)
    {
        var row = new Row { ["name"] = w.Name, ["title"] = w.Title, ["description"] = w.Description, ["enabled"] = w.Enabled, ["config"] = JsonSerializer.Serialize(w.C) }; if (w.Id == 0) w.Id = await s.Db.Insert("workflow", row); else await s.Db.Update("workflow", w.Id, row); s.Invalidate();
    }
    private static string Unique(string want, IEnumerable<string> used) { if (want is "" or "add") want = "step"; var have = used.ToHashSet(); var k = want; for (var i = 2; have.Contains(k); i++) k = $"{want}_{i}"; return k; }

    private static FlowConfig Preset(string kind, List<long> roles)
    {
        FlowState S(string k, string t, bool p, string color) => new() { Key = k, Title = t, Published = p, Color = color }; FlowMove M(string k, string l, string from, string to, bool author = false, bool note = false) => new() { Key = k, Label = l, From = [.. from.Split(',')], To = to, Author = author, Note = note, Roles = k is "submit" or "restore" ? new List<long>() : roles.ToList() };
        return kind == "two"
            ? new() { States = [S("draft", "Draft", false, "wait"), S("review", "First review", false, "wait"), S("final", "Final approval", false, "wait"), S("published", "Published", true, "good"), S("archived", "Archived", false, "")], Moves = [M("submit", "Submit for review", "draft", "review", true), M("pass", "Pass on for final approval", "review", "final"), M("approve", "Approve and publish", "final", "published"), M("reject", "Send back to the author", "review,final", "draft", false, true), M("archive", "Take offline", "published", "archived"), M("restore", "Back to draft", "archived", "draft", true)] }
            : new() { States = [S("draft", "Draft", false, "wait"), S("review", "Needs review", false, "wait"), S("published", "Published", true, "good"), S("archived", "Archived", false, "")], Moves = [M("submit", "Submit for review", "draft", "review", true), M("approve", "Approve and publish", "review", "published"), M("reject", "Send back to the author", "review", "draft", false, true), M("archive", "Take offline", "published", "archived"), M("restore", "Back to draft", "archived", "draft", true)] };
    }
    /// <summary>One ready-made workflow. No content type uses it until somebody chooses so.</summary>
    public static async Task Seed(Site s)
    {
        if (Val.Lng(await s.Db.Scalar("SELECT COUNT(*) FROM {workflow}")) > 0) return; await Save(s, new Flow { Name = "editorial", Title = "Editorial approval", Description = "The author writes and submits. Somebody else approves, and the content goes online.", C = Preset("one", []) });
    }

    private static async Task<List<NodeType>> Users(Site s, string name) => (await Nodes.AllTypes(s)).Values.Where(t => t.Set("workflow") == name).ToList();
    private static async Task Use(Site s, string name, HashSet<string> types)
    {
        foreach (var t in (await Nodes.AllTypes(s)).Values.ToList()) { var on = types.Contains(t.Type); if (on == (t.Set("workflow") == name)) continue; if (on) t.S["workflow"] = name; else t.S.Remove("workflow"); await Nodes.SaveType(s, t); }
    }
    private static async Task<string> TypeBoxes(Ctx c, string name) { var all = await All(c.Site); return $"<fieldset class=\"field choices\"><legend>{H(c.T("Content types that follow this workflow"))}</legend>{Join((await Nodes.Types(c.Site)).Values, t => $"<label><input type=\"checkbox\" name=\"types\" value=\"{t.Type}\"{When(name != "" && t.Set("workflow") == name, " checked")}> <span>{H(c.T(t.Name))}{When(t.Set("workflow") is { Length: > 0 } o && o != name && all.Any(w => w.Name == o), $"<small>{H(c.T("Now follows"))} {H(all.FirstOrDefault(w => w.Name == t.Set("workflow"))?.Title)}</small>")}</span></label>")}</fieldset>"; }
    private static async Task<string> RoleBoxes(Ctx c, List<long> on, string label, string help) => $"<fieldset class=\"field choices\"><legend>{H(c.T(label))}</legend>{Join((await c.Site.Roles()).Where(r => r.L("id") != 1), r => $"<label><input type=\"checkbox\" name=\"roles\" value=\"{r.L("id")}\"{When(on.Contains(r.L("id")), " checked")}> <span>{H(c.T(r.S("name")))}</span></label>")}<small>{H(c.T(help))}</small></fieldset>";
    private static string Chain(Ctx c, Flow w) => $"<span class=\"wf-chain\">{string.Join("<i aria-hidden=\"true\">→</i>", w.C.States.Select(x => Badge(c, x)))}</span>";

    private static async Task<Page?> List(Ctx c)
    {
        var t = new List<string[]>(); foreach (var w in await All(c.Site)) t.Add([$"<a href=\"{c.U($"{Base}/{w.Name}")}\"><b>{H(c.T(w.Title))}</b></a><p class=\"hint\">{H(c.T(w.Description))}</p>", Chain(c, w), await Users(c.Site, w.Name) is { Count: > 0 } u ? H(string.Join(", ", u.Select(x => c.T(x.Name)))) : $"<em>{H(c.T("none yet"))}</em>", H(c.T(!w.Enabled ? "Off" : w.Ready ? "On" : "Not complete")), $"<a href=\"{c.U($"{Base}/{w.Name}")}\">{H(c.T("configure"))}</a>"]);
        return new Page("Approval workflows", $"<p>{H(c.T("Content follows the steps of its workflow before visitors can see it. Every step has its own people. Open a workflow to choose the content types that use it."))}</p>" + Ui.Table(new[] { "Workflow", "States", "Content types", "Status", "Operations" }.Select(c.T), t, c.T("No workflows yet."))) { Crumbs = [("Configuration", "admin/config")], Actions = $"<a class=\"btn btn-primary\" href=\"{c.U(Base + "/add")}\">{Icon("plus")} {H(c.T("Add workflow"))}</a>" };
    }
    private static async Task<Page?> AddPage(Ctx c)
    {
        if (c.IsPost)
        {
            var title = c.F("title").Trim(); if (title == "") throw new UserError("Name field is required."); var name = Unique(StructurePages.Machine(title), (await All(c.Site)).Select(w => w.Name));
            await Save(c.Site, new Flow { Name = name, Title = title, Description = c.F("description").Trim(), C = Preset(c.F("kind"), c.Form["roles"].Select(x => Val.Lng(x)).Where(x => x > 1).ToList()) }); await Use(c.Site, name, c.Form["types"].ToHashSet()); await c.Site.Log("workflow", $"Added the workflow {title}.", c.Uid); c.Msg(c.T("The workflow has been added. Check who may do each step.")); return c.Redirect($"{Base}/{name}");
        }
        return new Page("Add workflow", Ui.Form(c, Ui.Text(c, "title", "Name", "", "For example: News approval.", "text", true) + Ui.Area(c, "description", "Description", "", "", 2) + Ui.Radios(c, "kind", "Start with", "one", [("one", "One approval", "Draft, Needs review, Published, Archived."), ("two", "Two approvals", "Draft, First review, Final approval, Published, Archived.")], "You can add, rename and remove states and steps afterwards.") + await RoleBoxes(c, [], "Who approves", "Administrators always can. The author submits the content.") + await TypeBoxes(c, ""), "Add workflow")) { Crumbs = Crumb };
    }
    private static async Task<Page?> Edit(Ctx c)
    {
        var w = await Get(c); var here = $"{Base}/{w.Name}";
        if (c.IsPost)
        {
            var title = c.F("title").Trim(); if (title == "") throw new UserError("Name field is required."); var order = w.C.States.OrderBy(x => Val.Lng(c.F("w_" + x.Key))).ToList(); if (order.Count > 0 && order[0].Published) throw new UserError("New content starts in the first state, so that one can't be a published state.");
            w.Title = title; w.Description = c.F("description").Trim(); w.Enabled = c.Form["enabled"].LastOrDefault() == "1"; w.C.States = order; w.C.Hide = c.F("hide") == "1"; w.C.Self = c.Form["self"].LastOrDefault() == "1"; w.C.Email = c.Form["email"].LastOrDefault() == "1";
            await Save(c.Site, w); await Use(c.Site, w.Name, c.Form["types"].ToHashSet()); await c.Site.Log("workflow", $"Saved the workflow {title}.", c.Uid); c.Msg(c.T("The configuration options have been saved.")); return c.Redirect(here);
        }
        var roles = (await c.Site.Roles()).ToDictionary(r => r.L("id"), r => c.T(r.S("name"))); string Who(FlowMove m) { var l = m.Roles.Where(roles.ContainsKey).Select(r => roles[r]).ToList(); if (m.Author) l.Insert(0, c.T("author")); return l.Count == 0 ? c.T("administrators only") : string.Join(", ", l); } var i = 0;
        var form = Ui.Form(c, Ui.Text(c, "title", "Name", w.Title, "", "text", true) + Ui.Area(c, "description", "Description", w.Description, "", 2) + Ui.Check(c, "enabled", "Use this workflow", w.Enabled) + await TypeBoxes(c, w.Name)
            + $"<div class=\"field\"><label>{H(c.T("Order of the states"))}</label><ul class=\"tree\" data-order>{Join(w.C.States, x => $"<li data-weight=\"w_{x.Key}\" draggable=\"true\" tabindex=\"0\"><span class=\"handle\" aria-hidden=\"true\">⠿</span><span class=\"grow\">{Badge(c, x)}</span><input type=\"hidden\" name=\"w_{x.Key}\" value=\"{i++}\"></li>")}</ul><small>{H(c.T("New content starts in the first one."))}</small></div>"
            + Ui.Radios(c, "hide", "When somebody who can't publish changes a published page", w.C.Hide ? "1" : "0", [("0", "Keep the present version online until the change is approved", "Visitors never see a gap."), ("1", "Take the page offline until the change is approved", "")]) + Ui.Check(c, "self", "People may approve their own content", w.C.Self) + Ui.Check(c, "email", "Also send an email", w.C.Email, "People always get a message under the bell in the toolbar. Email needs the mail server in Configuration."), "Save configuration");
        var states = Ui.Table(new[] { "State", "Visitors", "Operations" }.Select(c.T), w.C.States.Select(x => new[] { Badge(c, x), H(c.T(x.Published ? "can see the content" : "can't see the content")), $"<a href=\"{c.U($"{here}/state/{x.Key}")}\">{H(c.T("edit"))}</a> {Ui.Button(c, $"{here}/state/{x.Key}/delete", "delete", "linkish", "Delete this state and the steps that lead to it?")}" }), "");
        var moves = Ui.Table(new[] { "Step", "From", "To", "Who", "Operations" }.Select(c.T), w.C.Moves.Select(m => new[] { $"<b>{H(c.T(m.Label))}</b>{When(m.Note, $"<p class=\"hint\">{H(c.T("needs a note"))}</p>")}", string.Join(" ", m.From.Select(w.State).OfType<FlowState>().Select(x => Badge(c, x))), w.State(m.To) is { } to ? Badge(c, to) : "–", H(Who(m)), $"<a href=\"{c.U($"{here}/step/{m.Key}")}\">{H(c.T("edit"))}</a> {Ui.Button(c, $"{here}/step/{m.Key}/delete", "delete", "linkish", "Delete this step?")}" }), c.T("No steps yet. Without steps only administrators can publish."));
        string Add(string p, string l) => $"<a class=\"btn btn-sm\" href=\"{c.U($"{here}/{p}/add")}\">{Icon("plus")} {H(c.T(l))}</a>";
        return new Page(w.Title, When(!w.Ready && w.Enabled, $"<div class=\"msg msg-error\">{H(c.T("This workflow isn't used yet. It needs a first state that isn't published and at least one published state."))}</div>") + $"<p>{Chain(c, w)}</p>" + Ui.Card(c.T("Steps"), moves, Add("step", "Add step")) + Ui.Card(c.T("States"), states, Add("state", "Add state")) + Ui.Card(c.T("Settings"), form) + Ui.Button(c, here + "/delete", "Delete workflow", "btn btn-danger", "Delete this workflow? Content keeps its present status, and its types publish without approval again.")) { Crumbs = Crumb };
    }
    private static async Task<Page?> Drop(Ctx c)
    {
        var w = await Get(c); await Use(c.Site, w.Name, []); await c.Db.Exec("DELETE FROM {workflow} WHERE [id]=@id", new { id = w.Id }); await c.Db.Exec("DELETE FROM {workflow_node} WHERE [wf]=@w", new { w = w.Name }); c.Site.Invalidate(); await c.Site.Log("workflow", $"Deleted the workflow {w.Title}.", c.Uid); c.Msg(c.T("The workflow has been deleted.")); return c.Redirect(Base);
    }

    private static async Task<long> Held(Ctx c, Flow w, string state) => Val.Lng(await c.Db.Scalar("SELECT COUNT(*) FROM {workflow_node} WHERE [wf]=@w AND [state]=@s", new { w = w.Name, s = state }));
    private static async Task<Page?> StatePage(Ctx c)
    {
        var w = await Get(c); var isNew = c.R["key"] == "add"; var x = isNew ? new FlowState() : w.State(c.R["key"]) ?? throw new NotFound(); var held = isNew ? 0 : await Held(c, w, x.Key);
        if (c.IsPost)
        {
            var title = c.F("title").Trim(); if (title == "") throw new UserError("Name field is required."); var pub = c.Form["published"].LastOrDefault() == "1";
            if (!isNew && pub != x.Published) { if (held > 0) throw new UserError($"{held} pieces of content are in this state. Move them to another state before you change what visitors see."); if (pub && w.First.Key == x.Key) throw new UserError("New content starts in the first state, so that one can't be a published state."); if (!pub && w.C.States.Count(y => y.Published) == 1) throw new UserError("A workflow needs at least one published state."); }
            x.Title = title; x.Published = pub; x.Color = c.F("color"); if (isNew) { x.Key = Unique(StructurePages.Machine(title), w.C.States.Select(y => y.Key)); w.C.States.Add(x); } await Save(c.Site, w); c.Msg(c.T("Your configuration has been saved.")); return c.Redirect($"{Base}/{w.Name}");
        }
        return new Page(isNew ? "Add state" : x.Title, Ui.Form(c, Ui.Text(c, "title", "Name", x.Title, "For example: Legal check.", "text", true) + Ui.Check(c, "published", "Visitors can see content in this state", x.Published) + Ui.Select(c, "color", "Colour", x.Color, [("", c.T("Automatic")), ("wait", c.T("Yellow")), ("good", c.T("Green")), ("bad", c.T("Red"))])) + When(held > 0, $"<p class=\"hint\">{held} {H(c.T("pieces of content are in this state now."))}</p>")) { Crumbs = [.. Crumb, (w.Title, $"{Base}/{w.Name}")] };
    }
    private static async Task<Page?> DropState(Ctx c)
    {
        var w = await Get(c); var x = w.State(c.R["key"]) ?? throw new NotFound(); if (await Held(c, w, x.Key) is var held and > 0) throw new UserError($"{held} pieces of content are in this state. Move them to another state first."); var left = w.C.States.Where(y => y.Key != x.Key).ToList();
        if (left.Count < 2 || left[0].Published || !left.Any(y => y.Published)) throw new UserError("A workflow needs a first state that isn't published and at least one published state."); w.C.States = left; w.C.Moves.RemoveAll(m => m.To == x.Key); foreach (var m in w.C.Moves) m.From.Remove(x.Key); w.C.Moves.RemoveAll(m => m.From.Count == 0); await Save(c.Site, w); c.Msg(c.T("The state has been deleted.")); return c.Redirect($"{Base}/{w.Name}");
    }
    private static async Task<Page?> MovePage(Ctx c)
    {
        var w = await Get(c); var isNew = c.R["key"] == "add"; var m = isNew ? new FlowMove() : w.C.Moves.FirstOrDefault(y => y.Key == c.R["key"]) ?? throw new NotFound();
        if (c.IsPost)
        {
            var label = c.F("label").Trim(); if (label == "") throw new UserError("Name field is required."); var to = c.F("to"); var from = c.Form["from"].Where(k => w.State(k) != null && k != to).ToList(); if (w.State(to) == null) throw new UserError("Choose the state it leads to."); if (from.Count == 0) throw new UserError("Choose at least one state it starts from. It can't be the state it leads to.");
            m.Label = label; m.From = from; m.To = to; m.Author = c.Form["author"].LastOrDefault() == "1"; m.Note = c.Form["note"].LastOrDefault() == "1"; m.Roles = c.Form["roles"].Select(x => Val.Lng(x)).Where(x => x > 1).ToList(); if (isNew) { m.Key = Unique(StructurePages.Machine(label), w.C.Moves.Select(y => y.Key)); w.C.Moves.Add(m); } await Save(c.Site, w); c.Msg(c.T("Your configuration has been saved.")); return c.Redirect($"{Base}/{w.Name}");
        }
        return new Page(isNew ? "Add step" : m.Label, Ui.Form(c, Ui.Text(c, "label", "Text on the button", m.Label, "For example: Approve and publish.", "text", true) + $"<fieldset class=\"field choices\"><legend>{H(c.T("From"))}</legend>{Join(w.C.States, x => $"<label><input type=\"checkbox\" name=\"from\" value=\"{x.Key}\"{When(m.From.Contains(x.Key), " checked")}> <span>{H(c.T(x.Title))}</span></label>")}</fieldset>" + Ui.Select(c, "to", "To", m.To, w.C.States.Select(x => (x.Key, c.T(x.Title)))) + Ui.Check(c, "author", "The author may do this", m.Author) + await RoleBoxes(c, m.Roles, "People with these roles may do this", "Administrators always can.") + Ui.Check(c, "note", "Ask for a note", m.Note, "For example, why content was sent back."))) { Crumbs = [.. Crumb, (w.Title, $"{Base}/{w.Name}")] };
    }
    private static async Task<Page?> DropMove(Ctx c) { var w = await Get(c); w.C.Moves.RemoveAll(m => m.Key == c.R["key"]); await Save(c.Site, w); c.Msg(c.T("The step has been deleted.")); return c.Redirect($"{Base}/{w.Name}"); }
}
