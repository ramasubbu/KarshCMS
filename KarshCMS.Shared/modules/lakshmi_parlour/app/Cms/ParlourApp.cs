using KarshCMS.Core.Products;
using KarshCMS.Core.Products.Sql;
using Microsoft.Extensions.DependencyInjection;
using LakshmiBeautyParlour.Shared.Services;

namespace LakshmiBeautyParlour.Cms;

/// <summary>Lakshmi Beauty Parlour as a product of KarshCMS. Its tables start with the CMS prefix and lbp_.</summary>
public sealed class ParlourApp : ProductApp
{
    public static readonly ParlourApp One = new();
    public override string Module => "lakshmi_parlour";
    public override string Title => "Lakshmi Beauty Parlour";
    public override bool Public => true;
    public override Type WebRoot => typeof(ParlourWeb);
    public override Type Pages => typeof(ParlourPages);
    public override string Icon => "_content/LakshmiBeautyParlour.Shared/bridal-favicon.svg";
    public override string[] Styles => ["_content/LakshmiBeautyParlour.Shared/lib/bootstrap/dist/css/bootstrap.min.css", "_content/LakshmiBeautyParlour.Shared/app.css", "_content/LakshmiBeautyParlour.Shared/parlour.css"];
    public override string[] Scripts => ["_content/LakshmiBeautyParlour.Shared/studio-html-editor.js"];

    public override async Task Start(IServiceProvider services, ProductAccount account)
    {
        await AppDatabase.Prepare(account.Site, "lbp", [], () => services.GetRequiredService<ParlourService>().CreateAsync());
    }

    public override void Services(IServiceCollection s)
    {
        s.AddScoped<AdminSessionStore>();
        s.AddScoped<ParlourService>();
        s.AddScoped<IParlourService>(p => p.GetRequiredService<ParlourService>());
        s.AddScoped<SiteBrandState>();
    }
}
