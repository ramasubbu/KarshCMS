using FarmTractor.Shared.Services;
using KarshCMS.Core.Products;
using KarshCMS.Core.Products.Sql;
using Microsoft.Extensions.DependencyInjection;

namespace FarmTractor.Cms;

/// <summary>KarshFarm (Farm Tractor) as a product of KarshCMS. Its tables start with the CMS prefix and farm_.</summary>
public sealed class FarmApp : ProductApp
{
    public static readonly FarmApp One = new();
    public override string Module => "farm_tractor";
    public override string Title => "Farm Tractor";
    public override Type WebRoot => typeof(FarmWeb);
    public override Type Pages => typeof(FarmPages);
    public override string Icon => "_content/FarmTractor.Shared/favicon.svg";
    public override string[] Styles => ["_content/FarmTractor.Shared/lib/bootstrap/dist/css/bootstrap.min.css", "https://cdn.jsdelivr.net/npm/bootstrap-icons@1.11.3/font/bootstrap-icons.min.css", "_content/FarmTractor.Shared/app.css"];

    public override async Task Start(IServiceProvider services, ProductAccount account)
    {
        await AppDatabase.Prepare(account.Site, "farm", ["land_parcels", "tractors", "bookings", "crop_advisories", "mandi_prices", "farm_tasks", "agri_news", "helplines", "disease_library", "soil_health", "soil_test_labs", "government_schemes", "loan_products", "insurance_crops", "spray_schedule", "farm_expenses", "app_settings"], () => services.GetRequiredService<DatabaseService>().CreateAsync());
        await services.GetRequiredService<AppStateService>().LoadInitialDataAsync();
    }

    public override void Services(IServiceCollection s)
    {
        s.AddScoped<DatabaseService>();
        s.AddScoped<LanguageService>();
        s.AddScoped<AppStateService>();
    }
}
