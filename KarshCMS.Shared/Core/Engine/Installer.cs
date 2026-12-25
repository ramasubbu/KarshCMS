namespace KarshCMS.Core.Engine;

public sealed record InstallRequest(string SiteName, string AdminName, string AdminEmail, string AdminPassword, List<string> Modules, string Currency = "INR", string Lang = "en", bool Demo = true, string Theme = "meridian", string Profile = "standard", string Zone = "", string Country = "IN", string SiteMail = "", bool Clean = true, Dictionary<string, string>? Person = null);

/// <summary>Installs a site step by step as Drupal does: schema by module, then the profile, then the site's own details. Business apps are extra and optional.</summary>
public static class Installer
{
    /// <summary>The jobs of the "Install profile" step, one at a time, so the installer can show what it creates.</summary>
    public static List<(string Key, string Title)> Jobs(string profile) =>
        [.. CoreModules.WithNeeds(CoreModules.All.Where(m => profile == "standard" ? m.Standard : m.Name is "block" or "dblog" or "update").Select(m => m.Name)).Select(m => ("module:" + m, $"Installed {CoreModules.Get(m)!.Title} module.")), ("site", "Created the site building tables."), ("profile", profile == "standard" ? "Added content types, fields, menus, text formats, roles and blocks." : "Added roles, text formats and menus.")];

    public static async Task<List<string>> Job(Site s, string key, string profile)
    {
        await using var work = s.Db.Share();
        if (key.StartsWith("module:")) { var made = new List<string>(); await InstallCore(s, key[7..], made); return made; }
        if (key == "site") { var l = new List<string>(); foreach (var e in s.Library["core"].Entities) { await s.Store.Sync(e); l.Add(e.Name); } if (await s.Db.One("SELECT [id] FROM {module} WHERE [name]='core'") == null) await s.Db.Insert("module", new Row { ["name"] = "core", ["weight"] = 0, ["version"] = s.Library["core"].Version }); s.Invalidate(); return l; }
        await s.Db.Columns("users"); await Profile(s, profile); return [];
    }

    private static async Task InstallCore(Site s, string module, List<string> made)
    {
        made.AddRange(await Schema.Install(s.Db, module)); if (module == "system") foreach (var early in new[] { "user" }) await Schema.Install(s.Db, early);
        if (await s.Db.One("SELECT [id] FROM {module} WHERE [name]=@m", new { m = module }) == null) await s.Db.Insert("module", new Row { ["name"] = module, ["weight"] = 0, ["version"] = "7.1" }); s.Invalidate();
    }

    /// <summary>Turns core modules on, with everything they need.</summary>
    public static async Task<List<string>> EnableCore(Site s, IEnumerable<string> names)
    {
        var on = await s.ModulesOn(); var said = new List<string>(); foreach (var m in CoreModules.WithNeeds(names).Where(m => !on.Contains(m)).ToList()) { await InstallCore(s, m, []); await Extras.Installed(s, m); said.Add(CoreModules.Get(m)!.Title); }
        if (said.Count > 0) await s.SetVar("asset_version", Site.Now.ToString()); s.Invalidate(); return said;
    }
    /// <summary>Turns a module off. Its tables and settings stay until it is uninstalled.</summary>
    public static async Task Disable(Site s, string name)
    {
        if (CoreModules.Get(name)?.Required == true || name == "core") throw new UserError($"{name} is required and can't be turned off."); await s.Db.Exec("DELETE FROM {module} WHERE [name]=@n", new { n = name });
        if (s.Library.GetValueOrDefault(name) is { } gone && await s.Db.Columns("notice") != null) foreach (var e in gone.Entities) await s.Db.Exec("DELETE FROM {notice} WHERE [path] LIKE @p OR [path] LIKE @q", new { p = $"record/{e.Name}/%", q = $"my/{e.Name}/%" });
        var l = (await s.Var("modules_disabled")).Split(',', StringSplitOptions.RemoveEmptyEntries).Append(name).Distinct(); await s.SetVar("modules_disabled", string.Join(",", l)); s.Invalidate();
    }
    /// <summary>Turns off shared parts, such as the product list, when no app needs them any more.</summary>
    public static async Task Tidy(Site s)
    {
        for (var again = true; again;)
        {
            again = false; var on = (await s.Enabled()).Values.ToList();
            foreach (var m in on.Where(m => m.Hidden && !m.Core && !on.Any(x => x.Name != m.Name && x.Depends.Contains(m.Name)))) { await Disable(s, m.Name); again = true; }
        }
    }
    /// <summary>Removes a module's tables, permissions, settings and menu links for good.</summary>
    public static async Task Uninstall(Site s, string name)
    {
        if (await s.On(name)) throw new UserError("Turn the module off first."); var perms = CoreModules.Get(name)?.Perms.Select(p => p.Perm).ToList() ?? [];
        if (CoreModules.Get(name) != null)
        {
            if (name is "blog" or "book" or "poll" or "forum" && (await Nodes.AllTypes(s)).ContainsKey(name)) { foreach (var n in await s.Db.Query("SELECT [id] FROM {node} WHERE [type]=@t", new { t = name })) await Nodes.Delete(s, n.L("id"), 0); await Nodes.DeleteType(s, name); }
            foreach (var t in Schema.Tables.Where(t => t.Module == name)) if (await s.Db.Columns(t.Name) != null) await s.Db.Exec($"DROP TABLE {{{t.Name}}}");
        }
        else if (s.Library.GetValueOrDefault(name) is { } m)
        {
            var gone = new List<string>(); foreach (var e in m.Entities) if (await s.Db.Columns(e.Name) != null) gone.Add(e.Name); if (gone.Count > 0) await s.Db.Exec(string.Join(";\n", gone.Select(t => $"DROP TABLE {{{t}}}"))); foreach (var e in m.Entities) await s.Db.Exec("DELETE FROM {sequence} WHERE [name] LIKE @p", new { p = e.Name + ".%" }); foreach (var e in m.Entities) foreach (var op in new[] { "view", "create", "edit", "delete", "view own", "edit own" }) perms.Add($"{op} {e.Name}");
            perms.Add("use " + name); perms.Add("administer " + name); foreach (var r in await s.Db.Query("SELECT [id] FROM {role} WHERE [module]=@n", new { n = name })) { await s.Db.Exec("DELETE FROM {users_roles} WHERE [role_id]=@r", new { r = r.L("id") }); await s.Db.Exec("DELETE FROM {role_permission} WHERE [role_id]=@r", new { r = r.L("id") }); await s.Db.Exec("DELETE FROM {role} WHERE [id]=@r", new { r = r.L("id") }); }
            await s.Db.Exec("DELETE FROM {variable} WHERE [name] LIKE @p", new { p = $"mod.{name}.%" });
        }
        await s.Db.Tx(async () => { foreach (var part in perms.Distinct().Chunk(200)) { var a = new Row(); await s.Db.Exec($"DELETE FROM {{role_permission}} WHERE [perm] IN ({string.Join(",", part.Select((p, i) => { a["p" + i] = p; return "@p" + i; }))})", a); } }); await s.Db.Exec("DELETE FROM {menu_links} WHERE [module]=@n", new { n = name }); s.Invalidate();
        await s.SetVar("modules_disabled", string.Join(",", (await s.Var("modules_disabled")).Split(',', StringSplitOptions.RemoveEmptyEntries).Where(x => x != name)));
    }

    /// <summary>What the products need to know about a person. One KarshCMS account serves every product, so it is asked once and kept with the account.</summary>
    public static readonly (string Name, string Label, string Type, string Options, string Help)[] Person =
    [
        ("field_full_name", "Full name", "text", "", ""), ("field_mobile", "Mobile number", "text", "", ""), ("field_gender", "Gender", "list_text", "Female\nMale\nOther", ""), ("field_birth_date", "Date of birth", "date", "", ""),
        ("field_company", "Company", "text", "", ""), ("field_designation", "Designation", "text", "", ""), ("field_qualification", "Qualification", "text", "", ""), ("field_blood_group", "Blood group", "list_text", "A+\nA-\nB+\nB-\nAB+\nAB-\nO+\nO-", ""),
        ("field_address", "Address", "text_long", "", ""), ("field_city", "City", "text", "", ""), ("field_state", "State", "text", "", ""), ("field_postcode", "PIN code", "text", "", ""), ("field_emergency_contact", "Emergency contact", "text", "", "Name and phone number.")
    ];

    /// <summary>Adds the person fields to accounts. Fields that exist are left as they are.</summary>
    public static async Task PersonFields(Site s)
    {
        await EnableCore(s, Person.Select(f => Fields.Types[f.Type].Module).Distinct()); var have = await Fields.All(s); var used = (await Fields.Instances(s)).Where(i => i.EntityType == "user").Select(i => i.Field.Name).ToHashSet(); var w = 0;
        foreach (var f in Person)
        {
            w++; if (used.Contains(f.Name)) continue; if (!have.ContainsKey(f.Name)) { var info = new FieldInfo { Name = f.Name, Type = f.Type }; if (f.Options != "") info.Settings["allowed_values"] = f.Options; await Fields.Create(s, info); }
            await Fields.Attach(s, f.Name, "user", "user", new InstanceData { Label = f.Label, Description = f.Help, Widget = Fields.Types[f.Type].Widgets[0], Weight = w, Display = { ["default"] = new() { Label = "inline", Type = "hidden", Weight = w } } });
        }
        s.Invalidate();
    }
    private static async Task SavePerson(Site s, long uid, Dictionary<string, string>? about)
    {
        if (about == null) return; var v = new Dictionary<string, List<Row>>();
        foreach (var f in Person) if (about.GetValueOrDefault(f.Name, "").Trim() is { Length: > 0 } x) v[f.Name] = [f.Type switch { "text" or "text_long" => new Row { ["value"] = x.Length > 255 && f.Type == "text" ? x[..255] : x, ["format"] = "plain_text" }, "date" => new Row { ["value"] = x, ["value2"] = "" }, _ => new Row { ["value"] = x } }];
        if (v.Count > 0) await Fields.Store(s, "user", "user", uid, uid, v);
    }

    /// <summary>Everything in one go: used when a further site is added from the administration pages.</summary>
    public static async Task Install(Site s, InstallRequest r) { Check(r); foreach (var (k, _) in Jobs(r.Profile)) await Job(s, k, r.Profile); await Finish(s, r); }

    private static void Check(InstallRequest r)
    {
        if (r.SiteName.Trim() == "") throw new UserError("Enter a site name."); if (r.AdminPassword.Length < 8) throw new UserError("Use a password of at least 8 characters."); People.Check(r.AdminName.Trim(), r.AdminEmail.Trim().ToLowerInvariant());
    }

    /// <summary>The "Configure site" step: site details and the first account, then any business apps that were picked.</summary>
    public static async Task Finish(Site s, InstallRequest r)
    {
        await using var work = s.Db.Share(); Check(r); if (Val.Lng(await s.Db.Scalar("SELECT COUNT(*) FROM {users}")) > 0) throw new UserError("This database already holds a KarshCMS site. Use another database or a table prefix.");
        await s.Db.Insert("users", new Row { ["name"] = r.AdminName.Trim(), ["email"] = r.AdminEmail.Trim().ToLowerInvariant(), ["init"] = r.AdminEmail.Trim().ToLowerInvariant(), ["pass"] = Passwords.Hash(r.AdminPassword), ["active"] = 1, ["stamp"] = Passwords.Random(8), ["created"] = Site.Now, ["last_login"] = 0, ["access"] = 0, ["lang"] = "", ["picture"] = "", ["phone"] = "" }); if (r.Profile == "standard") await s.Db.Insert("users_roles", new Row { ["uid"] = 1L, ["role_id"] = 3L });
        await PersonFields(s); await SavePerson(s, 1, r.Person);
        foreach (var (k, v) in new[] { ("site_name", r.SiteName.Trim()), ("site_mail", r.SiteMail.Contains('@') ? r.SiteMail.Trim() : r.AdminEmail.Trim()), ("currency", r.Currency), ("lang", r.Lang), ("theme", r.Theme), ("page_cache", "1"), ("demo", r.Demo ? "1" : "0"), ("cron_key", Passwords.Random(12)), ("currency_url", "https://open.er-api.com/v6/latest/USD"), ("date_default_timezone", r.Zone), ("site_default_country", r.Country), ("install_time", Site.Now.ToString()), ("install_profile", r.Profile) }) await s.SetVar(k, v);
        await Locale.TurnOn(s, r.Lang); if (r.Lang != "en") await EnableCore(s, ["locale", "translation"]); if (r.Modules.Count > 0) { await EnableCore(s, ["dashboards", "currency", "rest", "rules"]); await Enable(s, r.Modules, 1); }
        s.Config.Installed = true; s.Config.Version = SiteConfig.Current; s.Manager.Save(s); s.Invalidate(); await s.Log("system", $"KarshCMS was installed with the {r.Profile} profile.", 1);
        // Drupal's volunteers translated much of the same text. It is fetched quietly; without internet the built-in words are used.
        if (r.Lang != "en") s.Aside(async () => { await Locale.Fetch(r.Lang, 60); s.Invalidate(); s.PageCache.Clear(); });
    }

    private static async Task Profile(Site s, string profile)
    {
        if (await s.Db.One("SELECT [id] FROM {role} WHERE [name]='anonymous user'") != null) return; var full = profile == "standard";
        foreach (var (name, w) in full ? new[] { ("anonymous user", 0), ("authenticated user", 1), ("administrator", 2) } : [("anonymous user", 0), ("authenticated user", 1)]) await s.Db.Insert("role", new Row { ["name"] = name, ["module"] = "", ["weight"] = w }); await s.SetVar("user_admin_role", full ? "3" : "0");
        var w2 = 0; foreach (var (f, name, on) in full ? new[] { ("filtered_html", "Filtered HTML", "filter_url,filter_html,filter_autop,filter_htmlcorrector"), ("full_html", "Full HTML", "filter_url,filter_autop,filter_htmlcorrector"), ("plain_text", "Plain text", "filter_html_escape,filter_url,filter_autop") } : [("plain_text", "Plain text", "filter_html_escape,filter_url,filter_autop")])
        { await s.Db.Insert("filter_format", new Row { ["format"] = f, ["name"] = name, ["weight"] = f == "plain_text" ? 10 : w2++, ["status"] = 1 }); var i = 0; foreach (var x in on.Split(',')) await s.Db.Insert("filter", new Row { ["format"] = f, ["name"] = x, ["weight"] = i++, ["status"] = 1, ["settings"] = x == "filter_html" ? Filters.DefaultTags : "" }); }
        foreach (var (k, d) in Dates.Default) await s.Db.Insert("date_formats", new Row { ["name"] = k, ["title"] = d.Title, ["format"] = d.Format, ["locked"] = 1 });
        foreach (var (m, t, d) in new[] { ("main-menu", "Main menu", "The Main menu is used on many sites to show the major sections of the site, often in a top navigation bar."), ("navigation", "Navigation", "The Navigation menu contains links intended for site visitors. Links are added to the Navigation menu automatically by some modules."), ("user-menu", "User menu", "The User menu contains links related to the user's account, as well as the 'Log out' link.") }) await s.Db.Insert("menu_custom", new Row { ["menu_name"] = m, ["title"] = t, ["description"] = d });
        await Menus.Add(s, "main-menu", "Home", "<front>", -50, 0, "system"); await Menus.Add(s, "user-menu", "My account", "user", -10, 0, "system"); await Menus.Add(s, "user-menu", "Log out", "user/logout", 10, 0, "system"); await Menus.Add(s, "navigation", "Add content", "node/add", 0, 0, "node"); await Menus.Add(s, "navigation", "Compose tips", "filter/tips", 50, 0, "filter");
        foreach (var l in new[] { ("English", "en", "English"), ("Hindi", "hi", "हिन्दी"), ("Tamil", "ta", "தமிழ்"), ("Telugu", "te", "తెలుగు") }) await s.Db.Insert("sys_language", new Row { ["title"] = l.Item1, ["code"] = l.Item2, ["native_name"] = l.Item3, ["enabled"] = l.Item2 == "en", ["rtl"] = 0, ["weight"] = 0, ["published"] = 1, ["created"] = Site.Now });
        foreach (var c in new[] { ("Indian rupee", "INR", "₹", 88m, 1), ("US dollar", "USD", "$", 1m, 1), ("Euro", "EUR", "€", 0.86m, 0), ("Pound sterling", "GBP", "£", 0.76m, 0), ("UAE dirham", "AED", "AED ", 3.67m, 0), ("Singapore dollar", "SGD", "S$", 1.3m, 0) }) await s.Db.Insert("sys_currency", new Row { ["title"] = c.Item1, ["code"] = c.Item2, ["symbol"] = c.Item3, ["rate"] = c.Item4, ["enabled"] = c.Item5, ["published"] = 1, ["created"] = Site.Now });
        foreach (var r in new[] { 1L, 2L }) await Perms.Grant(s, r, "access content"); await s.SetVar("filter_fallback_format", "plain_text"); await PlaceBlocks(s, "meridian", full); if (!full) return;
        foreach (var r in new[] { 1L, 2L }) await Perms.Grant(s, r, "access comments", "search content", "use text format filtered_html"); await Perms.Grant(s, 2, "post comments", "skip comment approval");
        await Nodes.SaveType(s, new NodeType { Type = "page", Name = "Basic page", Description = "Use <em>basic pages</em> for your static content, such as an 'About us' page.", S = new() { ["status"] = "1", ["promote"] = "0", ["submitted"] = "0", ["comment"] = "0", ["preview"] = "1", ["url_pattern"] = "[node:title]" } });
        await Nodes.SaveType(s, new NodeType { Type = "article", Name = "Article", Description = "Use <em>articles</em> for time-sensitive content like news, press releases or blog posts.", S = new() { ["status"] = "1", ["promote"] = "1", ["submitted"] = "1", ["comment"] = "2", ["preview"] = "1", ["comment_threaded"] = "1", ["comment_subject"] = "1", ["comment_form_below"] = "1", ["url_pattern"] = "articles/[node:title]" } });
        await s.Db.Insert("taxonomy_vocabulary", new Row { ["name"] = "Tags", ["machine_name"] = "tags", ["description"] = "Use tags to group articles on similar topics into categories.", ["weight"] = 0 }); s.Invalidate();
        await Fields.Create(s, new FieldInfo { Name = "field_tags", Type = "taxonomy_term_reference", Cardinality = -1, Settings = { ["vocabulary"] = "tags" } }); await Fields.Attach(s, "field_tags", "node", "article", new InstanceData { Label = "Tags", Description = "Enter a comma-separated list of words to describe your content.", Widget = "taxonomy_autocomplete", Weight = 2, Display = { ["default"] = new() { Label = "above", Type = "taxonomy_term_reference_link", Weight = 10 }, ["teaser"] = new() { Label = "above", Type = "taxonomy_term_reference_link", Weight = 10 } } });
        foreach (var (n, label, e, w, h) in new[] { ("thumbnail", "Thumbnail (100x100)", "scale", 100, 100), ("medium", "Medium (220x220)", "scale", 220, 220), ("large", "Large (480x480)", "scale", 480, 480), ("wide", "Wide (1200x500)", "scale_and_crop", 1200, 500) }) { await s.Db.Insert("image_styles", new Row { ["name"] = n, ["label"] = label }); await s.Db.Insert("image_effects", new Row { ["style"] = n, ["effect"] = e, ["weight"] = 0, ["data"] = JsonSerializer.Serialize(new Dictionary<string, string> { ["width"] = w.ToString(), ["height"] = h.ToString(), ["upscale"] = "0" }) }); }
        await Fields.Create(s, new FieldInfo { Name = "field_image", Type = "image" }); await Fields.Attach(s, "field_image", "node", "article", new InstanceData { Label = "Image", Description = "Upload an image to go with this article.", Weight = 1, Settings = { ["alt_field"] = "1" }, Display = { ["default"] = new() { Label = "hidden", Type = "image", Weight = -1, Settings = { ["image_style"] = "large" } }, ["teaser"] = new() { Label = "hidden", Type = "image", Weight = -1, Settings = { ["image_style"] = "medium", ["image_link"] = "content" } } } });
        await s.Db.Insert("shortcut_set", new Row { ["name"] = "shortcut-set-1", ["title"] = "Default" }); await Menus.Add(s, "shortcut-set-1", "Add content", "node/add", -20, 0, "shortcut"); await Menus.Add(s, "shortcut-set-1", "Find content", "admin/content", -19, 0, "shortcut");
        await Forms.Make(s, "Contact us", "contact_us", [("textfield", "Your name", true, ""), ("email", "Email", true, ""), ("textfield", "Subject", true, ""), ("textarea", "Message", true, "")], 1); await s.Db.Insert("views_view", new Row { ["name"] = "latest_articles", ["title"] = "Latest articles", ["description"] = "The newest articles, as a page and a block.", ["enabled"] = 1, ["config"] = JsonSerializer.Serialize(new Dictionary<string, string> { ["source"] = "node", ["types"] = "article", ["format"] = "teasers", ["fields"] = "title,created", ["items"] = "10", ["pager"] = "1", ["feed"] = "1", ["sort"] = "created", ["dir"] = "desc", ["path"] = "articles" }) }); if (await s.Db.Columns("workflow") != null) await Workflows.Seed(s); s.Invalidate();
    }

    /// <summary>Enables modules with their dependencies: tables, roles, starting records and menu links.</summary>
    public static async Task<List<string>> Enable(Site s, IEnumerable<string> names, long uid)
    {
        var have = (await s.Db.Query("SELECT [name] FROM {module}")).Select(r => r.S("name")).ToHashSet(); var added = new List<string>();
        var demo = await s.Var("demo", "1") == "1"; var samples = new List<ModuleDef>(); var before = (await s.Var("modules_disabled")).Split(',', StringSplitOptions.RemoveEmptyEntries).ToHashSet();
        foreach (var m in ModuleLibrary.WithDependencies(s.Library, names).Where(m => !have.Contains(m.Name)))
        {
            await s.Db.Together(async () => { foreach (var e in m.Entities) await s.Store.Sync(e); });
            await s.Db.Insert("module", new Row { ["name"] = m.Name, ["weight"] = m.Core ? 0 : 10, ["version"] = m.Version });
            s.Invalidate();
            foreach (var x in m.Extends) if (await s.Entity(x.Name) is { } full) await s.Store.Sync(full);
            // Everything else is one transaction: written to disk once, not once for every permission and record.
            try { await s.Db.Tx(async () =>
            {
            await Roles(s, m);
            foreach (var (entity, values) in m.Seeds)
            {
                if (!values.ContainsKey("_demo") && !before.Contains(m.Name)) await Seed(s, entity, values, uid); // turned on again: its records are still there
            }
            if (!m.Core && !m.Hidden) await Links(s, m);
            }); }
            catch { await s.Db.Exec("DELETE FROM {module} WHERE [name]=@n", new { n = m.Name }); s.Invalidate(); throw; }
            s.Invalidate(); added.Add(m.Title); if (demo && !before.Contains(m.Name) && m.Seeds.Any(x => x.Values.ContainsKey("_demo"))) samples.Add(m);
        }
        if (before.Count > 0 && added.Count > 0) { var on = await s.ModulesOn(); await s.SetVar("modules_disabled", string.Join(",", before.Where(x => !on.Contains(x)))); }
        s.Invalidate(); if (samples.Count > 0) _ = Task.Run(() => Samples(s, samples, uid));
        return added;
    }

    /// <summary>Sample records are added after the app is ready to use, so nobody waits for them.</summary>
    private static readonly SemaphoreSlim OneByOne = new(1, 1);
    private static async Task Samples(Site s, List<ModuleDef> mods, long uid)
    {
        await OneByOne.WaitAsync();
        try
        {
            await using var work = s.Db.Share();
            foreach (var m in mods)
                foreach (var part in m.Seeds.Where(x => x.Values.ContainsKey("_demo")).Chunk(10))
                    await s.Db.Tx(async () =>
                    {
                        foreach (var (entity, values) in part)
                        {
                            var data = new Row(values); data.Remove("_demo");
                            // A sample record that no longer fits the rules never stops the others.
                            try { await s.Db.Point(async () => await Trail.Add(s, entity, await Seed(s, entity, data, uid), uid, "sample", "")); }
                            catch (UserError x) { await s.Log("install", $"Sample {entity} in {m.Title} was skipped: {x.Message}", uid, "warning"); }
                        }
                    });
        }
        catch (Exception e) { await s.Log("install", $"The sample records couldn't all be added: {e.Message}", uid, "error"); }
        finally { OneByOne.Release(); s.PageCache.Clear(); }
    }

    private static async Task<long> Seed(Site s, string entity, Row values, long uid)
    {
        var e = await s.Store.Def(entity); var row = new Row(); Dictionary<string, List<Row>>? lines = null;
        foreach (var (k, raw) in values)
        {
            var v = Val.Str(raw);
            if (k.Contains('[') && Regex.Match(k, @"^(\w+)\[(\d+)\]\.(\w+)$") is { Success: true } lm)
            {
                lines ??= []; var child = lm.Groups[1].Value; if (!lines.TryGetValue(child, out var l)) lines[child] = l = [];
                while (l.Count <= int.Parse(lm.Groups[2].Value)) l.Add(new Row());
                l[int.Parse(lm.Groups[2].Value)][lm.Groups[3].Value] = await Resolve(s, (await s.Store.Def(child)).F(lm.Groups[3].Value), v, uid);
                continue;
            }
            row[k] = await Resolve(s, e.F(k), v, uid);
        }
        if (row.Get("parent_id") is string ps && e.Parent != "") row["parent_id"] = (await s.Store.Find(e.Parent, "title", ps))?.L("id");
        return await s.Store.Save(entity, row, 0, lines, uid);
    }

    private static async Task<object?> Resolve(Site s, FieldDef? f, string v, long uid)
    {
        if (Regex.Match(v, @"^today([+-]\d+)?$") is { Success: true } m) return DateTime.Today.AddDays(m.Groups[1].Success ? int.Parse(m.Groups[1].Value) : 0).ToString("yyyy-MM-dd") + (f?.Type == "datetime" ? "T10:00" : "");
        if (f?.Type == "user") return uid;
        return f?.Type == "ref" && !long.TryParse(v, out _) && await s.Entity(f.Arg) is { } to ? (await s.Store.Find(f.Arg, "title", v) ?? (to.F("name") != null ? await s.Store.Find(f.Arg, "name", v) : null))?.L("id") : v.Replace("\\n", "\n");
    }

    public static async Task Roles(Site s, ModuleDef m)
    {
        var ids = (await s.Db.Query("SELECT [id],[name] FROM {role}")).GroupBy(r => r.S("name")).ToDictionary(g => g.Key, g => g.First().L("id"), StringComparer.OrdinalIgnoreCase);
        var have = (await s.Db.Query("SELECT [role_id],[perm] FROM {role_permission}")).Select(r => (r.L("role_id"), r.S("perm"))).ToHashSet(); var give = new List<Row>();
        async Task<long> Role(string name) => ids.TryGetValue(name, out var id) ? id : ids[name] = await s.Db.Insert("role", new Row { ["name"] = name, ["module"] = m.Name, ["weight"] = 10 });
        Task Grant(long role, string perm) { perm = User.Real(perm); if (have.Add((role, perm))) give.Add(new Row { ["role_id"] = role, ["perm"] = perm }); return Task.CompletedTask; }
        if (!m.Core && !m.Hidden)
        {
            var admin = await Role(m.Title + " admin");
            await Grant(admin, "access admin"); await Grant(admin, "access toolbar"); await Grant(admin, "view the administration theme"); await Grant(admin, "administer " + m.Name); await Grant(admin, "use " + m.Name);
            foreach (var d in ModuleLibrary.WithDependencies(s.Library, [m.Name]).Where(d => !d.Core)) { await Grant(admin, "administer " + d.Name); await Grant(admin, "use " + d.Name); }
            // Whoever runs the site also runs every product.
            var bosses = (await s.Db.Query("SELECT [uid] FROM {users_roles} WHERE [role_id]=@r", new { r = await s.AdminRole() })).Select(r => r.L("uid")).Append(1).Distinct().ToList(); var already = (await s.Db.Query("SELECT [uid] FROM {users_roles} WHERE [role_id]=@r", new { r = admin })).Select(r => r.L("uid")).ToHashSet();
            await s.Db.InsertMany("users_roles", bosses.Where(b => !already.Contains(b)).Select(b => new Row { ["uid"] = b, ["role_id"] = admin }).ToList());
        }
        foreach (var e in m.Entities.Where(e => e.Public)) foreach (var r in new[] { 1L, 2L }) await Grant(r, "view " + e.Name);
        foreach (var (name, grants) in m.Roles)
        {
            var id = name switch { "Anonymous" => 1, "Authenticated" => 2, _ => await Role(name) };
            if (id > 2) { await Grant(id, "access admin"); await Grant(id, "access toolbar"); await Grant(id, "view the administration theme"); await Grant(id, "use " + m.Name); }
            foreach (var (op, ents) in grants)
                foreach (var e in ents)
                    foreach (var target in e == "*" ? m.Entities.Select(x => x.Name) : [e]) await Grant(id, $"{op} {target}");
        }
        await s.Db.InsertMany("role_permission", give); s.Invalidate();
    }

    private static async Task Links(Site s, ModuleDef m)
    {
        if (m.Features.Contains("shop")) await Link(s, "Shop", "shop", 1, m.Name);
        foreach (var e in m.Entities.Where(e => e.Public && !e.Has("nolink"))) await Link(s, e.Plural, e.Path, 5, m.Name);
        foreach (var (t, p) in m.Links) await Link(s, t, p, 6, m.Name);
    }
    public static Task Link(Site s, string title, string path, int weight, string module = "menu") => Menus.Add(s, "main-menu", title, path, weight, 0, module);

    /// <summary>Update.php: brings tables in line with the module files on disk.</summary>
    public static async Task<int> Update(Site s)
    {
        s.ReloadLibrary(); var n = 0; await s.Db.Together(async () =>
        {
            foreach (var m in await s.ModulesOn()) n += (await Schema.Install(s.Db, m)).Count;
            foreach (var e in (await s.Entities()).Values.Where(e => e.Sql == "")) { await s.Store.Sync(e); n++; }
        });
        foreach (var m in (await s.Enabled()).Values) { await Roles(s, m); await s.Db.Exec("UPDATE {module} SET [version]=@v WHERE [name]=@n", new { v = m.Version, n = m.Name }); }
        if (s.Config.Installed)
        {
            await PersonFields(s);
            // Sites that were made before the web editor get it once. Turned off again, it stays off.
            if (await s.Var("web_editor_offered") == "" && await s.On("block")) { await EnableCore(s, ["web_editor"]); await s.SetVar("web_editor_offered", "1"); }
            if (await s.Var("workflow_offered") == "" && await s.Var("install_profile") != "minimal") { await EnableCore(s, ["workflow"]); await s.SetVar("workflow_offered", "1"); }
        }
        s.Invalidate(); return n;
    }

    /// <summary>The blocks of the standard profile, in Drupal's places.</summary>
    public static async Task PlaceBlocks(Site s, string theme, bool full)
    {
        async Task B(string title, string kind, string region, int w, bool show = false, string cfg = "", string body = "") => await s.Db.Insert("sys_block", new Row
        { ["title"] = title, ["kind"] = kind, ["region"] = region, ["weight"] = w, ["theme"] = theme, ["body"] = body, ["config"] = cfg, ["pages"] = "", ["pages_mode"] = "All pages except these", ["enabled"] = 1, ["show_title"] = show, ["audience"] = "Everyone", ["published"] = 1, ["created"] = Site.Now, ["changed"] = Site.Now });
        await B("Site branding", "Site branding", "header", 0); await B("Main menu", "Menu", "header", 1, false, "main-menu"); await B("Main page content", "Main content", "content", 0); if (full) await B("Search form", "Search", "sidebar_first", -1);
        await B("Navigation", "Menu", "sidebar_first", 0, true, "navigation"); await B("User login", "User login", "sidebar_first", 1, true); await B("Powered by KarshCMS", "Powered by", "footer", 10); s.Invalidate();
    }
}
