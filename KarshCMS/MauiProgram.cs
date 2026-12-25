using KarshCMS.Apps;
using KarshCMS.Core.Products;
using KarshCMS.Services;
using KarshCMS.Shared.Services;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.Logging;

namespace KarshCMS
{
    public static class MauiProgram
    {
        public static MauiApp CreateMauiApp()
        {
            var builder = MauiApp.CreateBuilder();
            builder
                .UseMauiApp<App>()
                .ConfigureFonts(fonts =>
                {
                    fonts.AddFont("OpenSans-Regular.ttf", "OpenSansRegular");
                });

            // Add device-specific services used by the KarshCMS.Shared project
            builder.Services.AddSingleton<IFormFactor, FormFactor>();
            builder.Services.AddSingleton<AppCms>();
            builder.Services.AddSingleton<MainPage>();

            // The complete applications in KarshCMS.Shared/modules/apps, signed in with the same account.
            builder.Services.AddSingleton(s => s.GetRequiredService<AppCms>().Host);
            builder.Services.AddSingleton<NativeSignIn>();
            builder.Services.AddSingleton<AuthenticationStateProvider>(s => s.GetRequiredService<NativeSignIn>());
            builder.Services.AddSingleton<NativeProductExit>();
            builder.Services.AddSingleton<IProductExit>(s => s.GetRequiredService<NativeProductExit>());
            if (DeviceInfo.Platform != DevicePlatform.WinUI) builder.Services.AddSingleton<IProductFiles, NativeFiles>();
            builder.Services.AddAuthorizationCore();
            builder.Services.AddProducts(ProductList.All);

            builder.Services.AddMauiBlazorWebView();

#if DEBUG
            builder.Services.AddBlazorWebViewDeveloperTools();
            builder.Logging.AddDebug();
#endif

#if ANDROID
            Microsoft.Maui.Handlers.WebViewHandler.Mapper.AppendToMapping("KarshMeetings", (handler, _) =>
                handler.PlatformView.SetWebChromeClient(new Platforms.Android.KarshChromeClient(handler)));
#endif

            return builder.Build();
        }
    }
}
