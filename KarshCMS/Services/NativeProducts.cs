using System.Security.Claims;
using KarshCMS.Core.Products;
using KarshCMS.Core.Engine;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.Components.WebView.Maui;

namespace KarshCMS.Services
{
    /// <summary>The person signed in to the CMS inside this app is also signed in to every product. Visitors can open the public ones, as on the web.</summary>
    public sealed class NativeSignIn : AuthenticationStateProvider
    {
        private ClaimsPrincipal _who = new(new ClaimsIdentity());
        public void Set(Site? site, User? user) { _who = site == null ? new(new ClaimsIdentity()) : user == null ? ProductSession.Visitor(site) : ProductSession.Principal(site, user); NotifyAuthenticationStateChanged(GetAuthenticationStateAsync()); }
        public override Task<AuthenticationState> GetAuthenticationStateAsync() => Task.FromResult(new AuthenticationState(_who));
    }

    public sealed class NativeProductExit : IProductExit
    {
        public event Action<string>? Left;
        public void Go(string path) => MainThread.BeginInvokeOnMainThread(() => Left?.Invoke(path));
    }

    /// <summary>On phones and Mac a page can't save a file by itself, so the app does it.</summary>
    public sealed class NativeFiles(AppCms cms) : IProductFiles { public Task Keep(string name, byte[] data) => cms.KeepAsync(name, data); }

    /// <summary>The window of one product: its own pages, with a way back to the CMS.</summary>
    public sealed class ProductPage : ContentPage
    {
        private readonly Action _back;
        /// <summary>The Back button of a phone does the same as the button at the top.</summary>
        protected override bool OnBackButtonPressed() { _back(); return true; }

        public ProductPage(ProductApp app, string path, Action back)
        {
            _back = back;
            Title = app.Title; var green = Color.FromArgb("#0b6e4f");
            var close = new Button { Text = "‹ KarshCMS", BackgroundColor = Colors.Transparent, TextColor = Colors.White, Padding = new Thickness(12, 4), MinimumHeightRequest = 44 }; close.Clicked += (_, _) => back();
            var name = new Label { Text = app.Title, TextColor = Colors.White, FontAttributes = FontAttributes.Bold, VerticalOptions = LayoutOptions.Center };
            var bar = new HorizontalStackLayout { BackgroundColor = green, Spacing = 8, Children = { close, name } };
            var web = new BlazorWebView { HostPage = "wwwroot/product.html", StartPath = "/" + path.TrimStart('/') };
            web.RootComponents.Add(new RootComponent { Selector = "#app", ComponentType = typeof(ProductWindow), Parameters = new Dictionary<string, object?> { ["Product"] = app } });
            web.RootComponents.Add(new RootComponent { Selector = "head::after", ComponentType = typeof(Microsoft.AspNetCore.Components.Web.HeadOutlet) });
            var grid = new Grid { RowDefinitions = { new RowDefinition(GridLength.Auto), new RowDefinition(GridLength.Star) } }; grid.Add(bar, 0, 0); grid.Add(web, 0, 1); Content = grid;
        }
    }
}
