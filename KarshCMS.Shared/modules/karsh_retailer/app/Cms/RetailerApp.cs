using KarshCMS.Core.Products;
using KarshCMS.Core.Products.Sql;
using KarshRetailer.Shared.Data;
using KarshRetailer.Shared.Data.Repositories;
using KarshRetailer.Shared.Data.Repositories.Impl;
using KarshRetailer.Shared.Services;
using Microsoft.Extensions.DependencyInjection;

namespace KarshRetailer.Cms;

/// <summary>Karsh Retailer as a product of KarshCMS. Its tables start with the CMS prefix and kretl_.</summary>
public sealed class RetailerApp : ProductApp
{
    public static readonly RetailerApp One = new();
    public override string Module => "karsh_retailer";
    public override string Title => "Karsh Retailer";
    public override Type WebRoot => typeof(RetailerWeb);
    public override Type Pages => typeof(RetailerPages);
    public override string Icon => "_content/KarshRetailer.Shared/images/favicon.png";
    public override string[] Styles => ["https://fonts.googleapis.com/css2?family=Inter:wght@300;400;500;600;700;800&family=JetBrains+Mono:wght@400;500;600&display=swap", "https://cdn.jsdelivr.net/npm/@mdi/font@7.4.47/css/materialdesignicons.min.css", "_content/KarshRetailer.Shared/app.css"];
    public override string[] Scripts => ["https://cdn.jsdelivr.net/npm/chart.js@4.4.4/dist/chart.umd.min.js", "https://cdn.jsdelivr.net/npm/html2canvas@1.4.1/dist/html2canvas.min.js", "https://cdn.jsdelivr.net/npm/jspdf@2.5.2/dist/jspdf.umd.min.js", "https://cdn.jsdelivr.net/npm/jspdf-autotable@3.8.3/dist/jspdf.plugin.autotable.min.js", "https://cdnjs.cloudflare.com/ajax/libs/pdf.js/3.11.174/pdf.min.js", "_content/KarshRetailer.Shared/js/chart-interop.js", "_content/KarshRetailer.Shared/js/pdf-export.js", "_content/KarshRetailer.Shared/js/print-interop.js", "_content/KarshRetailer.Shared/js/ocr-interop.js"];

    public override Task Start(IServiceProvider services, ProductAccount account) => AppDatabase.Prepare(account.Site, "kretl",
        ["categories", "products", "stock_transactions", "customers", "bills", "bill_items", "customer_payments", "bill_templates", "app_settings"], () => services.GetRequiredService<DatabaseInitializer>().InitializeAsync());

    public override void Services(IServiceCollection s)
    {
        s.AddScoped<IDbConnectionFactory>(p => new MySqlConnectionFactory(p.GetRequiredService<ProductAccount>().Database("kretl")));
        s.AddScoped<DatabaseInitializer>();
        s.AddScoped<ICategoryRepository, CategoryRepository>(); s.AddScoped<IProductRepository, ProductRepository>(); s.AddScoped<ICustomerRepository, CustomerRepository>();
        s.AddScoped<IBillRepository, BillRepository>(); s.AddScoped<ICustomerPaymentRepository, CustomerPaymentRepository>(); s.AddScoped<IStockTransactionRepository, StockTransactionRepository>();
        s.AddScoped<IBillTemplateRepository, BillTemplateRepository>(); s.AddScoped<IDashboardRepository, DashboardRepository>(); s.AddScoped<IAppSettingRepository, AppSettingRepository>();
        s.AddScoped<ICategoryService, CategoryService>(); s.AddScoped<IProductService, ProductService>(); s.AddScoped<ICustomerService, CustomerService>(); s.AddScoped<IBillingService, BillingService>();
        s.AddScoped<IPaymentService, PaymentService>(); s.AddScoped<IInventoryService, InventoryService>(); s.AddScoped<IDashboardService, DashboardService>(); s.AddScoped<IBillTemplateService, BillTemplateService>();
        s.AddScoped<IAppSettingService, AppSettingService>(); s.AddScoped<IAuthService, AuthService>(); s.AddScoped<IOcrAiImportService, OcrAiImportService>(); s.AddScoped<ISyncService, SyncService>(); s.AddScoped<JsInteropService>();
    }
}
