using System.Net;
using System.Net.Sockets;
using System.Net.WebSockets;
using System.Security.Cryptography;

namespace KarshCMS.Core.Http;

/// <summary>
/// The server inside the phone and desktop app. It listens on this device only, and answers only the app's own window:
/// every request must carry a cookie holding a key that is made new each time the app starts.
/// </summary>
public sealed class LocalServer(Func<HttpContext, Task> handle, Action<Exception> log, string tempDir)
{
    private const string Gate = "kc_app";
    private readonly string _key = Passwords.Random(32);
    private TcpListener? _listener;
    private int _run;
    public int Port { get; private set; }
    public string Address => $"http://127.0.0.1:{Port}";
    /// <summary>The first address to open. It gives the window its key and moves on to the page.</summary>
    public string Entry(string page) => $"{Address}/__app?key={_key}&to={Uri.EscapeDataString("/" + page.TrimStart('/'))}";
    /// <summary>Downloads are saved here and handed to the app, which opens or shares them.</summary>
    public Action<string>? Downloaded;

    public void Start()
    {
        // The same port each time, so what the browser remembers for this address is kept.
        foreach (var port in Port > 0 ? [Port] : new[] { 48231, 48232, 48233, 48234, 0 })
            try
            {
                var l = new TcpListener(IPAddress.Loopback, port); l.Start(); _listener = l; Port = ((IPEndPoint)l.LocalEndpoint).Port;
                var run = Interlocked.Increment(ref _run); _ = Task.Run(() => Accept(l, run)); return;
            }
            catch (SocketException e) { if (port == 0 || Port > 0) throw new IOException("The app couldn't start its own server.", e); }
    }

    /// <summary>Phones may close the listener while the app is in the background. This opens it again.</summary>
    public async Task Ensure()
    {
        try { using var c = new TcpClient(); await c.ConnectAsync(IPAddress.Loopback, Port).WaitAsync(TimeSpan.FromSeconds(2)); return; } catch (Exception e) when (e is SocketException or TimeoutException) { /* closed: start again */ }
        try { _listener?.Stop(); } catch (SocketException) { /* already gone */ }
        Start();
    }

    private async Task Accept(TcpListener l, int run)
    {
        while (run == Volatile.Read(ref _run))
            try { var c = await l.AcceptTcpClientAsync(); _ = Task.Run(() => Connection(c)); }
            catch (Exception e) when (e is SocketException or ObjectDisposedException or InvalidOperationException) { return; }
    }

    private async Task Connection(TcpClient client)
    {
        using var _ = client; client.NoDelay = true; var wire = new Wire(client.GetStream());
        try { while (await One(wire)) { } }
        catch (Exception e) when (e is IOException or SocketException or ObjectDisposedException or WebSocketException or OperationCanceledException) { /* the window moved on */ }
        catch (Exception e) { log(e); }
    }

    /// <summary>Answers one request. True when the connection can be used again.</summary>
    private async Task<bool> One(Wire wire)
    {
        var line = await wire.Line(); if (line == null) return false; var head = line.Split(' '); if (head.Length < 3) return false;
        var c = new HttpContext(); var q = c.Request; var r = c.Response; q.Method = head[0].ToUpperInvariant(); c.Ip = "127.0.0.1"; var count = 0;
        while (await wire.Line() is { Length: > 0 } h) { if (++count > 200) return false; var i = h.IndexOf(':'); if (i > 0) q.Headers.Append(h[..i].Trim(), h[(i + 1)..].Trim()); }
        var target = head[1]; var qm = target.IndexOf('?'); q.Path = Uri.UnescapeDataString(qm < 0 ? target : target[..qm]); q.QueryString = qm < 0 ? "" : target[qm..]; q.Host = new(q.Headers["Host"].ToString());
        var keep = !q.Headers["Connection"].ToString().Contains("close", StringComparison.OrdinalIgnoreCase); string? temp = null; ChunkedStream? chunks = null; FileStream? saved = null; string savedAs = "";

        if (q.Headers.ContainsKey("Expect")) await wire.WriteAsync("HTTP/1.1 100 Continue\r\n\r\n"u8.ToArray());
        try
        {
            // ---- body ----
            Stream body = Stream.Null; var length = Val.Lng(q.Headers["Content-Length"].ToString()); var chunked = q.Headers["Transfer-Encoding"].ToString().Contains("chunked", StringComparison.OrdinalIgnoreCase);
            if (length > 300_000_000) return false;
            if (length > 0 || chunked)
            {
                if (chunked || length > 4_000_000) { Directory.CreateDirectory(tempDir); temp = Path.Combine(tempDir, Passwords.Random(12)); body = new FileStream(temp, FileMode.Create, FileAccess.ReadWrite, FileShare.Read, 65536, true); } else body = new MemoryStream((int)length);
                if (chunked) while (long.TryParse((await wire.Line() ?? "").Split(';')[0].Trim(), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var n)) { if (n == 0) { while (await wire.Line() is { Length: > 0 }) { } break; } if (body.Length + n > 300_000_000) return false; await wire.CopyExact(body, n); await wire.Line(); }
                else await wire.CopyExact(body, length);
                await body.FlushAsync(); body.Position = 0; q.Body = body;
            }
            var file = temp; q.ReadForm = () => Forms.Read(q.Headers["Content-Type"].ToString(), body, file);

            // ---- answer ----
            r.Open = async () =>
            {
                var none = q.Method == "HEAD" || r.StatusCode is 204 or 304; Stream to = none ? Stream.Null : wire;
                if (!none && r.StatusCode == 200 && Downloaded != null && r.Headers.ContentDisposition.ToString().StartsWith("attachment") && !q.Headers.ContainsKey("X-Token"))
                {
                    var n = Regex.Match(r.Headers.ContentDisposition.ToString(), "filename=\"([^\"]+)\"") is { Success: true } m ? m.Groups[1].Value : Path.GetFileName(q.Path); n = Regex.Replace(n, @"[^\w.\- ]", "_"); if (n.Trim('.', ' ') == "") n = "download";
                    var dir = Path.Combine(tempDir, "downloads"); Directory.CreateDirectory(dir); savedAs = Path.Combine(dir, n); saved = new FileStream(savedAs, FileMode.Create, FileAccess.Write, FileShare.Read, 65536, true); return saved;
                }
                if (!none && !r.Headers.ContainsKey("Content-Length")) { r.Headers["Transfer-Encoding"] = "chunked"; to = chunks = new ChunkedStream(wire); }
                await wire.WriteAsync(HeadOf(r, keep)); return to;
            };
            c.IsWebSocket = q.Headers["Upgrade"].ToString().Equals("websocket", StringComparison.OrdinalIgnoreCase); var upgraded = false;
            c.AcceptWebSocket = async () =>
            {
                var accept = Convert.ToBase64String(SHA1.HashData(Encoding.ASCII.GetBytes(q.Headers["Sec-WebSocket-Key"] + "258EAFA5-E914-47DA-95CA-C5AB0DC85B11"))); upgraded = true;
                await wire.WriteAsync(Encoding.ASCII.GetBytes($"HTTP/1.1 101 Switching Protocols\r\nUpgrade: websocket\r\nConnection: Upgrade\r\nSec-WebSocket-Accept: {accept}\r\n\r\n")); await wire.FlushAsync();
                return WebSocket.CreateFromStream(wire, new WebSocketCreationOptions { IsServer = true, KeepAliveInterval = TimeSpan.FromSeconds(30) });
            };
            var host = q.Host.Value;
            if (host != $"127.0.0.1:{Port}") { r.StatusCode = 403; await r.WriteAsync("Not allowed."); }
            else if (q.Path == "/__app")
            {
                if (!Same(q.Query["key"].ToString())) { r.StatusCode = 403; await r.WriteAsync("Not allowed."); }
                else { r.Cookies.Append(Gate, _key, new CookieOptions { HttpOnly = true }); var next = q.Query["to"].ToString(); r.Redirect(next.StartsWith('/') && !next.StartsWith("//") ? next : "/"); }
            }
            else if (!Same(q.Cookies[Gate] ?? "")) { r.StatusCode = 403; await r.WriteAsync("Open this page in the app."); }
            else { q.Tenant = q.Cookies["kc_site"] ?? ""; await handle(c); }
            if (upgraded) return false;

            if (!r.HasStarted) { if (r.StatusCode is not (204 or 304)) r.Headers["Content-Length"] = "0"; r.Headers.Remove("Content-Disposition"); await r.Start(); }
            if (chunks != null) await chunks.End();
            if (saved != null) { await saved.DisposeAsync(); saved = null; await wire.WriteAsync(Encoding.ASCII.GetBytes("HTTP/1.1 204 No Content\r\nConnection: " + (keep ? "keep-alive" : "close") + "\r\n\r\n")); Downloaded?.Invoke(savedAs); }
            await wire.FlushAsync(); return keep;
        }
        finally
        {
            if (saved != null) await saved.DisposeAsync(); await q.Body.DisposeAsync();
            if (temp != null) try { File.Delete(temp); } catch (IOException) { /* the system clears its cache folder later */ }
        }
    }

    private bool Same(string key) => CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(key), Encoding.UTF8.GetBytes(_key));

    private static byte[] HeadOf(HttpResponse r, bool keep)
    {
        var sb = new StringBuilder($"HTTP/1.1 {r.StatusCode} {(HttpStatusCode)r.StatusCode}\r\n");
        foreach (var (k, vs) in r.Headers) foreach (var v in vs) sb.Append(k).Append(": ").Append(Regex.Replace(v, @"[\r\n]", " ")).Append("\r\n");
        sb.Append("Connection: ").Append(keep ? "keep-alive" : "close").Append("\r\n\r\n"); return Encoding.UTF8.GetBytes(sb.ToString());
    }

    /// <summary>A socket stream with a read buffer, so lines and bodies can be read from the same place.</summary>
    private sealed class Wire(NetworkStream net) : Stream
    {
        private readonly byte[] _buf = new byte[32768]; private int _at, _end;
        private async ValueTask<bool> Fill(CancellationToken ct = default) { if (_at < _end) return true; _at = 0; _end = await net.ReadAsync(_buf, ct); return _end > 0; }
        public async Task<string?> Line()
        {
            var ms = new MemoryStream();
            while (await Fill()) { var b = _buf[_at++]; if (b == '\n') return Encoding.UTF8.GetString(ms.ToArray()).TrimEnd('\r'); ms.WriteByte(b); if (ms.Length > 65536) return null; }
            return null;
        }
        public async Task CopyExact(Stream to, long n) { while (n > 0) { if (!await Fill()) throw new IOException("The request was cut off."); var k = (int)Math.Min(n, _end - _at); await to.WriteAsync(_buf.AsMemory(_at, k)); _at += k; n -= k; } }
        public override async ValueTask<int> ReadAsync(Memory<byte> to, CancellationToken ct = default) { if (to.Length == 0) return 0; if (!await Fill(ct)) return 0; var k = Math.Min(to.Length, _end - _at); _buf.AsSpan(_at, k).CopyTo(to.Span); _at += k; return k; }
        public override Task<int> ReadAsync(byte[] b, int o, int n, CancellationToken ct) => ReadAsync(b.AsMemory(o, n), ct).AsTask();
        public override int Read(byte[] b, int o, int n) => ReadAsync(b.AsMemory(o, n)).AsTask().GetAwaiter().GetResult();
        public override ValueTask WriteAsync(ReadOnlyMemory<byte> b, CancellationToken ct = default) => net.WriteAsync(b, ct);
        public override Task WriteAsync(byte[] b, int o, int n, CancellationToken ct) => net.WriteAsync(b, o, n, ct);
        public override void Write(byte[] b, int o, int n) => net.Write(b, o, n);
        public override void Flush() { }
        public override Task FlushAsync(CancellationToken ct) => Task.CompletedTask;
        public override bool CanRead => true; public override bool CanWrite => true; public override bool CanSeek => false;
        public override long Length => throw new NotSupportedException(); public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override long Seek(long o, SeekOrigin s) => throw new NotSupportedException(); public override void SetLength(long v) => throw new NotSupportedException();
        protected override void Dispose(bool disposing) { if (disposing) net.Dispose(); base.Dispose(disposing); }
    }

    private sealed class ChunkedStream(Stream to) : Stream
    {
        public override async ValueTask WriteAsync(ReadOnlyMemory<byte> b, CancellationToken ct = default) { if (b.Length == 0) return; await to.WriteAsync(Encoding.ASCII.GetBytes(b.Length.ToString("x") + "\r\n"), ct); await to.WriteAsync(b, ct); await to.WriteAsync("\r\n"u8.ToArray(), ct); }
        public override Task WriteAsync(byte[] b, int o, int n, CancellationToken ct) => WriteAsync(b.AsMemory(o, n), ct).AsTask();
        public override void Write(byte[] b, int o, int n) => WriteAsync(b.AsMemory(o, n)).AsTask().GetAwaiter().GetResult();
        public ValueTask End() => to.WriteAsync("0\r\n\r\n"u8.ToArray());
        public override void Flush() { }
        public override Task FlushAsync(CancellationToken ct) => Task.CompletedTask;
        public override bool CanRead => false; public override bool CanWrite => true; public override bool CanSeek => false;
        public override int Read(byte[] b, int o, int n) => throw new NotSupportedException();
        public override long Length => throw new NotSupportedException(); public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override long Seek(long o, SeekOrigin s) => throw new NotSupportedException(); public override void SetLength(long v) => throw new NotSupportedException();
    }

    /// <summary>Reads posted forms, with files.</summary>
    private static class Forms
    {
        public static FormCollection Read(string type, Stream body, string? file)
        {
            var form = new FormCollection(); if (body == Stream.Null) return form; body.Position = 0;
            if (type.StartsWith("application/x-www-form-urlencoded", StringComparison.OrdinalIgnoreCase)) { using var sr = new StreamReader(body, Encoding.UTF8, false, 4096, true); return ValueMap.Parse(sr.ReadToEnd(), form); }
            var bm = Regex.Match(type, "boundary=\"?([^\";]+)"); if (!bm.Success) return form;
            var mark = Encoding.ASCII.GetBytes("--" + bm.Groups[1].Value); var cuts = Find(body, mark);
            for (var i = 0; i + 1 < cuts.Count; i++)
            {
                var start = cuts[i] + mark.Length + 2; var end = cuts[i + 1] - 2; if (end <= start) continue;
                var peek = new byte[Math.Min(8192, end - start)]; body.Position = start; body.ReadExactly(peek); var split = peek.AsSpan().IndexOf("\r\n\r\n"u8); if (split < 0) continue;
                var head = Encoding.UTF8.GetString(peek, 0, split); var name = Regex.Match(head, "[; ]name=\"([^\"]*)\"").Groups[1].Value; var from = start + split + 4; var size = end - from; if (size < 0) continue;
                name = name.Replace("%22", "\"");
                if (Regex.Match(head, "filename=\"([^\"]*)\"") is { Success: true } fm)
                {
                    var ct = Regex.Match(head, @"Content-Type:\s*([^\r\n]+)", RegexOptions.IgnoreCase).Groups[1].Value.Trim();
                    form.Files.Add(new UploadedFile(name, fm.Groups[1].Value.Replace("%22", "\""), ct == "" ? "application/octet-stream" : ct, size, () => file == null ? new MemoryStream(((MemoryStream)body).ToArray(), (int)from, (int)size, false) : new Slice(new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite), from, size)));
                }
                else { var b = new byte[size]; body.Position = from; body.ReadExactly(b); form.Append(name, Encoding.UTF8.GetString(b)); }
            }
            return form;
        }

        private static List<long> Find(Stream s, byte[] mark)
        {
            var l = new List<long>(); var buf = new byte[1 << 18]; long at = 0; var kept = 0; s.Position = 0;
            while (true)
            {
                var n = s.Read(buf, kept, buf.Length - kept); if (n == 0) return l; var len = kept + n; var i = 0;
                while (buf.AsSpan(i, len - i).IndexOf(mark) is var k and >= 0) { l.Add(at + i + k); i += k + mark.Length; }
                var keep = Math.Min(mark.Length - 1, len - i); Array.Copy(buf, len - keep, buf, 0, keep); at += len - keep; kept = keep;
            }
        }
    }

    /// <summary>Part of a file, read as if it were a file of its own.</summary>
    private sealed class Slice(FileStream f, long from, long size) : Stream
    {
        private long _at;
        public override int Read(byte[] b, int o, int n) { n = (int)Math.Min(n, size - _at); if (n <= 0) return 0; f.Position = from + _at; n = f.Read(b, o, n); _at += n; return n; }
        public override long Seek(long o, SeekOrigin s) => _at = s switch { SeekOrigin.Begin => o, SeekOrigin.Current => _at + o, _ => size + o };
        public override bool CanRead => true; public override bool CanSeek => true; public override bool CanWrite => false; public override long Length => size;
        public override long Position { get => _at; set => _at = value; }
        public override void Flush() { }
        public override void SetLength(long v) => throw new NotSupportedException(); public override void Write(byte[] b, int o, int n) => throw new NotSupportedException();
        protected override void Dispose(bool disposing) { if (disposing) f.Dispose(); base.Dispose(disposing); }
    }
}
