using KarshCMS.Core.Products;
using KarshCMS.Core.Products.Sql;
using Microsoft.Extensions.DependencyInjection;
using KarshResto.Shared.Data;
using KarshResto.Shared.Services;

namespace KarshResto.Cms;

/// <summary>Karsh Resto as a product of KarshCMS. Its tables start with the CMS prefix and krest_.</summary>
public sealed class RestoApp : ProductApp
{
    public static readonly RestoApp One = new();
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(30) };
    public override string Module => "karsh_resto";
    public override string Title => "Karsh Resto";
    public override bool Public => true;
    public override Type WebRoot => typeof(RestoWeb);
    public override Type Pages => typeof(RestoPages);
    public override string Icon => "_content/KarshResto.Shared/favicon.svg";
    public override string[] Styles => ["_content/KarshResto.Shared/lib/bootstrap/dist/css/bootstrap.min.css", "_content/KarshResto.Shared/app.css", "https://fonts.googleapis.com/css2?family=Poppins:wght@300;400;500;600;700&family=Roboto:wght@300;400;500;700&family=Satisfy&display=swap"];
    public override string[] Scripts => ["_content/KarshResto.Shared/report-utils.js", "_content/KarshResto.Shared/razorpay-checkout.js"];

    public override async Task Start(IServiceProvider services, ProductAccount account)
    {
        await AppDatabase.Prepare(account.Site, "krest", ["employees", "roles", "employee_roles", "restaurant_tables", "menu_categories", "products", "discount_offers", "attendance_records", "salary_payments", "orders", "order_items", "order_status_history", "parcel_options", "table_reservations", "app_config", "print_templates"], () => services.GetRequiredService<KarshRestoDataService>().InitializeAsync());
        if (account.SignedIn && await services.GetRequiredService<KarshRestoDataService>().SignedInEmployeeAsync() is { } employee) services.GetRequiredService<UserSession>().SignIn(employee);
    }

    public override void Services(IServiceCollection s)
    {
        s.AddScoped<UserSession>();
        s.AddScoped<UpiQrCodeService>();
        s.AddScoped<UpiGatewayService>();
        s.AddScoped<KarshRestoDataService>();
        s.AddScoped(p => new RazorpayPaymentService(Http, p.GetRequiredService<ProductAccount>().Configuration("krest"), p.GetRequiredService<KarshRestoDataService>(), p.GetRequiredService<ProductAccount>()));
        s.AddScoped<ToastService>();
        s.AddScoped<MenuParserService>();
        s.AddTransient<PaymentPollingService>();
    }
}
