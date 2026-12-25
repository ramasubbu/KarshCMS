using AngleSharp.Html.Parser;

namespace KarshCMS.Core.Engine;

public sealed class ListQuery
{
    public string Search = "", Where = "", Sort = "", Group = "";
    public Dictionary<string, string> Filters = [];
    public bool Desc = true, PublishedOnly;
    public int Page = 1, Size = 50;
    public long? Owner;
}

/// <summary>Loads and saves records of every entity type: validation, formulas, line items, numbering and business rules.</summary>
public sealed class EntityStore(Site site)
{
    private Db Db => site.Db;

    // ---- schema ---------------------------------------------------------------------------------
    /// <summary>The columns of a record type's table.</summary>
    public static List<(string, string)> Columns(EntityDef e)
    {
        var cols = new List<(string, string)> { ("id", "pk"), ("title", "str"), ("published", "int"), ("uid", "int"), ("lang", "str"), ("alias", "str"), ("parent_id", "int"), ("created", "int"), ("changed", "int") };
        cols.AddRange(e.Fields.Where(f => f.Name != "title").Select(f => (f.Name, f.DbType))); return cols;
    }
    public async Task Sync(EntityDef e)
    {
        var idx = new List<string> { "alias" };
        if (e.Parent != "") idx.Add("parent_id");
        idx.AddRange(e.Fields.Where(f => f.IsRef || f.Type == "status" || f.Has("unique") || f.Name == e.A("date") || f.Name == "payment_status").Select(f => f.Name)); if (e.Has("owner")) idx.Add("uid"); if (e.Parent == "") idx.Add("title"); if (e.Public) idx.Add("published+id"); idx = idx.Distinct().ToList();
        await Db.Ensure(e.Name, Columns(e), idx);
    }

    public async Task<EntityDef> Def(string name) => await site.Entity(name) ?? throw new UserError($"The record type \"{name}\" isn't available. Is its module enabled?");
    public async Task<List<EntityDef>> Children(EntityDef e) => (await site.Cached("children", async () => (await site.Entities()).Values.Where(c => c.Parent != "").GroupBy(c => c.Parent).ToDictionary(g => g.Key, g => g.ToList()))).GetValueOrDefault(e.Name) ?? [];

    // ---- reading --------------------------------------------------------------------------------
    public Task<Row?> Load(string entity, long id) => Db.Load(entity, id);
    public Task<List<Row>> Lines(string child, long parent) => Db.Query($"SELECT * FROM {{{child}}} WHERE [parent_id]=@p ORDER BY [id]", new { p = parent });
    public Task<Row?> Find(string entity, string field, object? value) => Db.One($"SELECT * FROM {{{entity}}} WHERE [{field}]=@v ORDER BY [id]", new { v = value });

    /// <summary>Translates a small, safe condition language ("status = 'Paid' and date >= monthstart") to SQL.</summary>
    public static string Where(EntityDef e, string where, Row args, long uid = 0)
    {
        var sb = new List<string>();
        foreach (var part in Regex.Split(where.Trim(), @"\s+and\s+", RegexOptions.IgnoreCase).Where(p => p != ""))
        {
            var m = Regex.Match(part, @"^\(?\s*(\w+)\s*(!=|>=|<=|=|>|<|~)\s*(.+?)\s*\)?$");
            if (!m.Success) throw new UserError($"Can't read the condition \"{part}\".");
            var col = m.Groups[1].Value.ToLowerInvariant(); var op = m.Groups[2].Value; var v = m.Groups[3].Value;
            var f = e.F(col);
            if (f == null && !EntityDef.Reserved.Contains(col)) throw new UserError($"{e.Label} has no field \"{col}\".");
            object val = v switch
            {
                "today" => DateTime.Today.ToString("yyyy-MM-dd"),
                "tomorrow" => DateTime.Today.AddDays(1).ToString("yyyy-MM-dd"),
                "week" => DateTime.Today.AddDays(7).ToString("yyyy-MM-dd"),
                "soon" => DateTime.Today.AddDays(30).ToString("yyyy-MM-dd"),
                "monthstart" => new DateTime(DateTime.Today.Year, DateTime.Today.Month, 1).ToString("yyyy-MM-dd"),
                "yearstart" => new DateTime(DateTime.Today.Year, 1, 1).ToString("yyyy-MM-dd"),
                "me" => uid,
                _ => v.Trim('\'', '"')
            };
            var other = val is string s && e.F(s) != null && !v.StartsWith('\'') && !v.StartsWith('"') ? s : null;
            if (other != null) { sb.Add($"COALESCE([{col}],0) {op.Replace("!=", "<>")} COALESCE([{other}],0)"); continue; }
            var p = "w" + args.Count;
            var num = f != null ? f.DbType is "int" or "dec" : col is "id" or "uid" or "published" or "parent_id" or "created" or "changed";
            if (op == "~") { args[p] = "%" + Val.Str(val).ToLowerInvariant() + "%"; sb.Add($"LOWER([{col}]) LIKE @{p}"); continue; }
            args[p] = num ? (f?.DbType == "dec" ? Val.Dec(val) : Val.Lng(val)) : Val.Str(val);
            sb.Add(op == "!=" ? $"([{col}] <> @{p} OR [{col}] IS NULL)" : $"[{col}] {op} @{p}");
        }
        return sb.Count == 0 ? "1=1" : string.Join(" AND ", sb);
    }

    public async Task<(List<Row> Rows, long Total)> List(EntityDef e, ListQuery q)
    {
        var args = new Row(); var w = new List<string> { Where(e, q.Where, args, q.Owner ?? 0) };
        if (q.PublishedOnly) w.Add("[published]=1");
        if (q.Search.Trim() != "")
        {
            args["q"] = "%" + q.Search.Trim().ToLowerInvariant() + "%";
            var cols = e.Fields.Where(f => f.Name != "title" && f.DbType is "str" or "text" && f.Type is not ("secret" or "code" or "image" or "file")).Take(8).Select(f => f.Name).Prepend("title");
            w.Add("(" + string.Join(" OR ", cols.Select(c => $"LOWER([{c}]) LIKE @q")) + ")");
        }
        foreach (var (k, v) in q.Filters.Where(f => f.Value != ""))
        {
            var f = e.F(k); if (f == null && k is not ("parent_id" or "published" or "uid" or "lang")) continue;
            var p = "f" + args.Count;
            if (f?.Type is "date" or "datetime" && v.Contains(".."))
            {
                var r = v.Split("..");
                if (r[0] != "") { args[p + "a"] = r[0]; w.Add($"[{k}] >= @{p}a"); }
                if (r[1] != "") { args[p + "b"] = r[1] + "T99"; w.Add($"[{k}] <= @{p}b"); }
            }
            else if (f?.Type == "tags") { args[p] = "%," + v.ToLowerInvariant() + ",%"; w.Add(Db.Kind == DbKind.Sqlite || Db.Kind == DbKind.Postgres ? $"LOWER(',' || [{k}] || ',') LIKE @{p}" : $"LOWER(CONCAT(',',[{k}],',')) LIKE @{p}"); }
            else { args[p] = f == null ? (k == "lang" ? v : Val.Lng(v)) : f.DbType == "int" ? Val.Lng(v) : f.DbType == "dec" ? Val.Dec(v) : v; w.Add($"[{k}]=@{p}"); }
        }
        if (q.Owner is { } o) { args["owner"] = o; w.Add(await OwnerSql(e)); }
        var where = string.Join(" AND ", w);
        var sort = e.F(q.Sort) != null || EntityDef.Reserved.Contains(q.Sort) ? q.Sort : "id";
        var size = Math.Clamp(q.Size, 1, 100000);
        var rows = await Db.Query($"SELECT * FROM {e.From} WHERE {where} ORDER BY [{sort}] {(q.Desc ? "DESC" : "ASC")}{(sort != "id" ? ",[id] DESC" : "")}{Db.Limit(size, (Math.Max(q.Page, 1) - 1) * size)}", args);
        // Counting is a second full search, so it is done only when there is more than one page.
        var total = q.Page <= 1 && rows.Count < size ? rows.Count : Val.Lng(await Db.Scalar($"SELECT COUNT(*) FROM {e.From} WHERE {where}", args));
        await AddRefTitles(e, rows);
        return (rows, total);
    }

    /// <summary>SQL that limits a list to the records a person owns. owner=field, or owner=ref.field for one hop.</summary>
    public async Task<string> OwnerSql(EntityDef e)
    {
        var own = e.A("owner");
        if (own.Contains('.') && e.F(own.Split('.')[0]) is { } rf && await site.Entity(rf.Arg) is { } target && target.F(own.Split('.')[1]) is { } uf)
            return $"([uid]=@owner OR [{rf.Name}] IN (SELECT [id] FROM {{{target.Name}}} WHERE [{uf.Name}]=@owner))";
        return e.F(own) is { } f ? $"([uid]=@owner OR [{f.Name}]=@owner)" : "[uid]=@owner";
    }

    public async Task<bool> Owns(EntityDef e, long id, long uid) =>
        uid > 0 && await Db.Scalar($"SELECT [id] FROM {e.From} WHERE [id]=@id AND {await OwnerSql(e)}", new { id, owner = uid }) != null;

    /// <summary>Whether visitors may see this record: published, and inside the type's public filter.</summary>
    public async Task<bool> IsPublic(EntityDef e, Row r)
    {
        if (!r.B("published")) return false;
        if (e.A("publicwhere") == "") return true;
        var args = new Row { ["id"] = r.L("id") };
        return await Db.Scalar($"SELECT [id] FROM {e.From} WHERE [id]=@id AND {Where(e, e.A("publicwhere"), args)}", args) != null;
    }

    /// <summary>Adds field__title for every reference so screens can show names instead of ids.</summary>
    public async Task AddRefTitles(EntityDef e, List<Row> rows)
    {
        if (rows.Count == 0) return;
        foreach (var f in e.Fields.Where(f => f.IsRef))
        {
            var ids = rows.Select(r => r.L(f.Name)).Where(i => i > 0).Distinct().ToList();
            if (ids.Count == 0) continue;
            var user = f.Type == "user";
            if (!user && await site.Entity(f.Arg) == null) continue;
            var map = new Dictionary<long, string>();
            foreach (var chunk in ids.Chunk(500))
                foreach (var r in await Db.Query($"SELECT [id],{(user ? "[name]" : "[title]")} AS t FROM {{{(user ? "users" : f.Arg)}}} WHERE [id] IN ({string.Join(",", chunk)})"))
                    map[r.L("id")] = r.S("t");
            foreach (var r in rows) r[f.Name + "__title"] = map.GetValueOrDefault(r.L(f.Name), "");
        }
    }

    public async Task<decimal> Aggregate(KpiDef k, long uid = 0)
    {
        if (await site.Entity(k.Entity) is not { } e) return 0;
        var args = new Row(); var w = Where(e, k.Where, args, uid);
        var fn = k.Fn == "count" ? "COUNT(*)" : $"{k.Fn.ToUpperInvariant()}([{k.Field}])";
        if (k.Fn != "count" && e.F(k.Field) == null) throw new UserError($"KPI \"{k.Label}\": no field {k.Field}.");
        return Val.Dec(await Db.Scalar($"SELECT {fn} FROM {e.From} WHERE {w}", args));
    }

    public async Task<List<(string Label, decimal Value)>> Group(ChartDef c)
    {
        if (await site.Entity(c.Entity) is not { } e || e.F(c.By) is not { } f) return [];
        var val = c.Sum == "" ? "COUNT(*)" : $"SUM([{c.Sum}])";
        if (f.Type is "date" or "datetime")
        {
            var from = DateTime.Today.AddDays(-13);
            var day = Db.Kind == DbKind.SqlServer ? $"LEFT([{f.Name}],10)" : $"SUBSTR([{f.Name}],1,10)";
            var got = (await Db.Query($"SELECT {day} AS k, {val} AS v FROM {e.From} WHERE [{f.Name}]>=@d GROUP BY {day}", new { d = from.ToString("yyyy-MM-dd") })).ToDictionary(r => r.S("k"), r => r.D("v"));
            return Enumerable.Range(0, 14).Select(i => from.AddDays(i)).Select(d => (d.ToString("d MMM", Locale.Now), got.GetValueOrDefault(d.ToString("yyyy-MM-dd")))).ToList();
        }
        var rows = await Db.Query($"SELECT [{f.Name}], {val} AS v FROM {e.From} GROUP BY [{f.Name}] ORDER BY v DESC{Db.Limit(8)}");
        await AddRefTitles(new EntityDef { Fields = [f] }, rows);
        return rows.Select(r => (f.IsRef ? r.S(f.Name + "__title") : r.S(f.Name), r.D("v"))).Select(x => (x.Item1 == "" ? "Not set" : x.Item1, x.Item2)).ToList();
    }

    // ---- computing ------------------------------------------------------------------------------
    public object? Normalise(FieldDef f, object? v)
    {
        var s = Val.Str(v).Trim();
        switch (f.Type)
        {
            case "int" or "count": return s == "" ? null : Val.Lng(v);
            case "ref" or "user": return Val.Lng(v) is var id && id > 0 ? id : null;
            case "bool": return Val.Bool(v) ? 1L : 0L;
            case "decimal" or "money" or "percent" or "sum": return s == "" ? null : Val.Dec(v);
            case "formula": return f.Has("text") ? s : Val.Dec(v);
            case "html": return Html.Clean(Val.Str(v));
            case "long" or "code": return Val.Str(v);
            case "tags": return string.Join(",", s.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Distinct());
            case "datetime": return s.Length > 16 ? s[..16] : s;
            case "secret": return s.StartsWith("enc:") ? s : site.Encrypt(s);
            case "url": return s == "" || Regex.IsMatch(s, @"^(https?://|/|mailto:|tel:)", RegexOptions.IgnoreCase) ? Cut(s) : Cut("https://" + s);
            default: return Cut(s);
        }
        static string Cut(string x) => x.Length > 255 ? x[..255] : x;
    }

    /// <summary>Variables for expressions: own fields, ref.field, parent.field and $old.field.</summary>
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, string[]> Links = new();
    private async Task<Expr.Lookup> Vars(EntityDef e, Row row, Row? old, Row? parent, bool deleted, IEnumerable<string> exprs, EntityDef? parentDef = null)
    {
        var refs = new Dictionary<string, Row?>(StringComparer.OrdinalIgnoreCase);
        async Task Collect(EntityDef def, Row r, string prefix, IEnumerable<string> names)
        {
            foreach (var n in names)
            {
                var key = prefix + n;
                if (!refs.ContainsKey(key) && def.F(n) is { IsRef: true } f && r.L(n) > 0)
                    refs[key] = f.Type == "user" ? await Db.One("SELECT [id],[name],[email] FROM {users} WHERE [id]=@id", new { id = r.L(n) }) : await site.Entity(f.Arg) != null ? await Load(f.Arg, r.L(n)) : null;
            }
        }
        var dotted = exprs.SelectMany(x => Links.GetOrAdd(x, y => Regex.Matches(Regex.Replace(y, @"'[^']*'", ""), @"\b[a-z_]\w*(?:\.\w+)+").Select(m => m.Value).ToArray())).Distinct().ToList();
        await Collect(e, row, "", dotted.Where(d => !d.StartsWith("parent.")).Select(d => d.Split('.')[0]));
        // Two steps, such as admission.bed.title.
        foreach (var d2 in dotted.Where(d => !d.StartsWith("parent.") && d.Count(ch => ch == '.') == 2).Select(d => d.Split('.')).DistinctBy(d => d[0] + "." + d[1]))
            if (refs.GetValueOrDefault(d2[0]) is { } mid && e.F(d2[0]) is { Type: "ref" } mf && await site.Entity(mf.Arg) is { } md) await Collect(md, mid, d2[0] + ".", [d2[1]]);
        if (parent != null && parentDef != null) await Collect(parentDef, parent, "parent.", dotted.Where(d => d.StartsWith("parent.") && d.Count(c => c == '.') > 1).Select(d => d.Split('.')[1]));
        return n =>
        {
            if (n == "$new") return old == null && !deleted;
            if (n == "$deleted") return deleted;
            if (n.StartsWith("$old.")) return old == null ? null : Typed(e, old, n[5..]);
            if (n.StartsWith("parent."))
            {
                var rest = n[7..]; var dot = rest.IndexOf('.');
                if (dot > 0) return refs.GetValueOrDefault("parent." + rest[..dot])?.Get(rest[(dot + 1)..]);
                return parent == null ? null : parentDef != null ? Typed(parentDef, parent, rest) : parent.Get(rest);
            }
            var i = n.LastIndexOf('.');
            if (i > 0) return refs.GetValueOrDefault(n[..i]) is { } rr ? rr.Get(n[(i + 1)..]) : null;
            return Typed(e, row, n);
        };
    }

    /// <summary>Works out one expression for a record.</summary>
    public async Task<object?> Eval(EntityDef e, Row row, string expr) => Expr.Eval(expr, await Vars(e, row, null, null, false, [expr]));

    /// <summary>Puts a record's values in place of {field} and {link.field}.</summary>
    public async Task<string> FillText(EntityDef e, Row row, string text)
    {
        foreach (Match x in Regex.Matches(text, @"\{([\w.]+)\}")) { var f = e.F(x.Groups[1].Value); var v = f is { IsRef: true } ? row.S(f.Name + "__title") : Val.Str(await Eval(e, row, x.Groups[1].Value)); if (f?.Type is "date" or "datetime" && DateTime.TryParse(v, CultureInfo.InvariantCulture, out var d)) v = d.ToString(f.Type == "date" ? "d MMMM yyyy" : "d MMMM yyyy, h:mm tt", CultureInfo.InvariantCulture); text = text.Replace(x.Value, v); }
        return text;
    }

    /// <summary>Fills a new record from another: "field = expression; field = expression".</summary>
    public async Task<Row> Map(EntityDef e, Row row, string set)
    {
        var pairs = ModuleDef.Lex(set, ';').Select(p => (Key: p[..Math.Max(0, p.IndexOf('='))].Trim(), Expr: p[(p.IndexOf('=') + 1)..].Trim())).Where(p => p.Key != "").ToList();
        var v = await Vars(e, row, null, null, false, pairs.Select(p => p.Expr)); var into = new Row(); foreach (var (k, x) in pairs) into[k] = Expr.Eval(x, v); return into;
    }

    private static object? Typed(EntityDef e, Row r, string n)
    {
        var v = r.Get(n);
        if (e.F(n) is { } f) return f.DbType is "int" or "dec" ? v == null ? null : Val.Dec(v) : Val.Str(v);
        return n is "id" or "uid" or "parent_id" or "created" or "published" ? Val.Dec(v) : v;
    }

    /// <summary>Applies autofill, line totals and formulas in memory. Used for saving and for live previews.</summary>
    public async Task Compute(EntityDef e, Row row, Dictionary<string, List<Row>>? lines, Row? parent = null, EntityDef? parentDef = null)
    {
        foreach (var f in e.Fields.Where(f => f.Has("from") && !row.Has(f.Name)))
        {
            var p = f.A("from").Split('.');
            if (p.Length == 2 && e.F(p[0]) is { IsRef: true } rf && row.L(p[0]) > 0 && await site.Entity(rf.Arg) != null && await Load(rf.Arg, row.L(p[0])) is { } src)
                row[f.Name] = src.Get(p[1]);
        }
        var children = await Children(e);
        if (lines != null)
            foreach (var c in children)
                if (lines.TryGetValue(c.Name, out var ls))
                    foreach (var l in ls) await Compute(c, l, null, row, e);
        var formulas = e.Fields.Where(f => f.Type == "formula").ToList();
        foreach (var f in e.Fields.Where(f => f.Type is "sum" or "count"))
        {
            var p = f.Arg.Split('.'); var child = p[0].Trim();
            List<Row> ls = lines != null && lines.TryGetValue(child, out var given) ? given : row.L("id") > 0 && await site.Entity(child) != null ? await Lines(child, row.L("id")) : [];
            row[f.Name] = f.Type == "count" ? ls.Count : ls.Sum(l => l.D(p[1].Trim()));
        }
        if (formulas.Count == 0) return;
        var vars = await Vars(e, row, null, parent, false, formulas.Select(f => f.Arg), parentDef);
        foreach (var f in formulas) row[f.Name] = Normalise(f, Expr.Eval(f.Arg, vars));
    }

    public async Task<string> TitleOf(EntityDef e, Row row)
    {
        if (e.F("title") != null) return row.S("title");
        var t = e.A("title");
        if (t == "") t = e.Fields.FirstOrDefault(f => f.Type is "text" or "auto" or "ref")?.Name ?? "";
        if (t == "") return e.Label;
        var parts = new List<string>();
        foreach (var n in t.Split('+'))
        {
            var f = e.F(n.Trim());
            if (f == null) continue;
            if (f.IsRef)
            {
                var one = new List<Row> { new() { [f.Name] = row.Get(f.Name) } };
                await AddRefTitles(new EntityDef { Fields = [f] }, one);
                parts.Add(one[0].S(f.Name + "__title"));
            }
            else parts.Add(row.S(f.Name));
        }
        var s = string.Join(" ", parts.Where(p => p != ""));
        return s == "" ? e.Label : s.Length > 250 ? s[..250] : s;
    }

    // ---- writing --------------------------------------------------------------------------------
    public async Task<long> Save(string entity, Row input, long id = 0, Dictionary<string, List<Row>>? lines = null, long uid = 0, int depth = 0, bool fromParent = false, Row? parent = null, EntityDef? parentDef = null)
    {
        if (depth > 8) throw new UserError("Business rules are calling each other in a loop.");
        var e = await Def(entity);
        if (entity == "sys_rule") ModuleDef.ParseRule($"rule \"x\" on {input.S("entity")} when {input.S("condition")} do {input.S("actions").Replace("\n", ";")}");
        await Db.Tx(async () =>
        {
            var old = id > 0 ? await Db.Load(entity, id, true) ?? throw new NotFound() : null;
            var row = old == null ? new Row() : new Row(old);
            foreach (var f in e.Fields)
            {
                if (f.Computed) continue;
                if (input.ContainsKey(f.Name))
                {
                    if (f.Type == "secret" && !input.Has(f.Name)) continue;
                    row[f.Name] = Normalise(f, input[f.Name]);
                }
                else if (old == null) row[f.Name] = Normalise(f, null);
                if (old == null && (!row.Has(f.Name) || f.Type == "bool" && !input.ContainsKey(f.Name)))
                {
                    var d = f.A("default");
                    if (d == "" && f.Type == "status") d = f.Options.FirstOrDefault() ?? "";
                    if (d != "") row[f.Name] = Normalise(f, d switch { "today" => DateTime.Today.ToString("yyyy-MM-dd"), "now" => DateTime.Now.ToString(f.Type == "time" ? "HH:mm" : "yyyy-MM-ddTHH:mm"), "me" => uid, _ => d });
                }
            }
            foreach (var k in new[] { "published", "lang", "alias", "parent_id" }) if (input.ContainsKey(k)) row[k] = k is "published" or "parent_id" ? Val.Lng(input[k]) : input.S(k);
            await Compute(e, row, lines, parent, parentDef);
            foreach (var f in e.Fields)
            {
                if (f.Required && !f.Computed && !row.Has(f.Name)) throw new UserError($"{e.Label}: {f.Label} is required.");
                if (f.Type == "email" && row.Has(f.Name) && !Regex.IsMatch(row.S(f.Name), @"^[^@\s]+@[^@\s]+\.[^@\s]+$")) throw new UserError($"{f.Label}: \"{row.S(f.Name)}\" isn't an email address.");
                if (f.Has("unique") && row.Has(f.Name) && await Db.Scalar($"SELECT [id] FROM {{{entity}}} WHERE [{f.Name}]=@v AND [id]<>@id", new { v = row[f.Name], id }) != null)
                    throw new UserError($"Another {e.Label.ToLowerInvariant()} already has {f.Label.ToLowerInvariant()} \"{row.S(f.Name)}\".");
                if (f.Type == "auto" && !row.Has(f.Name)) row[f.Name] = f.Arg + (await NextNumber(entity + "." + f.Name)).ToString("00000");
            }
            row["title"] = await TitleOf(e, row);
            if (!row.Has("alias") && e.Public) row["alias"] = await FreeAlias(e, Slug(row.S("title")), id);
            row["changed"] = Site.Now;
            row.Remove("id");
            if (old == null)
            {
                row["created"] = Site.Now; row["uid"] = uid;
                if (!input.ContainsKey("published")) row["published"] = 1L;
                id = await Db.Insert(entity, row);
            }
            else await Db.Update(entity, id, row);
            row["id"] = id;

            var children = await Children(e);
            foreach (var c in children)
            {
                if (lines == null || !lines.TryGetValue(c.Name, out var ls)) continue;
                var keep = ls.Select(l => l.L("id")).Where(i => i > 0).ToHashSet();
                foreach (var gone in (await Lines(c.Name, id)).Where(l => !keep.Contains(l.L("id")))) await Delete(c.Name, gone.L("id"), uid, depth + 1, true);
                foreach (var l in ls)
                {
                    if (l.L("id") > 0 && !await IsLine(c.Name, l.L("id"), id)) continue;
                    l["parent_id"] = id;
                    l["id"] = await Save(c.Name, l, l.L("id"), null, uid, depth + 1, true, row, e);
                }
            }
            await RunRules(e, row, old, false, uid, depth);
            await Trail.Saved(site, e, row, old, uid);
            if (!fromParent && e.Parent != "" && row.L("parent_id") > 0) await Recalc(e.Parent, row.L("parent_id"), uid, depth);
        });
        if (entity.StartsWith("sys_")) site.Invalidate(); else site.PageCache.Clear();
        return id;
    }

    private async Task<bool> IsLine(string child, long id, long parent) =>
        await Db.Scalar($"SELECT [id] FROM {{{child}}} WHERE [id]=@id AND [parent_id]=@p", new { id, p = parent }) != null;

    public Task<long> Recalc(string entity, long id, long uid = 0, int depth = 0) => Save(entity, new Row(), id, null, uid, depth + 1);

    public async Task Delete(string entity, long id, long uid = 0, int depth = 0, bool fromParent = false)
    {
        var e = await Def(entity);
        await Db.Tx(async () =>
        {
            var row = await Load(entity, id); if (row == null) return;
            foreach (var c in await Children(e))
                foreach (var l in await Lines(c.Name, id)) await Delete(c.Name, l.L("id"), uid, depth + 1, true);
            await RunRules(e, row, row, true, uid, depth);
            await Db.Exec($"DELETE FROM {{{entity}}} WHERE [id]=@id", new { id });
            if (!fromParent && e.Parent != "" && row.L("parent_id") > 0) await Recalc(e.Parent, row.L("parent_id"), uid, depth);
        });
        if (entity.StartsWith("sys_")) site.Invalidate(); else site.PageCache.Clear();
    }

    public async Task<long> NextNumber(string name)
    {
        if (await Db.Exec("UPDATE {sequence} SET [val]=[val]+1 WHERE [name]=@n", new { n = name }) == 0)
            await Db.Exec("INSERT INTO {sequence} ([name],[val]) VALUES (@n,1)", new { n = name });
        return Val.Lng(await Db.Scalar("SELECT [val] FROM {sequence} WHERE [name]=@n", new { n = name }));
    }

    private async Task<string> FreeAlias(EntityDef e, string slug, long id)
    {
        if (slug == "") slug = "item";
        for (var i = 0; ; i++)
        {
            var a = i == 0 ? slug : $"{slug}-{i + 1}";
            if (await Db.Scalar($"SELECT [id] FROM {e.From} WHERE [alias]=@a AND [id]<>@id", new { a, id }) == null) return a;
        }
    }

    public static string Slug(string s)
    {
        s = Regex.Replace(s.ToLowerInvariant(), @"[^\p{L}\p{M}\p{N}]+", "-").Trim('-');
        return s.Length > 80 ? s[..80].Trim('-') : s;
    }

    // ---- rules ----------------------------------------------------------------------------------
    private async Task RunRules(EntityDef e, Row row, Row? old, bool deleted, long uid, int depth)
    {
        foreach (var r in (await site.Rules()).Where(r => r.Entity == e.Name))
        {
            var vars = await Vars(e, row, old, null, deleted, [r.When]);
            if (!Val.Bool(Expr.Eval(r.When, vars))) continue; if (r.Each == "") { await Hold(e, row, r.Actions); vars = await Vars(e, row, old, null, deleted, r.Actions.Append(r.When)); }
            if (r.Each == "") foreach (var a in r.Actions) await Act(a, e, row, vars, uid, depth);
            else
            {
                var ce = await Def(r.Each);
                foreach (var line in await Lines(r.Each, row.L("id")))
                {
                    await Hold(ce, line, r.Actions); var lv = await Vars(ce, line, null, row, false, r.Actions, e);
                    foreach (var a in r.Actions) await Act(a, ce, line, lv, uid, depth);
                }
            }
        }
    }

    /// <summary>Holds the records that a rule is about to change, so two people selling the last item at once can't both succeed. SQLite already lets only one person write at a time.</summary>
    private async Task Hold(EntityDef e, Row row, List<string> actions)
    {
        if (Db.Kind == DbKind.Sqlite) return; foreach (var name in actions.Select(a => Regex.Match(a, @"^(?:add|set)\s+(\w+)\.\w+[\s=]")).Where(m => m.Success).Select(m => m.Groups[1].Value).Distinct()) if (e.F(name) is { Type: "ref" } f && row.L(name) > 0 && await site.Entity(f.Arg) != null) await Db.Load(f.Arg, row.L(name), true);
    }

    /// <summary>The values that pick one record: "product = product, store = parent.store". Nothing when one of them is empty.</summary>
    private Row? Keys(EntityDef e, string text, Expr.Lookup v)
    {
        var d = new Row(); foreach (var a in ModuleDef.Lex(text, ',')) { var i = a.IndexOf('='); var k = a[..i].Trim(); var x = Expr.Eval(a[(i + 1)..], v); if (Val.Str(x) is "" or "0") return null; d[k] = e.F(k) is { } f ? Normalise(f, x) : k == "uid" ? Val.Lng(x) : x; } return d;
    }
    private Task<Row?> FindBy(EntityDef e, Row by) => Db.One($"SELECT * FROM {{{e.Name}}} WHERE {string.Join(" AND ", by.Keys.Select(k => $"[{k}]=@{k}"))} ORDER BY [id]", by);

    private async Task Act(string action, EntityDef e, Row row, Expr.Lookup v, long uid, int depth)
    {
        var (verb, rest) = action.Split(' ', 2) is { Length: 2 } p ? (p[0], p[1].Trim()) : (action, "");
        string Fill(string s) => Regex.Replace(s, @"\{([\w.]+)\}", m => Val.Str(v(m.Groups[1].Value)));
        switch (verb)
        {
            case "add" or "set":
            {
                var m = Regex.Match(rest, @"^(?:([\w]+(?:\.\w+)?)\.)?(\w+)\s*=?\s*(.+)$");
                if (!m.Success) throw new UserError($"Can't read the action \"{action}\".");
                var target = m.Groups[1].Value; var field = m.Groups[2].Value; var val = Expr.Eval(m.Groups[3].Value, v);
                if (target == "")
                {
                    if (verb == "add") val = row.D(field) + Val.Dec(val);
                    row[field] = e.F(field) is { } own ? Normalise(own, val) : val;
                    await Db.Update(e.Name, row.L("id"), new Row { [field] = row[field] });
                    return;
                }
                string te; long tid;
                if (target == "parent") { te = e.Parent; tid = row.L("parent_id"); }
                else if (target.StartsWith("parent.")) { var pe = await Def(e.Parent); te = pe.F(target[7..])?.Arg ?? ""; tid = Val.Lng(v(target)); }
                else if (target.Contains('.')) { var hop = target.Split('.'); te = (await site.Entity(e.F(hop[0])?.Arg ?? ""))?.F(hop[1])?.Arg ?? ""; tid = Val.Lng(v(target)); }
                else { te = e.F(target)?.Arg ?? ""; tid = row.L(target); }
                if (te == "" || tid <= 0) return;
                var t = await Load(te, tid); if (t == null) return;
                await Save(te, new Row { [field] = verb == "add" ? t.D(field) + Val.Dec(val) : val }, tid, null, uid, depth + 1);
                return;
            }
            case "create":
            {
                var m = Regex.Match(rest, @"^(\w+)\s+(.+)$");
                var values = new Row();
                foreach (var a in ModuleDef.Lex(m.Groups[2].Value, ',')) { var i = a.IndexOf('='); values[a[..i].Trim()] = Expr.Eval(a[(i + 1)..], v); }
                if (await site.Entity(m.Groups[1].Value) != null) await Save(m.Groups[1].Value, values, 0, null, uid, depth + 1);
                return;
            }
            case "require":
            {
                var m = Regex.Match(rest, @"^(.+?)\s+""([^""]+)""$");
                if (!Val.Bool(Expr.Eval(m.Groups[1].Value, v))) throw new UserError(Fill(m.Groups[2].Value));
                return;
            }
            case "mail":
            {
                var m = Regex.Match(rest, @"^(\S+)\s+""([^""]+)""\s+""([^""]+)""$");
                if (!m.Success) throw new UserError($"Can't read the action \"{action}\".");
                var to = m.Groups[1].Value.Contains('@') ? m.Groups[1].Value : Val.Str(v(m.Groups[1].Value));
                if (to.Contains('@')) await Mail.Queue(site, to, Fill(m.Groups[2].Value), Fill(m.Groups[3].Value), e.Module);
                return;
            }
            // tally stock.qty -qty by product = product, store = parent.store [only] [min 0 "message"]: changes a figure kept for each combination, and starts it when there is none yet.
            case "tally":
            {
                var m = Regex.Match(rest, @"^(\w+)\.(\w+)\s+(.+?)\s+by\s+(.+?)(\s+only)?(?:\s+min\s+(\S+)\s+""([^""]+)"")?$"); if (!m.Success) throw new UserError($"Can't read the action \"{action}\".");
                if (await site.Entity(m.Groups[1].Value) is not { } te) return; var by = Keys(te, m.Groups[4].Value, v); var change = Val.Dec(Expr.Eval(m.Groups[3].Value, v)); if (by == null || change == 0) return;
                var have = await FindBy(te, by); if (have == null && m.Groups[5].Success) return; var now = (have?.D(m.Groups[2].Value) ?? 0) + change;
                if (m.Groups[6].Success && now < Val.Dec(m.Groups[6].Value)) throw new UserError(Fill(m.Groups[7].Value));
                var into = have == null ? new Row(by) : new Row(); into[m.Groups[2].Value] = now; await Save(te.Name, into, have?.L("id") ?? 0, null, uid, depth + 1); return;
            }
            // fetch store = staff.store by person = cashier: looks a value up in another record type.
            case "fetch":
            {
                var m = Regex.Match(rest, @"^(\w+)\s*=\s*(\w+)\.(\w+)\s+by\s+(.+)$"); if (!m.Success) throw new UserError($"Can't read the action \"{action}\".");
                if (await site.Entity(m.Groups[2].Value) is not { } te || Keys(te, m.Groups[4].Value, v) is not { } by || await FindBy(te, by) is not { } found) return; var f = m.Groups[1].Value;
                row[f] = e.F(f) is { } own ? Normalise(own, found.Get(m.Groups[3].Value)) : found.Get(m.Groups[3].Value); await Db.Update(e.Name, row.L("id"), new Row { [f] = row[f] }); return;
            }
            // consume recipe.dish = dish times qty take recipe_item.stock_item use_qty: uses up what a recipe lists.
            case "consume":
            {
                var m = Regex.Match(rest, @"^(\w+)\.(\w+)\s*=\s*([\w.]+)\s+times\s+([\w.]+)\s+take\s+(\w+)\.(\w+)\s+(\w+)$"); if (!m.Success) throw new UserError($"Can't read the action \"{action}\".");
                if (await site.Entity(m.Groups[1].Value) is not { } list || await site.Entity(m.Groups[5].Value) is not { } part || part.F(m.Groups[6].Value) is not { Type: "ref" } to || await FindBy(list, new Row { [m.Groups[2].Value] = Val.Lng(v(m.Groups[3].Value)) }) is not { } recipe) return; var times = Val.Dec(v(m.Groups[4].Value));
                foreach (var l in await Lines(part.Name, recipe.L("id"))) if (l.L(to.Name) > 0 && l.D(m.Groups[7].Value) != 0 && await Db.Load(to.Arg, l.L(to.Name), true) is { } item) await Save(to.Arg, new Row { ["stock"] = item.D("stock") - l.D(m.Groups[7].Value) * times }, item.L("id"), null, uid, depth + 1);
                return;
            }
            case "notify":
            {
                var m = Regex.Match(rest, @"^([\w.]+)\s+""([^""]+)""$"); if (!m.Success) throw new UserError($"Can't read the action \"{action}\".");
                await Trail.Notify(site, Val.Lng(v(m.Groups[1].Value)), Fill(m.Groups[2].Value), $"record/{e.Name}/{row.L("id")}"); return;
            }
            case "post":
            {
                if (await site.Entity("acc_voucher") == null) return;
                var m = Regex.Match(rest, @"^""([^""]+)""\s+(.+)$");
                var lines = new List<Row>();
                foreach (Match x in Regex.Matches(m.Groups[2].Value, @"\b(dr|cr)\s+(?:""([^""]+)""|([\w.]+))\s+(.+?)(?=\s+(?:dr|cr)\s|$)"))
                {
                    var amt = Math.Round(Val.Dec(Expr.Eval(x.Groups[4].Value, v)), 2);
                    if (amt == 0) continue;
                    var ledger = x.Groups[2].Success ? x.Groups[2].Value : Val.Str(v(x.Groups[3].Value));
                    var dr = x.Groups[1].Value == "dr"; if (amt < 0) { dr = !dr; amt = -amt; }
                    lines.Add(new Row { ["ledger"] = await Ledger(ledger, uid), ["debit"] = dr ? amt : 0m, ["credit"] = dr ? 0m : amt });
                }
                if (lines.Count == 0) return;
                await Save("acc_voucher", new Row { ["vtype"] = m.Groups[1].Value, ["vdate"] = DateTime.Today.ToString("yyyy-MM-dd"), ["narration"] = $"{e.Label} {row.S("title")}", ["source"] = e.Name + ":" + row.L("id"), ["state"] = "Posted" },
                    0, new() { ["acc_entry"] = lines }, uid, depth + 1);
                return;
            }
            default: throw new UserError($"Unknown rule action \"{verb}\".");
        }
    }

    public static readonly Dictionary<string, string> KnownLedgers = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Cash"] = "Cash-in-Hand", ["Bank"] = "Bank Accounts", ["Sales"] = "Sales Accounts", ["Purchases"] = "Purchase Accounts", ["Output GST"] = "Duties & Taxes", ["Input GST"] = "Duties & Taxes",
        ["Service Income"] = "Direct Incomes", ["Salaries"] = "Indirect Expenses", ["Salary Payable"] = "Current Liabilities", ["Accounts Receivable"] = "Sundry Debtors", ["Accounts Payable"] = "Sundry Creditors",
        ["Fee Income"] = "Direct Incomes", ["Expenses"] = "Indirect Expenses", ["Office Expenses"] = "Indirect Expenses", ["Wages"] = "Direct Expenses", ["Rent Income"] = "Indirect Incomes", ["Commission Expense"] = "Indirect Expenses", ["Commission Income"] = "Indirect Incomes", ["Vendor Payable"] = "Sundry Creditors", ["Loan Portfolio"] = "Current Assets", ["Interest Income"] = "Indirect Incomes", ["Depreciation"] = "Indirect Expenses", ["Accumulated Depreciation"] = "Fixed Assets", ["Interest Paid"] = "Indirect Expenses", ["Bank Loan"] = "Loans (Liability)", ["Petty Cash"] = "Cash-in-Hand", ["TDS Payable"] = "Duties & Taxes", ["Repairs"] = "Indirect Expenses", ["Delivery Cost"] = "Direct Expenses", ["Production Cost"] = "Direct Expenses", ["Cash short and over"] = "Indirect Expenses", ["Donations Held"] = "Current Liabilities", ["Gift Cards"] = "Current Liabilities", ["Staff Loans"] = "Current Assets"
    };
    private async Task<long> Ledger(string name, long uid)
    {
        if (name == "") name = "Suspense";
        if (await Find("acc_ledger", "title", name) is { } l) return l.L("id");
        var group = await Find("acc_group", "title", KnownLedgers.GetValueOrDefault(name, "Current Liabilities"));
        return await Save("acc_ledger", new Row { ["name"] = name, ["acc_group"] = group?.L("id") }, 0, null, uid);
    }
}
