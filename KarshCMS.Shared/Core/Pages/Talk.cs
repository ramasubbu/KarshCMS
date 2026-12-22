using System.Collections.Concurrent;
using System.Net.WebSockets;

namespace KarshCMS.Core.Pages;

/// <summary>Realtime rooms: chat channels, direct messages and browser-to-browser video meetings.</summary>
public static class Talk
{
    private sealed class Peer(string id, string name, WebSocket socket) { public string Id => id; public string Name => name; public WebSocket Socket => socket; public readonly SemaphoreSlim Gate = new(1, 1); }
    private static readonly ConcurrentDictionary<string, ConcurrentDictionary<string, Peer>> Rooms = new();

    public static void Map()
    {
        Router.Get("chat", null, Chat);
        Router.Get("chat/{id}", null, Chat);
        Router.Post("chat/new", null, New);
        Router.Post("chat/{id}/send", null, Send);
        Router.Post("chat/with/{id}", null, async c => { await On(c, "chat"); return c.Redirect("chat/" + await Direct(c, c.Id)); });
        Router.Get("meet", null, Lobby);
        Router.Post("meet/new", null, NewMeeting);
        Router.Get("meet/{code}", null, Meeting);
    }
    private static async Task On(Ctx c, string f) { if (c.Uid == 0) throw new Forbidden(); if (!await c.Site.Feature(f)) throw new NotFound(); }
    private static async Task<bool> Member(Ctx c, long channel) =>
        await c.Db.Scalar("SELECT [id] FROM {rt_member} WHERE [channel]=@c AND [person]=@u", new { c = channel, u = c.Uid }) != null || await c.Db.Scalar("SELECT [id] FROM {rt_channel} WHERE [id]=@c AND [kind]='Open'", new { c = channel }) != null;

    private static async Task<Page?> Chat(Ctx c)
    {
        await On(c, "chat");
        var list = await c.Db.Query("SELECT * FROM {rt_channel} WHERE [kind]='Open' OR [id] IN (SELECT [channel] FROM {rt_member} WHERE [person]=@u) ORDER BY [changed] DESC", new { u = c.Uid });
        var id = c.Id > 0 ? c.Id : list.FirstOrDefault()?.L("id") ?? 0; if (c.Id > 0 && !await Member(c, id)) throw new NotFound();
        var names = new Dictionary<long, string>();
        foreach (var d in list) names[d.L("id")] = d.S("kind") != "Direct" ? "# " + d.S("name") : Val.Str(await c.Db.Scalar("SELECT u.[name] FROM {rt_member} m JOIN {users} u ON u.[id]=m.[person] WHERE m.[channel]=@c AND m.[person]<>@u", new { c = d.L("id"), u = c.Uid }));
        var msgs = id == 0 ? new List<Row>() : await c.Db.Query($"SELECT m.*, u.[name] AS who FROM {{rt_message}} m LEFT JOIN {{users}} u ON u.[id]=m.[uid] WHERE m.[channel]=@c ORDER BY m.[id] DESC{c.Db.Limit(100)}", new { c = id }); msgs.Reverse();
        var people = await c.Db.Query($"SELECT [id],[name] FROM {{users}} WHERE [active]=1 AND [id]<>@u ORDER BY [name]{c.Db.Limit(200)}", new { u = c.Uid });
        var title = names.GetValueOrDefault(id, ""); var call = id > 0 && await c.Site.Feature("meet") ? Ui.Button(c, "meet/new", "Start video call", "btn btn-sm", "", Ui.Hidden("name", title)) : "";
        var send = $"<form class=\"chat-send\" action=\"{c.U($"chat/{id}/send")}\"><input type=\"hidden\" name=\"_token\" value=\"{c.Token()}\"><label class=\"btn\" title=\"{H(c.T("Attach a file"))}\">{Icon("file")}<input type=\"file\" name=\"file\" aria-label=\"{H(c.T("Attach a file"))}\"></label><input name=\"body\" placeholder=\"{H(c.T("Write a message"))}\" aria-label=\"{H(c.T("Write a message"))}\" autocomplete=\"off\"><button class=\"btn btn-primary\">{H(c.T("Send"))}</button>{await Connect.QuickReplies(c)}</form>";
        var room = id == 0 ? $"<div class=\"empty\"><p>{H(c.T("Start a channel or message someone."))}</p></div>" : $"<section class=\"chat-room\" data-chat=\"{id}\" data-me=\"{c.Uid}\"><header><h2>{H(title)}</h2>{call}</header><div class=\"chat-log\" aria-live=\"polite\">{Join(msgs, m => Bubble(m.L("uid") == c.Uid, m.L("uid") == 0 ? c.T("Automatic answer") : m.S("who"), m.S("body"), m.S("attachment"), m.L("created")))}</div>{send}</section>";
        var make = Ui.Form(c, Ui.Text(c, "name", "Channel name", "") + Ui.Wrap(c, "people", "People", $"<select id=\"f-people\" name=\"people\" multiple size=\"5\">{Ui.Options(people.Select(p => (p.S("id"), p.S("name"))), "")}</select>", "Pick one person and leave the name empty for a private chat.") + Ui.Check(c, "open", "Anyone can join", false), "Start", c.U("chat/new"));
        return new Page(c.T("Chat"), $"<div class=\"chat\"><aside><details class=\"more\"><summary>{H(c.T("New chat"))}</summary>{make}</details><nav>{Join(list, l => $"<a href=\"{c.U("chat/" + l.L("id"))}\"{When(l.L("id") == id, " aria-current=\"page\"")}>{H(names[l.L("id")])}</a>")}</nav></aside>{room}</div>") { Full = true };
    }

    private static string Bubble(bool mine, string who, string body, string file, long at)
    {
        var text = Regex.Replace(H(body), @"https?://[^\s<]+", m => $"<a href=\"{m.Value}\" target=\"_blank\" rel=\"noopener nofollow\">{m.Value}</a>").Replace("\n", "<br>");
        var att = file == "" ? "" : Regex.IsMatch(file, @"\.(jpe?g|png|gif|webp)$") ? $"<img src=\"{H(file)}\" alt=\"\">" : $"<a href=\"{H(file)}\" target=\"_blank\">{H(Path.GetFileName(file))}</a>";
        return $"<div class=\"bubble{When(mine, " mine")}\"><small>{H(who)} · {DateTimeOffset.FromUnixTimeSeconds(at).ToLocalTime():HH:mm}</small>{When(body != "", $"<p>{text}</p>")}{att}</div>";
    }

    private static async Task<long> Direct(Ctx c, long other)
    {
        var had = Val.Lng(await c.Db.Scalar("SELECT a.[channel] FROM {rt_member} a JOIN {rt_member} b ON b.[channel]=a.[channel] JOIN {rt_channel} ch ON ch.[id]=a.[channel] WHERE ch.[kind]='Direct' AND a.[person]=@a AND b.[person]=@b", new { a = c.Uid, b = other })); if (had > 0) return had;
        if (other == c.Uid || (await c.Site.LoadUser(other)).Id == 0) throw new NotFound();
        var id = await c.Store.Save("rt_channel", new Row { ["name"] = "Direct", ["kind"] = "Direct" }, 0, null, c.Uid);
        foreach (var p in new[] { c.Uid, other }) await c.Store.Save("rt_member", new Row { ["channel"] = id, ["person"] = p }, 0, null, c.Uid);
        return id;
    }

    private static async Task<Page?> New(Ctx c)
    {
        await On(c, "chat"); var ppl = c.Form["people"].Select(p => Val.Lng(p)).Where(p => p > 0).ToList(); var name = c.F("name").Trim();
        if (name == "") return ppl.Count == 1 ? c.Redirect("chat/" + await Direct(c, ppl[0])) : throw new UserError("Name the channel, or pick one person.");
        var id = await c.Store.Save("rt_channel", new Row { ["name"] = name, ["kind"] = c.Form["open"].LastOrDefault() == "1" ? "Open" : "Group" }, 0, null, c.Uid);
        foreach (var p in ppl.Append(c.Uid).Distinct()) await c.Store.Save("rt_member", new Row { ["channel"] = id, ["person"] = p }, 0, null, c.Uid);
        return c.Redirect("chat/" + id);
    }

    private static async Task<Page?> Send(Ctx c)
    {
        await On(c, "chat"); if (!await Member(c, c.Id)) throw new Forbidden();
        var body = c.F("body").Trim(); var file = c.Form.Files.FirstOrDefault(f => f.Length > 0) is { } up ? await Ui.SaveUpload(c, up) : "";
        if (body.Length > 8000) throw new UserError("That message is too long.");
        if (body != "" || file != "")
        {
            await c.Db.Insert("rt_message", new Row { ["title"] = body.Length > 80 ? body[..80] : body, ["channel"] = c.Id, ["body"] = body, ["attachment"] = file, ["uid"] = c.Uid, ["published"] = 1, ["created"] = Site.Now, ["changed"] = Site.Now });
            await c.Db.Exec("UPDATE {rt_channel} SET [changed]=@t WHERE [id]=@id", new { t = Site.Now, id = c.Id });
            await Broadcast($"{c.Site.Config.Host}/chat-{c.Id}", new { t = "msg", uid = c.Uid, html = Bubble(false, c.User.Name, body, file, Site.Now) }, null);
        }
        if (body != "" && await c.Db.Scalar("SELECT [id] FROM {rt_channel} WHERE [id]=@i AND [kind]='Direct'", new { i = c.Id }) != null && await Connect.Bot(c.Site, body) is { Length: > 0 } auto)
        {
            await c.Db.Insert("rt_message", new Row { ["title"] = auto.Length > 80 ? auto[..80] : auto, ["channel"] = c.Id, ["body"] = auto, ["attachment"] = "", ["uid"] = 0, ["published"] = 1, ["created"] = Site.Now, ["changed"] = Site.Now }); await Broadcast($"{c.Site.Config.Host}/chat-{c.Id}", new { t = "msg", uid = 0, html = Bubble(false, c.T("Automatic answer"), auto, "", Site.Now) }, null);
        }
        await c.Json(new { ok = true }); return null;
    }

    /// <summary>Puts a message in the private chat of two people, making the chat if they have none.</summary>
    public static async Task Say(Site s, long from, long to, string body, string file)
    {
        var ch = Val.Lng(await s.Db.Scalar("SELECT a.[channel] FROM {rt_member} a JOIN {rt_member} b ON b.[channel]=a.[channel] JOIN {rt_channel} ch ON ch.[id]=a.[channel] WHERE ch.[kind]='Direct' AND a.[person]=@a AND b.[person]=@b", new { a = from, b = to }));
        if (ch == 0) { ch = await s.Store.Save("rt_channel", new Row { ["name"] = "Direct", ["kind"] = "Direct" }, 0, null, from); foreach (var p in new[] { from, to }) await s.Store.Save("rt_member", new Row { ["channel"] = ch, ["person"] = p }, 0, null, from); }
        await s.Db.Insert("rt_message", new Row { ["title"] = body.Length > 80 ? body[..80] : body, ["channel"] = ch, ["body"] = body, ["attachment"] = file, ["uid"] = from, ["published"] = 1, ["created"] = Site.Now, ["changed"] = Site.Now }); await s.Db.Exec("UPDATE {rt_channel} SET [changed]=@t WHERE [id]=@i", new { t = Site.Now, i = ch });
        await Broadcast($"{s.Config.Host}/chat-{ch}", new { t = "msg", uid = from, html = Bubble(false, (await s.LoadUser(from)).Name, body, file, Site.Now) }, null); await Trail.Notify(s, to, body, "chat/" + ch);
    }

    private static async Task<Page?> NewMeeting(Ctx c)
    {
        await On(c, "meet"); var code = $"{Passwords.Random(2)}-{Passwords.Random(2)}-{Passwords.Random(2)}"; var later = c.F("starts") != "";
        await c.Store.Save("rt_meeting", new Row { ["name"] = c.F("name") == "" ? "Meeting" : c.F("name"), ["code"] = code, ["starts"] = later ? c.F("starts") : DateTime.Now.ToString("yyyy-MM-ddTHH:mm"), ["host"] = c.Uid, ["mode"] = c.F("mode") == "Broadcast" ? "Broadcast" : "Meeting" }, 0, null, c.Uid);
        return c.Redirect(later ? "meet" : "meet/" + code);
    }

    private static async Task<Page?> Lobby(Ctx c)
    {
        await On(c, "meet"); var rows = await c.Db.Query($"SELECT * FROM {{rt_meeting}} WHERE [host]=@u ORDER BY [starts] DESC{c.Db.Limit(20)}", new { u = c.Uid });
        var form = Ui.Form(c, "<div class=\"fields\">" + Ui.Text(c, "name", "Name", "") + Ui.Text(c, "starts", "Starts", "", "Leave empty to start now.", "datetime-local") + Ui.Select(c, "mode", "Kind", "Meeting", [("Meeting", c.T("Meeting: everyone can speak")), ("Broadcast", c.T("Broadcast: only you are seen and heard"))]) + "</div>", "Create meeting", c.U("meet/new"));
        var list = Ui.Table(new[] { "Name", "Starts", "Link" }.Select(c.T), rows.Select(r => new[] { H(r.S("name")), H(r.S("starts").Replace('T', ' ')), $"<a href=\"{c.U("meet/" + r.S("code"))}\">{H(c.BaseUrl)}/meet/{H(r.S("code"))}</a>" }), c.T("None yet."));
        return new Page(c.T("Meetings"), Ui.Card(c.T("Start or plan a meeting"), form) + Ui.Card(c.T("Your meetings"), list));
    }

    private static async Task<Page?> Meeting(Ctx c)
    {
        await On(c, "meet"); var m = await c.Store.Find("rt_meeting", "code", c.R["code"]) ?? throw new NotFound(); var talk = m.S("mode") != "Broadcast" || m.L("host") == c.Uid;
        var ice = await c.Site.Var("ice_servers", "[{\"urls\":\"stun:stun.l.google.com:19302\"}]"); string Act(string a, string l) => $"<button class=\"btn\" data-act=\"{a}\">{H(c.T(l))}</button>";
        return new Page(m.S("name"), $"<div class=\"meet\" data-meet=\"{H(m.S("code"))}\" data-send=\"{(talk ? 1 : 0)}\" data-ice=\"{H(ice)}\"><div class=\"stage\"></div><aside><div class=\"chat-log\" aria-live=\"polite\"></div><form class=\"chat-send\"><input name=\"body\" placeholder=\"{H(c.T("Message everyone"))}\" aria-label=\"{H(c.T("Message everyone"))}\" autocomplete=\"off\"><button class=\"btn\">{H(c.T("Send"))}</button></form></aside><div class=\"meet-bar\">{When(talk, Act("mic", "Mute") + Act("cam", "Camera off") + Act("screen", "Share screen") + Act("record", "Record"))}{Act("link", "Copy link")}<a class=\"btn btn-danger\" href=\"{c.U("meet")}\">{H(c.T("Leave"))}</a></div></div>") { Full = true };
    }

    /// <summary>WebSocket endpoint: ?room=chat-12 or ?room=meet-code. Signals are relayed only inside the room.</summary>
    public static async Task Socket(Ctx c)
    {
        var room = c.Query("room"); var origin = c.Http.Request.Headers.Origin.ToString();
        var ok = c.Uid > 0 && (origin == "" || Uri.TryCreate(origin, UriKind.Absolute, out var ou) && ou.Authority == c.Http.Request.Host.Value);
        if (ok && Regex.Match(room, @"^chat-(\d{1,15})$") is { Success: true } cm) ok = await c.Site.Feature("chat") && await Member(c, long.Parse(cm.Groups[1].Value));
        else ok = ok && Regex.IsMatch(room, @"^meet-[a-z0-9\-]{5,40}$") && await c.Site.Feature("meet") && await c.Store.Find("rt_meeting", "code", room[5..]) != null;
        if (!ok) { c.Http.Response.StatusCode = 403; return; }
        using var ws = await c.Http.AcceptWebSocket();
        var key = c.Site.Config.Host + "/" + room; var me = new Peer(Passwords.Random(6), c.User.Name, ws); var peers = Rooms.GetOrAdd(key, _ => new());
        await SendTo(me, new { t = "hello", id = me.Id, peers = peers.Values.Select(p => new { id = p.Id, name = p.Name }) });
        peers[me.Id] = me; await Broadcast(key, new { t = "join", id = me.Id, name = me.Name }, me.Id);
        var buf = new byte[64 * 1024];
        try
        {
            while (ws.State == WebSocketState.Open)
            {
                using var ms = new MemoryStream(); WebSocketReceiveResult r;
                do { r = await ws.ReceiveAsync(new ArraySegment<byte>(buf), c.Abort); ms.Write(buf, 0, r.Count); if (ms.Length > 512 * 1024) return; } while (!r.EndOfMessage);
                if (r.MessageType == WebSocketMessageType.Close) break;
                JsonNode? j; try { j = JsonNode.Parse(ms.ToArray()); } catch (JsonException) { continue; }
                switch (j?["t"]?.ToString())
                {
                    case "signal": if (peers.TryGetValue(j["to"]?.ToString() ?? "", out var to)) await SendTo(to, new { t = "signal", from = me.Id, name = me.Name, data = j["data"] }); break;
                    case "say": if (j["text"]?.ToString() is { Length: > 0 and < 4000 } text) await Broadcast(key, new { t = "say", name = me.Name, text }, null); break;
                }
            }
        }
        catch (Exception e) when (e is WebSocketException or OperationCanceledException) { /* tab closed or network dropped */ }
        finally
        {
            peers.TryRemove(me.Id, out _);
            await Broadcast(key, new { t = "leave", id = me.Id }, null);
        }
    }

    private static async Task SendTo(Peer p, object o)
    {
        await p.Gate.WaitAsync();
        try { if (p.Socket.State == WebSocketState.Open) await p.Socket.SendAsync(new ArraySegment<byte>(JsonSerializer.SerializeToUtf8Bytes(o)), WebSocketMessageType.Text, true, CancellationToken.None); }
        catch (Exception e) when (e is WebSocketException or ObjectDisposedException) { /* its own receive loop removes it */ }
        finally { p.Gate.Release(); }
    }
    private static async Task Broadcast(string room, object o, string? except)
    {
        if (Rooms.TryGetValue(room, out var peers)) foreach (var p in peers.Values.Where(p => p.Id != except)) await SendTo(p, o);
    }
}
