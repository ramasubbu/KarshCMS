using System.Text.Json;
using KarshCMS.Services;

namespace KarshCMS
{
    /// <summary>
    /// The window of the app on Windows, Android, iOS and Mac. The CMS runs inside the app, so it opens straight away and never
    /// asks for an address. An app that is built for one site (KarshCMS.Shared/sites/{name}) shows that site on the server instead.
    /// </summary>
    public partial class MainPage : ContentPage
    {
        private readonly AppCms _cms;
        private string _start = "/";
        private string _server = "";
        private Uri? _site;
        private bool _started, _retried;
        private DateTime _lastDownload;
        private Task _intro = Task.CompletedTask;

        public MainPage(AppCms cms, NativeProductExit exit)
        {
            InitializeComponent();
            _cms = cms;
            _cms.Opened += (app, path) => MainThread.BeginInvokeOnMainThread(async () =>
            {
                if (Navigation.ModalStack.Count == 0) await Navigation.PushModalAsync(new ProductPage(app, path, async () => { await CloseProductAsync(); if (web.CanGoBack) web.GoBack(); }));
            });
            exit.Left += async path => { await CloseProductAsync(); if (_server == "") web.Source = new UrlWebViewSource { Url = await _cms.StartAsync(path) }; };
            _cms.Downloaded += f => { _lastDownload = DateTime.UtcNow; MainThread.BeginInvokeOnMainThread(async () => await DeliverAsync(f)); };
            Loaded += async (_, _) =>
            {
                if (_started) return;
                _started = true;
                await ReadSettingsAsync();
                _intro = PlaySplashAsync();
                if (Window != null) Window.Resumed += async (_, _) => { try { await _cms.EnsureAsync(); } catch (IOException) { ShowProblem("The app couldn't restart. Close it and open it again."); } };
                await OpenAsync();
            };
        }

        private async Task ReadSettingsAsync()
        {
            try
            {
                using var file = await FileSystem.OpenAppPackageFileAsync("karsh.json");
                using var doc = await JsonDocument.ParseAsync(file);
                string Get(string k) => doc.RootElement.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : "";
                _server = Get("server").Trim().TrimEnd('/');
                // "live" is the address for the stores; "server" is the one for trying it out.
#if !DEBUG
                if (Get("live") != "") _server = Get("live").Trim().TrimEnd('/');
#endif
                if (Color.TryParse(Get("color"), out var color)) { splash.BackgroundColor = busy.Color = retry.BackgroundColor = color; }
                if (Get("start") != "") _start = Get("start");
                // Without a server the CMS runs in the app: a site's own app opens that site, the general app lets people choose once.
                if (_server == "") _start = Get("site") != "" ? "/sites/open/" + Get("site") : _start == "/" ? "/sites?first=1" : _start;
                if (Get("name") != "") { title.Text = Get("name"); if (Window != null) Window.Title = Get("name"); }
            }
            catch (Exception e) when (e is IOException or JsonException) { /* no settings: run the built-in site */ }
        }

        private async Task CloseProductAsync() { if (Navigation.ModalStack.Count > 0) await Navigation.PopModalAsync(); }

        private async Task OpenAsync()
        {
            failed.IsVisible = false;
            busy.IsRunning = true;
            try
            {
                var address = _server == "" ? await _cms.StartAsync(_start) : new Uri(new Uri(_server), _start).ToString();
                _site = new Uri(address);
                web.IsVisible = true;
                web.Source = new UrlWebViewSource { Url = address };
            }
            catch (Exception e) { ShowProblem("The app couldn't start. " + e.Message); }
        }

        /// <summary>Draws the K stroke by stroke, then drops in the gold dot, which beats until the first page is ready.</summary>
        private async Task PlaySplashAsync()
        {
            Task Draw(Microsoft.Maui.Controls.Shapes.Path p, string name)
            {
                var done = new TaskCompletionSource();
                p.Opacity = 1;
                new Animation(v => p.StrokeDashOffset = v, 12, 0, Easing.CubicOut).Commit(this, name, 16, 320, finished: (_, _) => done.TrySetResult());
                return done.Task;
            }
            await Draw(stem, "stem");
            await Draw(arm, "arm");
            await Draw(leg, "leg");
            await Task.WhenAll(dot.ScaleToAsync(1, 260, Easing.SpringOut), title.FadeToAsync(1, 260));
            new Animation { { 0, 0.5, new Animation(v => dot.Scale = v, 1, 1.25) }, { 0.5, 1, new Animation(v => dot.Scale = v, 1.25, 1) } }.Commit(this, "beat", 16, 900, Easing.SinInOut, repeat: () => splash.IsVisible);
        }

        private async Task HideSplashAsync()
        {
            if (!splash.IsVisible) return;
            await _intro;
            await splash.FadeToAsync(0, 250);
            splash.IsVisible = false;
        }

        private void ShowProblem(string text)
        {
            splash.IsVisible = false;
            web.IsVisible = false;
            busy.IsRunning = false;
            problem.Text = text;
            failed.IsVisible = true;
        }

        private async void OnRetry(object? sender, EventArgs e)
        {
            _retried = false;
            try { await _cms.EnsureAsync(); } catch (IOException) { /* OpenAsync reports it */ }
            await OpenAsync();
        }

        /// <summary>Links to other sites, phone numbers and email open in the right app instead of inside this one.</summary>
        private async void OnNavigating(object? sender, WebNavigatingEventArgs e)
        {
            if (_site == null || !Uri.TryCreate(e.Url, UriKind.Absolute, out var to)) return;
            if (to.Scheme is "about" or "data" or "blob" || to.Host == _site.Host || to.Host.EndsWith(".razorpay.com") || to.Host == "razorpay.com") return;
            if (to.Scheme is not ("http" or "https" or "tel" or "mailto" or "upi")) return;
            e.Cancel = true;
            try { await Launcher.Default.OpenAsync(to); }
            catch (Exception) { await DisplayAlertAsync("Can't open this link", "No app on this device can open it.", "OK"); }
        }

        private async void OnNavigated(object? sender, WebNavigatedEventArgs e)
        {
            busy.IsRunning = false;
            if (e.Result == WebNavigationResult.Success) { _retried = false; await HideSplashAsync(); return; }
            if (e.Result is not (WebNavigationResult.Failure or WebNavigationResult.Timeout)) return;
            // A download ends the navigation without a new page. That isn't a failure.
            await Task.Delay(500);
            if (DateTime.UtcNow - _lastDownload < TimeSpan.FromSeconds(5)) return;
            if (_server == "" && !_retried)
            {
                _retried = true;
                try { await _cms.EnsureAsync(); await OpenAsync(); return; } catch (IOException) { /* shown below */ }
            }
            ShowProblem(_server == "" ? "This page couldn't be opened." : "The site couldn't be reached. Check your connection.");
        }

        /// <summary>Computers keep a download in the Downloads folder. Phones offer to save or share it.</summary>
        private async Task DeliverAsync(string file)
        {
            try
            {
                if (DeviceInfo.Platform != DevicePlatform.WinUI) { await Share.Default.RequestAsync(new ShareFileRequest { Title = Path.GetFileName(file), File = new ShareFile(file) }); return; }
                var folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads"); Directory.CreateDirectory(folder);
                var to = Path.Combine(folder, Path.GetFileName(file));
                for (var i = 2; File.Exists(to); i++) to = Path.Combine(folder, $"{Path.GetFileNameWithoutExtension(file)} ({i}){Path.GetExtension(file)}");
                File.Copy(file, to);
                await DisplayAlertAsync("Download finished", $"{Path.GetFileName(to)} is in your Downloads folder.", "OK");
            }
            catch (Exception e) { await DisplayAlertAsync("Download failed", e.Message, "OK"); }
        }

        protected override bool OnBackButtonPressed()
        {
            if (!web.IsVisible || !web.CanGoBack) return base.OnBackButtonPressed();
            web.GoBack();
            return true;
        }
    }
}
