using KarshCMS.Core;
using KarshCMS.Core.Http;
using Microsoft.Extensions.Logging;

namespace KarshCMS.Services
{
    /// <summary>Runs the whole CMS from KarshCMS.Shared inside this app, with its own database on the device.</summary>
    public sealed class AppCms(ILogger<AppCms> log)
    {
        private LocalServer? _server;
        public event Action<string>? Downloaded;

        /// <summary>Starts the CMS and returns the address of the first page.</summary>
        public Task<string> StartAsync(string page) => Task.Run(() =>
        {
            if (_server == null)
            {
#if WINDOWS
                KarshCMS.Web.Services.SqlServerDriver.Register();
#endif
                var cms = new CmsHost(FileSystem.AppDataDirectory, null, log);
                var server = new LocalServer(cms.Handle, e => log.LogError(e, "A request failed"), Path.Combine(FileSystem.CacheDirectory, "karsh")) { Downloaded = f => Downloaded?.Invoke(f) };
                server.Start();
                _server = server;
                _ = cms.RunCron(CancellationToken.None);
            }
            return _server.Entry(page);
        });

        public Task EnsureAsync() => _server == null ? Task.CompletedTask : Task.Run(_server.Ensure);
    }
}
