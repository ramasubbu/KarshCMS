using System.IO.Compression;
using KarshCMS.Core;
using KarshCMS.Shared.Services;
using KarshCMS.Web.Components;
using KarshCMS.Web.Services;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.ResponseCompression;

// The web host. All pages, modules and themes are in KarshCMS.Shared, which the phone and desktop app runs too.
var builder = WebApplication.CreateBuilder(args);
var root = builder.Environment.ContentRootPath;
SqlServerDriver.Register();

builder.Services.AddRazorComponents().AddInteractiveServerComponents();
builder.Services.AddSingleton<IFormFactor, FormFactor>();
builder.Services.AddSingleton(sp => new CmsHost(root, Path.Combine(root, "..", "KarshCMS.Shared"), sp.GetRequiredService<ILogger<CmsHost>>()));
builder.Services.AddHostedService<CronRunner>();
builder.Services.AddProductHost(); // the complete applications in KarshCMS.Shared/modules/apps
builder.Services.AddResponseCompression(o => { o.Providers.Add<BrotliCompressionProvider>(); o.Providers.Add<GzipCompressionProvider>(); });
builder.Services.Configure<BrotliCompressionProviderOptions>(o => o.Level = CompressionLevel.Fastest);
builder.Services.Configure<ForwardedHeadersOptions>(o => o.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto);
builder.Services.Configure<Microsoft.AspNetCore.Http.Features.FormOptions>(o => { o.MultipartBodyLengthLimit = 300_000_000; o.ValueCountLimit = 20_000; });
builder.WebHost.ConfigureKestrel(o => o.Limits.MaxRequestBodySize = 300_000_000);

var app = builder.Build();
app.UseForwardedHeaders();
if (!app.Environment.IsDevelopment()) { app.UseHsts(); app.UseHttpsRedirection(); }
app.UseResponseCompression();
app.UseWebSockets();
var cms = app.Services.GetRequiredService<CmsHost>();
app.UseProducts(cms);
app.UseRouting();
app.UseAntiforgery();
app.MapStaticAssets();

// Blazor pages you add keep working: an @page route wins over the CMS.
app.MapRazorComponents<App>().AddInteractiveServerRenderMode().AddAdditionalAssemblies(typeof(KarshCMS.Shared._Imports).Assembly);

app.Map("{**path}", (HttpContext h) => WebBridge.Handle(h, cms)).DisableAntiforgery();
app.Run();
