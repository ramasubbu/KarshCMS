using System.Collections;
using System.Net.WebSockets;

namespace KarshCMS.Core.Http;

// The request and response every page works with. The web project fills them from ASP.NET Core and the phone and desktop app
// from its built-in server, so all pages live in this one project and run the same everywhere.

/// <summary>One name can hold several values, such as ticked boxes in a form.</summary>
public sealed class StringValues(params string[] items) : IEnumerable<string>
{
    public static readonly StringValues Empty = new();
    public int Count => items.Length;
    public string[] ToArray() => items;
    public IEnumerator<string> GetEnumerator() => ((IEnumerable<string>)items).GetEnumerator();
    IEnumerator IEnumerable.GetEnumerator() => items.GetEnumerator();
    public override string ToString() => items.Length == 0 ? "" : string.Join(",", items);
    public override bool Equals(object? o) => o is StringValues v && v.ToString() == ToString() || o is string s && s == ToString();
    public override int GetHashCode() => ToString().GetHashCode();
    public static implicit operator StringValues(string? s) => s == null ? Empty : new(s);
    public static bool operator ==(StringValues a, string b) => a.ToString() == b;
    public static bool operator !=(StringValues a, string b) => a.ToString() != b;
}

/// <summary>Named values that never fail on a missing name.</summary>
public class ValueMap : IEnumerable<KeyValuePair<string, StringValues>>
{
    private readonly Dictionary<string, StringValues> _d = new(StringComparer.OrdinalIgnoreCase);
    public StringValues this[string key] { get => _d.TryGetValue(key, out var v) ? v : StringValues.Empty; set => _d[key] = value; }
    public bool ContainsKey(string key) => _d.ContainsKey(key);
    public bool Remove(string key) => _d.Remove(key);
    public List<string> Keys => _d.Keys.ToList();
    public void Append(string key, string value) => _d[key] = _d.TryGetValue(key, out var v) ? new StringValues([.. v.ToArray(), value]) : new StringValues(value);
    public IEnumerator<KeyValuePair<string, StringValues>> GetEnumerator() => _d.GetEnumerator();
    IEnumerator IEnumerable.GetEnumerator() => _d.GetEnumerator();
    /// <summary>Reads a=1&amp;b=2.</summary>
    public static T Parse<T>(string text, T into) where T : ValueMap
    {
        foreach (var part in text.TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            var i = part.IndexOf('='); into.Append(Decode(i < 0 ? part : part[..i]), i < 0 ? "" : Decode(part[(i + 1)..]));
        }
        return into;
    }
    private static string Decode(string s) => Uri.UnescapeDataString(s.Replace('+', ' '));
}

public sealed class Headers : ValueMap
{
    public StringValues Authorization => this["Authorization"];
    public StringValues AcceptLanguage => this["Accept-Language"];
    public StringValues Origin => this["Origin"];
    public StringValues Referer => this["Referer"];
    public StringValues CacheControl { get => this["Cache-Control"]; set => this["Cache-Control"] = value; }
    public StringValues ContentDisposition { get => this["Content-Disposition"]; set => this["Content-Disposition"] = value; }
    public StringValues ContentSecurityPolicy { get => this["Content-Security-Policy"]; set => this["Content-Security-Policy"] = value; }
    public StringValues RetryAfter { get => this["Retry-After"]; set => this["Retry-After"] = value; }
    public StringValues XContentTypeOptions { get => this["X-Content-Type-Options"]; set => this["X-Content-Type-Options"] = value; }
    public StringValues XFrameOptions { get => this["X-Frame-Options"]; set => this["X-Frame-Options"] = value; }
}

public sealed class UploadedFile(string name, string fileName, string contentType, long length, Func<Stream> open)
{
    public string Name => name;
    public string FileName => fileName;
    public string ContentType => contentType;
    public long Length => length;
    public Stream OpenReadStream() => open();
    public async Task CopyToAsync(Stream to) { await using var s = open(); await s.CopyToAsync(to); }
}

public sealed class FileList : List<UploadedFile>
{
    public UploadedFile? this[string name] => this.FirstOrDefault(f => f.Name == name);
    public List<UploadedFile> GetFiles(string name) => this.Where(f => f.Name == name).ToList();
}

public sealed class FormCollection : ValueMap
{
    public static FormCollection Empty => new();
    public FileList Files { get; } = [];
}

public sealed class HostName(string value)
{
    public string Value => value;
    public string Host => Regex.Replace(value, @":\d+$", "");
    public override string ToString() => value;
}

public sealed class RequestCookies
{
    private readonly Dictionary<string, string> _d = [];
    public RequestCookies(string header)
    {
        foreach (var p in header.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            if (p.IndexOf('=') is var i and > 0) _d[p[..i]] = Uri.UnescapeDataString(p[(i + 1)..].Trim('"'));
    }
    public string? this[string key] => _d.GetValueOrDefault(key);
    public bool ContainsKey(string key) => _d.ContainsKey(key);
}

public sealed class HttpRequest
{
    public string Method = "GET", Scheme = "http", Path = "/", QueryString = "";
    public HostName Host = new("");
    /// <summary>Inside an app every site has the same address, so the chosen one is named here.</summary>
    public string Tenant = "";
    public Headers Headers = new();
    public Stream Body = Stream.Null;
    /// <summary>Reads the posted form, once, when a page first asks for it.</summary>
    public Func<FormCollection> ReadForm = () => FormCollection.Empty;
    private FormCollection? _form; private ValueMap? _query; private RequestCookies? _cookies;
    public bool IsHttps => Scheme == "https";
    public bool HasFormContentType => Headers["Content-Type"].ToString() is var t && (t.StartsWith("application/x-www-form-urlencoded", StringComparison.OrdinalIgnoreCase) || t.StartsWith("multipart/form-data", StringComparison.OrdinalIgnoreCase));
    public FormCollection Form => _form ??= ReadForm();
    public ValueMap Query => _query ??= ValueMap.Parse(QueryString, new ValueMap());
    public RequestCookies Cookies => _cookies ??= new(string.Join("; ", Headers["Cookie"].ToArray()));
}

public enum SameSiteMode { Lax, Strict }
public sealed class CookieOptions
{
    public bool HttpOnly, Secure, IsEssential;
    public SameSiteMode SameSite = SameSiteMode.Lax;
    public DateTimeOffset? Expires;
    public TimeSpan? MaxAge;
}

public sealed class ResponseCookies(HttpResponse res)
{
    private readonly Dictionary<string, string> _set = [];
    public void Append(string name, string value, CookieOptions? o = null)
    {
        o ??= new(); var s = $"{name}={Uri.EscapeDataString(value)}; Path=/; SameSite={o.SameSite}"; if (o.HttpOnly) s += "; HttpOnly"; if (o.Secure) s += "; Secure";
        if (o.Expires is { } e) s += "; Expires=" + e.UtcDateTime.ToString("R", CultureInfo.InvariantCulture); if (o.MaxAge is { } m) s += "; Max-Age=" + (long)m.TotalSeconds;
        _set[name] = s; res.Headers["Set-Cookie"] = new StringValues(_set.Values.ToArray());
    }
    public void Delete(string name) => Append(name, "", new CookieOptions { Expires = DateTimeOffset.UnixEpoch });
}

public sealed class HttpResponse
{
    public int StatusCode = 200;
    public Headers Headers { get; } = new();
    public ResponseCookies Cookies { get; }
    public bool HasStarted { get; private set; }
    /// <summary>Sends status and headers and returns where the body goes. Set by the host.</summary>
    public Func<Task<Stream>> Open = () => Task.FromResult(Stream.Null);
    private Stream? _body;
    public HttpResponse() => Cookies = new(this);

    public string ContentType { get => Headers["Content-Type"].ToString(); set => Headers["Content-Type"] = value; }
    public async Task<Stream> Start() { if (_body == null) { HasStarted = true; _body = await Open(); } return _body; }
    public async Task WriteAsync(string text) { if (ContentType == "") ContentType = "text/plain; charset=utf-8"; var s = await Start(); await s.WriteAsync(Encoding.UTF8.GetBytes(text)); }
    private static readonly JsonSerializerOptions Web = new(JsonSerializerDefaults.Web);
    public Task WriteAsJsonAsync(object? o) { ContentType = "application/json; charset=utf-8"; return WriteAsync(o == null ? "null" : JsonSerializer.Serialize(o, o.GetType(), Web)); }
    public void Redirect(string to) { StatusCode = 302; Headers["Location"] = Regex.Replace(to, @"[^\x21-\x7e]", m => Uri.EscapeDataString(m.Value)); }

    /// <summary>Sends a file: answers "not changed" when the browser has it, and sends parts of it so video can skip.</summary>
    public async Task SendFileAsync(HttpRequest req, string path, string type)
    {
        var info = new FileInfo(path); var changed = new DateTimeOffset(info.LastWriteTimeUtc.Ticks / TimeSpan.TicksPerSecond * TimeSpan.TicksPerSecond, TimeSpan.Zero); long from = 0, to = info.Length - 1;
        Headers["Last-Modified"] = changed.ToString("R", CultureInfo.InvariantCulture); Headers["Accept-Ranges"] = "bytes";
        if (DateTimeOffset.TryParse(req.Headers["If-Modified-Since"].ToString(), CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var since) && changed <= since) { StatusCode = 304; return; }
        ContentType = type;
        if (Regex.Match(req.Headers["Range"].ToString(), @"^bytes=(\d*)-(\d*)$") is { Success: true } m && (m.Groups[1].Value != "" || m.Groups[2].Value != "") && !req.Headers.ContainsKey("If-Range"))
        {
            if (m.Groups[1].Value == "") from = Math.Max(0, info.Length - Val.Lng(m.Groups[2].Value)); else { from = Val.Lng(m.Groups[1].Value); if (m.Groups[2].Value != "") to = Math.Min(to, Val.Lng(m.Groups[2].Value)); }
            if (from > to) { StatusCode = 416; Headers["Content-Range"] = "bytes */" + info.Length; return; }
            StatusCode = 206; Headers["Content-Range"] = $"bytes {from}-{to}/{info.Length}";
        }
        var left = to - from + 1; Headers["Content-Length"] = left.ToString(CultureInfo.InvariantCulture); if (req.Method == "HEAD") { await Start(); return; }
        await using var f = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 65536, true); f.Position = from; var body = await Start(); var buf = new byte[65536];
        while (left > 0) { var n = await f.ReadAsync(buf.AsMemory(0, (int)Math.Min(left, buf.Length))); if (n == 0) break; await body.WriteAsync(buf.AsMemory(0, n)); left -= n; }
        await body.FlushAsync();
    }
}

public sealed class HttpContext
{
    public HttpRequest Request { get; } = new();
    public HttpResponse Response { get; } = new();
    public string Ip = "";
    public CancellationToken RequestAborted = CancellationToken.None;
    public bool IsWebSocket;
    public Func<Task<WebSocket>> AcceptWebSocket = () => throw new InvalidOperationException("Not a live connection.");
}

/// <summary>Ready-made HTTP clients with sensible time limits.</summary>
public sealed class Clients
{
    private static HttpClient Make(int seconds) => new(new SocketsHttpHandler { PooledConnectionLifetime = TimeSpan.FromMinutes(5), AutomaticDecompression = System.Net.DecompressionMethods.All }) { Timeout = TimeSpan.FromSeconds(seconds) };
    private readonly HttpClient _ai = Make(180), _api = Make(25);
    public HttpClient CreateClient(string name) => name == "ai" ? _ai : _api;
}
