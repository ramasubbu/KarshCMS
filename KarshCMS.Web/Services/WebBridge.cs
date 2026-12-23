using KarshCMS.Core;
using KarshCMS.Core.Engine;
using Cms = KarshCMS.Core.Http;

namespace KarshCMS.Web.Services;

/// <summary>Hands ASP.NET Core requests to the CMS and its answers back.</summary>
public static class WebBridge
{
    [System.Diagnostics.DebuggerDisableUserUnhandledExceptions]
    public static async Task Handle(HttpContext h, CmsHost cms)
    {
        var c = Read(h);
        c.Response.Open = () => { Head(h, c.Response); return Task.FromResult(h.Response.Body); };
        await cms.Handle(c);
        if (!c.Response.HasStarted && !h.Response.HasStarted) Head(h, c.Response);
    }

    /// <summary>The request in the CMS's own form.</summary>
    public static Cms.HttpContext Read(HttpContext h)
    {
        var c = new Cms.HttpContext { Ip = h.Connection.RemoteIpAddress?.ToString() ?? "", RequestAborted = h.RequestAborted, IsWebSocket = h.WebSockets.IsWebSocketRequest, AcceptWebSocket = () => h.WebSockets.AcceptWebSocketAsync() };
        var q = c.Request; q.Method = h.Request.Method; q.Scheme = h.Request.Scheme; q.Path = h.Request.Path.Value ?? "/"; q.QueryString = h.Request.QueryString.Value ?? ""; q.Host = new Cms.HostName(h.Request.Host.Value ?? ""); q.Body = h.Request.Body;
        foreach (var (k, v) in h.Request.Headers) q.Headers[k] = new Cms.StringValues(v.Select(x => x ?? "").ToArray());
        q.ReadForm = () => Form(h.Request);
        return c;
    }

    private static void Head(HttpContext h, Cms.HttpResponse r)
    {
        h.Response.StatusCode = r.StatusCode;
        foreach (var (k, v) in r.Headers) h.Response.Headers[k] = v.ToArray();
    }

    private static Cms.FormCollection Form(HttpRequest req)
    {
        var to = new Cms.FormCollection();
        try
        {
            var from = req.Form;
            foreach (var (k, v) in from) to[k] = new Cms.StringValues(v.Select(x => x ?? "").ToArray());
            foreach (var f in from.Files) to.Files.Add(new Cms.UploadedFile(f.Name, f.FileName, f.ContentType ?? "application/octet-stream", f.Length, f.OpenReadStream));
        }
        catch (Exception e) when (e is BadHttpRequestException or InvalidDataException or IOException) { throw new UserError("The upload was too large or was cut off."); }
        return to;
    }
}

/// <summary>Runs the CMS's background work while the site is up.</summary>
public sealed class CronRunner(CmsHost cms) : BackgroundService
{
    protected override Task ExecuteAsync(CancellationToken stop) => cms.RunCron(stop);
}
