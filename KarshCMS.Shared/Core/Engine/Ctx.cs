using System.Security.Cryptography;

namespace KarshCMS.Core.Engine;

public sealed record Page(string Title, string Body)
{
    public string Actions = "";
    public string Template = "";
    public string Description = "";
    public string Image = "";
    public bool Bare, Full, Admin;
    public string Feed = "", NodeType = "";
    public List<(string Title, string Path)> Tabs = [];
    public List<(string Title, string Path)> Crumbs = [];
    public Dictionary<string, object?> Data = [];
}

/// <summary>Everything about the current request: site, user, language, currency, path and helpers.</summary>
public sealed class Ctx(HttpContext http, Site site)
{
    public HttpContext Http { get; } = http;
    public Site Site { get; } = site;
    public Db Db => Site.Db;
    public EntityStore Store => Site.Store;
    public User User = new(0, "Guest", "", "", [1], [], "", "");
    public string Path = "", Lang = "en", DefaultLang = "en", Currency = "INR";
    public bool Rtl, NoCache;
    public Dictionary<string, string> R = [];
    public FormCollection Form => _form ??= Http.Request.HasFormContentType ? Http.Request.Form : FormCollection.Empty;
    private FormCollection? _form;
    public Dictionary<string, string> Strings = [];
    /// <summary>Translations of what people made: terms, menus, blocks, components, views, fields and forms. See I18n.</summary>
    public Dictionary<string, string> Told = [];
    /// <summary>Content is translated on this site, and there is more than one language.</summary>
    public bool Multi;
    /// <summary>People or browsers may choose their language, so an address without a language can mean any of them.</summary>
    public bool Choosy; private bool _said;
    public Row CurrencyRow = new();
    public Row BaseCurrency = new();
    public bool IsPost => Http.Request.Method == "POST";
    public long Uid => User.Id;
    public string Sid = "";
    private readonly List<(string Kind, string Text)> _messages = [];

    public string Query(string k) => Http.Request.Query[k].ToString();
    public string F(string k) => Form[k].ToString();
    public long Id => long.TryParse(R.GetValueOrDefault("id"), out var i) ? i : 0;
    public CancellationToken Abort => Http.RequestAborted;
    public string Ip => Http.Ip;
    public string BaseUrl => $"{Http.Request.Scheme}://{Http.Request.Host}";

    /// <summary>The address as typed, before a friendly address was turned into its system path.</summary>
    public string Alias = "";
    public string PageType = "";
    /// <summary>The web editor is open on this page, or its draft is being previewed.</summary>
    public bool Editing, Drafting;
    /// <summary>Set when something on the page needs the components' style sheet and script.</summary>
    public bool UsesComponents;
    public string BlockTheme = ""; public List<Row> BlockRows = []; public readonly HashSet<long> Shown = [];
    /// <summary>What the database had to do for this page. Shown in the browser's network panel.</summary>
    public (int Asked, double Ms) Cost;
    public bool Can(string perm) => User.Can(perm);
    public void Need(string perm) { if (!Can(perm)) throw new Forbidden(); }
    public bool Can(EntityDef e, string op) => e.Sql != "" ? op == "view" && User.Can(e.A("perm")) : User.Can($"{op} {e.Name}") || User.Can("administer " + e.Module) || op == "view" && e.Parent != "" && User.Can("view " + e.Parent);
    public bool CanOwn(EntityDef e, string op) => User.Id > 0 && User.Can($"{op} own {e.Name}");

    public string U(string path) => (Lang == DefaultLang && !_said ? "" : "/" + Lang) + "/" + path.TrimStart('/');
    /// <summary>A text of something that people made, in the visitor's language. The web editor always works on the original.</summary>
    public string Say(string group, object id, string prop, string text, bool html = false) => !Editing && Told.Count > 0 && Told.TryGetValue($"{group}:{id}:{prop}", out var t) ? t : html ? text : T(text);
    public Page? Redirect(string path)
    {
        Http.Response.Redirect(path.StartsWith("http") ? path : U(path));
        return null;
    }
    public Page? Back(string fallback)
    {
        var r = F("_back"); if (r == "") r = Query("back");
        if (r.StartsWith('/') && !r.StartsWith("//") && !r.StartsWith("/\\")) { Http.Response.Redirect(r); return null; }
        return Redirect(fallback);
    }

    public string T(string s)
    {
        if (Lang == "en" || s == "") return s;
        if (Strings.TryGetValue(s, out var t) && t != "") return t;
        if (Site is { } site && site.Untranslated.Count < 3000 && s.Length < 250) site.Untranslated.TryAdd(s, 0); // the installer has no site yet
        return s;
    }

    /// <summary>Formats an amount held in the site's base currency in the visitor's chosen currency.</summary>
    public string Money(decimal v)
    {
        var c = CurrencyRow; var rate = c.D("rate") == 0 ? 1 : c.D("rate"); var bas = BaseCurrency.D("rate") == 0 ? 1 : BaseCurrency.D("rate");
        return Format(v * rate / bas, c);
    }
    public string BaseMoney(decimal v) => Format(v, BaseCurrency);
    private static string Format(decimal v, Row c)
    {
        var sym = c.S("symbol") == "" ? "₹" : c.S("symbol");
        var n = Math.Abs(v).ToString("N2", c.S("code") is "INR" or "" ? Indian : CultureInfo.InvariantCulture);
        return (v < 0 ? "−" : "") + sym + n;
    }
    private static readonly CultureInfo Indian = MakeIndian();
    private static CultureInfo MakeIndian() { var c = (CultureInfo)CultureInfo.InvariantCulture.Clone(); c.NumberFormat.NumberGroupSizes = [3, 2]; return c; }

    // ---- messages and tokens --------------------------------------------------------------------
    public void Msg(string text, string kind = "ok")
    {
        _messages.Add((kind, text));
        Http.Response.Cookies.Append("kc_msg", Url(JsonSerializer.Serialize(_messages.Select(m => new[] { m.Kind, m.Text }))), new CookieOptions { HttpOnly = true, SameSite = SameSiteMode.Lax });
    }
    public string Messages()
    {
        var all = new List<(string, string)>();
        if (Http.Request.Cookies["kc_msg"] is { Length: > 0 } raw)
            try { all.AddRange(JsonSerializer.Deserialize<string[][]>(Uri.UnescapeDataString(raw))!.Select(m => (m[0], m[1]))); } catch (Exception) { /* stale cookie */ }
        all.AddRange(_messages);
        if (all.Count == 0) return "";
        NoCache = true;
        Http.Response.Cookies.Delete("kc_msg");
        return Join(all.Distinct(), m => $"<div class=\"msg msg-{H(m.Item1)}\" role=\"status\">{H(m.Item2)}</div>");
    }

    public string Token()
    {
        NoCache = true;
        if (Sid == "")
        {
            Sid = Passwords.Random(16);
            Http.Response.Cookies.Append("kc_sid", Sid, new CookieOptions { HttpOnly = true, SameSite = SameSiteMode.Lax, Secure = Http.Request.IsHttps, MaxAge = TimeSpan.FromDays(60), IsEssential = true });
        }
        return Convert.ToHexString(HMACSHA256.HashData(Encoding.UTF8.GetBytes(Site.Config.Secret), Encoding.UTF8.GetBytes(Sid + "|" + Uid))).ToLowerInvariant();
    }
    public bool TokenOk()
    {
        if (Sid == "") return false;
        var given = Http.Request.Headers["X-Token"].ToString(); if (given == "") given = F("_token");
        return CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(given), Encoding.UTF8.GetBytes(Token()));
    }

    // ---- sign-in --------------------------------------------------------------------------------
    public void SignIn(long uid, string stamp)
    {
        var until = DateTimeOffset.UtcNow.AddDays(14).ToUnixTimeSeconds();
        Http.Response.Cookies.Append("kc_auth", Site.Protector.Protect($"{uid}|{until}|{stamp}"), new CookieOptions
        { HttpOnly = true, SameSite = SameSiteMode.Lax, Secure = Http.Request.IsHttps, Expires = DateTimeOffset.UtcNow.AddDays(14), IsEssential = true });
    }
    public void SignOut() => Http.Response.Cookies.Delete("kc_auth");

    /// <summary>The person whose sign-in cookie came with the request, or the anonymous user.</summary>
    public static async Task<User> Visitor(Site site, HttpContext http)
    {
        long uid = 0; var stamp = "";
        if (http.Request.Cookies["kc_auth"] is { Length: > 0 } auth)
            try
            {
                var p = site.Protector.Unprotect(auth).Split('|');
                if (long.Parse(p[1]) > Site.Now) { uid = long.Parse(p[0]); stamp = p[2]; }
            }
            catch (Exception) { /* forged or expired cookie */ }
        var user = await site.LoadUser(uid);
        return user.Id > 0 && user.Stamp != stamp ? await site.LoadUser(0) : user;
    }

    public async Task Init()
    {
        Sid = Http.Request.Cookies["kc_sid"] is { Length: 32 } s && s.All(char.IsAsciiHexDigit) ? s : "";
        User = await Visitor(Site, Http);

        Path = (Http.Request.Path ?? "/").Trim('/');
        var multi = await Site.On("locale"); var langs = (await Site.SysRows("sys_language", "[weight],[id]")).Where(l => l.B("enabled") && multi).ToList();
        DefaultLang = Lang = await Site.Var("lang", "en");
        var first = Path.Split('/')[0];
        if (User.Id > 0 && User.Lang != "" && await Site.Var("language_user") == "1" && langs.Any(l => l.S("code") == User.Lang)) Lang = User.Lang;
        else if (await Site.Var("language_browser") == "1") { NoCache = true; Lang = Locale.Browser(Http.Request.Headers.AcceptLanguage.ToString(), x => langs.Any(l => l.S("code") == x)) ?? Lang; } // one address, several languages: not for the page cache
        Multi = langs.Count > 1 && await Site.On("translation"); Choosy = await Site.Var("language_user") == "1" || await Site.Var("language_browser") == "1";
        if (langs.Any(l => l.S("code") == first)) { Lang = first; _said = Choosy; Path = Path.Length > first.Length ? Path[(first.Length + 1)..] : ""; }
        Alias = Path; Path = await Paths.Source(this, Path);
        Rtl = langs.FirstOrDefault(l => l.S("code") == Lang)?.B("rtl") ?? false;
        if (Lang != "en") Strings = await Locale.Words(Site, Lang); if (Multi) Told = await I18n.Words(Site, Lang);
        var cur = await Site.SysRows("sys_currency", "[id]");
        var bas = await Site.Var("currency", "INR");
        BaseCurrency = cur.FirstOrDefault(c => c.S("code") == bas) ?? new Row { ["code"] = bas, ["rate"] = 1m };
        var want = Http.Request.Cookies["kc_cur"] ?? bas;
        CurrencyRow = cur.FirstOrDefault(c => c.S("code") == want && c.B("enabled")) ?? BaseCurrency;
        Currency = CurrencyRow.S("code");
    }

    public async Task Json(object? o, int status = 200)
    {
        Http.Response.StatusCode = status;
        await Http.Response.WriteAsJsonAsync(o);
    }
    public async Task<JsonNode?> Body()
    {
        try { return await JsonNode.ParseAsync(Http.Request.Body); } catch (JsonException) { throw new UserError("The request isn't valid JSON."); }
    }
}

public delegate Task<Page?> Handler(Ctx c);
public sealed record Route(string Method, string[] Parts, string? Perm, Handler Run);

/// <summary>Drupal-style menu router: path patterns, permission, handler.</summary>
public static class Router
{
    private static readonly Dictionary<string, List<Route>> Map = [];

    public static void Add(string method, string path, string? perm, Handler h)
    {
        var parts = path.Split('/', StringSplitOptions.RemoveEmptyEntries);
        var key = parts.Length == 0 ? "" : parts[0];
        if (!Map.TryGetValue(key, out var l)) Map[key] = l = [];
        l.Add(new Route(method, parts, perm, h));
    }
    public static void Get(string path, string? perm, Handler h) => Add("GET", path, perm, h);
    public static void Post(string path, string? perm, Handler h) => Add("POST", path, perm, h);
    public static void Both(string path, string? perm, Handler h) { Get(path, perm, h); Post(path, perm, h); }

    public static Route? Match(string method, string path, out Dictionary<string, string> values)
    {
        values = [];
        var seg = path.Split('/', StringSplitOptions.RemoveEmptyEntries);
        if (method == "HEAD") method = "GET";
        if (!Map.TryGetValue(seg.Length == 0 ? "" : seg[0], out var list)) return null;
        Route? best = null; var score = -1;
        foreach (var r in list)
        {
            if (r.Method != method || r.Parts.Length != seg.Length) continue;
            var ok = true; var sc = 0; var v = new Dictionary<string, string>();
            for (var i = 0; i < seg.Length && ok; i++)
                if (r.Parts[i][0] == '{') { var n = r.Parts[i][1..^1]; v[n] = Uri.UnescapeDataString(seg[i]); if (n == "id" && !long.TryParse(seg[i], out _)) ok = false; }
                else if (r.Parts[i].Equals(seg[i], StringComparison.OrdinalIgnoreCase)) sc++;
                else ok = false;
            if (ok && sc > score) { best = r; score = sc; values = v; }
        }
        return best;
    }
    public static bool Owns(string first) => Map.ContainsKey(first);
}
