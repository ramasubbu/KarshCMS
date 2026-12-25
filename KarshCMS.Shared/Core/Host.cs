using System.Reflection;
using System.Security.Cryptography;
using Microsoft.Extensions.Logging;

namespace KarshCMS.Core;

/// <summary>Starts the CMS. The web project and the phone and desktop app both call this and nothing else of the engine.</summary>
public sealed class CmsHost
{
    public SiteManager Sites { get; }
    private readonly ILogger _log;
    private static bool _mapped;

    /// <param name="dataDir">A folder that can be written: sites, databases and uploads go in its "sites" folder.</param>
    /// <param name="sourceDir">The KarshCMS.Shared folder while developing, so edits to themes and modules show at once. Otherwise the copies built into the program are used.</param>
    public CmsHost(string dataDir, string? sourceDir, ILogger log)
    {
        // Dates and numbers are stored in one fixed format, whatever the region settings of the device.
        CultureInfo.DefaultThreadCurrentCulture = CultureInfo.CurrentCulture = CultureInfo.InvariantCulture; CultureInfo.DefaultThreadCurrentUICulture = CultureInfo.InvariantCulture; _log = log;
        if (!_mapped)
        {
            _mapped = true;
            NodePages.Map(); Workflows.Map(); BackupPages.Map(); UserPages.Map(); StructurePages.Map(); AdminPages.Map(); ConfigPages.Map(); I18n.Map(); AutoTranslate.Map(); Views.Map(); SearchPages.Map(); Forms.Map(); Extras.Map(); NodeApi.Map();
            Content.Map(); Accounts.Map(); Apps.Map(); Admin.Map(); Look.Map(); Dash.Map(); Shop.Map(); Pos.Map(); Books.Map(); Talk.Map(); Social.Map(); RestApi.Map(); Connect.Map(); WebEditor.Map();
        }
        var sites = Path.Combine(dataDir, "sites"); Directory.CreateDirectory(sites);
        Sites = new SiteManager(sites, sourceDir != null && Directory.Exists(Path.Combine(sourceDir, "modules")) ? sourceDir : Unpack(Path.Combine(sites, "_core")));
        Locale.Load(Sites.Root, sites);
    }

    public Task Handle(HttpContext h) => FrontController.Handle(h, Sites, _log);

    /// <summary>The site a request is for and who is signed in there, or null for a visitor. The applications in modules/apps use this.</summary>
    public async Task<(Site Site, User User)?> Who(HttpContext h)
    {
        if (Sites.Resolve(h.Request) is not { Config.Installed: true } site) return null;
        var user = await Ctx.Visitor(site, h); if (Sites.OnDevice && h.Request.Cookies[Locale.Cookie] is { Length: > 0 } pick) Locale.Keep(pick);
        return user.Id > 0 ? (site, user) : null;
    }

    /// <summary>Background work, once a minute, until stopped.</summary>
    public Task RunCron(CancellationToken stop) => CronService.Loop(Sites, _log, stop);

    /// <summary>Writes the built-in modules, themes and guides next to the sites, again after each update of the program.</summary>
    private static string Unpack(string dir)
    {
        var asm = typeof(CmsHost).Assembly; var id = asm.ManifestModule.ModuleVersionId.ToString("N"); var stamp = Path.Combine(dir, ".version");
        if (File.Exists(stamp) && File.ReadAllText(stamp) == id) return dir;
        foreach (var part in new[] { "modules", "themes", "docs", "sites", "languages" }) if (Directory.Exists(Path.Combine(dir, part))) Directory.Delete(Path.Combine(dir, part), true);
        foreach (var name in asm.GetManifestResourceNames().Where(n => n.StartsWith("cms/")))
        {
            var to = Path.Combine(dir, name[4..].Replace('\\', '/').Replace('/', Path.DirectorySeparatorChar)); Directory.CreateDirectory(Path.GetDirectoryName(to)!);
            using var s = asm.GetManifestResourceStream(name)!; using var f = File.Create(to); s.CopyTo(f);
        }
        File.WriteAllText(stamp, id); return dir;
    }
}

/// <summary>Locks secrets and sign-in cookies with a key kept in sites/_keys. Without that key they can't be read.</summary>
public sealed class Protector
{
    private readonly byte[] _key;
    private Protector(byte[] key) => _key = key;
    public static Protector ForFolder(string dir)
    {
        var f = Path.Combine(dir, "master.key"); Directory.CreateDirectory(dir); if (!File.Exists(f)) File.WriteAllText(f, Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)));
        return new(Convert.FromBase64String(File.ReadAllText(f).Trim()));
    }
    public Protector For(string purpose) => new(HMACSHA256.HashData(_key, Encoding.UTF8.GetBytes(purpose)));
    public string Protect(string text)
    {
        var plain = Encoding.UTF8.GetBytes(text); var o = new byte[28 + plain.Length]; RandomNumberGenerator.Fill(o.AsSpan(0, 12)); using var g = new AesGcm(_key, 16);
        g.Encrypt(o.AsSpan(0, 12), plain, o.AsSpan(28), o.AsSpan(12, 16)); return Convert.ToBase64String(o).Replace('+', '-').Replace('/', '_').TrimEnd('=');
    }
    public string Unprotect(string text)
    {
        byte[] b; try { b = Convert.FromBase64String(text.Replace('-', '+').Replace('_', '/').PadRight((text.Length + 3) / 4 * 4, '=')); } catch (FormatException e) { throw new CryptographicException("Not readable.", e); }
        if (b.Length < 28) throw new CryptographicException("Not readable."); var plain = new byte[b.Length - 28]; using var g = new AesGcm(_key, 16); g.Decrypt(b.AsSpan(0, 12), b.AsSpan(28), b.AsSpan(12, 16), plain); return Encoding.UTF8.GetString(plain);
    }
}
