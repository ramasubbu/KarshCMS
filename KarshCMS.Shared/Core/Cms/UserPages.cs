namespace KarshCMS.Core.Cms;

/// <summary>Everything about accounts: sign-in, registration, profiles, People, Roles, Permissions, Account settings, IP blocking.</summary>
public static class UserPages
{
    public static void Map()
    {
        Router.Both("user/login", null, Login); Router.Both("user/register", null, Register); Router.Both("user/password", null, Forgot); Router.Both("user/reset/{token}", null, Reset);
        Router.Get("user/logout", null, async c => { await Hooks.Fire(c.Site, "user_logout", null, c.Uid); await c.Db.Exec("DELETE FROM {sessions} WHERE [uid]=@u", new { u = c.Uid }); c.SignOut(); return c.Redirect(""); });
        Router.Get("user", null, c => c.Uid == 0 ? Task.FromResult(c.Redirect("user/login")) : Profile(c, c.Uid)); Router.Get("user/{id}", null, c => Profile(c, c.Id));
        Router.Both("user/{id}/edit", null, EditAccount); Router.Both("user/{id}/cancel", null, Cancel);
        Router.Both("admin/people", "administer users", List); Router.Both("admin/people/create", "administer users", Create);
        Router.Both("admin/people/permissions", "administer permissions", Permissions); Router.Both("admin/people/permissions/roles", "administer permissions", Roles); Router.Both("admin/people/permissions/roles/edit/{id}", "administer permissions", EditRole); Router.Post("admin/people/permissions/roles/delete/{id}", "administer permissions", DeleteRole);
        Router.Both("admin/config/people/accounts", "administer users", Settings); Router.Both("admin/config/people/ip-blocking", "block IP addresses", IpBlocking);
        FieldUi.Register("admin/config/people/accounts", "user", _ => "user", "Account settings", "administer users");
    }
    private static Page Narrow(string title, string body, List<(string, string)>? tabs = null) => new(title, $"<div class=\"narrow\">{body}</div>") { Tabs = tabs ?? [] };
    private static async Task<List<(string, string)>> GuestTabs(Ctx c) { var l = new List<(string, string)>(); if (await c.Site.Var("user_register", "1") != "0") l.Add(("Create new account", "user/register")); l.Add(("Log in", "user/login")); l.Add(("Request new password", "user/password")); return l; }
    private static string Sha(string s) => Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(Encoding.UTF8.GetBytes(s)));

    // ---- emails ----------------------------------------------------------------------------------------------------------
    public static readonly (string Key, string Title, string Help, string Subject, string Body)[] Mails =
    [
        ("register_admin_created", "Welcome (new user created by administrator)", "Sent to new accounts created by an administrator.", "An administrator created an account for you at [site:name]", "[user:name],\n\nA site administrator at [site:name] has created an account for you. Log in once with this link and choose your password:\n\n[user:one-time-login-url]\n\nAfter that, log in at [site:login-url] with:\n\nusername: [user:name]\n\n--  [site:name] team"),
        ("register_pending_approval", "Welcome (awaiting approval)", "Sent when someone registers and an administrator has to approve the account.", "Account details for [user:name] at [site:name] (pending admin approval)", "[user:name],\n\nThank you for registering at [site:name]. Your account is waiting for approval. We'll email you again when it's approved.\n\n--  [site:name] team"),
        ("register_no_approval_required", "Welcome (no approval required)", "Sent when someone registers and no approval is needed.", "Account details for [user:name] at [site:name]", "[user:name],\n\nThank you for registering at [site:name]. Log in once with this link and choose your password:\n\n[user:one-time-login-url]\n\nAfter that, log in at [site:login-url] with:\n\nusername: [user:name]\n\n--  [site:name] team"),
        ("password_reset", "Password recovery", "Sent to people who ask for a new password.", "Replacement login information for [user:name] at [site:name]", "[user:name],\n\nSomeone asked to reset the password for your account at [site:name].\n\nOpen this link to choose a new one. It works once, for one day:\n\n[user:one-time-login-url]\n\nIf you didn't ask for this, ignore this email.\n\n--  [site:name] team"),
        ("status_activated", "Account activation", "Sent when an account is activated.", "Account details for [user:name] at [site:name] (approved)", "[user:name],\n\nYour account at [site:name] is now active. Log in once with this link and choose your password:\n\n[user:one-time-login-url]\n\n--  [site:name] team"),
        ("status_blocked", "Account blocked", "Sent when an account is blocked.", "Account details for [user:name] at [site:name] (blocked)", "[user:name],\n\nYour account on [site:name] has been blocked.\n\n--  [site:name] team"),
        ("cancel_confirm", "Account cancellation confirmation", "Sent when someone asks to cancel their account.", "Account cancellation request for [user:name] at [site:name]", "[user:name],\n\nYou asked to cancel your account at [site:name]. Open this page while logged in to finish:\n\n[user:cancel-url]\n\nThe account can't be restored afterwards.\n\n--  [site:name] team"),
        ("status_canceled", "Account canceled", "Sent when an account is cancelled.", "Account details for [user:name] at [site:name] (canceled)", "[user:name],\n\nYour account on [site:name] has been canceled.\n\n--  [site:name] team")
    ];
    public static async Task SendMail(Ctx c, string key, long uid, string name, string email)
    {
        var m = Mails.First(x => x.Key == key); if (key is "status_activated" or "status_blocked" or "status_canceled" && await c.Site.Var($"user_mail_{key}_notify", key == "status_activated" ? "1" : "0") != "1") return; var root = await c.Site.Var("site_url", c.BaseUrl); var link = "";
        var s = await c.Site.Var($"user_mail_{key}_subject", m.Subject); var b = await c.Site.Var($"user_mail_{key}_body", m.Body);
        if ((s + b).Contains("[user:one-time-login-url]")) { var t = Passwords.Random(); await c.Db.Insert("password_reset", new Row { ["uid"] = uid, ["hash"] = Sha(t), ["expires"] = Site.Now + 86400 }); link = $"{root}/user/reset/{t}"; } var site = await c.Site.Var("site_name");
        string R(string x) => x.Replace("[user:name]", name).Replace("[user:mail]", email).Replace("[site:name]", site).Replace("[site:url]", root).Replace("[site:login-url]", root + "/user/login").Replace("[user:one-time-login-url]", link).Replace("[user:cancel-url]", $"{root}/user/{uid}/cancel").Replace("[user:edit-url]", $"{root}/user/{uid}/edit"); await Mail.Queue(c.Site, email, R(s), R(b));
    }

    // ---- sign-in ----------------------------------------------------------------------------------------------------------------
    private static async Task<Page?> Login(Ctx c)
    {
        if (c.IsPost)
        {
            await Content.Flood(c, "login", 20); var who = c.F("name").Trim(); var u = await c.Db.One("SELECT * FROM {users} WHERE LOWER([name])=@n OR [email]=@n", new { n = who.ToLowerInvariant() });
            if (u == null || !Passwords.Verify(c.F("pass"), u.S("pass"))) { await c.Site.Log("user", $"Login attempt failed for {Plain(who, 60)}.", 0, "notice"); c.Msg(c.T("Sorry, unrecognized username or password."), "error"); return c.Redirect("user/login"); }
            if (!u.B("active")) { c.Msg(c.T("This account has not been activated or is blocked."), "error"); return c.Redirect("user/login"); }
            await SignIn(c, u.L("id")); return c.Back("user");
        }
        if (c.Uid > 0) return c.Redirect("user"); return Narrow(c.T("User account"), Ui.Form(c, Ui.Hidden("_back", c.Query("back")) + Ui.Text(c, "name", "Username or email", "", "", "text", true) + Ui.Text(c, "pass", "Password", "", "", "password", true).Replace("new-password", "current-password"), "Log in"), await GuestTabs(c));
    }
    public static async Task SignIn(Ctx c, long uid)
    {
        var u = await c.Site.LoadUser(uid); c.SignIn(uid, u.Stamp); await c.Db.Update("users", uid, new Row { ["last_login"] = Site.Now, ["access"] = Site.Now }); await c.Db.Exec("DELETE FROM {flood} WHERE [name]=@n", new { n = "login:" + c.Ip }); await c.Site.Log("user", $"Session opened for {u.Name}.", uid); await Hooks.Fire(c.Site, "user_login", await c.Db.One("SELECT * FROM {users} WHERE [id]=@id", new { id = uid }), uid);
    }

    private static async Task<Page?> Register(Ctx c)
    {
        var mode = await c.Site.Var("user_register", "1"); if (mode == "0") throw new Forbidden(); if (c.Uid > 0) return c.Redirect("user"); var verify = await c.Site.Var("user_email_verification", "0") == "1";
        if (c.IsPost)
        {
            await Content.Flood(c, "register", 10); if (c.F("_website") != "") return c.Redirect(""); var er = new List<string>(); var fv = await Fields.Read(c, "user", "user", er); if (er.Count > 0) throw new UserError(string.Join(" ", er));
            var id = await People.Create(c.Site, c.F("name"), c.F("mail"), verify ? Passwords.Random(12) : Pair(c), null, mode == "1"); await Fields.Store(c.Site, "user", "user", id, id, fv); await Hooks.Fire(c.Site, "user_insert", await c.Db.One("SELECT * FROM {users} WHERE [id]=@id", new { id }), id); await c.Site.Log("user", $"New user: {c.F("name")}.", id);
            if (mode == "2") { await SendMail(c, "register_pending_approval", id, c.F("name"), c.F("mail")); await Mail.Queue(c.Site, await c.Site.Var("site_mail"), $"New account waiting for approval: {c.F("name")}", $"{await c.Site.Var("site_url", c.BaseUrl)}/user/{id}/edit"); c.Msg(c.T("Thank you for applying for an account. Your account is currently pending approval by the site administrator.")); return c.Redirect(""); }
            await SendMail(c, "register_no_approval_required", id, c.F("name"), c.F("mail")); if (verify) { c.Msg(c.T("A welcome message with further instructions has been sent to your e-mail address.")); return c.Redirect(""); }
            await SignIn(c, id); c.Msg(c.T("Registration successful. You are now logged in.")); return c.Back("user");
        }
        return Narrow(c.T("User account"), Ui.Form(c, Ui.Hidden("_back", c.Query("back")) + Ui.Text(c, "name", "Username", "", "Spaces are allowed; punctuation is not allowed except for periods, hyphens, apostrophes, and underscores.", "text", true) + Ui.Text(c, "mail", "E-mail address", "", "The e-mail address is not made public and will only be used if you wish to receive a new password or certain notifications.", "email", true) + When(!verify, PassFields(c, true)) + await Fields.Form(c, "user", "user", [], true) + "<div class=\"trap\" aria-hidden=\"true\"><input name=\"_website\" tabindex=\"-1\" autocomplete=\"off\"></div>", "Create new account", "", "", true), await GuestTabs(c));
    }
    private static string PassFields(Ctx c, bool req) => Ui.Text(c, "pass", "Password", "", req ? "At least 8 characters." : "To change the current user password, enter the new password in both fields.", "password", req) + Ui.Text(c, "pass2", "Confirm password", "", "", "password", req);
    private static string Pair(Ctx c) { if (c.F("pass") != c.F("pass2")) throw new UserError("The specified passwords do not match."); return c.F("pass"); }

    private static async Task<Page?> Forgot(Ctx c)
    {
        if (!c.IsPost) return Narrow(c.T("User account"), Ui.Form(c, Ui.Text(c, "name", "Username or e-mail address", c.User.Email, "", "text", true), "E-mail new password"), c.Uid > 0 ? [] : await GuestTabs(c));
        await Content.Flood(c, "reset", 6); if (await c.Db.One("SELECT * FROM {users} WHERE ([email]=@n OR LOWER([name])=@n) AND [active]=1", new { n = c.F("name").Trim().ToLowerInvariant() }) is { } u) { await SendMail(c, "password_reset", u.L("id"), u.S("name"), u.S("email")); await c.Site.Log("user", $"Password reset instructions mailed to {u.S("name")}.", u.L("id")); }
        c.Msg(c.T("If that account exists, further instructions have been sent to its e-mail address.")); return c.Redirect("user/login");
    }
    private static async Task<Page?> Reset(Ctx c)
    {
        var r = await c.Db.One("SELECT p.*, u.[name] FROM {password_reset} p JOIN {users} u ON u.[id]=p.[uid] WHERE p.[hash]=@h AND p.[expires]>@t AND u.[active]=1", new { h = Sha(c.R["token"]), t = Site.Now }); if (r == null) { c.Msg(c.T("You have tried to use a one-time login link that has either been used or has expired. Please request a new one using the form below."), "error"); return c.Redirect("user/password"); }
        if (!c.IsPost) return Narrow(c.T("Reset password"), $"<p>{H(c.T("This is a one-time login for"))} <b>{H(r.S("name"))}</b>. {H(c.T("Choose your new password."))}</p>" + Ui.Form(c, PassFields(c, true), "Save password and log in"));
        await People.SetPassword(c.Site, r.L("uid"), Pair(c)); await c.Db.Exec("DELETE FROM {password_reset} WHERE [uid]=@u", new { u = r.L("uid") }); await SignIn(c, r.L("uid")); c.Msg(c.T("Your password has been changed.")); return c.Redirect("user");
    }

    // ---- profile ---------------------------------------------------------------------------------------------------------------------
    public static async Task<List<(string, string)>> Tabs(Ctx c, long uid)
    {
        var l = new List<(string, string)> { ("View", "user/" + uid) }; if (uid == c.Uid || c.Can("administer users")) l.Add(("Edit", $"user/{uid}/edit")); if (await c.Site.On("tracker")) l.Add(("Track", $"user/{uid}/track"));
        if (await c.Site.On("contact") && uid != c.Uid && c.Can("access user contact forms")) l.Add(("Contact", $"user/{uid}/contact")); return l.Count > 1 ? l : [];
    }
    private static async Task<Page?> Profile(Ctx c, long uid)
    {
        var u = await c.Db.One("SELECT * FROM {users} WHERE [id]=@id", new { id = uid }) ?? throw new NotFound(); var me = uid == c.Uid; if (!me && !c.Can("access user profiles") && !c.Can("administer users") || !me && !u.B("active") && !c.Can("administer users")) throw new Forbidden();
        var pic = await c.Site.Var("user_pictures", "1") == "1" ? u.Has("picture") ? u.S("picture") : await c.Site.Var("user_picture_default") : "";
        var body = $"<div class=\"profile\">{When(pic != "", $"<img class=\"face big\" src=\"{H(pic)}\" alt=\"\">")}<div>{await Fields.Render(c, "user", "user", await Fields.Load(c.Site, "user", "user", uid), "default")}<h3>{H(c.T("History"))}</h3><dl><dt>{H(c.T("Member for"))}</dt><dd>{Pages.Content.Ago(c, u.L("created"))}</dd></dl>{When(await c.Site.On("blog"), $"<p><a href=\"{c.U("blog/" + uid)}\">{H(c.T("View recent blog entries"))}</a></p>")}</div></div>";
        if (me) { var news = await c.Db.Query($"SELECT * FROM {{notice}} WHERE [uid]=@u ORDER BY [id] DESC{c.Db.Limit(5)}", new { u = uid }); if (news.Count > 0) body += Ui.Card(c.T("Notifications"), $"<ul class=\"rows\">{Join(news, x => $"<li><a href=\"{c.U(x.S("path"))}\">{H(x.S("body"))}</a><small>{Pages.Content.Ago(c, x.L("created"))}</small></li>")}</ul>", $"<a class=\"btn btn-sm\" href=\"{c.U("notices")}\">{H(c.T("All"))}</a>"); body += await Accounts.Records(c); } return new Page(u.S("name"), body) { Tabs = await Tabs(c, uid), Actions = me ? $"<a class=\"btn btn-sm\" href=\"{c.U("user/logout")}\">{H(c.T("Log out"))}</a>" : "" };
    }

    private static async Task<string> AccountFields(Ctx c, Row u)
    {
        var id = u.L("id"); var admin = c.Can("administer users"); var self = id == c.Uid; var sb = new StringBuilder();
        if (admin || c.Can("change own username")) sb.Append(Ui.Text(c, "name", "Username", u.S("name"), "Spaces are allowed; punctuation is not allowed except for periods, hyphens, apostrophes, and underscores.", "text", true)); if (self && !c.User.Super) sb.Append(Ui.Text(c, "current", "Current password", "", "Enter your current password to change the e-mail address or password.", "password").Replace("new-password", "current-password"));
        sb.Append(Ui.Text(c, "mail", "E-mail address", u.S("email"), "", "email", true)).Append(PassFields(c, id == 0)); if (admin && id != 1) sb.Append(Ui.Radios(c, "active", "Status", id == 0 || u.B("active") ? "1" : "0", [("0", "Blocked", ""), ("1", "Active", "")]));
        if (c.Can("administer permissions")) { var has = (await c.Db.Query("SELECT [role_id] FROM {users_roles} WHERE [uid]=@id", new { id })).Select(r => r.L("role_id")).ToHashSet(); sb.Append($"<fieldset class=\"choices\"><legend>{H(c.T("Roles"))}</legend>{Ui.Hidden("_roles", 1)}<label><input type=\"checkbox\" checked disabled> {H(c.T("authenticated user"))}</label>{Join((await c.Site.Roles()).Where(r => r.L("id") > 2), r => $"<label><input type=\"checkbox\" name=\"role\" value=\"{r.L("id")}\"{When(has.Contains(r.L("id")), " checked")}> {H(c.T(r.S("name")))}</label>")}</fieldset>"); }
        if (id == 0) sb.Append(Ui.Check(c, "notify", "Notify user of new account", false)); return sb.ToString();
    }
    private static async Task SaveRoles(Ctx c, long id)
    {
        if (!c.Can("administer permissions") || c.F("_roles") == "") return; var pick = c.Form["role"].Select(Val.Lng).Where(r => r > 2).ToHashSet(); var seen = (await c.Site.Roles()).Select(r => r.L("id")).ToHashSet(); pick.UnionWith((await c.Db.Query("SELECT [role_id] FROM {users_roles} WHERE [uid]=@id", new { id })).Select(r => r.L("role_id")).Where(r => r > 2 && !seen.Contains(r))); var admin = await c.Site.AdminRole(); if (!c.User.Super) { var had = await c.Db.One("SELECT [id] FROM {users_roles} WHERE [uid]=@id AND [role_id]=@r", new { id, r = admin }) != null; if (had) pick.Add(admin); else pick.Remove(admin); }
        await c.Db.Exec("DELETE FROM {users_roles} WHERE [uid]=@id", new { id }); await c.Db.InsertMany("users_roles", pick.Select(r => new Row { ["uid"] = id, ["role_id"] = r }).ToList());
    }
    private static async Task<Page?> EditAccount(Ctx c)
    {
        var u = await c.Db.One("SELECT * FROM {users} WHERE [id]=@id", new { id = c.Id }) ?? throw new NotFound(); var self = c.Id == c.Uid; var admin = c.Can("administer users"); if (!self && !admin || c.Id == 1 && c.Uid != 1) throw new Forbidden(); var pics = await c.Site.Var("user_pictures", "1") == "1";
        if (c.IsPost)
        {
            var mail = c.F("mail").Trim().ToLowerInvariant(); var name = c.Form.ContainsKey("name") && (admin || c.Can("change own username")) ? c.F("name").Trim() : u.S("name"); People.Check(name, mail); if (await c.Db.One("SELECT [id] FROM {users} WHERE ([email]=@m OR LOWER([name])=@n) AND [id]<>@id", new { m = mail, n = name.ToLowerInvariant(), id = c.Id }) != null) throw new UserError("That username or e-mail address is already taken.");
            if (self && !c.User.Super && (c.F("pass") != "" || mail != u.S("email")) && !Passwords.Verify(c.F("current"), u.S("pass"))) throw new UserError("Your current password is missing or incorrect; it's required to change the e-mail address or password."); var er = new List<string>(); var fv = await Fields.Read(c, "user", "user", er); if (er.Count > 0) throw new UserError(string.Join(" ", er));
            var up = new Row { ["name"] = name, ["email"] = mail }; if (admin && c.Id != 1 && c.Form.ContainsKey("active")) { up["active"] = Val.Lng(c.F("active")); if (up.L("active") == 0) up["stamp"] = Passwords.Random(8); } if (c.Form.ContainsKey("signature")) up["signature"] = c.F("signature"); if (c.Form.ContainsKey("timezone")) up["timezone"] = c.F("timezone"); if (c.Form.ContainsKey("lang")) up["lang"] = c.F("lang");
            if (pics) { if (c.Form["picture_delete"].LastOrDefault() == "1") up["picture"] = ""; if (c.Form.Files["picture"] is { Length: > 0 } f) { if (f.Length > Val.Lng(await c.Site.Var("user_picture_file_size", "800")) * 1024) throw new UserError("That picture is too large."); if (Path.GetExtension(f.FileName).ToLowerInvariant() is not (".png" or ".gif" or ".jpg" or ".jpeg" or ".webp")) throw new UserError("Only PNG, GIF, JPG and WebP images are allowed."); up["picture"] = await Ui.SaveUpload(c, f); } }
            await c.Db.Update("users", c.Id, up); if (c.F("pass") != "") await People.SetPassword(c.Site, c.Id, Pair(c)); await SaveRoles(c, c.Id); await Fields.Store(c.Site, "user", "user", c.Id, c.Id, fv); if (c.Form.ContainsKey("contact")) await c.Site.SetVar("user_contact_" + c.Id, c.Form["contact"].LastOrDefault() ?? "0"); c.Site.Invalidate(); if (self) c.SignIn(c.Uid, (await c.Site.LoadUser(c.Uid)).Stamp);
            if (up.ContainsKey("active") && up.B("active") != u.B("active")) await SendMail(c, up.B("active") ? "status_activated" : "status_blocked", c.Id, name, mail); await Hooks.Fire(c.Site, "user_update", new Row(u) { ["name"] = name, ["email"] = mail }, c.Uid); c.Msg(c.T("The changes have been saved.")); return c.Redirect($"user/{c.Id}/edit");
        }
        var more = await Fields.Form(c, "user", "user", await Fields.Load(c.Site, "user", "user", c.Id), false); if (pics) more += $"<fieldset><legend>{H(c.T("Picture"))}</legend>{When(u.Has("picture"), $"<img class=\"face big\" src=\"{H(u.S("picture"))}\" alt=\"\">" + Ui.Check(c, "picture_delete", "Delete picture", false))}{Ui.Wrap(c, "picture", "Upload picture", "<input type=\"file\" id=\"f-picture\" name=\"picture\" accept=\"image/*\">", await c.Site.Var("user_picture_guidelines", "Your virtual face or picture."))}</fieldset>";
        if (await c.Site.Var("user_signatures", "0") == "1") more += Ui.Area(c, "signature", "Signature", u.S("signature"), "Your signature will be publicly displayed at the end of your comments.", 3); if (await c.Site.On("contact")) more += Ui.Check(c, "contact", "Personal contact form", await c.Site.Var("user_contact_" + c.Id, await c.Site.Var("contact_default_status", "1")) == "1", "Allow other users to contact you via a personal contact form.");
        if (await c.Site.Var("configurable_timezones", "1") == "1") more += Ui.Select(c, "timezone", "Time zone", u.S("timezone"), ConfigPages.Zones().Prepend(("", c.T("Site default")))); if (await c.Site.On("locale")) more += Ui.Select(c, "lang", "Language", u.S("lang"), (await c.Site.SysRows("sys_language", "[weight],[id]")).Where(l => l.B("enabled")).Select(l => (l.S("code"), l.S("title"))).Prepend(("", c.T("Site default"))));
        return new Page(u.S("name"), Ui.Form(c, await AccountFields(c, u) + more, "Save", "", When(c.Id != 1 && (admin || c.Can("cancel account")), $"<a class=\"btn btn-danger\" href=\"{c.U($"user/{c.Id}/cancel")}\">{H(c.T("Cancel account"))}</a>"), true)) { Tabs = await Tabs(c, c.Id), Admin = !self };
    }
    private static async Task<Page?> Create(Ctx c)
    {
        if (c.IsPost)
        {
            var er = new List<string>(); var fv = await Fields.Read(c, "user", "user", er); if (er.Count > 0) throw new UserError(string.Join(" ", er)); var id = await People.Create(c.Site, c.F("name"), c.F("mail"), Pair(c), null, c.F("active") != "0"); await SaveRoles(c, id); await Fields.Store(c.Site, "user", "user", id, id, fv); await Hooks.Fire(c.Site, "user_insert", await c.Db.One("SELECT * FROM {users} WHERE [id]=@id", new { id }), c.Uid);
            if (c.Form["notify"].LastOrDefault() == "1") await SendMail(c, "register_admin_created", id, c.F("name"), c.F("mail")); c.Msg($"{c.T("Created a new user account for")} {c.F("name")}."); return c.Redirect("admin/people/create");
        }
        return new Page("Add user", $"<p>{H(c.T("This web page allows administrators to register new users. Users' e-mail addresses and usernames must be unique."))}</p>" + Ui.Form(c, await AccountFields(c, new Row()) + await Fields.Form(c, "user", "user", [], true), "Create new account", "", "", true)) { Crumbs = [("People", "admin/people")] };
    }

    public static readonly (string Key, string Title)[] CancelMethods = [("block", "Disable the account and keep its content."), ("block_unpublish", "Disable the account and unpublish its content."), ("reassign", "Delete the account and make its content belong to the Anonymous user."), ("delete", "Delete the account and its content.")];
    public static async Task CancelAccount(Ctx c, long id, string method)
    {
        if (id <= 1) throw new UserError("The first account can't be cancelled."); var u = await c.Db.One("SELECT * FROM {users} WHERE [id]=@id", new { id }); if (u == null) return;
        if (method.StartsWith("block")) { await c.Db.Update("users", id, new Row { ["active"] = 0, ["stamp"] = Passwords.Random(8) }); if (method == "block_unpublish") { await c.Db.Exec("UPDATE {node} SET [status]=0 WHERE [uid]=@id", new { id }); if (await c.Site.On("comment")) await c.Db.Exec("UPDATE {comment} SET [status]=0 WHERE [uid]=@id", new { id }); } }
        else
        {
            if (method == "delete") { foreach (var n in await c.Db.Query("SELECT [id] FROM {node} WHERE [uid]=@id", new { id })) await Nodes.Delete(c.Site, n.L("id"), c.Uid); if (await c.Site.On("comment")) foreach (var k in await c.Db.Query("SELECT [id] FROM {comment} WHERE [uid]=@id", new { id })) await Comments.Remove(c.Site, k.L("id"), c.Uid); }
            else { await c.Db.Exec("UPDATE {node} SET [uid]=0 WHERE [uid]=@id", new { id }); await c.Db.Exec("UPDATE {node_revision} SET [uid]=0 WHERE [uid]=@id", new { id }); if (await c.Site.On("comment")) await c.Db.Exec("UPDATE {comment} SET [uid]=0,[name]='' WHERE [uid]=@id", new { id }); }
            await Fields.Erase(c.Site, "user", "user", id); foreach (var t in new[] { "users_roles", "password_reset", "sessions", "history", "api_key" }) if (await c.Db.Columns(t) != null) await c.Db.Exec($"DELETE FROM {{{t}}} WHERE [uid]=@id", new { id }); await c.Db.Exec("DELETE FROM {users} WHERE [id]=@id", new { id }); await Hooks.Fire(c.Site, "user_delete", u, c.Uid);
        }
        c.Site.Invalidate(); await SendMail(c, method.StartsWith("block") ? "status_blocked" : "status_canceled", id, u.S("name"), u.S("email")); await c.Site.Log("user", $"Cancelled account {u.S("name")} ({method}).", c.Uid);
    }
    private static async Task<Page?> Cancel(Ctx c)
    {
        var u = await c.Db.One("SELECT * FROM {users} WHERE [id]=@id", new { id = c.Id }) ?? throw new NotFound(); var admin = c.Can("administer users"); var self = c.Id == c.Uid; if (c.Id == 1 || !admin && !(self && c.Can("cancel account"))) throw new Forbidden(); var def = await c.Site.Var("user_cancel_method", "block");
        if (c.IsPost) { var m = admin && CancelMethods.Any(x => x.Key == c.F("method")) ? c.F("method") : def; await CancelAccount(c, c.Id, m); if (self) c.SignOut(); c.Msg($"{u.S("name")} {c.T("has been cancelled.")}"); return c.Redirect(admin && !self ? "admin/people" : ""); }
        return new Page($"{c.T("Are you sure you want to cancel the account")} {u.S("name")}?", Ui.Form(c, admin ? Ui.Radios(c, "method", "When cancelling the account", def, CancelMethods.Select(m => (m.Key, m.Title, ""))) : $"<p>{H(c.T(CancelMethods.First(m => m.Key == def).Title))} {H(c.T("This action cannot be undone."))}</p>", "Cancel account", "", $"<a class=\"btn\" href=\"{c.U($"user/{c.Id}/edit")}\">{H(c.T("Go back"))}</a>")) { Admin = !self };
    }

    // ---- People ---------------------------------------------------------------------------------------------------------------------------
    private static List<(string, string)> PeopleTabs => [("List", "admin/people"), ("Permissions", "admin/people/permissions"), ("Roles", "admin/people/permissions/roles")];
    private static async Task<Page?> List(Ctx c)
    {
        var roles = await c.Site.Roles(); var admin = await c.Site.AdminRole();
        if (c.IsPost)
        {
            var ids = c.Form["u"].Select(Val.Lng).Where(i => i > 0).ToList(); if (ids.Count == 0) throw new UserError("No users selected."); var op = c.F("op"); var arg = op.Contains(':') ? Val.Lng(op.Split(':')[1]) : 0; if (arg > 0) { c.Need("administer permissions"); if (arg == admin && !c.User.Super) throw new Forbidden(); }
            foreach (var id in ids.Where(i => i != 1))
                switch (op.Split(':')[0])
                {
                    case "unblock" or "block": { var on = op == "unblock"; var u = await c.Db.One("SELECT * FROM {users} WHERE [id]=@id", new { id }); if (u == null || u.B("active") == on || id == c.Uid) break; await c.Db.Update("users", id, new Row { ["active"] = on, ["stamp"] = Passwords.Random(8) }); await SendMail(c, on ? "status_activated" : "status_blocked", id, u.S("name"), u.S("email")); break; }
                    case "add": if (await c.Db.One("SELECT [id] FROM {users_roles} WHERE [uid]=@id AND [role_id]=@r", new { id, r = arg }) == null) await c.Db.Insert("users_roles", new Row { ["uid"] = id, ["role_id"] = arg }); break;
                    case "remove": await c.Db.Exec("DELETE FROM {users_roles} WHERE [uid]=@id AND [role_id]=@r", new { id, r = arg }); break; case "cancel": if (id != c.Uid) await CancelAccount(c, id, await c.Site.Var("user_cancel_method", "block")); break;
                }
            c.Site.Invalidate(); c.Msg(c.T("The update has been performed.")); return c.Back("admin/people");
        }
        var w = new List<string> { "1=1" }; var a = new Row(); var q = c.Query("q").Trim(); if (q != "") { a["q"] = "%" + q.ToLowerInvariant() + "%"; w.Add("(LOWER(u.[name]) LIKE @q OR LOWER(u.[email]) LIKE @q)"); } if (c.Query("role") is { Length: > 0 } rq) { a["r"] = Val.Lng(rq); w.Add("u.[id] IN (SELECT [uid] FROM {users_roles} WHERE [role_id]=@r)"); } if (c.Query("status") is { Length: > 0 } sq) { a["s"] = Val.Lng(sq); w.Add("u.[active]=@s"); }
        if (c.Query("perm") is { Length: > 0 } pq) { a["p"] = pq; w.Add("(u.[id]=1 OR u.[id] IN (SELECT x.[uid] FROM {users_roles} x JOIN {role_permission} y ON y.[role_id]=x.[role_id] WHERE y.[perm]=@p))"); }
        var page = (int)Math.Max(1, Val.Lng(c.Query("page"))); var where = string.Join(" AND ", w); var sort = c.Query("sort") switch { "name" => "u.[name]", "status" => "u.[active]", "access" => "u.[access] DESC", _ => "u.[created] DESC" }; var total = Val.Lng(await c.Db.Scalar($"SELECT COUNT(*) FROM {{users}} u WHERE {where}", a)); var rows = await c.Db.Query($"SELECT u.* FROM {{users}} u WHERE {where} ORDER BY {sort}{c.Db.Limit(50, (page - 1) * 50)}", a);
        var ur = rows.Count == 0 ? [] : await c.Db.Query($"SELECT * FROM {{users_roles}} WHERE [uid] IN ({string.Join(",", rows.Select(r => r.L("id")))})"); var names = roles.ToDictionary(r => r.L("id"), r => r.S("name")); var perms = (await Perms.All(c.Site)).SelectMany(g => g.Perms).Select(p => (p.Key, p.Title));
        var filter = $"<form class=\"filters\"><input type=\"search\" name=\"q\" value=\"{H(q)}\" placeholder=\"{H(c.T("Name or e-mail"))}\" aria-label=\"{H(c.T("Name or e-mail"))}\"><select name=\"role\" aria-label=\"{H(c.T("role"))}\"><option value=\"\">{H(c.T("Any role"))}</option>{Ui.Options(roles.Where(r => r.L("id") > 2).Select(r => (r.S("id"), c.T(r.S("name")))), c.Query("role"))}</select><select name=\"perm\" aria-label=\"{H(c.T("permission"))}\"><option value=\"\">{H(c.T("Any permission"))}</option>{Ui.Options(perms, c.Query("perm"))}</select><select name=\"status\" aria-label=\"{H(c.T("status"))}\"><option value=\"\">{H(c.T("Any status"))}</option>{Ui.Options([("1", c.T("active")), ("0", c.T("blocked"))], c.Query("status"))}</select><button class=\"btn\">{H(c.T("Filter"))}</button></form>";
        var more = roles.Where(r => r.L("id") > 2 && (r.L("id") != admin || c.User.Super)).ToList(); var ops = new List<(string, string)> { ("unblock", c.T("Unblock the selected users")), ("block", c.T("Block the selected users")), ("cancel", c.T("Cancel the selected user accounts")) }; if (c.Can("administer permissions")) { ops.AddRange(more.Select(r => ("add:" + r.L("id"), $"{c.T("Add a role to the selected users")}: {r.S("name")}"))); ops.AddRange(more.Select(r => ("remove:" + r.L("id"), $"{c.T("Remove a role from the selected users")}: {r.S("name")}"))); }
        string Th(string key, string t) => $"<a href=\"?sort={key}\">{H(c.T(t))}</a>";
        var table = $"<div class=\"table-wrap\"><table class=\"table\"><thead><tr><th><input type=\"checkbox\" data-all=\"u\" aria-label=\"{H(c.T("Select all"))}\"></th><th>{Th("name", "Username")}</th><th>{Th("status", "Status")}</th><th>{H(c.T("Roles"))}</th><th>{Th("created", "Member for")}</th><th>{Th("access", "Last access")}</th><th>{H(c.T("Operations"))}</th></tr></thead><tbody>{Join(rows, r => $"<tr><td><input type=\"checkbox\" name=\"u\" value=\"{r.L("id")}\" aria-label=\"{H(r.S("name"))}\"></td><td><a href=\"{c.U("user/" + r.L("id"))}\">{H(r.S("name"))}</a><br><small>{H(r.S("email"))}</small></td><td>{H(c.T(r.B("active") ? "active" : "blocked"))}</td><td>{string.Join(", ", ur.Where(x => x.L("uid") == r.L("id")).Select(x => H(c.T(names.GetValueOrDefault(x.L("role_id"), "")))))}</td><td>{Content.Ago(c, r.L("created"))}</td><td>{(r.L("access") == 0 ? H(c.T("never")) : Content.Ago(c, r.L("access")))}</td><td><a href=\"{c.U($"user/{r.L("id")}/edit")}\">{H(c.T("edit"))}</a></td></tr>")}</tbody></table></div>";
        return new Page("People", filter + Ui.BulkForm(c, ops, rows.Count == 0 ? $"<div class=\"empty\">{H(c.T("No people available."))}</div>" : table) + Ui.Pager(c, total, page, 50)) { Tabs = PeopleTabs, Actions = $"<a class=\"btn btn-primary\" href=\"{c.U("admin/people/create")}\">{Icon("plus")} {H(c.T("Add user"))}</a>" };
    }

    private static async Task<Page?> Permissions(Ctx c)
    {
        var admin = await c.Site.AdminRole(); var only = Val.Lng(c.Query("role")); var roles = (await c.Site.Roles()).Where(r => only == 0 || r.L("id") == only).ToList(); var every = await Perms.All(c.Site); var have = await c.Site.RolePerms();
        // Every role times every permission is a page nobody can read, so a big site shows one module at a time.
        var mod = c.Query("module"); if (mod == "" && only == 0 && every.Sum(g => g.Perms.Count) * roles.Count > 6000) mod = every.FirstOrDefault(g => g.Module == "node")?.Module ?? every[0].Module; if (mod == "all") mod = ""; var groups = every.Where(g => mod == "" || g.Module == mod).ToList();
        if (c.IsPost)
        {
            var known = groups.SelectMany(g => g.Perms).Select(p => p.Key).ToHashSet(); await c.Db.Tx(async () => { foreach (var r in roles.Where(r => r.L("id") != admin)) { var id = r.L("id"); var want = c.Form["p" + id].OfType<string>().Where(known.Contains).ToHashSet(); var had = have.GetValueOrDefault(id) ?? []; foreach (var x in had.Where(known.Contains).Except(want).ToList()) await c.Db.Exec("DELETE FROM {role_permission} WHERE [role_id]=@id AND [perm]=@x", new { id, x }); foreach (var x in want.Except(had)) await c.Db.Insert("role_permission", new Row { ["role_id"] = id, ["perm"] = x }); } });
            c.Site.Invalidate(); await c.Site.Log("user", "Changed permissions.", c.Uid); c.Msg(c.T("The changes have been saved.")); return c.Redirect($"admin/people/permissions?module={Url(c.Query("module"))}{(only > 0 ? "&role=" + only : "")}");
        }
        string Cell(Row r, string p, string t) { var id = r.L("id"); var on = id == admin || have.GetValueOrDefault(id)?.Contains(p) == true; return $"<td class=\"tick\"><input type=\"checkbox\" name=\"p{id}\" value=\"{H(p)}\"{When(on, " checked")}{When(id == admin, " disabled")} aria-label=\"{H(r.S("name"))}: {H(t)}\"></td>"; }
        var body = Join(groups, g => $"<tr class=\"module\" id=\"module-{H(g.Module)}\"><td colspan=\"{roles.Count + 1}\">{H(c.T(g.Title))}</td></tr>{Join(g.Perms, p => $"<tr data-find=\"{H((g.Title + " " + p.Title + " " + p.Key).ToLowerInvariant())}\"><td>{H(c.T(p.Title))}{When(p.Warn, $"<br><small><em>{H(c.T("Warning: Give to trusted roles only; this permission has security implications."))}</em></small>")}</td>{Join(roles, r => Cell(r, p.Key, p.Title))}</tr>")}");
        return new Page("People", $"<p>{H(c.T("Permissions let you control what users can do and see on your site. You can define a specific set of permissions for each role. Any permissions granted to the Authenticated user role will be given to any user who is logged in to your site."))} <a href=\"{c.U("admin/people/permissions/roles")}\">{H(c.T("Edit roles"))}</a></p><form class=\"filters\"><select name=\"module\" data-submit aria-label=\"{H(c.T("Module"))}\"><option value=\"all\">{H(c.T("All modules"))}</option>{Ui.Options(every.Select(g => (g.Module, c.T(g.Title))), mod)}</select><select name=\"role\" aria-label=\"{H(c.T("Role"))}\"><option value=\"\">{H(c.T("All roles"))}</option>{Ui.Options((await c.Site.Roles()).Select(r => (r.S("id"), c.T(r.S("name")))), only == 0 ? "" : only.ToString())}</select><button class=\"btn\">{H(c.T("Show"))}</button></form><div class=\"filters\"><input type=\"search\" data-filter=\".perms [data-find]\" placeholder=\"{H(c.T("Filter permissions"))}\" aria-label=\"{H(c.T("Filter permissions"))}\"></div>"
            + Ui.Form(c, $"<div class=\"table-wrap\"><table class=\"table perms\"><thead><tr><th>{H(c.T("Permission"))}</th>{Join(roles, r => $"<th>{H(c.T(r.S("name")))}</th>")}</tr></thead><tbody>{body}</tbody></table></div>", "Save permissions")) { Tabs = PeopleTabs };
    }
    private static async Task<Page?> Roles(Ctx c)
    {
        if (c.IsPost)
        {
            if (c.F("name").Trim() is { Length: > 0 } n) { if ((await c.Site.Roles()).Any(r => r.S("name").Equals(n, StringComparison.OrdinalIgnoreCase))) throw new UserError($"The role name {n} already exists. Please choose another role name."); await c.Db.Insert("role", new Row { ["name"] = n, ["module"] = "", ["weight"] = 10 }); c.Msg(c.T("The role has been added.")); }
            else { foreach (var r in await c.Site.Roles()) if (c.Form.ContainsKey("w" + r.L("id"))) await c.Db.Update("role", r.L("id"), new Row { ["weight"] = Val.Lng(c.F("w" + r.L("id"))) }); c.Msg(c.T("The role settings have been updated.")); } c.Site.Invalidate(); return c.Redirect("admin/people/permissions/roles");
        }
        var rows = await c.Site.Roles();
        return new Page("People", $"<p>{H(c.T("Roles allow you to fine tune the security and administration of your site. A role defines a group of users that have certain privileges."))}</p>" + Ui.Form(c, Ui.Table(new[] { "Name", "Weight", "Operations" }.Select(c.T), rows.Select(r => new[] { r.L("id") <= 2 ? $"{H(c.T(r.S("name")))} <em>({H(c.T("locked"))})</em>" : H(c.T(r.S("name"))), $"<input class=\"w\" type=\"number\" name=\"w{r.L("id")}\" value=\"{r.L("weight")}\" aria-label=\"{H(c.T("Weight for"))} {H(r.S("name"))}\">", When(r.L("id") > 2, $"<a href=\"{c.U("admin/people/permissions/roles/edit/" + r.L("id"))}\">{H(c.T("edit role"))}</a> · ") + $"<a href=\"{c.U("admin/people/permissions")}?role={r.L("id")}\">{H(c.T("edit permissions"))}</a>" }), "") + $"<div class=\"add-row\"><input name=\"name\" placeholder=\"{H(c.T("New role name"))}\" aria-label=\"{H(c.T("New role name"))}\"></div>", "Save order or add role")) { Tabs = PeopleTabs };
    }
    private static async Task<Page?> EditRole(Ctx c)
    {
        var r = (await c.Site.Roles()).FirstOrDefault(x => x.L("id") == c.Id) ?? throw new NotFound(); if (c.Id <= 2) throw new Forbidden(); if (c.IsPost) { if (c.F("name").Trim() == "") throw new UserError("You must specify a valid role name."); await c.Db.Update("role", c.Id, new Row { ["name"] = c.F("name").Trim() }); c.Site.Invalidate(); c.Msg(c.T("The role has been renamed.")); return c.Redirect("admin/people/permissions/roles"); }
        return new Page("Edit role", Ui.Form(c, Ui.Text(c, "name", "Role name", r.S("name"), "Example: \"moderator\", \"editorial board\", \"site architect\".", "text", true), "Save role") + When(c.Id != await c.Site.AdminRole(), Ui.Button(c, "admin/people/permissions/roles/delete/" + c.Id, "Delete role", "btn btn-danger", "Delete this role? People who have it lose its permissions."))) { Crumbs = [("People", "admin/people"), ("Roles", "admin/people/permissions/roles")] };
    }
    private static async Task<Page?> DeleteRole(Ctx c)
    {
        if (c.Id <= 2 || c.Id == await c.Site.AdminRole()) throw new UserError("This role can't be deleted."); foreach (var (t, k) in new[] { ("role_permission", "role_id"), ("users_roles", "role_id"), ("role", "id") }) await c.Db.Exec($"DELETE FROM {{{t}}} WHERE [{k}]=@id", new { id = c.Id }); c.Site.Invalidate(); c.Msg(c.T("The role has been deleted.")); return c.Redirect("admin/people/permissions/roles");
    }

    // ---- settings ------------------------------------------------------------------------------------------------------------------------------
    private static async Task<Page?> Settings(Ctx c)
    {
        string[] checks = ["user_email_verification", "user_signatures", "user_pictures", "user_mail_status_activated_notify", "user_mail_status_blocked_notify", "user_mail_status_canceled_notify"]; string[] texts = ["anonymous", "user_admin_role", "user_register", "user_cancel_method", "user_picture_file_size", "user_picture_guidelines", .. Mails.SelectMany(m => new[] { $"user_mail_{m.Key}_subject", $"user_mail_{m.Key}_body" })];
        if (c.IsPost) { foreach (var k in checks) if (c.Form.ContainsKey(k)) await c.Site.SetVar(k, c.Form[k].LastOrDefault() ?? "0"); foreach (var k in texts) if (c.Form.ContainsKey(k)) { if (k == "user_admin_role" && !c.User.Super) continue; await c.Site.SetVar(k, c.F(k).Replace("\r", "")); } if (c.Form.Files["user_picture_default"] is { Length: > 0 } f) await c.Site.SetVar("user_picture_default", await Ui.SaveUpload(c, f)); c.Msg(c.T("The configuration options have been saved.")); return c.Redirect("admin/config/people/accounts"); }
        async Task<string> V(string k, string d = "") => await c.Site.Var(k, d); var mails = new List<(string, string, string)>(); foreach (var m in Mails) mails.Add((m.Title, "", $"<p class=\"hint\">{H(c.T(m.Help))} {H(c.T("Available variables are:"))} [site:name], [site:url], [user:name], [user:mail], [site:login-url], [user:one-time-login-url].</p>" + (m.Key is "status_activated" or "status_blocked" or "status_canceled" ? Ui.Check(c, $"user_mail_{m.Key}_notify", "Notify user.", await V($"user_mail_{m.Key}_notify", m.Key == "status_activated" ? "1" : "0") == "1") : "") + Ui.Text(c, $"user_mail_{m.Key}_subject", "Subject", await V($"user_mail_{m.Key}_subject", m.Subject)) + Ui.Area(c, $"user_mail_{m.Key}_body", "Body", await V($"user_mail_{m.Key}_body", m.Body), "", 12)));
        var body = Ui.Set(c, "Anonymous users", Ui.Text(c, "anonymous", "Name", await V("anonymous", "Anonymous"), "The name used to indicate anonymous users.")) + Ui.Set(c, "Administrator role", Ui.Select(c, "user_admin_role", "Administrator role", (await c.Site.AdminRole()).ToString(), (await c.Site.Roles()).Where(r => r.L("id") > 2).Select(r => (r.S("id"), c.T(r.S("name")))).Prepend(("0", c.T("disabled"))), "This role will be automatically assigned new permissions whenever a module is enabled."))
            + Ui.Set(c, "Registration and cancellation", Ui.Radios(c, "user_register", "Who can register accounts?", await V("user_register", "1"), [("0", "Administrators only", ""), ("1", "Visitors", ""), ("2", "Visitors, but administrator approval is required", "")]) + Ui.Check(c, "user_email_verification", "Require e-mail verification when a visitor creates an account.", await V("user_email_verification", "0") == "1", "New users will be required to validate their e-mail address prior to logging into the site. Set up email first.") + Ui.Radios(c, "user_cancel_method", "When cancelling a user account", await V("user_cancel_method", "block"), CancelMethods.Select(m => (m.Key, m.Title, ""))))
            + Ui.Set(c, "Personalization", Ui.Check(c, "user_signatures", "Enable signatures.", await V("user_signatures", "0") == "1") + Ui.Check(c, "user_pictures", "Enable user pictures.", await V("user_pictures", "1") == "1") + Ui.Wrap(c, "user_picture_default", "Default picture", "<input type=\"file\" id=\"f-user_picture_default\" name=\"user_picture_default\" accept=\"image/*\">", "Shown for users without a picture.") + Ui.Text(c, "user_picture_file_size", "Picture upload file size (KB)", await V("user_picture_file_size", "800"), "", "number") + Ui.Area(c, "user_picture_guidelines", "Picture guidelines", await V("user_picture_guidelines", "Your virtual face or picture."), "", 2))
            + $"<h2 class=\"section\">{H(c.T("E-mails"))}</h2>" + Ui.VTabs(c, mails);
        return new Page("Account settings", Ui.Form(c, body, "Save configuration", "", "", true)) { Crumbs = [("Configuration", "admin/config")], Tabs = [("Settings", "admin/config/people/accounts"), ("Manage fields", "admin/config/people/accounts/fields"), ("Manage display", "admin/config/people/accounts/display")] };
    }
    private static async Task<Page?> IpBlocking(Ctx c)
    {
        if (c.IsPost)
        {
            if (Val.Lng(c.F("_del")) is var d and > 0) { await c.Db.Exec("DELETE FROM {blocked_ips} WHERE [id]=@d", new { d }); c.Site.Invalidate(); c.Msg(c.T("The IP address was deleted.")); return c.Redirect("admin/config/people/ip-blocking"); }
            var ip = c.F("ip").Trim(); if (!System.Net.IPAddress.TryParse(ip, out var p)) throw new UserError("Enter a valid IP address."); if (p.ToString() == c.Ip) throw new UserError("You may not block your own IP address."); await c.Db.Insert("blocked_ips", new Row { ["ip"] = p.ToString() }); c.Site.Invalidate(); c.Msg(c.T("The IP address has been blocked.")); return c.Redirect("admin/config/people/ip-blocking");
        }
        return new Page("IP address blocking", $"<p>{H(c.T("IP addresses listed here are blocked from your site. Blocked addresses are completely forbidden from accessing the site and instead see a brief message explaining the situation."))}</p>" + Ui.Form(c, Ui.Text(c, "ip", "IP address", c.Query("ip"), "Enter a valid IP address.", "text", true), "Add") + Ui.Table(new[] { "Blocked IP addresses", "Operations" }.Select(c.T), (await c.Db.Query("SELECT * FROM {blocked_ips} ORDER BY [id] DESC")).Select(r => new[] { H(r.S("ip")), Ui.Button(c, "admin/config/people/ip-blocking", "delete", "linkish", "", Ui.Hidden("_del", r.L("id"))) }), c.T("No blocked IP addresses available."))) { Crumbs = [("Configuration", "admin/config")] };
    }
}

/// <summary>Every permission on the site, grouped by module as on Drupal's Permissions page.</summary>
public static class Perms
{
    public sealed record Perm(string Key, string Title, bool Warn);
    public sealed record Group(string Module, string Title, List<Perm> Perms);
    private static readonly string[] Trusted = ["administer modules", "administer site configuration", "administer permissions", "administer users", "administer filters", "bypass node access", "administer content types", "administer nodes", "administer forms", "administer views", "administer fields", "administer connectors", "administer actions", "access site in maintenance mode", "block IP addresses"];

    public static Task<List<Group>> All(Site s) => s.Cached("all_perms", async () =>
    {
        var o = new List<Group>(); var on = await s.ModulesOn();
        foreach (var m in CoreModules.All.Where(m => on.Contains(m.Name)).OrderBy(m => m.Title))
        {
            var l = m.Perms.Select(p => new Perm(p.Perm, p.Title, Trusted.Contains(p.Perm))).ToList(); if (m.Name == "node") foreach (var t in (await Nodes.Types(s)).Values) l.AddRange(Nodes.Perms(t).Select(p => new Perm(p.Item1, p.Item2, false))); if (m.Name == "filter") foreach (var f in (await Filters.Formats(s)).Where(f => f.S("format") != "plain_text")) l.Add(new($"use text format {f.S("format")}", $"Use the {f.S("name")} text format", f.S("format") == "full_html"));
            if (m.Name == "webform") foreach (var f in await s.Db.Query("SELECT [name],[title] FROM {webform} ORDER BY [title]")) l.Add(new($"submit form {f.S("name")}", $"{f.S("title")}: Submit the form", false)); if (l.Count > 0) o.Add(new(m.Name, m.Title, l));
        }
        string[] ops = ["view", "create", "edit", "delete", "view own", "edit own"]; var ents = (await s.Entities()).Values.ToList();
        foreach (var m in (await s.Enabled()).Values.Where(m => !m.Core).OrderBy(m => m.Title)) { var l = new List<Perm>(); if (!m.Hidden) { l.Add(new("use " + m.Name, "Use this app", false)); } l.Add(new("administer " + m.Name, "Manage everything in it, including settings", true)); foreach (var e in ents.Where(e => e.Module == m.Name && e.Parent == "")) foreach (var op in ops) l.Add(new($"{op} {e.Name}", $"{e.Plural}: {op}", false)); o.Add(new(m.Name, m.Title, l)); }
        return o;
    });

    public static async Task Grant(Site s, long role, params string[] perms) { var have = (await s.Db.Query("SELECT [perm] FROM {role_permission} WHERE [role_id]=@r", new { r = role })).Select(r => r.S("perm")).ToHashSet(); await s.Db.InsertMany("role_permission", perms.Distinct().Where(p => !have.Contains(p)).Select(p => new Row { ["role_id"] = role, ["perm"] = p }).ToList()); s.Invalidate(); }
}
