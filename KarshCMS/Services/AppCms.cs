using KarshCMS.Apps;
using KarshCMS.Core;
using KarshCMS.Core.Http;
using KarshCMS.Core.Products;
using Microsoft.Extensions.Logging;

namespace KarshCMS.Services
{
    /// <summary>Runs the whole CMS from KarshCMS.Shared inside this app, with its own database on the device.</summary>
    public sealed class AppCms(ILogger<AppCms> log, NativeSignIn signIn)
    {
        private LocalServer? _server;
        private CmsHost? _cms;
        public CmsHost Host => _cms ?? throw new InvalidOperationException("The CMS hasn't started yet.");
        public event Action<string>? Downloaded;
        /// <summary>A product's own application was opened: which one, and at which of its pages.</summary>
        public event Action<ProductApp, string>? Opened;

        /// <summary>Applications and Blazor pages open in their own window. Everything else is a CMS page. Who may open what is decided in KarshCMS.Shared, as on the web.</summary>
        private async Task Handle(CmsHost cms, HttpContext h)
        {
            var path = h.Request.Path; var product = SitePages.Has(path) ? SitePages.One : ProductGate.Find(ProductList.All, path);
            if (product == null) { await cms.Handle(h); return; }
            var site = cms.Sites.Resolve(h.Request); var user = (await cms.Who(h))?.User;
            switch (product == SitePages.One ? Door.Open : await ProductGate.Check(product, site, user))
            {
                case Door.Off: await cms.Handle(h); return;
                case Door.SignIn: h.Response.Redirect(ProductGate.SignIn(path + h.Request.QueryString)); return;
                case Door.Denied: h.Response.StatusCode = 403; await h.Response.WriteAsync(ProductGate.Refusal); return;
            }
            signIn.Set(site, user);
            h.Response.ContentType = "text/html; charset=utf-8";
            await h.Response.WriteAsync($"<!DOCTYPE html><meta name=\"viewport\" content=\"width=device-width\"><title>{product.Title}</title><body style=\"font:16px/1.5 system-ui;display:grid;place-items:center;min-height:90vh\"><a href=\"/\">{product.Title} is open. Go to KarshCMS</a>");
            Opened?.Invoke(product, path[product.Address.Length..] + h.Request.QueryString);
        }

        /// <summary>Keeps a file that a page of an application made, and offers to save or share it like any other download.</summary>
        public async Task KeepAsync(string name, byte[] data)
        {
            var folder = Path.Combine(FileSystem.CacheDirectory, "karsh", "downloads"); Directory.CreateDirectory(folder);
            var file = Path.Combine(folder, name); await File.WriteAllBytesAsync(file, data); Downloaded?.Invoke(file);
        }

        /// <summary>Starts the CMS and returns the address of the first page.</summary>
        public Task<string> StartAsync(string page) => Task.Run(() =>
        {
            if (_server == null)
            {
#if WINDOWS
                KarshCMS.Web.Services.SqlServerDriver.Register();
#endif
                var cms = _cms ??= new CmsHost(FileSystem.AppDataDirectory, null, log);
                cms.Sites.OnDevice = true;
                var server = new LocalServer(h => Handle(cms, h), e => log.LogError(e, "A request failed"), Path.Combine(FileSystem.CacheDirectory, "karsh")) { Downloaded = f => Downloaded?.Invoke(f) };
                server.Start();
                _server = server;
                _ = cms.RunCron(CancellationToken.None);
            }
            return _server.Entry(page);
        });

        public Task EnsureAsync() => _server == null ? Task.CompletedTask : Task.Run(_server.Ensure);
    }
}
