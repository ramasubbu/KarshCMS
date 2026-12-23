using KarshCMS.Core.Products;
using Microsoft.Extensions.DependencyInjection;
using KarshErp.Shared.Services;

namespace KarshErp.Cms;

/// <summary>Karsh ERP as a product of KarshCMS.</summary>
public sealed class ErpApp : ProductApp
{
    public override string Module => "karsh_erp";
    public override string Title => "Karsh ERP";
    public override Type WebRoot => typeof(ErpWeb);
    public override Type Pages => typeof(KarshErp.Shared.Routes);
    public override string Icon => "_content/KarshErp.Shared/favicon.svg";
    public override string[] Styles => ["_content/KarshErp.Shared/lib/bootstrap/dist/css/bootstrap.min.css", "_content/KarshErp.Shared/app.css"];

    public override void Services(IServiceCollection services)
    {
        services.AddScoped<IErpWorkspaceStore, ErpCmsStore>();
        services.AddScoped<IErpAccountFlow, ErpCmsAccount>();
        services.AddScoped<ErpWorkspace>();
        services.AddScoped<ToastService>();
    }
}
