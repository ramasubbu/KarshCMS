namespace KarshCMS.Core.Engine;

/// <summary>
/// Each module has its own folder, as in Drupal 7: modules/{name}/{name}.info and {name}.module, with templates/, css/, scss/ and js/.
/// The templates go around the module's pages, and its style sheets and scripts are loaded on those pages only.
/// </summary>
public static class ModuleFiles
{
    /// <summary>Reads a Drupal-style .info file: key = value, and key[] = value for lists.</summary>
    public static void Describe(ModuleDef d, string info)
    {
        foreach (var (key, v) in Lines(info))
            switch (key)
            {
                case "name": d.Title = v; break;
                case "description": d.Description = v; break;
                case "package": d.Package = v; break;
                case "version": d.Version = v; break;
                case "tagline": d.Tagline = v; break;
                case "home": d.Home = v; break;
                case "hidden": d.Hidden = v.Equals("TRUE", StringComparison.OrdinalIgnoreCase) || v == "1"; break;
                case "dependencies[]": if (!d.Depends.Contains(v)) d.Depends.Add(v); break;
                case "features[]": if (!d.Features.Contains(v)) d.Features.Add(v); break;
                case "scripts[]": d.Scripts.Add(v); break;
                default: if (key.StartsWith("stylesheets[")) d.Styles.Add(v); break;
            }
    }

    public static IEnumerable<(string Key, string Value)> Lines(string info) =>
        info.Split('\n').Select(l => l.Trim()).Where(l => l != "" && l[0] is not (';' or '#') && l.Contains('=')).Select(l => l.Split('=', 2)).Select(p => (p[0].Trim(), p[1].Trim().Trim('"')));

    // Pages outside app/ and the module they belong to.
    private static readonly Dictionary<string, string> Fixed = new(StringComparer.OrdinalIgnoreCase)
    { ["shop"] = "ecommerce", ["cart"] = "ecommerce", ["pos"] = "pos", ["books"] = "accounts", ["vendor"] = "marketplace", ["sell"] = "marketplace", ["live"] = "broadcast" };

    /// <summary>Which module and which kind of page this is.</summary>
    private static async Task<(ModuleDef Module, string Kind, EntityDef? Entity, string Part)?> Of(Ctx c)
    {
        var p = c.Path.Split('/'); var on = await c.Site.Enabled();
        if (p[0] == "app" && p.Length > 1 && on.GetValueOrDefault(p[1]) is { Core: false } m)
        {
            if (p.Length == 2) return (m, "dashboard", null, "");
            if (p[2] is "settings" or "setup") return (m, p[2], null, "");
            if (p[2] == "reports") return (m, p.Length > 3 ? "report" : "reports", null, p.Length > 3 ? p[3] : "");
            if (p[2] == "do") return (m, "screen", null, p.Length > 3 ? p[3] : "");
            if (await c.Site.Entity(p[2] == "bulk" && p.Length > 3 ? p[3] : p[2]) is not { } e) return null;
            return (m, p.Length == 3 || p[2] == "bulk" ? "list" : p[^1] is "new" or "edit" or "translate" ? "form" : p[^1] == "import" ? "import" : "record", e, "");
        }
        if (c.Path != "" && p.Length <= 2 && (await c.Site.Entities()).Values.FirstOrDefault(x => x.Public && x.Path == p[0]) is { } pub && on.GetValueOrDefault(pub.Module) is { Core: false } pm)
            return (pm, p.Length == 1 ? "public-list" : "public-record", pub, "");
        return Fixed.TryGetValue(p[0], out var name) && on.GetValueOrDefault(name) is { } fm ? (fm, "page", null, p[0]) : null;
    }

    private static string? Folder(ModuleDef m) => Path.GetDirectoryName(m.File) is { } dir && Path.GetFileName(dir).Equals(m.Name, StringComparison.OrdinalIgnoreCase) ? dir : null;

    /// <summary>Puts the module's template around the page. The most exact name wins: crm_lead--list, then list.</summary>
    public static async Task<Page> Dress(Ctx c, Page page)
    {
        if (page.Bare || await Of(c) is not var (m, kind, e, part) || Folder(m) is not { } dir) return page;
        var v = await ModuleFiles.Stamp(c.Site); var body = page.Body;
        var tpl = await Template(c.Site, dir, e != null ? $"{e.Name}--{kind}" : part != "" ? $"{kind}--{EntityStore.Slug(part)}" : kind, kind);
        if (tpl != null) body = Engine.Template.Render(tpl, new Dictionary<string, object?>
        {
            ["title"] = page.Title, ["content"] = page.Body, ["kind"] = kind, ["part"] = part, ["path"] = c.Path, ["signed_in"] = c.Uid > 0,
            ["module"] = new Dictionary<string, object?> { ["name"] = m.Name, ["title"] = c.T(m.Title), ["description"] = c.T(m.Description), ["tagline"] = c.T(m.Tagline), ["home"] = c.U("app/" + m.Name) },
            ["entity"] = new Dictionary<string, object?> { ["name"] = e?.Name ?? "", ["label"] = e == null ? "" : c.T(e.Label), ["plural"] = e == null ? "" : c.T(e.Plural) },
            ["user"] = new Dictionary<string, object?> { ["id"] = c.Uid, ["name"] = c.User.Name }
        });
        string At(string f) => $"/modules/{m.Name}/{H(f)}?v={v}";
        return page with { Body = Join(m.Styles, s => $"<link rel=\"stylesheet\" href=\"{At(s)}\">") + body + Join(m.Scripts, s => $"<script src=\"{At(s)}\" defer></script>") };
    }

    private static async Task<string?> Template(Site s, string dir, params string[] names)
    {
        var here = await s.Cached("tplfiles", () => Task.FromResult(new System.Collections.Concurrent.ConcurrentDictionary<string, bool>()));
        foreach (var n in names) { var f = Path.Combine(dir, "templates", n + ".tpl.html"); if (here.GetOrAdd(f, File.Exists)) return await s.Cached("tpl:" + f, () => File.ReadAllTextAsync(f)); }
        return null;
    }

    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, (DateTime Until, string Text)> Stamps = new();

    /// <summary>
    /// The mark at the end of every style sheet and script address. It is made from the files themselves, so a browser
    /// that kept files of an older copy, or of a site that was installed at this address before, asks for the new ones.
    /// </summary>
    public static async Task<string> Stamp(Site s)
    {
        var set = await s.Var("asset_version", "1"); var key = s.Config.Host + "|" + set;
        if (Stamps.TryGetValue(key, out var kept) && kept.Until > DateTime.UtcNow) return kept.Text;
        var on = (await s.Enabled()).Values.Select(Folder).OfType<string>().Order(StringComparer.Ordinal).ToList(); ulong mark = 14695981039346656037;
        void Add(string dir)
        {
            if (!Directory.Exists(dir)) return;
            foreach (var f in new DirectoryInfo(dir).EnumerateFiles("*", SearchOption.AllDirectories).Where(f => f.Extension is ".css" or ".js" or ".scss" or ".svg").OrderBy(f => f.FullName, StringComparer.Ordinal))
                foreach (var ch in $"{Path.GetRelativePath(dir, f.FullName)}:{f.Length}:{f.LastWriteTimeUtc.Ticks};") mark = unchecked((mark ^ ch) * 1099511628211);
        }
        try { foreach (var (dir, _) in s.Manager.Folders(s, "themes")) Add(dir); foreach (var dir in on) foreach (var part in new[] { "css", "scss", "js" }) Add(Path.Combine(dir, part)); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { /* a file that is being written now is counted next time */ }
        var text = $"{set}-{mark:x}"; Stamps[key] = (DateTime.UtcNow.AddSeconds(10), text); return text;
    }

    /// <summary>Sends modules/{name}/css, js and images. A style sheet whose .scss was changed later is made again first.</summary>
    public static async Task Serve(HttpContext h, Site site, string rel)
    {
        var p = rel.Split('/', 3);
        if (p.Length < 3 || p[1] is not ("css" or "js" or "images") || site.Library.GetValueOrDefault(p[0]) is not { } m || Folder(m) is not { } dir) { h.Response.StatusCode = 404; return; }
        if (p[1] == "css" && Regex.IsMatch(p[2], @"^[\w-]+\.css$")) Refresh(Path.Combine(dir, "scss", Path.ChangeExtension(p[2], ".scss")), Path.Combine(dir, "css", p[2]));
        await Themes.Serve(h, Path.Combine(dir, p[1]), p[2]);
    }

    private static readonly Lock One = new();
    private static void Refresh(string scss, string css)
    {
        if (!File.Exists(scss) || File.Exists(css) && File.GetLastWriteTimeUtc(css).AddSeconds(3) >= File.GetLastWriteTimeUtc(scss)) return;
        try { lock (One) { Directory.CreateDirectory(Path.GetDirectoryName(css)!); File.WriteAllText(css, "/* Made from " + Path.GetFileName(scss) + ". Change that file, not this one. */\n" + Scss.Compile(File.ReadAllText(scss), n => { var f = Path.Combine(Path.GetDirectoryName(scss)!, n + ".scss"); if (!File.Exists(f)) f = Path.Combine(Path.GetDirectoryName(scss)!, "_" + n + ".scss"); return File.Exists(f) ? File.ReadAllText(f) : ""; })); } }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { /* a read-only folder keeps the style sheet it came with */ }
    }
}

/// <summary>The parts of SCSS that the modules use: variables, nesting, &amp;, @media inside a rule, @mixin, @include, @import and // comments.</summary>
public static class Scss
{
    public static string Compile(string src, Func<string, string> import)
    {
        var b = new StringBuilder(); Block(Clean(src, import, 0), [""], new(), new(), b, ""); return b.ToString();
    }

    private static string Clean(string s, Func<string, string> import, int depth)
    {
        s = Regex.Replace(s, @"/\*.*?\*/", "", RegexOptions.Singleline); s = Regex.Replace(s, @"(?<![:""'(\w])//[^\n]*", "");
        return depth > 5 ? s : Regex.Replace(s, @"@import\s+[""']([\w-]+)[""']\s*;", m => Clean(import(m.Groups[1].Value), import, depth + 1));
    }

    private static void Block(string s, List<string> parents, Dictionary<string, string> outer, Dictionary<string, string> mixins, StringBuilder b, string media)
    {
        var vars = new Dictionary<string, string>(outer); var own = new StringBuilder(); var later = new List<Action>();
        string Fill(string x) => Regex.Replace(x, @"\#\{\s*\$([\w-]+)\s*\}|\$([\w-]+)", m => vars.GetValueOrDefault(m.Groups[1].Value + m.Groups[2].Value, m.Value));
        for (var i = 0; i < s.Length;)
        {
            // Read up to the end of a line of settings, or to the start of a rule.
            var at = i; var paren = 0; while (at < s.Length && (paren > 0 || s[at] is not (';' or '{'))) { if (s[at] == '#' && at + 1 < s.Length && s[at + 1] == '{') { at = s.IndexOf('}', at); if (at < 0) return; } else if (s[at] == '(') paren++; else if (s[at] == ')') paren--; at++; }
            var head = s[i..Math.Min(at, s.Length)].Trim();
            if (at >= s.Length || s[at] == ';')
            {
                i = at + 1; if (head == "") continue;
                if (Regex.Match(head, @"^\$([\w-]+)\s*:\s*(.+)$", RegexOptions.Singleline) is { Success: true } v) vars[v.Groups[1].Value] = Fill(v.Groups[2].Value.Replace("!default", "").Trim());
                else if (Regex.Match(head, @"^@include\s+([\w-]+)") is { Success: true } inc) { if (mixins.TryGetValue(inc.Groups[1].Value, out var body)) { var copy = new StringBuilder(); Block(body, parents, vars, mixins, copy, media); later.Add(() => b.Append(copy)); } }
                else own.Append(Fill(head)).Append(';');
                continue;
            }
            var d = 0; var end = at; for (; end < s.Length; end++) { if (s[end] == '{') d++; else if (s[end] == '}' && --d == 0) break; }
            var inner = s[(at + 1)..Math.Min(end, s.Length)]; i = end + 1; var name = Fill(head);
            if (Regex.Match(name, @"^@mixin\s+([\w-]+)") is { Success: true } mix) { mixins[mix.Groups[1].Value] = inner; continue; }
            var snapshot = vars;
            if (name.StartsWith("@media") || name.StartsWith("@supports")) later.Add(() => { var x = new StringBuilder(); Block(inner, parents, snapshot, mixins, x, name); if (x.Length > 0) b.Append(name).Append('{').Append(x).Append("}\n"); });
            else if (name.StartsWith('@')) later.Add(() => b.Append(name).Append('{').Append(Fill(inner)).Append("}\n"));
            else
            {
                var next = (from o in parents from n in name.Split(',') let t = n.Trim() select t.Contains('&') ? t.Replace("&", o) : o == "" ? t : o + " " + t).ToList();
                later.Add(() => Block(inner, next, snapshot, mixins, b, media));
            }
        }
        if (own.Length > 0) b.Append(parents is [""] ? ":root" : string.Join(",", parents)).Append('{').Append(own).Append("}\n");
        foreach (var x in later) x();
    }
}
