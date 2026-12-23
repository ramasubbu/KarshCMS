using System.Collections.Concurrent;
using System.Security.Cryptography;

namespace KarshCMS.Core.Engine;

public sealed class SiteConfig
{
    public string Host { get; set; } = "default";
    public DbKind Kind { get; set; }
    public string Connection { get; set; } = "";
    public string Prefix { get; set; } = "";
    public string Secret { get; set; } = "";
    public bool Installed { get; set; }
    public int Version { get; set; }
    public const int Current = 72;
    /// <summary>Only trial sites older than this are set aside. Every later site is brought up to date in place.</summary>
    public const int Oldest = 72;
    /// <summary>Raise this when a table or column is added. Each site then adds what it misses on its next start.</summary>
    public const int Tables = 79;
}

/// <summary>One website: its own settings file, database, files, modules and theme (Drupal's sites/ folder).</summary>
public sealed class Site
{
    public SiteManager Manager { get; }
    public SiteConfig Config { get; }
    public string Dir { get; }
    public string FilesDir => Path.Combine(Dir, "files");
    public Db Db { get; }
    public EntityStore Store { get; }
    public Protector Protector { get; }
    private ConcurrentDictionary<string, Lazy<Task<object?>>> _cache = new();
    public ConcurrentDictionary<string, (DateTime Until, string Html)> PageCache { get; } = new();
    public ConcurrentDictionary<long, long> Seen { get; } = new();
    public ConcurrentDictionary<string, byte> Untranslated { get; } = new();

    public Site(SiteManager m, SiteConfig c, string dir)
    {
        Manager = m; Config = c; Dir = dir;
        Protector = m.Protection.For("karsh|" + c.Host);
        var con = c.Connection.StartsWith("enc:") ? Protector.Unprotect(c.Connection[4..]) : c.Connection;
        if (c.Kind == DbKind.Sqlite) con = con.Replace("{site}", dir);
        Db = new Db(c.Kind, con, c.Prefix) { Wrote = Forget, Changed = new SchemaScripts(dir, c.Kind).Add };
        Store = new EntityStore(this);
    }

    public void Invalidate() { _cache = new(); _quick.Clear(); PageCache.Clear(); }

    /// <summary>Notes that nobody has to wait for, such as when somebody was last here.</summary>
    public void Aside(Func<Task> work) => _ = Task.Run(async () => { try { await work(); } catch (Exception) { /* only a note */ } });

    // Small answers that every page needs, such as who is signed in. They are kept briefly and dropped at once when their table changes.
    private readonly ConcurrentDictionary<string, (string Table, DateTime Until, object? Value)> _quick = new();
    private static readonly HashSet<string> Watched = ["users", "users_roles", "role", "role_permission", "notice", "cart"];
    public async Task<T> Quick<T>(string table, string key, int seconds, Func<Task<T>> make)
    {
        if (Db.InTx) return await make(); key = table + "|" + key; if (_quick.TryGetValue(key, out var hit) && hit.Until > DateTime.UtcNow) return (T)hit.Value!;
        if (_quick.Count > 5000) _quick.Clear(); var v = await make(); _quick[key] = (table, DateTime.UtcNow.AddSeconds(seconds), v); return v;
    }
    private void Forget(string table) { if (Watched.Contains(table) && !_quick.IsEmpty) foreach (var k in _quick.Where(x => x.Value.Table == table || table != "notice" && table != "cart" && x.Value.Table == "users").Select(x => x.Key).ToList()) _quick.TryRemove(k, out _); }

    private readonly SemaphoreSlim _upgrading = new(1, 1);
    private bool _upgraded, _found;
    /// <summary>
    /// The settings say this site is installed, but its database was emptied or deleted. Asked once after a start, and again after a
    /// database error. A server that doesn't answer is not the same thing: then nothing is concluded.
    /// </summary>
    public async Task<bool> Gone(bool again = false)
    {
        if (!Config.Installed || _found && !again) return false;
        try
        {
            // A connection of its own, so nothing remembered about the tables is used.
            var db = new Db(Config.Kind, Db.Text, Config.Prefix); _found = await db.Columns("variable") != null || await db.Columns("users") != null || await db.Columns("module") != null; return !_found;
        }
        catch (System.Data.Common.DbException e) { return Config.Kind == DbKind.MySql && e.GetType().GetProperty("Number")?.GetValue(e) is { } n && Convert.ToInt32(n) == 1049 || Config.Kind == DbKind.Postgres && e.SqlState == "3D000"; }
    }
    /// <summary>After an update of the program, adds the new tables and columns once. Nothing is ever removed.</summary>
    public async Task Upgrade(ILogger log)
    {
        if (_upgraded || !Config.Installed) return;
        await _upgrading.WaitAsync();
        try
        {
            if (_upgraded) return; var want = SiteConfig.Tables.ToString();
            if (await Var("schema_tables") != want) 
            {
                var later = new Queue<Func<Task>>(); Db.Later = later; try { await Installer.Update(this); await Installer.Tidy(this); } finally { Db.Later = null; }
                _ = Task.Run(async () =>
                {
                    var bad = 0; while (later.TryDequeue(out var one)) try { await one(); await Task.Delay(5); } catch (System.Data.Common.DbException e) { bad++; log.LogWarning(e, "An index couldn't be added"); }
                    await SetVar("schema_tables", want); await Log("system", $"The database was brought up to date after an update of the program.{(bad > 0 ? $" {bad} indexes couldn't be added." : "")}");
                });
            }
        }
        catch (Exception e) { log.LogError(e, "The database couldn't be brought up to date"); }
        finally { _upgraded = true; _upgrading.Release(); }
    }

    public async Task<T> Cached<T>(string key, Func<Task<T>> make)
    {
        var lazy = _cache.GetOrAdd(key, _ => new Lazy<Task<object?>>(async () => await make()));
        try { return (T)(await lazy.Value)!; }
        catch { _cache.TryRemove(key, out _); throw; }
    }

    // ---- variables ------------------------------------------------------------------------------
    public Task<Dictionary<string, string>> Vars() => Cached("vars", async () =>
        (await Db.Query("SELECT [name],[val] FROM {variable}")).ToDictionary(r => r.S("name"), r => r.S("val"), StringComparer.OrdinalIgnoreCase));

    public async Task<string> Var(string name, string def = "") => (await Vars()).TryGetValue(name, out var v) && v != "" ? v : def;

    private static readonly string[] Counters = ["cron_", "remind_", "jobs_alert_", "statistics_day", "currency_last"];
    public async Task SetVar(string name, string value)
    {
        if ((await Vars()).TryGetValue(name, out var now) && now == value) return;
        if (await Db.Exec("UPDATE {variable} SET [val]=@v WHERE [name]=@n", new { n = name, v = value }) == 0)
            await Db.Exec("INSERT INTO {variable} ([name],[val]) VALUES (@n,@v)", new { n = name, v = value });
        // Background counters change every few minutes; they mustn't throw away everything the site has remembered.
        if (Counters.Any(name.StartsWith)) _cache.TryRemove("vars", out _); else Invalidate();
    }
    public Task SetSecret(string name, string value) => SetVar(name, Encrypt(value));
    public string Encrypt(string v) => v == "" ? "" : "enc:" + Protector.Protect(v);
    public string Decrypt(string v)
    {
        if (!v.StartsWith("enc:")) return v;
        try { return Protector.Unprotect(v[4..]); } catch (CryptographicException) { return ""; }
    }

    /// <summary>Reads a setting for a product module, falling back to the site-wide value.</summary>
    public async Task<string> Setting(string name, string? module = null, string def = "")
    {
        var v = module is null or "" ? "" : await Var($"mod.{module}.{name}");
        if (v == "") v = await Var(name, def);
        return Decrypt(v);
    }

    // ---- modules --------------------------------------------------------------------------------
    public Dictionary<string, ModuleDef> Library => _library ??= ModuleLibrary.Load(Manager.Folders(this, "modules").Select(f => f.Dir).ToArray());
    private Dictionary<string, ModuleDef>? _library;
    public void ReloadLibrary() { _library = null; Invalidate(); }

    public Task<Dictionary<string, ModuleDef>> Enabled() => Cached("enabled", async () =>
    {
        var d = new Dictionary<string, ModuleDef>(StringComparer.OrdinalIgnoreCase);
        foreach (var r in await Db.Query("SELECT [name] FROM {module} ORDER BY [weight],[name]"))
            if (Library.TryGetValue(r.S("name"), out var m)) d[m.Name] = m;
        return d;
    });
    /// <summary>Names of every module that is turned on, core modules included.</summary>
    public Task<HashSet<string>> ModulesOn() => Cached("modules_on", async () => (await Db.Query("SELECT [name] FROM {module}")).Select(r => r.S("name")).ToHashSet());
    /// <summary>Addresses that belong to modules that are turned off. Nothing on the site links to them.</summary>
    public Task<(HashSet<string> Modules, List<string> Paths)> Off() => Cached("modules_off", async () =>
    {
        var on = await ModulesOn(); var enabled = await Enabled(); var mods = CoreModules.All.Select(m => m.Name).Concat(Library.Values.Where(m => m.Name != "core").Select(m => m.Name)).Where(n => !on.Contains(n)).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var paths = new List<string>(); string At(string feature) => feature switch { "accounts" => "books", "clinical" => "", _ => feature };
        foreach (var m in Library.Values.Where(m => mods.Contains(m.Name)))
        {
            paths.Add("app/" + m.Name); foreach (var e in m.Entities) { paths.Add("form/" + e.Name); paths.Add("record/" + e.Name); paths.Add("my/" + e.Name); if (e.Public) paths.Add(e.Path); }
            foreach (var f in m.Features.Where(f => !enabled.Values.Any(x => x.Features.Contains(f)))) { if (At(f) != "") paths.Add(At(f)); if (f == "shop") paths.AddRange(["cart", "checkout", "wishlist"]); if (f == "feed") paths.Add("people"); }
            if (m.Name == "marketplace") paths.AddRange(["sell", "vendor"]); if (m.Name == "broadcast") paths.Add("live");
        }
        foreach (var n in new[] { "blog", "book", "forum", "poll", "contact", "aggregator", "tracker", "search" }) if (mods.Contains(n)) paths.Add(n);
        return (mods, paths);
    });
    public async Task<bool> IsOff(string module, string path) { var (mods, paths) = await Off(); path = path.Trim('/').Split('?', '#')[0]; if (module != "" && mods.Contains(module)) return true; return paths.Any(p => path == p || path.StartsWith(p + "/")) && !(await Paths.Map(this)).ToSource.ContainsKey(path); }
    public async Task<bool> On(string module) => (await ModulesOn()).Contains(module);
    /// <summary>The role that has every permission, chosen under Account settings. 0 means none.</summary>
    public async Task<long> AdminRole() => Val.Lng(await Var("user_admin_role", "3"));
    public async Task<bool> Feature(string f) => (await Enabled()).Values.Any(m => m.Features.Contains(f));
    public async Task<ModuleDef?> FeatureModule(string f) => (await Enabled()).Values.LastOrDefault(m => m.Features.Contains(f));

    /// <summary>All entity types: from modules, from content types made in the admin, plus custom fields.</summary>
    public Task<Dictionary<string, EntityDef>> Entities() => Cached("entities", async () =>
    {
        var map = new Dictionary<string, EntityDef>(StringComparer.OrdinalIgnoreCase);
        foreach (var m in (await Enabled()).Values)
            foreach (var e in m.Entities)
                map[e.Name] = new EntityDef { Name = e.Name, Module = e.Module, Label = e.Label, Plural = e.Plural, Attr = new(e.Attr, StringComparer.OrdinalIgnoreCase), Fields = [.. e.Fields] };
        foreach (var x in (await Enabled()).Values.SelectMany(m => m.Extends))
            if (map.TryGetValue(x.Name, out var target)) target.Fields.AddRange(x.Fields.Where(f => target.F(f.Name) == null));
        foreach (var r in await Db.Query("SELECT * FROM {entity_type} ORDER BY [name]"))
        {
            var e = ModuleDef.ParseEntity(ModuleDef.Lex(r.S("def")), "content");
            e.Fields.Add(ModuleDef.ParseField("title text \"Title\" required"));
            map[e.Name] = e;
        }
        foreach (var r in await Db.Query("SELECT * FROM {entity_field} ORDER BY [weight],[id]"))
            if (map.TryGetValue(r.S("entity"), out var e) && e.F(r.S("name")) == null)
            {
                var f = ModuleDef.ParseField(r.S("def")); f.Custom = true; e.Fields.Add(f);
            }
        if (await On("dashboards")) foreach (var e in await Virtual.Entities(this)) map.TryAdd(e.Name, e);
        return map;
    });
    public async Task<EntityDef?> Entity(string name) => (await Entities()).GetValueOrDefault(name);

    public Task<List<RuleDef>> Rules() => Cached("rules", async () =>
    {
        var l = (await Enabled()).Values.SelectMany(m => m.Rules).ToList();
        if (await Entity("sys_rule") != null)
            foreach (var r in await Db.Query("SELECT * FROM {sys_rule} WHERE [enabled]=1"))
                try
                {
                    var each = r.Has("each_line") ? " each " + r.S("each_line") : "";
                    l.Add(ModuleDef.ParseRule($"rule \"{r.S("title").Replace("\"", "'")}\" on {r.S("entity")} when {r.S("condition")}{each} do {r.S("actions").Replace("\r", "").Replace("\n", ";")}"));
                }
                catch (UserError) { /* a broken custom rule never stops the site; the form validates it */ }
        return l;
    });

    public Task<List<Row>> SysRows(string entity, string order = "[id]") => Cached("sys:" + entity + order, async () =>
        await Entity(entity) == null ? [] : await Db.Query($"SELECT * FROM {{{entity}}} ORDER BY {order}"));

    // ---- people ---------------------------------------------------------------------------------
    public Task<Dictionary<long, HashSet<string>>> RolePerms() => Cached("perms", async () =>
        (await Db.Query("SELECT * FROM {role_permission}")).GroupBy(r => r.L("role_id")).ToDictionary(g => g.Key, g => g.Select(r => r.S("perm")).ToHashSet()));
    /// <summary>The roles in use. Roles that came with a module that is turned off rest until it is turned on again.</summary>
    public Task<List<Row>> Roles() => Cached("roles", async () => { var (off, _) = await Off(); return (await Db.Query("SELECT * FROM {role} ORDER BY [weight],[id]")).Where(r => !off.Contains(r.S("module"))).ToList(); });

    public Task<User> LoadUser(long id) => id <= 0 ? ReadUser(0) : Quick("users", id.ToString(), 30, () => ReadUser(id));
    private async Task<User> ReadUser(long id)
    {
        var perms = await RolePerms();
        if (id > 0 && await Db.One("SELECT * FROM {users} WHERE [id]=@id AND [active]=1", new { id }) is { } r)
        {
            var roles = (await Db.Query("SELECT [role_id] FROM {users_roles} WHERE [uid]=@id", new { id })).Select(x => x.L("role_id")).Append(2).ToHashSet();
            return new User(id, r.S("name"), r.S("email"), r.S("picture"), roles, roles.SelectMany(x => perms.GetValueOrDefault(x) ?? []).ToHashSet(), r.S("lang"), r.S("stamp"), await AdminRole());
        }
        return new User(0, "Guest", "", "", [1], perms.GetValueOrDefault(1) ?? [], "", "");
    }

    public async Task Log(string type, string message, long uid = 0, string severity = "info", string location = "", string host = "")
    {
        try { if (await On("dblog")) await Db.Insert("watchdog", new Row { ["type"] = type, ["message"] = message.Length > 4000 ? message[..4000] : message, ["uid"] = uid, ["severity"] = severity, ["created"] = Now, ["location"] = location, ["referer"] = "", ["hostname"] = host }); }
        catch (Exception) { /* logging must never break a request */ }
    }
    public static long Now => DateTimeOffset.UtcNow.ToUnixTimeSeconds();
}

public sealed record User(long Id, string Name, string Email, string Picture, HashSet<long> Roles, HashSet<string> Perms, string Lang, string Stamp, long AdminRole = 0)
{
    public bool Super => Id == 1 || AdminRole > 0 && Roles.Contains(AdminRole);
    /// <summary>Older code asks for the short names; they mean the Drupal permissions.</summary>
    public static string Real(string perm) => perm switch { "access admin" => "access administration pages", "administer site" => "administer site configuration", _ => perm };
    public bool Can(string perm) => Super || Perms.Contains(Real(perm));
}

public static class Passwords
{
    public static string Hash(string pw)
    {
        var salt = RandomNumberGenerator.GetBytes(16);
        return "p1$" + Convert.ToBase64String(salt) + "$" + Convert.ToBase64String(Rfc2898DeriveBytes.Pbkdf2(pw, salt, 210_000, HashAlgorithmName.SHA256, 32));
    }
    public static bool Verify(string pw, string hash)
    {
        var p = hash.Split('$');
        if (p.Length != 3) return false;
        var h = Rfc2898DeriveBytes.Pbkdf2(pw, Convert.FromBase64String(p[1]), 210_000, HashAlgorithmName.SHA256, 32);
        return CryptographicOperations.FixedTimeEquals(h, Convert.FromBase64String(p[2]));
    }
    public static string Random(int bytes = 24) => Convert.ToHexString(RandomNumberGenerator.GetBytes(bytes)).ToLowerInvariant();
}

/// <summary>Maps host names to sites. sites/default answers every host that has no folder of its own.</summary>
public sealed class SiteManager
{
    private readonly ConcurrentDictionary<string, Site> _sites = new(StringComparer.OrdinalIgnoreCase);
    // Further addresses of a site, from "domains" in KarshCMS.Shared/sites/{name}/site.json.
    private readonly ConcurrentDictionary<string, string> _domains = new(StringComparer.OrdinalIgnoreCase);
    public Protector Protection { get; }
    /// <summary>Where the built-in modules, themes and guides are.</summary>
    public string Root { get; }
    public string SitesDir { get; }
    public string ModulesDir => Path.Combine(Root, "modules");
    public string ThemesDir => Path.Combine(Root, "themes");
    /// <summary>
    /// Where a site's modules or themes come from. First what every site has: the program's own folder and the folder of the default site.
    /// Then what only this site has. A later folder wins, so a site can carry its own version of something shared.
    /// </summary>
    public List<(string Dir, bool Own)> Folders(Site s, string what)
    {
        var l = new List<(string, bool)> { (Path.Combine(Root, what), false), (Path.Combine(Root, "sites", "default", what), false) }; var here = Path.Combine(s.Dir, what);
        if (s.Config.Host != "default") { l.Add((Path.Combine(SitesDir, "default", what), false)); if (Defined.FirstOrDefault(d => d.Host.Equals(s.Config.Host, StringComparison.OrdinalIgnoreCase)) is { } described) l.Add((Path.Combine(described.Folder, what), false)); }
        l.RemoveAll(x => x.Item1 == here); l.Add((here, true)); return l;
    }
    public Clients Clients { get; } = new();

    public SiteManager(string sitesDir, string coreDir)
    {
        Root = coreDir; SitesDir = sitesDir; Protection = Protector.ForFolder(Path.Combine(sitesDir, "_keys"));
        Directory.CreateDirectory(SitesDir);
        Reload(); Names();
    }

    public void Reload()
    {
        _sites.Clear();
        foreach (var dir in Directory.EnumerateDirectories(SitesDir).ToList())
        {
            var f = Path.Combine(dir, "settings.json");
            if (!File.Exists(f)) continue;
            var c = JsonSerializer.Deserialize<SiteConfig>(File.ReadAllText(f));
            if (c == null) continue;
            // Trial sites made before the Drupal-style schema can't run on it; they are set aside whole, never deleted.
            if (c.Version < SiteConfig.Oldest) try { var old = Path.Combine(SitesDir, "_old"); Directory.CreateDirectory(old); Directory.Move(dir, Path.Combine(old, $"{Path.GetFileName(dir)}-{DateTime.Now:yyyyMMddHHmmss}")); continue; } catch (IOException) { continue; }
            _sites[c.Host] = new Site(this, c, dir);
        }
    }

    public IEnumerable<Site> All => _sites.Values.OrderBy(s => s.Config.Host == "default" ? "" : s.Config.Host);
    /// <summary>The CMS runs inside an app, so there is one address and the person chooses the site.</summary>
    public bool OnDevice;
    /// <summary>The sites described in KarshCMS.Shared/sites, for the web server and the apps alike.</summary>
    public List<SiteFile> Defined { get; private set; } = [];
    public Site? Resolve(HttpRequest r) => (r.Tenant != "" ? _sites.GetValueOrDefault(r.Tenant) : null) ?? Resolve(r.Host);
    public Site? Resolve(HostName host) => Named(host.Value ?? "") ?? Named(host.Host) ?? _sites.GetValueOrDefault("default");
    private Site? Named(string host) => _sites.GetValueOrDefault(host) ?? (_domains.TryGetValue(host, out var main) ? _sites.GetValueOrDefault(main) : null);
    /// <summary>A site that is described and asked for, but not created yet.</summary>
    public SiteFile? Waiting(HttpRequest r)
    {
        if (Defined.Count == 0 || _sites.GetValueOrDefault("default") is not { Config.Installed: true }) return null; var want = r.Tenant != "" ? r.Tenant : r.Host.Host; if (_sites.ContainsKey(want)) return null; if (_domains.TryGetValue(want, out var main)) want = main;
        return _sites.ContainsKey(want) ? null : Defined.FirstOrDefault(d => d.Host.Equals(want, StringComparison.OrdinalIgnoreCase));
    }
    /// <summary>The further addresses that open a site.</summary>
    public IEnumerable<string> Domains(string host) => _domains.Where(d => d.Value.Equals(host, StringComparison.OrdinalIgnoreCase)).Select(d => d.Key).Order();
    /// <summary>Reads the descriptions again, so a new site or domain works without a restart.</summary>
    public void Names()
    {
        Defined = SiteFile.All(Path.Combine(Root, "sites"), SitesDir); var now = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase); foreach (var s in Defined) foreach (var d in s.Domains.Select(SiteFile.Tidy).Where(d => d != "")) now.TryAdd(d, s.Host);
        foreach (var (d, h) in now) _domains[d] = h; foreach (var d in _domains.Keys.Where(d => !now.ContainsKey(d))) _domains.TryRemove(d, out _);
    }
    /// <summary>Forgets a site whose tables are gone: the main site goes back to the installer, a described site is created again. Its folder with uploads stays.</summary>
    public void Lost(Site s) { s.Config.Installed = false; s.Invalidate(); if (s.Config.Host != "default") _sites.TryRemove(s.Config.Host, out _); }
    public Site? Get(string host) => _sites.GetValueOrDefault(host);

    public Site Create(SiteConfig c)
    {
        if (!Regex.IsMatch(c.Host, @"^[a-z0-9.\-:]+$")) throw new UserError("The site address can only contain letters, numbers, dots and hyphens.");
        var dir = Path.Combine(SitesDir, c.Host.Replace(':', '_'));
        Directory.CreateDirectory(Path.Combine(dir, "files"));
        if (c.Secret == "") c.Secret = Passwords.Random(32);
        return new Site(this, c, dir);
    }

    public void Save(Site s)
    {
        if (!s.Config.Connection.StartsWith("enc:")) s.Config.Connection = "enc:" + s.Protector.Protect(s.Config.Connection);
        File.WriteAllText(Path.Combine(s.Dir, "settings.json"), JsonSerializer.Serialize(s.Config, new JsonSerializerOptions { WriteIndented = true }));
        _sites[s.Config.Host] = s;
    }
}
