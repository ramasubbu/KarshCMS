using System.Security.Claims;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;

namespace KarshCMS.Core.Products;

/// <summary>
/// A complete application that runs inside KarshCMS: its own Razor pages, services and styles, in modules/apps/{name}.
/// On the web it opens at /apps/{module}. The phone and desktop app shows the same pages in its own window.
/// </summary>
public abstract class ProductApp
{
    /// <summary>The module that turns this application on and off.</summary>
    public abstract string Module { get; }
    public abstract string Title { get; }
    /// <summary>The whole web page (html, head, body) that holds the application.</summary>
    public abstract Type WebRoot { get; }
    /// <summary>The application's router, used by the phone and desktop app.</summary>
    public abstract Type Pages { get; }
    public abstract string Icon { get; }
    public abstract string[] Styles { get; }
    public virtual string[] Scripts => [];
    /// <summary>Extra HTML at the end of the page, on the web and in the app.</summary>
    public virtual string Body => "";
    /// <summary>Whether visitors may open it without signing in, as for a shop or a company's website.</summary>
    public virtual bool Public => false;
    /// <summary>Runs before the first page of a visit: creates the application's tables and tells it who is here.</summary>
    public virtual Task Start(IServiceProvider services, ProductAccount account) => Task.CompletedTask;
    public abstract void Services(IServiceCollection services);
    public virtual string Address => "/apps/" + Module;
}

/// <summary>Leaves an application and opens a page of the CMS.</summary>
public interface IProductExit { void Go(string path); }

/// <summary>Saves or shares a file that an application made. Only an app whose window can't do that by itself has this: phones and Mac.</summary>
public interface IProductFiles { Task Keep(string name, byte[] data); }

/// <summary>Who is using the application, and on which site. Everyone signs in once, with a KarshCMS account.</summary>
public sealed class ProductSession(AuthenticationStateProvider state, CmsHost cms, Microsoft.AspNetCore.Components.NavigationManager nav)
{
    private const string SiteClaim = "kc_site", StampClaim = "kc_stamp", Scheme = "KarshCMS";

    public static ClaimsPrincipal Principal(Site site, User user) => new(new ClaimsIdentity(
        [new(SiteClaim, site.Config.Host), new(ClaimTypes.NameIdentifier, user.Id.ToString()), new(ClaimTypes.Name, user.Name), new(ClaimTypes.Email, user.Email), new(StampClaim, user.Stamp)], Scheme));

    /// <summary>Somebody who isn't signed in, on a site. The app has no address of its own that tells which site is open.</summary>
    public static ClaimsPrincipal Visitor(Site site) => new(new ClaimsIdentity([new Claim(SiteClaim, site.Config.Host)]));

    /// <summary>The site this address belongs to, also for visitors who aren't signed in.</summary>
    public async Task<Site> Here() => (await state.GetAuthenticationStateAsync()).User.FindFirst(SiteClaim)?.Value is { } host && cms.Sites.Get(host) is { } site ? site : cms.Sites.Resolve(new HostName(new Uri(nav.Uri).Authority)) ?? throw new UserError("This site isn't installed yet.");

    /// <summary>The site and person, or null when nobody is signed in or the product was turned off.</summary>
    public async Task<(Site Site, User User)?> Find(string module)
    {
        var who = (await state.GetAuthenticationStateAsync()).User;
        if (who.FindFirst(SiteClaim)?.Value is not { } host || !long.TryParse(who.FindFirst(ClaimTypes.NameIdentifier)?.Value, out var uid) || uid <= 0) return null;
        if (cms.Sites.Get(host) is not { } site || !await site.On(module)) return null;
        var user = await site.LoadUser(uid);
        // A new password or a suspended account ends the visit here too.
        return user.Id > 0 && user.Stamp == who.FindFirst(StampClaim)?.Value && user.Can("use " + module) ? (site, user) : null;
    }

    public async Task<(Site Site, User User)> Enter(string module) => await Find(module) ?? throw new UserError("Sign in to KarshCMS to use this product. If you are signed in, ask an administrator to turn the product on for you.");
}

/// <summary>The person in an application: a KarshCMS account, or a visitor. Filled in before the first page is shown.</summary>
public sealed class ProductAccount(ProductSession session, IProductExit exit)
{
    public Site Site { get; private set; } = null!;
    public User? User { get; private set; }
    public string Module { get; private set; } = "";
    public string FullName { get; private set; } = "";
    public string Email => User?.Email ?? "";
    public int Id => (int)(User?.Id ?? 0);
    public bool SignedIn => User != null;
    /// <summary>An administrator of the product, or of the whole site.</summary>
    public bool Admin => User?.Can("administer " + Module) == true;
    public bool Manager => Admin || Roles.Any(r => r.EndsWith(" manager", StringComparison.OrdinalIgnoreCase));
    public List<string> Roles { get; private set; } = [];

    internal async Task Load(string module)
    {
        Module = module; Site = await session.Here(); User = (await session.Find(module))?.User;
        if (await Site.Setting("smtp_host", module) is { Length: > 0 } host)
        {
            var from = await Site.Setting("smtp_from", module); var login = await Site.Setting("smtp_user", module);
            _mail = new() { ["SmtpSettings:Host"] = host, ["SmtpSettings:Port"] = await Site.Setting("smtp_port", module, "587"), ["SmtpSettings:UseSsl"] = await Site.Setting("smtp_tls", module, "1") == "1" ? "true" : "false", ["SmtpSettings:Username"] = login, ["SmtpSettings:Password"] = await Site.Setting("smtp_password", module), ["SmtpSettings:FromEmail"] = from == "" ? login : from, ["SmtpSettings:FromName"] = await Site.Var("site_name", "KarshCMS"), ["SmtpSettings:ContactRecipient"] = from == "" ? login : from };
        }
        if (User == null) return;
        FullName = (await Fields.Load(Site, "user", "user", User.Id)).GetValueOrDefault("field_full_name")?.FirstOrDefault()?.S("value") is { Length: > 0 } full ? full : User.Name;
        Roles = (await Site.Db.Query("SELECT r.[name] FROM {role} r JOIN {users_roles} x ON x.[role_id]=r.[id] WHERE x.[uid]=@u", new { u = User.Id })).Select(r => r.S("name")).ToList();
    }

    /// <summary>The number of the KarshCMS account with this email address, or 0.</summary>
    public async Task<long> PersonAsync(string email) => (await Site.Db.One("SELECT [id] FROM {users} WHERE [email]=@e", new { e = email.Trim().ToLowerInvariant() }))?.L("id") ?? 0;
    public void SignIn(string back = "") => exit.Go($"user/login?back=/apps/{Module}{(back == "" ? "" : "/" + back.TrimStart('/'))}");
    public void Register() => exit.Go("user/register");
    public void SignOut() => exit.Go("user/logout");
    /// <summary>Returns "" when it is changed, otherwise what is wrong.</summary>
    public async Task<string> ChangePassword(string current, string next)
    {
        if (User == null) return "Sign in first."; var row = await Site.Db.One("SELECT [pass] FROM {users} WHERE [id]=@id", new { id = User.Id });
        if (row == null || !Passwords.Verify(current, row.S("pass"))) return "Your current password is not correct.";
        try { await People.SetPassword(Site, User.Id, next); return ""; } catch (UserError e) { return e.Message; }
    }
    private Dictionary<string, string?> _mail = [];
    /// <summary>The settings an application reads: its database and the email server of the CMS. Nothing is kept in a file.</summary>
    public Microsoft.Extensions.Configuration.IConfiguration Configuration(string shortName, params (string Key, string? Value)[] more)
    {
        var all = new Dictionary<string, string?>(_mail) { ["ConnectionStrings:DefaultConnection"] = Database(shortName) }; foreach (var (k, v) in more) all[k] = v;
        return Microsoft.Extensions.Configuration.MemoryConfigurationBuilderExtensions.AddInMemoryCollection(new Microsoft.Extensions.Configuration.ConfigurationBuilder(), all).Build();
    }

    /// <summary>The connection string for an application that keeps its own tables.</summary>
    public string Database(string shortName) => Sql.AppDatabase.For(Site, shortName);
}
