namespace KarshCMS.Core.Pages;

/// <summary>Sign-in, registration, password reset, the visitor's own account and records.</summary>
public static class Accounts
{
    public static void Map()
    {
        Router.Get("my/{entity}/{id}", null, MyRecord);
    }
    /// <summary>What a person has in the installed business apps: orders, bookings, applications and so on.</summary>
    public static async Task<string> Records(Ctx c)
    {
        var sb = new StringBuilder();
        foreach (var e in (await c.Site.Entities()).Values.Where(e => e.Has("owner") && e.Parent == ""))
        {
            var (rows, total) = await c.Store.List(e, new ListQuery { Owner = c.Uid, Size = 10 }); var may = e.Has("submit") && Content.MaySubmit(c, e);
            if (total == 0 && !may) continue;
            var fs = e.ListFields().Where(f => !f.Has("private") && f.Name != e.A("title")).Take(4).ToList();
            sb.Append(Ui.Card(c.T(e.Plural), Ui.Table(fs.Select(f => c.T(f.Label)).Prepend(""), rows.Select(r => fs.Select(f => Ui.Show(c, f, r, false)).Prepend($"<a href=\"{c.U($"my/{e.Name}/{r.L("id")}")}\">{H(r.S("title"))}</a>")), c.T("Nothing here yet.")),
                may ? $"<a class=\"btn btn-sm\" href=\"{c.U("form/" + e.Name)}\">{H(c.T(e.A("cta", "New " + e.Label.ToLowerInvariant())))}</a>" : ""));
        }
        return sb.ToString();
    }

    private static async Task<Page?> MyRecord(Ctx c)
    {
        var e = await c.Store.Def(c.R["entity"]);
        if (!e.Has("owner") || !await c.Store.Owns(e, c.Id, c.Uid)) throw new NotFound();
        var r = await c.Store.Load(e.Name, c.Id) ?? throw new NotFound(); await c.Store.AddRefTitles(e, [r]);
        var sb = new StringBuilder($"<dl class=\"facts\">{Join(e.Fields.Where(f => !f.Has("private") && !f.Has("hidden") && f.Type != "secret" && r.Has(f.Name)), f => $"<div><dt>{H(c.T(f.Label))}</dt><dd>{Ui.Show(c, f, r, false)}</dd></div>")}</dl>");
        foreach (var ch in await c.Store.Children(e))
        {
            var ls = await c.Store.Lines(ch.Name, c.Id); await c.Store.AddRefTitles(ch, ls); var fs = ch.Fields.Where(f => !f.Has("private") && !f.Has("hidden")).ToList();
            if (ls.Count > 0) sb.Append($"<h2>{H(c.T(ch.Plural))}</h2>" + Ui.Table(fs.Select(f => c.T(f.Label)), ls.Select(l => fs.Select(f => Ui.Show(c, f, l, false))), ""));
        }
        sb.Append(await Connect.Mine(c, e, r));
        if (Shop.CanPay(e, r)) sb.Append($"<p><a class=\"btn btn-primary\" href=\"{c.U($"pay/{e.Name}/{c.Id}")}\">{H(c.T("Pay now"))}</a></p>");
        return new Page(r.S("title"), sb.ToString());
    }
}

public static class People
{
    public static void Check(string name, string email)
    {
        if (name == "") throw new UserError("You must enter a username."); if (name.Length > 60) throw new UserError("The username is too long: use 60 characters or fewer.");
        if (Regex.IsMatch(name, @"[^\p{L}\p{M}\p{N} .\-'_@]")) throw new UserError("The username contains an illegal character.");
        if (!Regex.IsMatch(email, @"^[^@\s]+@[^@\s]+\.[^@\s]+$")) throw new UserError("Enter a valid e-mail address.");
    }
    public static async Task<long> Create(Site s, string name, string email, string password, IEnumerable<long>? roles = null, bool active = true)
    {
        email = email.Trim().ToLowerInvariant(); Check(name.Trim(), email);
        if (password.Length < 8) throw new UserError("Use a password of at least 8 characters.");
        if (await s.Db.One("SELECT [id] FROM {users} WHERE [email]=@e", new { e = email }) != null) throw new UserError($"The e-mail address {email} is already registered.");
        if (await s.Db.One("SELECT [id] FROM {users} WHERE LOWER([name])=@n", new { n = name.Trim().ToLowerInvariant() }) != null) throw new UserError($"The name {name.Trim()} is already taken.");
        var id = await s.Db.Insert("users", new Row { ["name"] = name.Trim(), ["email"] = email, ["pass"] = Passwords.Hash(password), ["active"] = active, ["init"] = email, ["access"] = 0, ["stamp"] = Passwords.Random(8), ["created"] = Site.Now, ["last_login"] = 0, ["lang"] = "", ["picture"] = "", ["phone"] = "" });
        foreach (var r in roles ?? []) await s.Db.Insert("users_roles", new Row { ["uid"] = id, ["role_id"] = r });
        return id;
    }
    public static async Task SetPassword(Site s, long uid, string password)
    {
        if (password.Length < 8) throw new UserError("Use a password of at least 8 characters.");
        await s.Db.Update("users", uid, new Row { ["pass"] = Passwords.Hash(password), ["stamp"] = Passwords.Random(8) });
    }
}
