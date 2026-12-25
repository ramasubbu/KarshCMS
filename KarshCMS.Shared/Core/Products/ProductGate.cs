using System.Reflection;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace KarshCMS.Core.Products;

/// <summary>What happens when somebody opens an application.</summary>
public enum Door { Open, SignIn, Denied, Off }

/// <summary>
/// Decides who may open an application, once for every platform. The web site and the phone and desktop app both ask here,
/// so the same person always gets the same answer in both.
/// </summary>
public static class ProductGate
{
    public const string Refusal = "Your account can't use this product. Ask an administrator for a role in it.";

    /// <summary>The application at an address such as /apps/karsh_crm/leads, or null.</summary>
    public static ProductApp? Find(IEnumerable<ProductApp> all, string path) =>
        all.FirstOrDefault(a => path.StartsWith(a.Address, StringComparison.OrdinalIgnoreCase) && (path.Length == a.Address.Length || path[a.Address.Length] == '/'));

    /// <param name="user">Who is signed in, or null for a visitor.</param>
    public static async Task<Door> Check(ProductApp app, Site? site, User? user)
    {
        if (site is not { Config.Installed: true } || !await site.On(app.Module)) return Door.Off; // the CMS answers "not found"
        if (app.Public) return Door.Open;
        return user == null ? Door.SignIn : user.Can("use " + app.Module) ? Door.Open : Door.Denied;
    }

    /// <summary>The sign-in page, which comes back to this address afterwards.</summary>
    public static string SignIn(string address) => "/user/login?back=" + Uri.EscapeDataString(address);
}

/// <summary>
/// The Blazor pages in KarshCMS.Shared/Pages. On the web an @page address wins over the CMS. The phone and desktop app
/// uses this list to do the same.
/// </summary>
public sealed class SitePages : ProductApp
{
    public static readonly SitePages One = new();
    public override string Module => "";
    public override string Title => "KarshCMS";
    public override string Address => "";
    public override bool Public => true;
    public override Type WebRoot => Pages;
    public override Type Pages => typeof(KarshCMS.Shared.Routes);
    public override string Icon => "_content/KarshCMS.Shared/favicon.png";
    public override string[] Styles => ["_content/KarshCMS.Shared/lib/bootstrap/dist/css/bootstrap.min.css", "_content/KarshCMS.Shared/app.css"];
    public override void Services(IServiceCollection services) { }

    private static readonly Regex[] Routes = [.. typeof(SitePages).Assembly.GetTypes().SelectMany(t => t.GetCustomAttributes<RouteAttribute>(false)).Select(r => Pattern(r.Template))];
    public static bool Has(string path) => Routes.Any(r => r.IsMatch("/" + path.Trim('/')));

    /// <summary>Turns an @page address such as /orders/{id:int} into a pattern.</summary>
    internal static Regex Pattern(string template)
    {
        var b = new StringBuilder("^");
        foreach (var part in template.Split('/', StringSplitOptions.RemoveEmptyEntries))
        {
            if (Regex.Match(part, @"^\{(\*{0,2})\w+(?::(\w+)[^?}]*)?(\??)\}$") is not { Success: true } m) { b.Append('/').Append(Regex.Escape(part)); continue; }
            if (m.Groups[1].Length > 0) { b.Append("(/.*)?"); continue; }
            var value = m.Groups[2].Value switch { "int" or "long" => @"-?\d+", "guid" => "[0-9a-f-]{32,36}", "bool" => "true|false", "decimal" or "double" or "float" => @"-?\d+(\.\d+)?", _ => "[^/]+" };
            b.Append(m.Groups[3].Length > 0 ? $"(/({value}))?" : $"/({value})");
        }
        return new(b.Length == 1 ? "^/$" : b.Append('$').ToString(), RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    }
}
