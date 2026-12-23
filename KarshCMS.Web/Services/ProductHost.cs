using System.Reflection;
using System.Text.Encodings.Web;
using KarshCMS.Apps;
using KarshCMS.Core;
using KarshCMS.Core.Products;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.Options;

namespace KarshCMS.Web.Services;

/// <summary>Lets the applications in modules/apps use the CMS sign-in, so one account works everywhere.</summary>
public sealed class CmsSignIn(IOptionsMonitor<AuthenticationSchemeOptions> options, ILoggerFactory log, UrlEncoder encoder, CmsHost cms) : AuthenticationHandler<AuthenticationSchemeOptions>(options, log, encoder)
{
    public const string Name = "KarshCMS";
    protected override async Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        // Asked once for each request, possibly before the address is split, so the whole address counts.
        if (!(Request.PathBase + Request.Path).StartsWithSegments("/apps")) return AuthenticateResult.NoResult();
        return await ProductHost.Who(Context, cms) is var (site, user) ? AuthenticateResult.Success(new AuthenticationTicket(ProductSession.Principal(site, user), Name)) : AuthenticateResult.NoResult();
    }
    protected override Task HandleChallengeAsync(AuthenticationProperties p) { Response.Redirect(ProductHost.SignIn(Request)); return Task.CompletedTask; }
}

public sealed class WebProductExit(NavigationManager nav) : IProductExit
{
    public void Go(string path) => nav.NavigateTo(new Uri(new Uri(nav.BaseUri), "/" + path.TrimStart('/')).ToString(), forceLoad: true);
}

/// <summary>Opens each application at /apps/{module}, with its own routes, for people who may use it.</summary>
public static class ProductHost
{
    public static async Task<(Core.Engine.Site Site, Core.Engine.User User)?> Who(HttpContext h, CmsHost cms)
    {
        if (h.Items.TryGetValue(nameof(ProductHost), out var known)) return ((Core.Engine.Site, Core.Engine.User)?)known;
        var who = await cms.Who(WebBridge.Read(h)); h.Items[nameof(ProductHost)] = who; return who;
    }

    public static string SignIn(HttpRequest r) => "/user/login?back=" + Uri.EscapeDataString(r.PathBase + r.Path + r.QueryString);

    public static void AddProductHost(this IServiceCollection s)
    {
        s.AddAuthentication(CmsSignIn.Name).AddScheme<AuthenticationSchemeOptions, CmsSignIn>(CmsSignIn.Name, null);
        s.AddAuthorization(); s.AddCascadingAuthenticationState(); s.AddScoped<IProductExit, WebProductExit>(); s.AddProducts(ProductList.All);
    }

    /// <summary>Must run before UseRouting, so the CMS's own catch-all route doesn't answer first.</summary>
    public static void UseProducts(this WebApplication app, CmsHost cms)
    {
        // Pictures, styles and Blazor's script are the same files for every application.
        app.Use((h, next) =>
        {
            if (h.Request.Path.StartsWithSegments("/apps", out var rest) && rest.Value is { } p && p.IndexOf('/', 1) is var i && i > 0 && (p.AsSpan(i).StartsWith("/_content/") || p.AsSpan(i).StartsWith("/_framework/"))) h.Request.Path = p[i..];
            return next();
        });
        foreach (var product in ProductList.All)
            ((IApplicationBuilder)app).Map(new PathString(product.Address), branch =>
            {
                branch.Use(async (h, next) =>
                {
                    var who = await Who(h, cms); var site = cms.Sites.Resolve(new KarshCMS.Core.Http.HostName(h.Request.Host.Value ?? ""));
                    if (site is not { Config.Installed: true } || !await site.On(product.Module)) { await Hand(h, cms); return; } // turned off: the CMS answers "not found"
                    if (who is not var (_, user)) { if (product.Public) { await next(); return; } if (h.Request.Path.StartsWithSegments("/_blazor")) h.Response.StatusCode = 401; else h.Response.Redirect(SignIn(h.Request)); return; }
                    if (!product.Public && !user.Can("use " + product.Module)) { h.Response.StatusCode = 403; await h.Response.WriteAsync("Your account can't use this product. Ask an administrator for a role in it."); return; }
                    await next();
                });
                branch.UseRouting(); branch.UseAuthentication(); branch.UseAuthorization(); branch.UseAntiforgery();
                branch.UseEndpoints(e =>
                {
                    var map = typeof(RazorComponentsEndpointRouteBuilderExtensions).GetMethod(nameof(RazorComponentsEndpointRouteBuilderExtensions.MapRazorComponents), BindingFlags.Public | BindingFlags.Static)!;
                    ((RazorComponentsEndpointConventionBuilder)map.MakeGenericMethod(product.WebRoot).Invoke(null, [e])!).AddInteractiveServerRenderMode();
                });
            });
    }

    private static Task Hand(HttpContext h, CmsHost cms) { h.Request.Path = h.Request.PathBase + h.Request.Path; h.Request.PathBase = ""; return WebBridge.Handle(h, cms); }
}
