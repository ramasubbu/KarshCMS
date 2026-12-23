using System.Security.Cryptography;
using Microsoft.Extensions.DependencyInjection;

namespace KarshCMS.Core.Products;

public sealed record CatalogField(string Name, string Type);
/// <summary>One kind of record of an application, such as leads, with its table.</summary>
public sealed record CatalogList(string Key, IReadOnlyList<CatalogField> Fields);
public sealed record CatalogItem(long Id, Dictionary<string, string> Values, DateTime UpdatedAtUtc);
public sealed record CatalogPerson(string Name, string Email, string Organisation, string Roles);

/// <summary>
/// Keeps the records of an application in the CMS's own tables, one table for each kind of record, so the application's pages,
/// the CMS reports and the REST API all work on the same data. People are KarshCMS accounts and are never copied.
/// </summary>
public sealed class CatalogStore(ProductSession session)
{
    private static string Column(string name) => Regex.Replace(Regex.Replace(name, "([a-z0-9])([A-Z])", "$1_$2"), "([A-Z]+)([A-Z][a-z])", "$1_$2").ToLowerInvariant();
    private static string Table(string prefix, string key) => prefix + "_" + key.Replace('-', '_');
    private static readonly string[] Computed = ["users", "roles", "audit", "tenants"];
    /// <summary>The CMS permission for one table, or being an administrator of the whole product.</summary>
    private static bool May(User u, string module, string prefix, string op, EntityDef e) =>
        u.Can($"{op} {e.Name}") || u.Can("administer " + module) || u.Perms.Any(p => p.StartsWith($"delete {prefix}_"));

    // ---- who ---------------------------------------------------------------------------------------------------
    /// <param name="admin">What the application calls its administrator, for example "CRM Administrator".</param>
    public async Task<CatalogPerson?> Me(string module, string prefix, string admin)
    {
        if (await session.Find(module) is not var (site, user)) return null;
        return new(await FullName(site, user.Id, user.Name), user.Email, await site.Var("site_name", "KarshCMS"), Role(user, module, prefix, admin));
    }

    private static string Role(User user, string module, string prefix, string admin) =>
        user.Can("administer " + module) ? "Super Admin"
        : user.Perms.Any(p => p.StartsWith($"delete {prefix}_")) ? admin
        : user.Perms.Any(p => p.StartsWith($"edit {prefix}_")) ? "Sales Manager" : "Read-Only User";

    private static async Task<string> FullName(Site site, long uid, string name) =>
        (await Fields.Load(site, "user", "user", uid)).GetValueOrDefault("field_full_name")?.FirstOrDefault()?.S("value") is { Length: > 0 } full ? full : name;

    public async Task<CatalogPerson> SaveMe(string module, string prefix, string admin, string fullName, string email)
    {
        var (site, user) = await session.Enter(module); fullName = fullName.Trim(); email = email.Trim().ToLowerInvariant();
        if (fullName.Length is 0 or > 180) throw new UserError("Enter your name.");
        People.Check(user.Name, email);
        if (await site.Db.One("SELECT [id] FROM {users} WHERE [email]=@e AND [id]<>@id", new { e = email, id = user.Id }) != null) throw new UserError("An account with that email address already exists.");
        await site.Db.Update("users", user.Id, new Row { ["email"] = email });
        if ((await Fields.Of(site, "user", "user")).Any(f => f.Field.Name == "field_full_name")) await Fields.Store(site, "user", "user", user.Id, user.Id, new() { ["field_full_name"] = [new Row { ["value"] = fullName, ["format"] = "plain_text" }] });
        await site.Log(module, $"Update: profile {email}", user.Id);
        return new(fullName, email, await site.Var("site_name", "KarshCMS"), Role(user, module, prefix, admin));
    }

    public async Task ChangePassword(string module, string current, string next)
    {
        var (site, user) = await session.Enter(module); var row = await site.Db.One("SELECT [pass] FROM {users} WHERE [id]=@id", new { id = user.Id });
        if (row == null || !Passwords.Verify(current, row.S("pass"))) throw new UserError("Your current password is not correct.");
        await People.SetPassword(site, user.Id, next); await site.Log(module, "Update: own password", user.Id);
    }

    /// <summary>Everyone whose password an administrator may set.</summary>
    public async Task<List<CatalogItem>> Resettable(string module) { var (site, user) = await session.Enter(module); return user.Can("administer users") ? await Users(site, module) : []; }

    public async Task ResetPassword(string module, long uid, string next)
    {
        var (site, user) = await session.Enter(module); if (!user.Can("administer users")) throw new UserError("Only a site administrator can reset another person's password.");
        if (uid == 1 && user.Id != 1) throw new UserError("The first account's password can only be changed by its owner.");
        await People.SetPassword(site, uid, next); await site.Log(module, $"Update: password of user {uid}", user.Id);
    }

    // ---- records -----------------------------------------------------------------------------------------------
    public async Task<Dictionary<string, List<CatalogItem>>> ReadAll(string module, string prefix, IReadOnlyList<CatalogList> lists)
    {
        var (site, user) = await session.Enter(module);
        async Task<(string, List<CatalogItem>)> One(CatalogList l) => (l.Key, l.Key switch
        {
            "users" => user.Can("administer " + module) || user.Can("administer users") ? await Users(site, module) : [], "roles" => await Roles(site, module), "audit" => await Audit(site, module), "tenants" => await Tenant(site, module),
            _ => await Records(site, user, module, prefix, l)
        });
        return (await Task.WhenAll(lists.Select(One))).ToDictionary(x => x.Item1, x => x.Item2, StringComparer.OrdinalIgnoreCase);
    }

    private static async Task<List<CatalogItem>> Records(Site site, User user, string module, string prefix, CatalogList l)
    {
        if (await site.Entity(Table(prefix, l.Key)) is not { } e || !May(user, module, prefix, "view", e)) return [];
        var rows = await site.Db.Query($"SELECT * FROM {{{e.Name}}} ORDER BY [changed] DESC,[id] DESC{site.Db.Limit(2000)}"); await Name(site, e, l, rows);
        return rows.Select(r => Item(l, r)).ToList();
    }

    /// <summary>The applications show and type names, such as a customer's name. The tables link to the real record.</summary>
    private static async Task Name(Site site, EntityDef e, CatalogList l, List<Row> rows)
    {
        foreach (var f in l.Fields.Select(x => e.F(Column(x.Name))).OfType<FieldDef>().Where(f => f.IsRef))
        {
            var ids = rows.Select(r => r.L(f.Name)).Where(i => i > 0).Distinct().ToList(); var names = new Dictionary<long, string>();
            foreach (var part in ids.Chunk(500)) foreach (var x in await site.Db.Query(f.Type == "user" ? $"SELECT [id],[name] AS t FROM {{users}} WHERE [id] IN ({string.Join(",", part)})" : $"SELECT [id],[title] AS t FROM {{{f.Arg}}} WHERE [id] IN ({string.Join(",", part)})")) names[x.L("id")] = x.S("t");
            foreach (var r in rows) r[f.Name] = names.GetValueOrDefault(r.L(f.Name), "");
        }
    }

    /// <summary>Finds the record or person with this name. A customer, supplier or other record that isn't there yet is added.</summary>
    private static async Task<(long Id, string Note)> Link(Site site, FieldDef f, string name, long uid)
    {
        if (name == "") return (0, "");
        if (f.Type == "user") return await site.Db.One("SELECT [id] FROM {users} WHERE LOWER([name])=@n OR [email]=@n", new { n = name.ToLowerInvariant() }) is { } u ? (u.L("id"), "") : (0, $"Nobody in KarshCMS is called {name}, so {f.Label} was left empty.");
        if (await site.Db.One($"SELECT [id] FROM {{{f.Arg}}} WHERE LOWER([title])=@n ORDER BY [id]{site.Db.Limit(1)}", new { n = name.ToLowerInvariant() }) is { } old) return (old.L("id"), "");
        var made = await site.Entity(f.Arg) ?? throw new UserError($"{f.Label} can't be linked."); var first = made.A("title") is { Length: > 0 } t && made.F(t) != null ? t : "name";
        return (await site.Store.Save(f.Arg, new Row { [first] = name }, 0, null, uid), "");
    }

    private static CatalogItem Item(CatalogList l, Row r)
    {
        var v = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase); foreach (var f in l.Fields) v[f.Name] = r.S(Column(f.Name));
        return new(r.L("id"), v, DateTimeOffset.FromUnixTimeSeconds(r.L("changed")).UtcDateTime);
    }

    public async Task<(CatalogItem Item, string? Note)> Save(string module, string prefix, CatalogList l, long id, Dictionary<string, string> values)
    {
        var (site, user) = await session.Enter(module);
        if (l.Key == "users") return await SaveUser(site, module, prefix, user, id, values);
        if (Computed.Contains(l.Key)) throw new UserError("This list is kept by KarshCMS. Change it under People or Configuration.");
        if (await site.Entity(Table(prefix, l.Key)) is not { } e) throw new UserError("The requested list was not found.");
        if (!May(user, module, prefix, id == 0 ? "create" : "edit", e)) throw new UserError("Your account can't change these records.");
        var row = new Row(); var notes = new List<string>(); var before = id == 0 ? null : await site.Store.Load(e.Name, id) ?? throw new UserError("The record is no longer available.");
        if (before != null) before = new Row(before);
        if (before != null) await Name(site, e, l, [before]);
        foreach (var f in l.Fields)
        {
            if (!values.TryGetValue(f.Name, out var v) || e.F(Column(f.Name)) is not { } d) continue; v = v.Trim();
            if (v.Length > 20000) throw new UserError($"{f.Name} is too long.");
            if (d.IsRef)
            {
                if (before != null && before.S(d.Name) == v) continue; // unchanged
                var (link, note) = await Link(site, d, v, user.Id); if (note != "") notes.Add(note); row[d.Name] = link > 0 ? link : null; continue;
            }
            // Amounts may be typed as ₹4,20,000.
            if (d.Numeric && v != "") { var n = Regex.Replace(v, @"[^\d.\-]", ""); if (!decimal.TryParse(n, NumberStyles.Number, CultureInfo.InvariantCulture, out var amount)) throw new UserError($"{d.Label} must be a number."); row[d.Name] = amount; }
            else row[d.Name] = v;
        }
        if (l.Fields.Count > 0 && row.S(Column(l.Fields[0].Name)) == "") throw new UserError("Enter a name for the record.");
        var saved = await site.Store.Save(e.Name, row, id, null, user.Id);
        await site.Log(module, $"{(id == 0 ? "Create" : "Update")}: {l.Key} #{saved} {row.S(Column(l.Fields[0].Name))}", user.Id);
        var now = await site.Store.Load(e.Name, saved) ?? throw new UserError("The record was not found."); now = new Row(now); await Name(site, e, l, [now]);
        return (Item(l, now), notes.Count == 0 ? null : string.Join(" ", notes));
    }

    public async Task Delete(string module, string prefix, string key, long id)
    {
        var (site, user) = await session.Enter(module);
        if (key == "users")
        {
            if (!user.Can("administer users")) throw new UserError("Only a site administrator can suspend an account."); if (id == user.Id) throw new UserError("You cannot suspend your own account."); if (id == 1) throw new UserError("The first account can't be suspended.");
            await site.Db.Update("users", id, new Row { ["active"] = 0, ["stamp"] = Passwords.Random(8) }); await site.Log(module, $"Suspend: user {id}", user.Id); return;
        }
        if (Computed.Contains(key) || await site.Entity(Table(prefix, key)) is not { } e) throw new UserError("This list is kept by KarshCMS.");
        if (!May(user, module, prefix, "delete", e)) throw new UserError("Your account can't delete these records.");
        await site.Store.Delete(e.Name, id, user.Id); await site.Log(module, $"Delete: {key} #{id}", user.Id);
    }

    // ---- people, roles and history come from the CMS -------------------------------------------------------------
    private static async Task<List<CatalogItem>> Users(Site site, string module)
    {
        var rows = await site.Db.Query("SELECT DISTINCT u.[id],u.[name],u.[email],u.[active],u.[access],u.[created] FROM {users} u JOIN {users_roles} x ON x.[uid]=u.[id] JOIN {role} r ON r.[id]=x.[role_id] WHERE r.[module]=@m ORDER BY u.[name]" + site.Db.Limit(500), new { m = module });
        var roles = (await site.Db.Query("SELECT x.[uid],r.[name] FROM {users_roles} x JOIN {role} r ON r.[id]=x.[role_id] WHERE r.[module]=@m", new { m = module })).ToLookup(r => r.L("uid"), r => r.S("name"));
        var names = await Fields.LoadMany(site, "user", "user", rows.Select(r => r.L("id")).ToList());
        return rows.Select(r =>
        {
            var full = names[r.L("id")].GetValueOrDefault("field_full_name")?.FirstOrDefault()?.S("value"); var seen = r.L("access");
            return new CatalogItem(r.L("id"), new(StringComparer.OrdinalIgnoreCase)
            {
                ["Name"] = string.IsNullOrEmpty(full) ? r.S("name") : full, ["Email"] = r.S("email"), ["Role"] = string.Join(", ", roles[r.L("id")]), ["Branch"] = "", ["Tenant"] = site.Config.Host,
                ["Status"] = !r.B("active") ? "Suspended" : seen == 0 ? "Invited" : "Active", ["LastSeen"] = seen == 0 ? "Never" : DateTimeOffset.FromUnixTimeSeconds(seen).UtcDateTime.ToString("yyyy-MM-ddTHH:mm", CultureInfo.InvariantCulture)
            }, DateTimeOffset.FromUnixTimeSeconds(r.L("created")).UtcDateTime);
        }).ToList();
    }

    private static async Task<(CatalogItem, string?)> SaveUser(Site site, string module, string prefix, User me, long id, Dictionary<string, string> v)
    {
        if (!me.Can("administer users")) throw new UserError("Only a site administrator can add or change people.");
        string G(string k) => v.GetValueOrDefault(k, "").Trim(); var email = G("Email").ToLowerInvariant(); var name = G("Name"); string? note = null; if (name == "") throw new UserError("Enter the person's name.");
        var offered = await site.Db.Query("SELECT [id],[name] FROM {role} WHERE [module]=@m ORDER BY [id]", new { m = module }); var asked = G("Role").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var role = offered.Where(r => asked.Contains(r.S("name"), StringComparer.OrdinalIgnoreCase)).ToList();
        // The application's own role names become the KarshCMS roles of the product.
        if (role.Count == 0) role = offered.Where(r => r.S("name").EndsWith(asked.Any(a => a.Contains("admin", StringComparison.OrdinalIgnoreCase)) ? " admin" : asked.Any(a => Regex.IsMatch(a, "manager|director|head|owner", RegexOptions.IgnoreCase)) ? " manager" : " staff")).Take(1).ToList();
        if (id == 0)
        {
            var login = Regex.Replace(name, @"[^\p{L}\p{M}\p{N} .\-'_@]", ""); if (login == "" || await site.Db.One("SELECT [id] FROM {users} WHERE LOWER([name])=@n", new { n = login.ToLowerInvariant() }) != null) login = email;
            id = await People.Create(site, login, email, Passwords.Random(16), role.Select(r => r.L("id")));
            await Invite(site, module, prefix, id, name, email); note = "The account was created. The invitation is sent as soon as an email server is set up in KarshCMS.";
            await site.Log(module, $"Create: user {email}", me.Id);
        }
        else
        {
            if (id == 1 && me.Id != 1) throw new UserError("The first account can only be changed by its owner."); var old = await site.Db.One("SELECT * FROM {users} WHERE [id]=@id", new { id }) ?? throw new UserError("The user is no longer available.");
            People.Check(old.S("name"), email); if (await site.Db.One("SELECT [id] FROM {users} WHERE [email]=@e AND [id]<>@id", new { e = email, id }) != null) throw new UserError("An account with that email already exists.");
            var off = G("Status") == "Suspended"; if (off && id == me.Id) throw new UserError("You cannot suspend your own account.");
            var up = new Row { ["email"] = email, ["active"] = off ? 0 : 1 }; if (off) up["stamp"] = Passwords.Random(8); await site.Db.Update("users", id, up);
            foreach (var r in offered) await site.Db.Exec("DELETE FROM {users_roles} WHERE [uid]=@u AND [role_id]=@r", new { u = id, r = r.L("id") });
            foreach (var r in role) await site.Db.Insert("users_roles", new Row { ["uid"] = id, ["role_id"] = r.L("id") });
            await site.Log(module, $"Update: user {email}", me.Id);
        }
        if ((await Fields.Of(site, "user", "user")).Any(f => f.Field.Name == "field_full_name")) await Fields.Store(site, "user", "user", id, id, new() { ["field_full_name"] = [new Row { ["value"] = name, ["format"] = "plain_text" }] });
        site.Invalidate(); return ((await Users(site, module)).FirstOrDefault(x => x.Id == id) ?? throw new UserError("The user is no longer available."), note);
    }

    /// <summary>Uses the application's own invitation email if one was written under Settings.</summary>
    private static async Task Invite(Site site, string module, string prefix, long uid, string name, string email)
    {
        var token = Passwords.Random(); await site.Db.Insert("password_reset", new Row { ["uid"] = uid, ["hash"] = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token))), ["expires"] = Site.Now + 86400 });
        var title = await site.Var("site_name", "KarshCMS"); var link = (await site.Var("site_url")).TrimEnd('/') + "/user/reset/" + token;
        var own = await site.Entity(prefix + "_settings") == null ? null : await site.Db.One($"SELECT * FROM {{{prefix}_settings}} WHERE [name]=@n AND [module]='Email' ORDER BY [id] DESC{site.Db.Limit(1)}", new { n = "User invitation email" });
        string Fill(string x, bool html) { string E(string y) => html ? System.Net.WebUtility.HtmlEncode(y) : y; return x.Replace("{{Name}}", E(name)).Replace("{{Email}}", E(email)).Replace("{{TenantName}}", E(title)).Replace("{{ActivationUrl}}", E(link)); }
        await Mail.Queue(site, email, Fill(own?.S("type") is { Length: > 0 } s ? s : "Your account at {{TenantName}}", false), Fill(own?.S("value") is { Length: > 0 } b ? b : "Hello {{Name}},\n\nAn account was made for you at {{TenantName}}. Open this link once to choose your password:\n\n{{ActivationUrl}}", own != null), module);
    }

    private static async Task<List<CatalogItem>> Roles(Site site, string module) =>
        (await site.Db.Query("SELECT r.[id],r.[name],COUNT(p.[perm]) AS n FROM {role} r LEFT JOIN {role_permission} p ON p.[role_id]=r.[id] WHERE r.[module]=@m GROUP BY r.[id],r.[name] ORDER BY r.[id]", new { m = module }))
        .Select(r => new CatalogItem(r.L("id"), new(StringComparer.OrdinalIgnoreCase) { ["Name"] = r.S("name"), ["Scope"] = "This product", ["Permissions"] = r.S("n"), ["Type"] = "KarshCMS role", ["Status"] = "Active" }, DateTime.UtcNow)).ToList();

    private static async Task<List<CatalogItem>> Audit(Site site, string module)
    {
        var rows = await site.Db.Query($"SELECT l.*,u.[name] AS who FROM {{watchdog}} l LEFT JOIN {{users}} u ON u.[id]=l.[uid] WHERE l.[type]=@m ORDER BY l.[id] DESC{site.Db.Limit(300)}", new { m = module });
        return rows.Select(r =>
        {
            var at = DateTimeOffset.FromUnixTimeSeconds(r.L("created")).UtcDateTime; var part = r.S("message").Split(':', 2);
            return new CatalogItem(r.L("id"), new(StringComparer.OrdinalIgnoreCase)
            { ["Name"] = r.S("message"), ["Owner"] = r.S("who"), ["Actor"] = r.S("who"), ["Target"] = part[^1].Trim(), ["Entity"] = part[^1].Trim(), ["Action"] = part[0], ["Permission"] = part[0], ["When"] = at.ToString("yyyy-MM-ddTHH:mm", CultureInfo.InvariantCulture), ["Status"] = "Success" }, at);
        }).ToList();
    }

    private static async Task<List<CatalogItem>> Tenant(Site site, string module) =>
        [new(1, new(StringComparer.OrdinalIgnoreCase) { ["Name"] = await site.Var("site_name", "KarshCMS"), ["Plan"] = "KarshCMS site", ["Status"] = "Active", ["Users"] = Val.Str(await site.Db.Scalar("SELECT COUNT(DISTINCT x.[uid]) FROM {users_roles} x JOIN {role} r ON r.[id]=x.[role_id] WHERE r.[module]=@m", new { m = module })), ["Companies"] = "1" }, DateTime.UtcNow)];
}

public static class ProductServices
{
    /// <summary>What every application needs from the CMS. The web and MAUI projects add sign-in and IProductExit themselves.</summary>
    public static void AddProducts(this IServiceCollection services, IEnumerable<ProductApp> apps)
    {
        services.AddScoped<ProductSession>(); services.AddScoped<ProductAccount>(); services.AddScoped<CatalogStore>();
        foreach (var a in apps) a.Services(services);
    }
}
