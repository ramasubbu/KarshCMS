using KarshCMS.Services;
using KarshCMS.Shared.Services;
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
