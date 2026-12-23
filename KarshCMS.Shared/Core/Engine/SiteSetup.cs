using System.Collections.Concurrent;
using Microsoft.Extensions.Logging;

namespace KarshCMS.Core.Engine;

/// <summary>
/// What KarshCMS.Shared/sites/{name}/site.json may say. The web server and the apps read the same file. It holds no password: a new site
/// uses the main site's database and administrator.
/// </summary>
public sealed class SiteFile
{
    public string Name { get; set; } = "";
    /// <summary>The address on this computer. Empty means {name}.localhost.</summary>
    public string Address { get; set; } = "";
    /// <summary>Other addresses that open the same site, such as its real domain names.</summary>
    public List<string> Domains { get; set; } = [];
    /// <summary>The start of this site's table names. Every site in one database needs its own.</summary>
    public string Prefix { get; set; } = "";
    /// <summary>"main" for the main site's database, or "sqlite" for a file of its own.</summary>
    public string Database { get; set; } = "main";
    public string Theme { get; set; } = "meridian";
    public string Profile { get; set; } = "standard";
    public string Language { get; set; } = "en";
    public string Currency { get; set; } = "INR";
    public string Color { get; set; } = "";
    public List<string> Modules { get; set; } = [];
    /// <summary>The folder it was read from, which is also its short name.</summary>
    [System.Text.Json.Serialization.JsonIgnore] public string Folder = "";
    public string Key => Path.GetFileName(Folder).ToLowerInvariant();
    public string Host => Address != "" ? Tidy(Address) : Key.Contains('.') ? Key : Key + ".localhost";
    public static string Tidy(string a) => Regex.Replace(a.Trim().ToLowerInvariant(), "^https?://|/.*$", "");

    private static readonly JsonSerializerOptions Loose = new() { PropertyNameCaseInsensitive = true, ReadCommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true };
    public static List<SiteFile> All(params string[] roots)
    {
        var l = new List<SiteFile>();
        foreach (var root in roots.Where(Directory.Exists)) foreach (var dir in Directory.GetDirectories(root).Order())
        {
            var f = Path.Combine(dir, "site.json"); if (Path.GetFileName(dir) is "default" || Path.GetFileName(dir).StartsWith('_') || !File.Exists(f)) continue;
            try { if (JsonSerializer.Deserialize<SiteFile>(File.ReadAllText(f), Loose) is { } s) { s.Folder = dir; if (!l.Any(x => x.Host == s.Host)) l.Add(s); } } catch (Exception e) when (e is JsonException or IOException) { /* a file with a mistake is left out until it is corrected */ }
        }
        return l;
    }
}

/// <summary>Creates the sites that are described in KarshCMS.Shared/sites but don't exist here yet: on the server in the background, on a device when they are first opened.</summary>
public static class SiteSetup
{
    private static readonly ConcurrentDictionary<string, DateTime> Tried = new(); private static readonly SemaphoreSlim One = new(1, 1);

    public static async Task Run(SiteManager m, ILogger log, CancellationToken stop)
    {
        m.Names(); if (m.OnDevice) return;
        foreach (var s in m.Defined.Where(s => m.Get(s.Host) == null)) { if (stop.IsCancellationRequested) return; await Now(m, s, log); }
    }

    /// <summary>Creates one site and gives it back, or null when it can't be made.</summary>
    public static async Task<Site?> Now(SiteManager m, SiteFile f, ILogger log)
    {
        await One.WaitAsync();
        try
        {
            if (m.Get(f.Host) is { } there) return there; if (m.Get("default") is not { Config.Installed: true } main) return null;
            // After a failure it is tried again when the file changes, or at the next start.
            var file = Path.Combine(f.Folder, "site.json"); var at = File.GetLastWriteTimeUtc(file); if (Tried.TryGetValue(file, out var before) && before == at) return null; Tried[file] = at; var dir = Path.Combine(m.SitesDir, f.Host.Replace(':', '_')); Directory.CreateDirectory(dir);
            try
            {
                log.LogInformation("Creating the site {Host}", f.Host); await Create(m, main, f.Host, f);
                await main.Log("system", $"The site {f.Host} was created from sites/{f.Key}/site.json."); Note(dir, "Created."); log.LogInformation("The site {Host} is ready", f.Host); return m.Get(f.Host);
            }
            catch (Exception e) when (e is not OperationCanceledException) { Note(dir, "Not created. " + e.Message); log.LogError(e, "The site {Host} couldn't be created", f.Host); return null; }
        }
        finally { One.Release(); }
    }

    private static void Note(string dir, string text) { try { File.WriteAllText(Path.Combine(dir, "setup.log"), $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} {text}{Environment.NewLine}"); } catch (IOException) { /* only a note */ } }

    private static async Task Create(SiteManager m, Site main, string host, SiteFile f)
    {
        var name = f.Name.Trim() == "" ? host : f.Name.Trim(); var own = f.Database.Equals("sqlite", StringComparison.OrdinalIgnoreCase) || main.Config.Kind == DbKind.Sqlite;
        if (!Regex.IsMatch(f.Prefix, "^[a-z0-9_]{0,20}$")) throw new UserError("The table prefix can only use small letters, numbers and _.");
        if (!own && f.Prefix == "") throw new UserError("Give the site a table prefix, such as site1_. It shares the main site's database.");
        if (!own && m.All.FirstOrDefault(s => s.Config.Prefix == f.Prefix && s.Db.Text == main.Db.Text) is { } twin) throw new UserError($"The site {twin.Config.Host} already uses the table prefix {f.Prefix}.");
        var admin = await main.Db.One("SELECT [name],[email],[pass] FROM {users} WHERE [id]=1") ?? throw new UserError("The main site has no administrator account.");

        var s = m.Create(new SiteConfig { Host = host, Kind = own ? DbKind.Sqlite : main.Config.Kind, Connection = own ? "Data Source={site}/karsh.db;Default Timeout=30" : main.Db.Text, Prefix = f.Prefix });
        // The site's own folder may hold modules and themes that no other site has.
        var missing = f.Modules.Where(x => !s.Library.ContainsKey(x)).ToList(); if (missing.Count > 0) throw new UserError("There is no module named " + string.Join(", ", missing) + "."); if (!Themes.All(s).ContainsKey(f.Theme)) throw new UserError($"There is no theme named {f.Theme}.");
        if (await s.Db.Columns("users") is { } cols)
        {
            // An unfinished installation is carried on. Anything else in the way is left alone.
            if (!cols.Contains("pass") || await s.Db.Columns("module") == null) throw new UserError($"Another application already uses tables that start with {f.Prefix}. Choose another prefix.");
            if (Val.Lng(await s.Db.Scalar("SELECT COUNT(*) FROM {users}")) > 0) throw new UserError($"The database already holds a site with the prefix {f.Prefix}. Choose another prefix, or connect it under Sites > Add site.");
        }
        await Installer.Install(s, new InstallRequest(name, admin.S("name"), admin.S("email"), Passwords.Random(), f.Modules, f.Currency, f.Language, false, f.Theme, f.Profile == "minimal" ? "minimal" : "standard", "Asia/Kolkata"));
        // The same person looks after both sites: the login is copied once. Changing it later on one site doesn't change the other.
        await s.Db.Exec("UPDATE {users} SET [pass]=@p WHERE [id]=1", new { p = admin.S("pass") }); s.Invalidate();
    }
}

/// <summary>Keeps every change to a site's tables as a script in sites/{address}/schema, one file for each day, ready to run on another server.</summary>
public sealed class SchemaScripts(string dir, DbKind kind)
{
    private readonly object _gate = new(); private HashSet<string>? _once;
    private static readonly Regex Change = new(@"^\s*(CREATE|ALTER|DROP|RENAME|TRUNCATE)\s", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex Again = new(@"^\s*(CREATE\s+(TABLE|(UNIQUE\s+)?INDEX)|DROP\s+\w+)\s+IF\s", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    public static bool Is(string sql) => Change.IsMatch(sql);
    public void Add(string sql)
    {
        if (!Change.IsMatch(sql) || Regex.IsMatch(sql, @"^\s*CREATE\s+TEMP", RegexOptions.IgnoreCase)) return; var text = sql.Trim().TrimEnd(';') + ";";
        try
        {
            lock (_gate)
            {
                var folder = Path.Combine(dir, "schema");
                // Applications repeat "CREATE TABLE IF NOT EXISTS" at every start. Once is enough in the script.
                if (Again.IsMatch(sql)) { _once ??= Directory.Exists(folder) ? Directory.GetFiles(folder, "*.sql").SelectMany(f => File.ReadAllText(f).Split("\n\n")).Select(x => x.Trim()).ToHashSet() : []; if (!_once.Add(text.Replace("\r\n", "\n").Trim())) return; }
                Directory.CreateDirectory(folder); var file = Path.Combine(folder, $"{DateTime.Now:yyyy-MM-dd}.sql");
                if (!File.Exists(file)) File.WriteAllText(file, $"-- KarshCMS table changes for {kind}. Each statement below has already run on this site.\n\n");
                File.AppendAllText(file, text.Replace("\r\n", "\n") + "\n\n");
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { /* the script is a record; the change itself was made */ }
    }
}
