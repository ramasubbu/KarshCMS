using KarshCMS.Core.Products;
using Microsoft.Extensions.DependencyInjection;

namespace RamPortfolio.Cms;

/// <summary>Portfolio as a product of KarshCMS.</summary>
public sealed class PortfolioApp : ProductApp
{
    public static readonly PortfolioApp One = new();
    public override string Module => "portfolio";
    public override string Title => "Portfolio";
    public override bool Public => true;
    public override Type WebRoot => typeof(PortfolioWeb);
    public override Type Pages => typeof(PortfolioPages);
    public override string Icon => "_content/RamPortfolio/favicon.png";
    public override string[] Styles => ["_content/RamPortfolio/lib/bootstrap/dist/css/bootstrap.min.css", "_content/RamPortfolio/app.css"];
    public override string[] Scripts => [];

    public override Task Start(IServiceProvider services, ProductAccount account) => Task.CompletedTask;

    public override void Services(IServiceCollection s)
    {
    }
}
