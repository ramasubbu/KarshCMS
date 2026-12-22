namespace KarshCMS.Core.Pages;

/// <summary>JSON API for every record type, with the permissions of the key's owner.</summary>
public static class RestApi
{
    public static void Map()
    {
        Router.Get("api/v1", null, Types);
        Router.Get("api/v1/{entity}", null, List);
        Router.Post("api/v1/{entity}", null, c => Write(c, "create"));
        Router.Get("api/v1/{entity}/{id}", null, One);
        Router.Add("PUT", "api/v1/{entity}/{id}", null, c => Write(c, "edit"));
        Router.Add("DELETE", "api/v1/{entity}/{id}", null, async c => { var e = await Ent(c, "delete"); await c.Store.Delete(e.Name, c.Id, c.Uid); await c.Json(new { ok = true }); return null; });
    }

    public static async Task Authenticate(Ctx c)
    {
        var h = c.Http.Request.Headers.Authorization.ToString(); if (!h.StartsWith("Bearer ")) return;
        var hash = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(Encoding.UTF8.GetBytes(h[7..].Trim())));
        var k = await c.Db.One("SELECT * FROM {api_key} WHERE [hash]=@h", new { h = hash }) ?? throw new Forbidden();
        c.User = await c.Site.LoadUser(k.L("uid"));
        if (k.L("last_used") < Site.Now - 60) await c.Db.Exec("UPDATE {api_key} SET [last_used]=@t WHERE [id]=@id", new { t = Site.Now, id = k.L("id") });
    }

    private static async Task<EntityDef> Ent(Ctx c, string op)
    {
        var e = await c.Site.Entity(c.R["entity"]) ?? throw new NotFound();
        if (e.Name.StartsWith("sys_") && !c.Can("administer site configuration") || !c.Can(e, op)) throw new Forbidden();
        return e;
    }
    private static bool Hidden(FieldDef f, Ctx c) => f.Type == "secret" || f.Has("private") && !c.Can("access admin");

    private static async Task<Page?> Types(Ctx c)
    {
        await c.Json((await c.Site.Entities()).Values.Where(e => c.Can(e, "view") && !e.Name.StartsWith("sys_")).Select(e => new { name = e.Name, label = e.Label, fields = e.Fields.Where(f => !Hidden(f, c)).Select(f => new { name = f.Name, type = f.Type, label = f.Label, required = f.Required, options = f.Type is "select" or "status" ? f.Options : null }) }));
        return null;
    }
    private static Dictionary<string, object?> Out(Ctx c, EntityDef e, Row r)
    {
        var d = new Dictionary<string, object?> { ["id"] = r.L("id"), ["title"] = r.S("title"), ["created"] = r.L("created"), ["changed"] = r.L("changed") };
        foreach (var f in e.Fields.Where(f => !Hidden(f, c))) { d[f.Name] = f.Type == "bool" ? r.B(f.Name) : r.Get(f.Name); if (f.IsRef) d[f.Name + "_title"] = r.S(f.Name + "__title"); }
        return d;
    }
    private static async Task<Page?> List(Ctx c)
    {
        var e = await Ent(c, "view"); var size = Val.Lng(c.Query("size")); var staff = c.Can("access admin");
        var q = new ListQuery { Search = c.Query("q"), Sort = e.F(c.Query("sort")) is { } sf && Hidden(sf, c) ? "" : c.Query("sort"), Desc = c.Query("dir") != "asc", Page = (int)Math.Max(1, Val.Lng(c.Query("page"))), Size = (int)Math.Clamp(size == 0 ? 50 : size, 1, 500), PublishedOnly = !staff, Where = staff ? "" : e.A("publicwhere"), Filters = c.Http.Request.Query.Where(x => e.F(x.Key) is { } f && !Hidden(f, c)).ToDictionary(x => x.Key, x => x.Value.ToString()) };
        var (rows, total) = await c.Store.List(e, q);
        await c.Json(new { total, page = q.Page, size = q.Size, items = rows.Select(r => Out(c, e, r)) }); return null;
    }
    private static async Task<Page?> One(Ctx c)
    {
        var e = await Ent(c, "view"); var r = await c.Store.Load(e.Name, c.Id) ?? throw new NotFound(); if (!c.Can("access admin") && !await c.Store.IsPublic(e, r)) throw new NotFound();
        await c.Store.AddRefTitles(e, [r]); var d = Out(c, e, r);
        foreach (var ch in await c.Store.Children(e)) { var ls = await c.Store.Lines(ch.Name, c.Id); await c.Store.AddRefTitles(ch, ls); d[ch.Name] = ls.Select(l => Out(c, ch, l)); }
        await c.Json(d); return null;
    }
    private static Row Map(EntityDef e, JsonObject o)
    {
        var r = new Row();
        foreach (var kv in o)
            if (e.F(kv.Key) != null || kv.Key is "published" or "alias" or "lang" or "id") r[kv.Key] = kv.Value is JsonValue v && v.TryGetValue<bool>(out var b) ? b : kv.Value?.ToString();
        return r;
    }
    private static async Task<Page?> Write(Ctx c, string op)
    {
        var e = await Ent(c, op); if (await c.Body() is not JsonObject j) throw new UserError("Send one record as a JSON object.");
        var row = Map(e, j); row.Remove("id"); Dictionary<string, List<Row>>? lines = null;
        foreach (var ch in await c.Store.Children(e)) if (j[ch.Name] is JsonArray a) { lines ??= []; lines[ch.Name] = a.OfType<JsonObject>().Select(o => Map(ch, o)).ToList(); }
        var id = await c.Store.Save(e.Name, row, op == "create" ? 0 : c.Id, lines, c.Uid);
        await c.Json(new { id }, op == "create" ? 201 : 200); return null;
    }
}
