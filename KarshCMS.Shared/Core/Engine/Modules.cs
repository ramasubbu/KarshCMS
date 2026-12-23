namespace KarshCMS.Core.Engine;

public sealed class FieldDef
{
    public string Name = "", Type = "text", Arg = "", Label = "", Source = "";
    public bool Custom;
    public Dictionary<string, string> Attr = new(StringComparer.OrdinalIgnoreCase);
    public bool Has(string flag) => Attr.ContainsKey(flag);
    public string A(string k, string def = "") => Attr.TryGetValue(k, out var v) ? v : def;
    public bool Required => Has("required");
    public bool Computed => Type is "formula" or "sum" or "count" or "auto";
    public bool Numeric => Type is "int" or "decimal" or "money" or "percent" or "formula" or "sum" or "count";
    public bool Money => Type == "money" || Has("money");
    public bool IsRef => Type is "ref" or "user";
    public bool Long => Type is "long" or "html" or "code";
    public string[] Options => Arg.Split('|', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
    public string DbType => Type switch
    {
        "int" or "bool" or "ref" or "user" or "count" => "int",
        "decimal" or "money" or "percent" or "sum" => "dec",
        "formula" => Has("text") ? "str" : "dec",
        "long" or "html" or "code" or "secret" or "tags" => "text",
        _ => "str"
    };
}

public sealed class EntityDef
{
    public static readonly string[] Reserved = ["id", "title", "published", "uid", "lang", "alias", "parent_id", "created", "changed"];
    public string Name = "", Module = "", Label = "", Plural = "";
    /// <summary>For read-only record types made from a query, such as content or form answers in charts.</summary>
    public string Sql = "";
    public string From => Sql == "" ? "{" + Name + "}" : "(" + Sql + ") q";
    public List<FieldDef> Fields = [];
    public Dictionary<string, string> Attr = new(StringComparer.OrdinalIgnoreCase);
    public bool Has(string flag) => Attr.ContainsKey(flag);
    public string A(string k, string def = "") => Attr.TryGetValue(k, out var v) ? v : def;
    public string Parent => A("parent");
    public bool Public => Has("public");
    public string Path => A("path", Name.Replace('_', '-'));
    public FieldDef? F(string n) => Fields.FirstOrDefault(f => f.Name.Equals(n, StringComparison.OrdinalIgnoreCase));
    public FieldDef? Status => Fields.FirstOrDefault(f => f.Type == "status");
    public IEnumerable<FieldDef> ListFields()
    {
        var l = Fields.Where(f => f.Has("list")).ToList();
        return l.Count > 0 ? l : Fields.Where(f => !f.Long && f.Type is not ("secret" or "tags" or "image" or "file") && !f.Has("hidden") && f.Name != "title").Take(6);
    }
}

public sealed record RuleDef(string Label, string Entity, string When, string Each, List<string> Actions);
public sealed record KpiDef(string Label, string Fn, string Entity, string Field, string Where, string Module);
public sealed record ChartDef(string Label, string Entity, string By, string Sum);
public sealed record AiDef(string Label, string Entity, string Prompt);
/// <summary>report "Title" entity columns a,b by field sum c,d where condition</summary>
public sealed record ReportDef(string Title, string Entity, string[] Columns, string By, string[] Sum, string Where);
/// <summary>screen "Title" kind key=value …: a working screen. action "Button" on=entity make=entity set="…": a button that makes the next document.</summary>
public sealed record ScreenDef(string Title, string Kind, Dictionary<string, string> Attr) { public string this[string k] => Attr.GetValueOrDefault(k, ""); public string Slug => EntityStore.Slug(Title); }
/// <summary>remind "Title" entity where condition mail field "Subject" "Text": sent once for each record.</summary>
public sealed record RemindDef(string Title, string Entity, string Where, string To, string Subject, string Text);
public sealed record BulkDef(string Label, string Entity, string Member, string Group);

/// <summary>A module, parsed from its .module file. See docs/MODULES.md for the format.</summary>
public sealed class ModuleDef
{
    public string Name = "", Title = "", Package = "Other", Description = "", Tagline = "", Home = "", Version = "1.0", Text = "", File = "";
    public List<string> Depends = [], Features = [], Styles = [], Scripts = [];
    public List<EntityDef> Entities = [];
    public List<RuleDef> Rules = [];
    public List<KpiDef> Kpis = [];
    public List<ChartDef> Charts = [];
    public List<AiDef> Ai = [];
    public List<BulkDef> Bulk = [];
    public List<ReportDef> Reports = [];
    public List<RemindDef> Reminders = [];
    public List<ScreenDef> Screens = [], Actions = [];
    public List<(string Role, List<(string Op, string[] Entities)> Grants)> Roles = [];
    public List<(string Title, string Path)> Links = [];
    public List<(string Entity, Row Values)> Seeds = [];
    public List<EntityDef> Extends = [];
    public bool Hidden, Core;

    public static List<string> Lex(string s, char sep = ' ')
    {
        var list = new List<string>(); var sb = new StringBuilder(); int depth = 0; var q = false;
        foreach (var c in s)
        {
            if (c == '"') q = !q;
            if (!q && c == '(') depth++;
            if (!q && c == ')') depth--;
            if (!q && depth <= 0 && (c == sep || sep == ' ' && c == '\t'))
            {
                if (sb.Length > 0) list.Add(sb.ToString().Trim());
                sb.Clear();
            }
            else sb.Append(c);
        }
        if (sb.ToString().Trim() != "") list.Add(sb.ToString().Trim());
        return list;
    }

    private static string Unq(string s) => s.Length > 1 && s[0] == '"' && s[^1] == '"' ? s[1..^1] : s;

    private static void Attrs(IEnumerable<string> tokens, Dictionary<string, string> into)
    {
        foreach (var t in tokens)
        {
            var i = t.IndexOf('=');
            if (i > 0) into[t[..i]] = Unq(t[(i + 1)..]); else into[t] = "1";
        }
    }

    public static FieldDef ParseField(string line)
    {
        var t = Lex(line);
        if (t.Count < 2) throw new UserError($"A field needs a name and a type: \"{line}\"");
        var f = new FieldDef { Name = t[0].ToLowerInvariant(), Source = line.Trim() };
        if (!Regex.IsMatch(f.Name, @"^[a-z][a-z0-9_]{0,59}$")) throw new UserError($"\"{t[0]}\" can't be a field name. Use small letters, numbers and _.");
        var m = Regex.Match(t[1], @"^(\w+)(?:\((.*)\))?$", RegexOptions.Singleline);
        if (!m.Success) throw new UserError($"Can't read the field type \"{t[1]}\".");
        f.Type = m.Groups[1].Value.ToLowerInvariant(); f.Arg = m.Groups[2].Value;
        if (!FieldTypes.ContainsKey(f.Type)) throw new UserError($"Unknown field type \"{f.Type}\" on {f.Name}.");
        var rest = t.Skip(2).ToList();
        if (rest.Count > 0 && rest[0].StartsWith('"')) { f.Label = Unq(rest[0]); rest.RemoveAt(0); }
        if (f.Label == "") f.Label = Humanise(f.Name);
        Attrs(rest, f.Attr);
        if (f.Type == "formula" && Expr.Check(f.Arg) is { } err) throw new UserError(err);
        return f;
    }

    public static readonly Dictionary<string, string> FieldTypes = new()
    {
        ["text"] = "Short text", ["long"] = "Long text", ["html"] = "Formatted text", ["int"] = "Whole number", ["decimal"] = "Decimal number",
        ["money"] = "Money", ["percent"] = "Percentage", ["date"] = "Date", ["datetime"] = "Date and time", ["time"] = "Time", ["bool"] = "Yes / no",
        ["select"] = "Choice list", ["status"] = "Workflow status", ["ref"] = "Link to another record", ["user"] = "User", ["image"] = "Image", ["file"] = "File",
        ["email"] = "Email", ["phone"] = "Phone", ["url"] = "Web address", ["color"] = "Colour", ["tags"] = "Tags", ["formula"] = "Formula",
        ["sum"] = "Sum of line items", ["count"] = "Count of line items", ["auto"] = "Automatic number", ["code"] = "Code / raw HTML", ["secret"] = "Secret (encrypted)"
    };

    public static string Humanise(string s)
    {
        s = Regex.Replace(s, "_id$", "").Replace('_', ' ').Trim();
        return s == "" ? s : char.ToUpper(s[0]) + s[1..];
    }

    public static EntityDef ParseEntity(List<string> t, string module)
    {
        if (t.Count < 3) throw new UserError("An entity line needs a name and a \"Label\".");
        var e = new EntityDef { Name = t[1].ToLowerInvariant(), Module = module, Label = Unq(t[2]) };
        if (!Regex.IsMatch(e.Name, @"^[a-z][a-z0-9_]{1,49}$")) throw new UserError($"\"{t[1]}\" can't be an entity name.");
        var rest = t.Skip(3).ToList();
        if (rest.Count > 0 && rest[0].StartsWith('"')) { e.Plural = Unq(rest[0]); rest.RemoveAt(0); } else e.Plural = e.Label + "s";
        Attrs(rest, e.Attr);
        return e;
    }

    public static ModuleDef Parse(string name, string text)
    {
        var d = new ModuleDef { Name = name, Title = Humanise(name), Text = text };
        EntityDef? cur = null;
        var n = 0;
        foreach (var raw in text.Replace("\r", "").Split('\n'))
        {
            n++;
            var line = raw.Trim();
            if (line == "" || line[0] == '#') continue;
            try
            {
                if (char.IsWhiteSpace(raw[0]) && cur != null)
                {
                    var f = ParseField(line);
                    if (EntityDef.Reserved.Contains(f.Name) && f.Name != "title") throw new UserError($"\"{f.Name}\" is a built-in column; choose another name.");
                    if (cur.F(f.Name) != null) throw new UserError($"{cur.Name} has two fields called {f.Name}.");
                    cur.Fields.Add(f);
                    continue;
                }
                cur = null;
                var kv = Regex.Match(line, @"^(name|package|description|tagline|depends|features|home|version|hidden):\s*(.*)$");
                if (kv.Success)
                {
                    var v = kv.Groups[2].Value.Trim();
                    var items = v.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
                    switch (kv.Groups[1].Value)
                    {
                        case "name": d.Title = v; break;
                        case "package": d.Package = v; break;
                        case "description": d.Description = v; break;
                        case "tagline": d.Tagline = v; break;
                        case "depends": d.Depends.AddRange(items); break;
                        case "features": d.Features.AddRange(items); break;
                        case "home": d.Home = v; break;
                        case "version": d.Version = v; break;
                        case "hidden": d.Hidden = true; break;
                    }
                    continue;
                }
                var t = Lex(line);
                switch (t[0])
                {
                    case "extend": cur = new EntityDef { Name = t[1], Module = name }; d.Extends.Add(cur); break;
                    case "entity": cur = ParseEntity(t, name); d.Entities.Add(cur); break;
                    case "rule": d.Rules.Add(ParseRule(line)); break;
                    case "kpi": d.Kpis.Add(ParseKpi(line, name)); break;
                    case "chart":
                    {
                        var m = Regex.Match(line, @"^chart\s+""([^""]+)""\s+(\w+)\s+by\s+(\w+)(?:\s+sum\s+(\w+))?$");
                        if (!m.Success) throw new UserError("Write a chart as: chart \"Label\" entity by field sum field");
                        d.Charts.Add(new(m.Groups[1].Value, m.Groups[2].Value, m.Groups[3].Value, m.Groups[4].Value)); break;
                    }
                    case "ai":
                    {
                        var m = Regex.Match(line, @"^ai\s+""([^""]+)""\s+on\s+(\w+)\s+""([^""]+)""$");
                        if (!m.Success) throw new UserError("Write an AI action as: ai \"Label\" on entity \"prompt\"");
                        d.Ai.Add(new(m.Groups[1].Value, m.Groups[2].Value, m.Groups[3].Value)); break;
                    }
                    case "bulk":
                    {
                        var m = Regex.Match(line, @"^bulk\s+""([^""]+)""\s+(\w+)\s+of\s+(\w+)\s+by\s+(\w+)$");
                        if (!m.Success) throw new UserError("Write a bulk entry screen as: bulk \"Label\" entity of member by group");
                        d.Bulk.Add(new(m.Groups[1].Value, m.Groups[2].Value, m.Groups[3].Value, m.Groups[4].Value)); break;
                    }
                    case "screen" or "action":
                    {
                        var act = t[0] == "action"; var at = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase); Attrs(t.Skip(act ? 2 : 3), at); var def = new ScreenDef(Unq(t[1]), act ? "action" : t[2], at);
                        if (!act && !Pages.Apps.KnownKind(def.Kind)) throw new UserError($"There is no screen kind \"{def.Kind}\".");
                        (act ? d.Actions : d.Screens).Add(def); break;
                    }
                    case "remind":
                    {
                        var m = Regex.Match(line, @"^remind\s+""([^""]+)""\s+(\w+)\s+where\s+(.+?)\s+mail\s+([\w.]+)\s+""([^""]+)""\s+""([^""]+)""$"); if (!m.Success) throw new UserError("Write a reminder as: remind \"Title\" entity where condition mail field \"Subject\" \"Text\"");
                        d.Reminders.Add(new(m.Groups[1].Value, m.Groups[2].Value, m.Groups[3].Value, m.Groups[4].Value, m.Groups[5].Value, m.Groups[6].Value)); break;
                    }
                    case "report":
                    {
                        var m = Regex.Match(line, @"^report\s+""([^""]+)""\s+(\w+)(?:\s+columns\s+([\w,]+))?(?:\s+by\s+(\w+))?(?:\s+sum\s+([\w,]+))?(?:\s+where\s+(.+))?$");
                        if (!m.Success) throw new UserError("Write a report as: report \"Title\" entity columns a,b sum b where condition, or: report \"Title\" entity by field sum b");
                        d.Reports.Add(new(m.Groups[1].Value, m.Groups[2].Value, m.Groups[3].Value.Split(',', StringSplitOptions.RemoveEmptyEntries), m.Groups[4].Value, m.Groups[5].Value.Split(',', StringSplitOptions.RemoveEmptyEntries), m.Groups[6].Value)); break;
                    }
                    case "role":
                    {
                        var m = Regex.Match(line, @"^role\s+""([^""]+)""\s+(.+)$");
                        if (!m.Success) throw new UserError("Write a role as: role \"Name\" view,edit: entity, entity; view: entity");
                        var grants = m.Groups[2].Value.Split(';').Select(g => g.Split(':', 2)).Where(g => g.Length == 2)
                            .SelectMany(g => g[0].Split(',').Select(op => (op.Trim(), g[1].Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)))).ToList();
                        d.Roles.Add((m.Groups[1].Value, grants)); break;
                    }
                    case "link": d.Links.Add((Unq(t[1]), t[2])); break;
                    case "seed":
                    {
                        var m = Regex.Match(line, @"^seed\s+(\w+)\s+(.+)$");
                        foreach (var rec in Lex(m.Groups[2].Value, ';'))
                        {
                            var r = new Row();
                            foreach (var p in Lex(rec, '|')) { var i = p.IndexOf('='); if (i > 0) r[p[..i].Trim()] = Unq(p[(i + 1)..].Trim()); }
                            d.Seeds.Add((m.Groups[1].Value, r));
                        }
                        break;
                    }
                    default: throw new UserError($"Unknown keyword \"{t[0]}\".");
                }
            }
            catch (UserError e) { throw new UserError($"{name}.module, line {n}: {e.Message}"); }
        }
        return d;
    }

    public static RuleDef ParseRule(string line)
    {
        var m = Regex.Match(line, @"^rule\s+""([^""]+)""\s+on\s+(\w+)\s+when\s+(.+?)(?:\s+each\s+(\w+))?\s+do\s+(.+)$");
        if (!m.Success) throw new UserError("Write a rule as: rule \"Label\" on entity when condition do action; action");
        if (Expr.Check(m.Groups[3].Value) is { } err) throw new UserError(err);
        return new(m.Groups[1].Value, m.Groups[2].Value, m.Groups[3].Value, m.Groups[4].Value, Lex(m.Groups[5].Value, ';'));
    }

    public static KpiDef ParseKpi(string line, string module)
    {
        var m = Regex.Match(line, @"^kpi\s+""([^""]+)""\s+(count|sum|avg)\s+(\w+)(?:\.(\w+))?(?:\s+where\s+(.+))?$");
        if (!m.Success) throw new UserError("Write a KPI as: kpi \"Label\" sum entity.field where field = 'x'");
        return new(m.Groups[1].Value, m.Groups[2].Value, m.Groups[3].Value, m.Groups[4].Value, m.Groups[5].Value, module);
    }
}

/// <summary>Finds every module on disk. Shared modules live in /modules, site-only ones in /sites/{site}/modules.</summary>
public static class ModuleLibrary
{
    public static readonly List<string> Errors = [];
    private static readonly Dictionary<string, (DateTime At, ModuleDef Def)> Parsed = [];

    public static Dictionary<string, ModuleDef> Load(params string[] roots)
    {
        var all = new Dictionary<string, ModuleDef>(StringComparer.OrdinalIgnoreCase);
        lock (Errors)
        {
            Errors.Clear();
            foreach (var root in roots.Where(Directory.Exists))
            {
                // modules/{name}/{name}.module with {name}.info beside it. A single file made in the browser has everything in one.
                foreach (var info in Directory.Exists(System.IO.Path.Combine(root, "core")) ? Directory.EnumerateFiles(System.IO.Path.Combine(root, "core"), "*.info", new EnumerationOptions { RecurseSubdirectories = true, MaxRecursionDepth = 1 }) : [])
                    if (Cms.CoreModules.Get(System.IO.Path.GetFileNameWithoutExtension(info)) is { } part) foreach (var (key, v) in ModuleFiles.Lines(File.ReadAllText(info))) { if (key == "name") part.Title = v; else if (key == "description") part.Description = v; }
                foreach (var file in Directory.EnumerateFiles(root, "*.module", new EnumerationOptions { RecurseSubdirectories = true, MaxRecursionDepth = 2 }))
                {
                    var name = System.IO.Path.GetFileNameWithoutExtension(file).ToLowerInvariant();
                    try
                    {
                        // Reading and checking all module files takes a moment, so each is read again only after it changed.
                        var about = System.IO.Path.ChangeExtension(file, ".info"); var at = File.GetLastWriteTimeUtc(file); if (File.Exists(about) && File.GetLastWriteTimeUtc(about) is var at2 && at2 > at) at = at2; ModuleDef d; if (Parsed.TryGetValue(file, out var was) && was.At == at) d = was.Def; else { d = ModuleDef.Parse(name, File.ReadAllText(file)); if (File.Exists(about)) ModuleFiles.Describe(d, File.ReadAllText(about)); d.File = file; d.Core = d.Package == "Core"; Parsed[file] = (at, d); }
                        all[name] = d;
                    }
                    catch (UserError e) { Errors.Add(e.Message); }
                }
            }
        }
        return all;
    }

    /// <summary>The module plus everything it needs, dependencies first.</summary>
    public static List<ModuleDef> WithDependencies(Dictionary<string, ModuleDef> all, IEnumerable<string> names)
    {
        var done = new List<ModuleDef>(); var visiting = new HashSet<string>();
        void Visit(string n)
        {
            if (done.Any(d => d.Name == n) || !visiting.Add(n)) return;
            if (!all.TryGetValue(n, out var m)) throw new UserError($"The module \"{n}\" is missing.");
            foreach (var d in m.Depends) Visit(d);
            done.Add(m);
        }
        foreach (var n in names) Visit(n);
        return done;
    }
}
