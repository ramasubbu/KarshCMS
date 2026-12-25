using System.Collections.Concurrent;
using System.Net;

namespace KarshCMS.Core.Engine;

/// <summary>A language that can be chosen: its code, its name in English, its own name, and its place among the most spoken ones (0 = not among them).</summary>
public sealed record Language(string Code, string Name, string Native, bool Rtl, int Popular)
{
    public string Label => Native == Name || Native == "" ? Name : $"{Name} ({Native})";
}

/// <summary>
/// The languages and their words, for the web and the app alike. Words come from three places, the later ones winning:
/// the packs in KarshCMS.Shared/languages, Drupal 7's own translation files, and what was translated on this site.
/// </summary>
public static class Locale
{
    public static List<Language> All { get; private set; } = [new("en", "English", "English", false, 1)];
    private static string _dir = "", _got = "";
    private static readonly ConcurrentDictionary<string, Dictionary<string, string>> Packs = new();
    private static Dictionary<string, HashSet<string>> _source = new();

    /// <param name="sites">Where translations from Drupal are kept.</param>
    public static void Load(string root, string sites)
    {
        _got = Path.Combine(sites, "_languages"); _dir = Path.Combine(root, "languages"); Packs.Clear(); var file = Path.Combine(_dir, "languages.txt"); if (!File.Exists(file)) return;
        All = File.ReadAllLines(file).Where(l => l != "" && l[0] != '#').Select(l => l.Split('|')).Where(p => p.Length == 5).Select(p => new Language(p[0], p[1], p[2], p[3] == "rtl", int.TryParse(p[4], out var n) ? n : 0)).ToList();
        var j = JsonNode.Parse(File.ReadAllText(Path.Combine(_dir, "strings.json")))!; _source = new() { [""] = Set(j["core"]) }; foreach (var (k, v) in j["products"]!.AsObject()) _source[k] = Set(v);
        static HashSet<string> Set(JsonNode? n) => n!.AsArray().Select(x => x!.ToString()).ToHashSet();
    }
    public static Language? Get(string code) => All.FirstOrDefault(l => l.Code.Equals(code, StringComparison.OrdinalIgnoreCase));

    /// <summary>The language of a browser, from its Accept-Language header, or English.</summary>
    public static string Browser(string accept)
    {
        foreach (var w in accept.Split(',').Select(x => x.Split(';')[0].Trim().ToLowerInvariant()).Where(x => x != ""))
        {
            var want = w switch { "zh-tw" or "zh-hk" or "zh-mo" => "zh-hant", "no" => "nb", "or-in" => "or", _ => w.StartsWith("zh") ? "zh-hans" : w };
            if (Get(want) is { } l || (l = Get(want.Split('-')[0])!) != null) return l.Code;
        }
        return "en";
    }

    /// <summary>The words that come with the program, and those from Drupal.</summary>
    public static Dictionary<string, string> Pack(string code) => Packs.GetOrAdd(code, c =>
    {
        var d = new Dictionary<string, string>(Built(c)); if (Get(c) != null && File.Exists(Got(c))) try { foreach (var (k, v) in JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(Got(c))) ?? []) d[k] = v; } catch (Exception e) when (e is IOException or JsonException) { /* fetched again from the Translate page */ }
        return d;
    });
    private static Dictionary<string, string> Built(string c)
    {
        // Languages that were added by an older version, or by hand, may use a shorter or longer code.
        foreach (var name in new[] { c, c == "zh" ? "zh-hans" : c, c.Split('-')[0] }) if (Regex.IsMatch(name, "^[a-zA-Z0-9-]+$") && Path.Combine(_dir, name + ".json") is var f && File.Exists(f)) return JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(f)) ?? [];
        return [];
    }

    /// <summary>Every word a site has in a language.</summary>
    public static Task<Dictionary<string, string>> Words(Site s, string code) => code == "en" ? Task.FromResult(new Dictionary<string, string>()) : s.Cached("tr:" + code, async () =>
    {
        var d = new Dictionary<string, string>(Pack(code)); foreach (var r in await s.Db.Query("SELECT [source],[target] FROM {sys_translation} WHERE [lang_code]=@l AND [target]<>''", new { l = code })) d[r.S("source")] = r.S("target"); return d;
    });

    /// <summary>The language for a person, when the address doesn't say one.</summary>
    public static async Task<string> For(Site s, User? u)
    {
        var def = await s.Var("lang", "en"); if (u is not { Id: > 0, Lang.Length: > 0 } || await s.Var("language_user") != "1" || !await s.On("locale")) return def;
        return (await s.SysRows("sys_language", "[weight],[id]")).Any(l => l.B("enabled") && l.S("code") == u.Lang) ? u.Lang : def;
    }

    // ---- dates ----------------------------------------------------------------------------------------------------
    private static readonly ConcurrentDictionary<string, CultureInfo> Cultures = new();
    /// <summary>Names of months and days. Always the common calendar, whatever a country uses.</summary>
    public static CultureInfo Culture(string code) => Cultures.GetOrAdd(code, c =>
    {
        if (c == "en") return CultureInfo.InvariantCulture;
        try { var ci = (CultureInfo)CultureInfo.GetCultureInfo(c).Clone(); ci.DateTimeFormat.Calendar = ci.OptionalCalendars.OfType<GregorianCalendar>().FirstOrDefault() ?? ci.DateTimeFormat.Calendar; return ci.DateTimeFormat.Calendar is GregorianCalendar ? ci : CultureInfo.InvariantCulture; }
        catch (Exception e) when (e is CultureNotFoundException or ArgumentException) { return CultureInfo.InvariantCulture; }
    });
    /// <summary>For the page that is being made now. FrontController sets it.</summary>
    public static CultureInfo Now => CultureInfo.CurrentUICulture;

    // ---- whole pages ----------------------------------------------------------------------------------------------
    /// <summary>
    /// Words for text that is already on a page. A word that is also the translation of another word is left out,
    /// because a page can't tell which of the two it is.
    /// </summary>
    private static Dictionary<string, string> Safe(Dictionary<string, string> words) { var made = words.Values.ToHashSet(); return words.Where(w => w.Key != w.Value && w.Value != "" && !made.Contains(w.Key)).ToDictionary(w => w.Key, w => w.Value); }
    public static Task<Dictionary<string, string>> PageWords(Site s, string code) => s.Cached("trp:" + code, async () => Safe(await Words(s, code)));
    public static Dictionary<string, string> PackPageWords(string code) => Safe(Pack(code));

    private static readonly HashSet<string> Void = ["area", "base", "br", "col", "embed", "hr", "img", "input", "link", "meta", "source", "track", "wbr", "path", "circle", "rect", "line", "use"];
    private static readonly HashSet<string> Raw = ["script", "style", "textarea", "pre", "code", "svg", "template"];
    private static readonly Regex Attr = new("(?<= )(placeholder|title|aria-label|data-confirm|data-summary)=\"([^\"]+)\"", RegexOptions.Compiled);

    /// <summary>
    /// Translates the texts of a finished page that the page itself didn't. Only whole texts that are known are changed.
    /// Table cells and articles hold what people entered, so text directly in them stays as it is.
    /// </summary>
    public static string Html(string html, Dictionary<string, string> words)
    {
        if (words.Count == 0) return html;
        var sb = new StringBuilder(html.Length + 1024); var open = new Stack<(string Tag, bool Skip)>(); var i = 0;
        while (i < html.Length)
        {
            var lt = html.IndexOf('<', i); if (lt < 0) lt = html.Length;
            if (lt > i) { var text = html[i..lt]; sb.Append(open.Count > 0 && (open.Peek().Skip || open.Peek().Tag is "td" or "article") ? text : Word(text, words)); i = lt; continue; }
            if (string.CompareOrdinal(html, i, "<!--", 0, 4) == 0) { var end = html.IndexOf("-->", i, StringComparison.Ordinal); end = end < 0 ? html.Length : end + 3; sb.Append(html, i, end - i); i = end; continue; }
            var gt = Close(html, i); var tag = html[i..gt]; i = gt; var m = Regex.Match(tag, @"^<(/?)([a-zA-Z][\w-]*)"); if (!m.Success) { sb.Append(tag); continue; } var name = m.Groups[2].Value.ToLowerInvariant();
            if (m.Groups[1].Length > 0) { if (open.Any(o => o.Tag == name)) while (open.Pop().Tag != name) { } sb.Append(tag); continue; }
            if (name is "li" or "option" or "p" or "td" or "th" or "tr" or "dt" or "dd" && open.Count > 0 && open.Peek().Tag == name) open.Pop(); // closed without saying so
            var skip = open.Count > 0 && open.Peek().Skip || Raw.Contains(name) || tag.Contains("translate=\"no\"") || tag.Contains("contenteditable");
            // Without a value the text of an option is what the form sends, so that stays the English word.
            if (!skip && name == "option" && !tag.Contains(" value=") && html.IndexOf('<', i) is var stop and > 0) tag = tag[..^1] + $" value=\"{html[i..stop].Trim()}\">";
            sb.Append(skip && name != "textarea" || !tag.Contains('"') ? tag : Attr.Replace(tag, a => $"{a.Groups[1].Value}=\"{Word(a.Groups[2].Value, words)}\""));
            if (!Void.Contains(name) && !tag.EndsWith("/>")) { if (name is "script" or "style" or "textarea") { var end = html.IndexOf("</" + name, i, StringComparison.OrdinalIgnoreCase); if (end < 0) end = html.Length; sb.Append(html, i, end - i); i = end; } open.Push((name, skip)); }
        }
        return sb.ToString();
    }
    private static int Close(string s, int i) { var q = '\0'; for (; i < s.Length; i++) { var c = s[i]; if (q != '\0') { if (c == q) q = '\0'; } else if (c is '"' or '\'') q = c; else if (c == '>') return i + 1; } return s.Length; }
    private static string Word(string text, Dictionary<string, string> words)
    {
        var a = 0; while (a < text.Length && char.IsWhiteSpace(text[a])) a++; var b = text.Length; while (b > a && char.IsWhiteSpace(text[b - 1])) b--; if (b - a < 2) return text;
        var key = Regex.Replace(WebUtility.HtmlDecode(text[a..b]), @"\s+", " ");
        if (!words.TryGetValue(key, out var t)) { if (key[^1] != ':' || !words.TryGetValue(key[..^1], out t)) return text; t += ":"; }
        return text[..a] + H(t) + text[b..];
    }

    /// <summary>The script that does the same for text that appears later, and for the complete applications. Empty in English.</summary>
    public static async Task<string> Script(Site s, string code)
    {
        if (code == "en") return ""; var file = Path.Combine(s.Manager.ThemesDir, "_core", "translate.js"); if (!File.Exists(file)) return "";
        var rtl = (await s.SysRows("sys_language", "[weight],[id]")).FirstOrDefault(l => l.S("code") == code)?.B("rtl") ?? Get(code)?.Rtl ?? false;
        return "window.kcWords=" + JsonSerializer.Serialize(new { lang = code, rtl, words = await PageWords(s, code) }) + ";\n" + await File.ReadAllTextAsync(file);
    }

    // ---- filling in the rest ----------------------------------------------------------------------------------------
    private static readonly ConcurrentDictionary<string, (DateTime At, HashSet<string> Words)> Files = new();
    /// <summary>Every English text of a site: the CMS, the modules that are on, and their complete applications.</summary>
    public static async Task<HashSet<string>> Sources(Site s)
    {
        var all = new HashSet<string>(_source.GetValueOrDefault("") ?? []);
        foreach (var m in (await s.Enabled()).Values.Where(m => !m.Core)) { all.UnionWith(OfModule(m)); if (_source.TryGetValue(m.Name, out var p)) all.UnionWith(p); }
        // Names that are made from the modules, roles that people added, and texts that were met while the site was used.
        foreach (var e in (await s.Entities()).Values) { all.Add(e.Label); all.Add(e.Plural); all.Add("Add " + e.Label.ToLowerInvariant()); foreach (var f in e.Fields) all.Add(f.Label); }
        foreach (var r in await s.Roles()) all.Add(r.S("name"));
        foreach (var r in await s.Db.Query("SELECT DISTINCT [source] FROM {sys_translation}")) all.Add(r.S("source"));
        all.RemoveWhere(x => x.Length < 2 || !Regex.IsMatch(x, "[A-Za-z]{2}"));
        return all;
    }
    private static HashSet<string> OfModule(ModuleDef m)
    {
        var l = new HashSet<string> { m.Title }; if (m.Description != "") l.Add(m.Description); if (m.Tagline != "") l.Add(m.Tagline); if (!File.Exists(m.File)) return l; var at = File.GetLastWriteTimeUtc(m.File);
        if (!Files.TryGetValue(m.File, out var had) || had.At != at)
        {
            var w = new HashSet<string>(); var text = File.ReadAllText(m.File);
            foreach (Match x in Regex.Matches(text, "(?<!=)\"([^\"\\n]{2,500})\"|(?:cta|label|plural|group|help|title|text)=\"([^\"\\n]{2,500})\"")) w.Add(x.Groups[1].Length > 0 ? x.Groups[1].Value : x.Groups[2].Value);
            foreach (Match x in Regex.Matches(text, @"\b(?:select|status|tags)\(([^)\n]*\|[^)\n]*)\)")) foreach (var o in x.Groups[1].Value.Split('|')) w.Add(o.Trim());
            w.RemoveWhere(x => !Regex.IsMatch(x, "[A-Za-z]{2}")); Files[m.File] = had = (at, w);
        }
        l.UnionWith(had.Words); return l;
    }
    public static async Task<List<string>> Missing(Site s, string code) { var have = await Words(s, code); return (await Sources(s)).Where(x => !have.ContainsKey(x)).Order(StringComparer.Ordinal).ToList(); }

    /// <summary>Lists every text that still needs a translation, so that it can be typed, or filled in by a service.</summary>
    public static async Task<int> Prepare(Site s, string code)
    {
        var have = (await s.Db.Query("SELECT [source] FROM {sys_translation} WHERE [lang_code]=@l", new { l = code })).Select(r => r.S("source")).ToHashSet(); var add = (await Missing(s, code)).Where(x => !have.Contains(x)).ToList();
        foreach (var part in add.Chunk(500)) await s.Db.InsertMany("sys_translation", part.Select(x => New(code, x, "")).ToList()); return add.Count;
    }
    private static Row New(string code, string source, string target) => new() { ["title"] = source.Length > 250 ? source[..250] : source, ["source"] = source, ["target"] = target, ["lang_code"] = code, ["published"] = 1L, ["created"] = Site.Now };

    /// <summary>Saves translations. Texts that already have one on this site are only replaced when that is asked for.</summary>
    public static async Task<int> Save(Site s, string code, IEnumerable<KeyValuePair<string, string>> words, bool replace)
    {
        var have = new Dictionary<string, Row>(); foreach (var r in await s.Db.Query("SELECT [id],[source],[target] FROM {sys_translation} WHERE [lang_code]=@l", new { l = code })) have[r.S("source")] = r; var fresh = new List<Row>(); var n = 0;
        await s.Db.Tx(async () =>
        {
            foreach (var (k, v) in words)
            {
                if (k == "" || string.IsNullOrWhiteSpace(v)) continue;
                if (!have.TryGetValue(k, out var r)) { fresh.Add(New(code, k, v)); n++; }
                else if (r.S("target") == "" || replace && r.S("target") != v) { await s.Db.Exec("UPDATE {sys_translation} SET [target]=@t WHERE [id]=@id", new { t = v, id = r.L("id") }); n++; }
            }
        });
        foreach (var part in fresh.Chunk(500)) await s.Db.InsertMany("sys_translation", part.ToList()); s.Invalidate(); s.PageCache.Clear(); return n;
    }

    /// <summary>Puts a language in the site's list and turns it on.</summary>
    public static async Task TurnOn(Site s, string code)
    {
        if (await s.Db.One("SELECT [id] FROM {sys_language} WHERE [code]=@c", new { c = code }) is { } r) await s.Db.Update("sys_language", r.L("id"), new Row { ["enabled"] = 1 });
        else if (Get(code) is { } l) await s.Db.Insert("sys_language", new Row { ["title"] = l.Name, ["code"] = l.Code, ["native_name"] = l.Native, ["enabled"] = 1, ["rtl"] = l.Rtl ? 1 : 0, ["weight"] = 0, ["published"] = 1, ["created"] = Site.Now });
    }

    private const string Drupal = "https://ftp.drupal.org/files/translations/7.x/drupal/";
    private static readonly HttpClient Web = new(new SocketsHttpHandler { PooledConnectionLifetime = TimeSpan.FromMinutes(5), AutomaticDecompression = DecompressionMethods.All }) { Timeout = TimeSpan.FromSeconds(60) };
    private static string Got(string code) => Path.Combine(_got, code + ".json");
    /// <summary>
    /// Gets the translation of Drupal 7 that its volunteers made, as Drupal's own Localization update does, and keeps the texts that KarshCMS has too.
    /// They are kept in sites/_languages, for every site on this server or device.
    /// </summary>
    public static async Task<int> FromDrupal(string code)
    {
        if (code == "en" || Get(code) == null) return 0; var name = code switch { "zh-hk" => "zh-hant", "es-mx" => "es", "fr-ca" => "fr", _ => code };
        try
        {
            var file = Newest(await Web.GetStringAsync(Drupal), name) ?? throw new UserError("Drupal has no translation for this language.");
            var known = _source.Values.SelectMany(x => x).ToHashSet(); var words = Po(await Web.GetStringAsync(Drupal + file)).Where(p => known.Contains(p.Key)).ToDictionary(p => p.Key, p => p.Value);
            Directory.CreateDirectory(_got); await File.WriteAllTextAsync(Got(code), JsonSerializer.Serialize(words)); Packs.TryRemove(code, out _); return words.Count;
        }
        catch (Exception e) when (e is HttpRequestException or OperationCanceledException or IOException or UnauthorizedAccessException) { throw new UserError("Drupal's translation server didn't answer. Check the internet connection and try again."); }
    }
    /// <summary>The same, quietly and only once: without internet the built-in words are used.</summary>
    public static async Task Fetch(string code, int seconds)
    {
        if (code == "en" || File.Exists(Got(code))) return; var work = Task.Run(async () => { try { await FromDrupal(code); } catch (UserError) { /* later, from the Translate page */ } });
        await Task.WhenAny(work, Task.Delay(TimeSpan.FromSeconds(seconds)));
    }
    internal static string? Newest(string list, string code) => Regex.Matches(list, $@"drupal-7\.(\d+)\.{Regex.Escape(code)}\.po").OrderByDescending(m => int.Parse(m.Groups[1].Value)).FirstOrDefault()?.Value;

    /// <summary>Reads a gettext .po file. Plural forms, texts for one special context and unsure translations are left out.</summary>
    public static Dictionary<string, string> Po(string text)
    {
        var d = new Dictionary<string, string>(); string id = "", str = "", at = ""; bool odd = false, fuzzy = false;
        void Done() { if (id != "" && str != "" && !odd && !fuzzy) d[id] = str; id = str = at = ""; odd = fuzzy = false; }
        foreach (var raw in text.Split('\n'))
        {
            var l = raw.Trim(); if (l == "") { Done(); continue; } if (l[0] == '#') { if (id != "" || str != "") Done(); if (l.StartsWith("#,") && l.Contains("fuzzy")) fuzzy = true; continue; }
            if (l.StartsWith("msgctxt")) { if (str != "") Done(); odd = true; at = "x"; continue; } if (l.StartsWith("msgid_plural")) { odd = true; at = "x"; continue; }
            if (l.StartsWith("msgid ")) { if (str != "") Done(); at = "id"; l = l[6..]; } else if (l.StartsWith("msgstr ")) { at = "str"; l = l[7..]; } else if (l.StartsWith("msgstr[")) { at = "x"; continue; }
            if (l.Length < 2 || l[0] != '"' || l[^1] != '"') continue; var part = Regex.Replace(l[1..^1], @"\\(.)", m => m.Groups[1].Value switch { "n" => "\n", "t" => "\t", var x => x }); if (at == "id") id += part; else if (at == "str") str += part;
        }
        Done(); return d;
    }
}
