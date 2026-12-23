using KarshCMS.Core.Products;
using Microsoft.Extensions.DependencyInjection;
using KarshCrm.Shared.Services;

namespace KarshCrm.Cms;

/// <summary>Karsh CRM as a product of KarshCMS.</summary>
public sealed class CrmApp : ProductApp
{
    public override string Module => "karsh_crm";
    public override string Title => "Karsh CRM";
    public override Type WebRoot => typeof(CrmWeb);
    public override Type Pages => typeof(KarshCrm.Shared.Routes);
    public override string Icon => "_content/KarshCrm.Shared/favicon.svg";
    public override string[] Styles => ["_content/KarshCrm.Shared/lib/bootstrap/dist/css/bootstrap.min.css", "_content/KarshCrm.Shared/app.css"];

    public override void Services(IServiceCollection services)
    {
        services.AddScoped<ICrmWorkspaceStore, CrmCmsStore>();
        services.AddScoped<ICrmAccountFlow, CrmCmsAccount>();
        services.AddScoped<CrmWorkspace>();
    }
}
