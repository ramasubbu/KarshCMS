using System.Security.Claims;
using KarshCMS.Core.Products;
using KarshCMS.Core.Engine;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.Components.WebView.Maui;

namespace KarshCMS.Services
{
    /// <summary>The person signed in to the CMS inside this app is also signed in to every product.</summary>
    public sealed class NativeSignIn : AuthenticationStateProvider
    {
        private ClaimsPrincipal _who = new(new ClaimsIdentity());
        public void Set(Site site, User user) { _who = ProductSession.Principal(site, user); NotifyAuthenticationStateChanged(GetAuthenticationStateAsync()); }
        public override Task<AuthenticationState> GetAuthenticationStateAsync() => Task.FromResult(new AuthenticationState(_who));
    }

    public sealed class NativeProductExit : IProductExit
    {
        public event Action<string>? Left;
        public void Go(string path) => MainThread.BeginInvokeOnMainThread(() => Left?.Invoke(path));
    }

    /// <summary>The window of one product: its own pages, with a way back to the CMS.</summary>
    public sealed class ProductPage : ContentPage
    {
        public ProductPage(ProductApp app, string path, Action back)
        {
            Title = app.Title; var green = Color.FromArgb("#0b6e4f");
            var close = new Button { Text = "‹ KarshCMS", BackgroundColor = Colors.Transparent, TextColor = Colors.White, Padding = new Thickness(12, 4), MinimumHeightRequest = 44 }; close.Clicked += (_, _) => back();
            var name = new Label { Text = app.Title, TextColor = Colors.White, FontAttributes = FontAttributes.Bold, VerticalOptions = LayoutOptions.Center };
            var bar = new HorizontalStackLayout { BackgroundColor = green, Spacing = 8, Children = { close, name } };
            var web = new BlazorWebView { HostPage = "wwwroot/product.html", StartPath = "/" + path.TrimStart('/') };
            web.RootComponents.Add(new RootComponent { Selector = "#app", ComponentType = typeof(Components.NativeProduct), Parameters = new Dictionary<string, object?> { ["Product"] = app } });
            web.RootComponents.Add(new RootComponent { Selector = "head::after", ComponentType = typeof(Microsoft.AspNetCore.Components.Web.HeadOutlet) });
            var grid = new Grid { RowDefinitions = { new RowDefinition(GridLength.Auto), new RowDefinition(GridLength.Star) } }; grid.Add(bar, 0, 0); grid.Add(web, 0, 1); Content = grid;
        }
    }
}
