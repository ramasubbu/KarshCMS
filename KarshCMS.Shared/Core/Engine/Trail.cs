namespace KarshCMS.Core.Engine;

/// <summary>What happened to each record, notes staff add to it, and the messages people get about it.</summary>
public static class Trail
{
    private static readonly HashSet<string> Quiet = ["user", "buyer", "parent_user", "cashier", "nurse", "host", "checked_by", "paid_by", "asked_by"];

    public static Task Add(Site s, string entity, long id, long uid, string kind, string body) => s.Db.Insert("record_log", new Row { ["entity"] = entity, ["record_id"] = id, ["uid"] = uid, ["kind"] = kind, ["body"] = body.Length > 4000 ? body[..4000] : body, ["created"] = Site.Now });
    public static async Task Notify(Site s, long to, string text, string path) { if (to > 0) await s.Db.Insert("notice", new Row { ["uid"] = to, ["body"] = text.Length > 250 ? text[..250] : text, ["path"] = path, ["seen"] = 0, ["created"] = Site.Now }); }

    /// <summary>The account a record belongs to: its owner field, the owner of a linked record, or whoever made it.</summary>
    public static async Task<long> OwnerOf(Site s, EntityDef e, Row r)
    {
        var o = e.A("owner"); if (o == "") return 0; var p = o.Split('.'); if (e.F(p[0]) is not { } f) return r.L("uid"); if (p.Length == 1) return r.L(f.Name) > 0 ? r.L(f.Name) : r.L("uid");
        return r.L(f.Name) > 0 && await s.Entity(f.Arg) != null ? (await s.Store.Load(f.Arg, r.L(f.Name)))?.L(p[1]) ?? 0 : 0;
    }

    /// <summary>Called after every save: writes the history and tells the people concerned.</summary>
    public static async Task Saved(Site s, EntityDef e, Row row, Row? old, long uid)
    {
        if (e.Name.StartsWith("sys_") || e.Parent != "") return; var id = row.L("id"); var changed = old == null ? [] : e.Fields.Where(f => !f.Computed && row.S(f.Name) != old.S(f.Name)).ToList(); if (old != null && changed.Count == 0) return;
        if (old == null) await Add(s, e.Name, id, uid, "change", "Created");
        else
        {
            var a = new Row(old); var b = new Row(row); if (changed.Any(f => f.IsRef)) await s.Store.AddRefTitles(new EntityDef { Fields = changed.Where(f => f.IsRef).ToList() }, [a, b]); string V(FieldDef f, Row r) => r.S(f.Name) == "" ? "empty" : f.IsRef ? r.S(f.Name + "__title") : r.S(f.Name);
            await Add(s, e.Name, id, uid, "change", string.Join("\n", changed.Select(f => f.Long || f.Has("private") || f.Type is "secret" or "image" or "file" ? $"{f.Label} changed" : $"{f.Label}: {V(f, a)} → {V(f, b)}")));
        }
        foreach (var f in e.Fields.Where(f => f.Type == "user" && !Quiet.Contains(f.Name))) if (row.L(f.Name) is var who and > 0 && who != uid && who != (old?.L(f.Name) ?? 0)) await Notify(s, who, $"{e.Label} for you: {row.S("title")}", $"record/{e.Name}/{id}");
        if (old != null && e.Status is { } st && changed.Contains(st) && await OwnerOf(s, e, row) is var owner and > 0 && owner != uid) await Notify(s, owner, $"{e.Label} {row.S("title")}: {row.S(st.Name)}", $"my/{e.Name}/{id}");
    }

    public static async Task<string> Card(Ctx c, EntityDef e, long id, string path)
    {
        var rows = await c.Db.Query($"SELECT l.*, u.[name] AS who FROM {{record_log}} l LEFT JOIN {{users}} u ON u.[id]=l.[uid] WHERE l.[entity]=@e AND l.[record_id]=@i AND l.[kind] IN ('change','note','mail') ORDER BY l.[id] DESC{c.Db.Limit(60)}", new { e = e.Name, i = id });
        var form = $"<form method=\"post\" class=\"note-form noprint\" action=\"{c.U(path + "/note")}\"><input type=\"hidden\" name=\"_token\" value=\"{c.Token()}\"><input name=\"body\" required maxlength=\"2000\" placeholder=\"{H(c.T("Write a note for your team"))}\" aria-label=\"{H(c.T("Note"))}\"><button class=\"btn\">{H(c.T("Add note"))}</button></form>";
        return Ui.Card(c.T("Notes and history"), form + (rows.Count == 0 ? "" : $"<ul class=\"trail\">{Join(rows, r => $"<li class=\"{H(r.S("kind"))}\"><small>{H(r.Has("who") ? r.S("who") : c.T("System"))}, {Pages.Content.Ago(c, r.L("created"))}</small><p>{H(r.S("body")).Replace("\n", "<br>")}</p></li>")}</ul>"));
    }

    public static async Task<string> Bell(Ctx c)
    {
        if (c.Uid == 0) return ""; var n = await c.Site.Quick("notice", c.Uid.ToString(), 20, async () => Val.Lng(await c.Db.Scalar("SELECT COUNT(*) FROM {notice} WHERE [uid]=@u AND [seen]=0", new { u = c.Uid })));
        return $"<a href=\"{c.U("notices")}\" aria-label=\"{H(c.T("Notifications"))}\">{Icon("bell")}{When(n > 0, $" <b class=\"count\">{n}</b>")}</a>";
    }

    /// <summary>Once a day: reminders written in the module files, each sent once for each record.</summary>
    public static async Task Remind(Site s, List<string> done)
    {
        var today = DateTime.Today.ToString("yyyy-MM-dd"); if (await s.Var("remind_last") == today) return; await s.SetVar("remind_last", today); var ents = await s.Entities();
        foreach (var d in (await s.Enabled()).Values.SelectMany(m => m.Reminders))
        {
            if (!ents.TryGetValue(d.Entity, out var e)) continue; var sent = 0; var args = new Row { ["rk"] = "remind:" + d.Title, ["re"] = e.Name };
            foreach (var r in await s.Db.Query($"SELECT * FROM {e.From} WHERE {EntityStore.Where(e, d.Where, args)} AND [id] NOT IN (SELECT l.[record_id] FROM {{record_log}} l WHERE l.[entity]=@re AND l.[kind]=@rk) ORDER BY [id]{s.Db.Limit(2000)}", args))
                try
                {
                    await s.Store.AddRefTitles(e, [r]); var to = Val.Str(await s.Store.Eval(e, r, d.To)); var text = await s.Store.FillText(e, r, d.Text); var owner = await OwnerOf(s, e, r); if (!to.Contains('@') && owner == 0) continue;
                    if (to.Contains('@')) await Mail.Queue(s, to, await s.Store.FillText(e, r, d.Subject), text, e.Module); await Notify(s, owner, text, $"my/{e.Name}/{r.L("id")}"); await Add(s, e.Name, r.L("id"), 0, "remind:" + d.Title, text); await Add(s, e.Name, r.L("id"), 0, "mail", $"{d.Title}: reminder sent"); sent++;
                }
                catch (UserError x) { await s.Log("reminder", $"{d.Title}: {x.Message}", 0, "warning"); }
            if (sent > 0) done.Add($"{d.Title}: {sent} reminders");
        }
    }
}
