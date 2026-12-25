namespace KarshCMS.Core.Engine;

/// <summary>Form API and shared interface pieces.</summary>
public static class Ui
{
    public static string Form(Ctx c, string inner, string submit = "Save", string action = "", string extra = "", bool files = false) =>
        $"<form method=\"post\" class=\"form\" action=\"{H(action)}\"{When(files, " enctype=\"multipart/form-data\"")}><input type=\"hidden\" name=\"_token\" value=\"{c.Token()}\">{inner}<div class=\"form-actions\"><button class=\"btn btn-primary\">{H(c.T(submit))}</button>{extra}</div></form>";

    /// <summary>A one-button form, used for anything that changes data.</summary>
    public static string Button(Ctx c, string action, string label, string cls = "btn", string confirm = "", string hidden = "") =>
        $"<form method=\"post\" class=\"inline\" action=\"{H(c.U(action))}\"{When(confirm != "", $" data-confirm=\"{H(c.T(confirm))}\"")}><input type=\"hidden\" name=\"_token\" value=\"{c.Token()}\">{hidden}<button class=\"{cls}\">{H(c.T(label))}</button></form>";

    public static string Hidden(string n, object? v) => $"<input type=\"hidden\" name=\"{H(n)}\" value=\"{H(v)}\">";

    public static string Wrap(Ctx c, string name, string label, string control, string help = "", bool required = false, string cls = "") =>
        $"<div class=\"field {cls}\"><label for=\"f-{H(name)}\">{H(c.T(label))}{When(required, " <b class=\"req\" title=\"Required\">*</b>")}</label>{control}{When(help != "", $"<small>{H(c.T(help))}</small>")}</div>";

    public static string Text(Ctx c, string name, string label, object? v, string help = "", string type = "text", bool required = false, string ph = "") =>
        Wrap(c, name, label, $"<input type=\"{type}\" id=\"f-{H(name)}\" name=\"{H(name)}\" value=\"{(type == "password" ? "" : H(v))}\" placeholder=\"{H(ph)}\"{When(required, " required")}{When(type == "password", " autocomplete=\"new-password\"")}>", help, required);

    public static string Area(Ctx c, string name, string label, object? v, string help = "", int rows = 5, bool code = false) =>
        Wrap(c, name, label, $"<textarea id=\"f-{H(name)}\" name=\"{H(name)}\" rows=\"{rows}\"{When(code, " class=\"code\" spellcheck=\"false\"")}>{H(v)}</textarea>", help, false, "wide");

    /// <summary>Formatted text. Shows the HTML itself first when the text is a designed layout, so opening it never changes it.</summary>
    public static string Rich(Ctx c, string name, string label, string v, string help = "", int rows = 10) => Wrap(c, name, label, $"<textarea id=\"f-{H(name)}\" name=\"{H(name)}\" rows=\"{rows}\" class=\"rich\"{When(Regex.IsMatch(v, "<(section|script|style|form|svg)|class=", RegexOptions.IgnoreCase), " data-start=\"source\"")}>{H(v)}</textarea>", help, false, "wide");

    public static string Check(Ctx c, string name, string label, bool on, string help = "") =>
        $"<div class=\"field check\"><label><input type=\"hidden\" name=\"{H(name)}\" value=\"0\"><input type=\"checkbox\" name=\"{H(name)}\" value=\"1\"{When(on, " checked")}> {H(c.T(label))}</label>{When(help != "", $"<small>{H(c.T(help))}</small>")}</div>";

    public static string Select(Ctx c, string name, string label, object? v, IEnumerable<(string Value, string Label)> opts, string help = "", bool required = false) =>
        Wrap(c, name, label, $"<select id=\"f-{H(name)}\" name=\"{H(name)}\"{When(required, " required")}>{Options(opts, Val.Str(v))}</select>", help, required);

    public static string Options(IEnumerable<(string Value, string Label)> opts, string v) =>
        Join(opts, o => $"<option value=\"{H(o.Value)}\"{When(o.Value == v, " selected")}>{H(o.Label)}</option>");

    /// <summary>Radio buttons with an optional explanation for each choice.</summary>
    public static string Radios(Ctx c, string name, string label, string v, IEnumerable<(string Value, string Label, string Help)> opts, string help = "") =>
        $"<fieldset class=\"field choices\"><legend>{H(c.T(label))}</legend>{Join(opts, o => $"<label><input type=\"radio\" name=\"{H(name)}\" value=\"{H(o.Value)}\"{When(o.Value == v, " checked")}> <span>{H(c.T(o.Label))}{When(o.Help != "", $"<small>{H(c.T(o.Help))}</small>")}</span></label>")}{When(help != "", $"<small>{H(c.T(help))}</small>")}</fieldset>";
    public static string Set(Ctx c, string title, string body) => $"<fieldset class=\"set\"><legend>{H(c.T(title))}</legend>{body}</fieldset>";

    /// <summary>Drupal's vertical tabs. Without scripts every section is simply shown one after another.</summary>
    public static string VTabs(Ctx c, List<(string Title, string Summary, string Html)> tabs) => tabs.Count == 0 ? "" :
        $"<div class=\"vtabs\" data-vtabs>{Join(tabs, t => $"<fieldset data-summary=\"{H(c.T(t.Summary))}\"><legend>{H(c.T(t.Title))}</legend><div class=\"vtab-body\">{t.Html}</div></fieldset>")}</div>";

    /// <summary>A list with check boxes and an "Update options" menu.</summary>
    public static string BulkForm(Ctx c, IEnumerable<(string Value, string Label)> ops, string table) =>
        $"<form method=\"post\" data-bulk><input type=\"hidden\" name=\"_token\" value=\"{c.Token()}\">{Hidden("_back", c.Http.Request.Path + c.Http.Request.QueryString)}<div class=\"filters bulk\"><select name=\"op\" aria-label=\"{H(c.T("Operation"))}\">{Options(ops, "")}</select><button class=\"btn\">{H(c.T("Update"))}</button></div>{table}</form>";

    /// <summary>The input control for one field of a record form.</summary>
    public static string Control(Ctx c, FieldDef f, Row row, string prefix = "")
    {
        var n = H(prefix + f.Name); var v = row.S(f.Name);
        var req = When(f.Required, " required");
        var id = $"id=\"f-{n}\" name=\"{n}\"";
        string Num(string step) => $"<input type=\"number\" step=\"{step}\" {id} value=\"{H(v)}\"{req}{When(f.Has("from"), $" data-from=\"{H(prefix + f.A("from"))}\"")} inputmode=\"decimal\">";
        switch (f.Type)
        {
            case "long": return $"<textarea {id} rows=\"4\"{req}>{H(v)}</textarea>";
            case "html": return $"<textarea {id} rows=\"8\" class=\"rich\">{H(v)}</textarea>";
            case "code": return $"<textarea {id} rows=\"10\" class=\"code\" spellcheck=\"false\">{H(v)}</textarea>";
            case "int": return Num("1");
            case "decimal" or "money" or "percent": return Num("any");
            case "date": return $"<input type=\"date\" {id} value=\"{H(v)}\"{req}>";
            case "datetime": return $"<input type=\"datetime-local\" {id} value=\"{H(v)}\"{req}>";
            case "time": return $"<input type=\"time\" {id} value=\"{H(v)}\"{req}>";
            case "bool": return $"<input type=\"hidden\" name=\"{n}\" value=\"0\"><input type=\"checkbox\" {id} value=\"1\"{When(row.B(f.Name), " checked")}>";
            case "select" or "status":
                return $"<select {id}{req}>{When(!f.Required && f.Type == "select", "<option value=\"\"></option>")}{Options(f.Options.Concat(v != "" && !f.Options.Contains(v) ? [v] : []).Select(o => (o, c.T(o))), v)}</select>";
            case "ref" or "user":
                return $"<span class=\"lookup\" data-entity=\"{(f.Type == "user" ? "_user" : H(f.Arg))}\"><input type=\"hidden\" name=\"{n}\" value=\"{H(v)}\"><input type=\"text\" id=\"f-{n}\" value=\"{H(row.S(f.Name + "__title"))}\" placeholder=\"{H(c.T("Type to search"))}\" autocomplete=\"off\" role=\"combobox\" aria-expanded=\"false\"{req}></span>";
            case "image" or "file":
                return $"{When(v != "", f.Type == "image" ? $"<img class=\"thumb\" src=\"{H(v)}\" alt=\"\">" : $"<a href=\"{H(v)}\" target=\"_blank\">{H(System.IO.Path.GetFileName(v))}</a>")}<input type=\"hidden\" name=\"{n}\" value=\"{H(v)}\"><input type=\"file\" id=\"f-{n}\" name=\"{n}__file\"{When(f.Type == "image", " accept=\"image/*\"")}>";
            case "secret": return $"<input type=\"password\" {id} value=\"\" placeholder=\"{(v == "" ? "" : "•••••••• saved")}\" autocomplete=\"new-password\">";
            case "color": return $"<input type=\"color\" {id} value=\"{H(v == "" ? "#0b6e4f" : v)}\">";
            case "email": return $"<input type=\"email\" {id} value=\"{H(v)}\"{req}>";
            case "phone": return $"<input type=\"tel\" {id} value=\"{H(v)}\"{req}>";
            case "tags": return $"<input type=\"text\" {id} value=\"{H(v)}\" placeholder=\"{H(c.T("Separate with commas"))}\"{req}>";
            case "formula" or "sum" or "count" or "auto": return $"<output class=\"calc\" data-calc=\"{n}\">{(f.Type == "auto" && v == "" ? H(c.T("Automatic")) : f.Money ? H(c.BaseMoney(row.D(f.Name))) : H(v))}</output>";
            default: return $"<input type=\"text\" {id} value=\"{H(v)}\"{req}>";
        }
    }

    /// <summary>Displays a stored value.</summary>
    public static string Show(Ctx c, FieldDef f, Row r, bool link = true)
    {
        var v = r.S(f.Name);
        if (v == "" && f.Type != "bool") return "<span class=\"nil\">–</span>";
        switch (f.Type)
        {
            case "bool": return r.B(f.Name) ? $"<span class=\"badge good\">{H(c.T("Yes"))}</span>" : $"<span class=\"badge\">{H(c.T("No"))}</span>";
            case "status": return Badge(c, v);
            case "percent": return H(v) + "%";
            case "date": return DateTime.TryParse(v, out var d) ? H(d.ToString("d MMM yyyy", Locale.Now)) : H(v);
            case "datetime": return DateTime.TryParse(v, out var dt) ? H(dt.ToString("d MMM yyyy, h:mm tt", Locale.Now)) : H(v);
            case "ref": return link ? $"<a href=\"{c.U($"record/{f.Arg}/{v}")}\">{H(r.S(f.Name + "__title"))}</a>" : H(r.S(f.Name + "__title"));
            case "user": return H(r.S(f.Name + "__title"));
            case "image": return $"<img class=\"thumb\" src=\"{H(v)}\" alt=\"\" loading=\"lazy\">";
            case "file": return $"<a href=\"{H(v)}\" target=\"_blank\" rel=\"noopener\">{H(System.IO.Path.GetFileName(v))}</a>";
            case "email": return $"<a href=\"mailto:{H(v)}\">{H(v)}</a>";
            case "phone": return $"<a href=\"tel:{H(v)}\">{H(v)}</a>";
            case "url": return $"<a href=\"{H(v)}\" target=\"_blank\" rel=\"noopener nofollow\">{H(Regex.Replace(v, "^https?://", ""))}</a>";
            case "color": return $"<span class=\"swatch\" style=\"background:{H(v)}\"></span> {H(v)}";
            case "secret": return "••••••••";
            case "tags": return Join(v.Split(','), t => $"<span class=\"badge\">{H(t)}</span> ");
            case "html": return v;
            case "code": return $"<pre>{H(v.Length > 600 ? v[..600] + "…" : v)}</pre>";
            case "long": return H(v).Replace("\n", "<br>");
            default: return f.Money ? $"<span class=\"num\">{H(c.BaseMoney(r.D(f.Name)))}</span>" : f.Numeric && !f.Has("text") ? $"<span class=\"num\">{H(v)}</span>" : H(v);
        }
    }

    private static readonly string[] Good = ["paid", "completed", "active", "approved", "delivered", "confirmed", "closed won", "won", "present", "posted", "published", "sold", "available", "done", "resolved", "hired", "admitted", "issued", "reported", "ready", "received", "served", "verified", "live", "enrolled", "pass"];
    private static readonly string[] Bad = ["out of use", "under repair", "repair", "held", "refused", "bounced", "at risk", "behind", "cancelled", "rejected", "overdue", "lost", "absent", "failed", "expired", "refunded", "no show", "blocked", "critical", "emergency", "fail", "void", "defaulted", "damaged"];
    private static readonly string[] Wait = ["cleaning", "reserved", "confirmed soon", "preparing", "ready for discharge", "in use", "sick", "notice", "due", "pending", "new", "draft", "open", "waiting", "in progress", "scheduled", "unpaid", "ordered", "late", "on hold", "processing", "applied", "partial", "hold", "preparing", "requested"];
    public static string BadgeClass(string v) { var l = v.ToLowerInvariant(); return Good.Contains(l) ? "good" : Bad.Contains(l) ? "bad" : Wait.Contains(l) ? "wait" : ""; }
    public static string Badge(Ctx c, string v) => $"<span class=\"badge {BadgeClass(v)}\">{H(c.T(v))}</span>";

    public static string Table(IEnumerable<string> head, IEnumerable<IEnumerable<string>> rows, string empty)
    {
        var body = Join(rows, r => "<tr>" + Join(r, x => $"<td>{x}</td>") + "</tr>");
        return body == "" ? $"<div class=\"empty\">{H(empty)}</div>" : $"<div class=\"table-wrap\"><table class=\"table\"><thead><tr>{Join(head, h => $"<th>{H(h)}</th>")}</tr></thead><tbody>{body}</tbody></table></div>";
    }

    public static string Card(string title, string body, string actions = "") => $"<section class=\"card\"><header><h2>{H(title)}</h2>{actions}</header><div class=\"card-body\">{body}</div></section>";

    public static string Pager(Ctx c, long total, int page, int size)
    {
        var pages = (int)Math.Ceiling(total / (double)size);
        if (pages <= 1) return "";
        string L(int p, string t) => $"<a class=\"btn btn-sm\" href=\"?{string.Join("&amp;", c.Http.Request.Query.Where(q => q.Key != "page").Select(q => Url(q.Key) + "=" + Url(q.Value.ToString())).Append("page=" + p))}\">{t}</a>";
        return $"<nav class=\"pager\">{When(page > 1, L(page - 1, H(c.T("Previous"))))}<span>{page} / {pages}</span>{When(page < pages, L(page + 1, H(c.T("Next"))))}</nav>";
    }

    public static string Bars(Ctx c, List<(string Label, decimal Value)> data, bool money)
    {
        if (data.Count == 0 || data.All(d => d.Value == 0)) return $"<div class=\"empty\">{H(c.T("Nothing to show yet."))}</div>";
        var max = data.Max(d => Math.Abs(d.Value));
        return "<div class=\"bars\">" + Join(data, d => $"<div class=\"bar\"><span>{H(c.T(d.Label))}</span><i style=\"--w:{(Math.Abs(d.Value) / max * 100).ToString("0.#", CultureInfo.InvariantCulture)}%\"></i><b>{H(money ? c.BaseMoney(d.Value) : Val.Str(d.Value))}</b></div>") + "</div>";
    }

    private static readonly HashSet<string> Allowed = [".jpg", ".jpeg", ".png", ".gif", ".webp", ".avif", ".ico", ".pdf", ".txt", ".csv", ".doc", ".docx", ".xls", ".xlsx", ".ppt", ".pptx", ".zip", ".mp3", ".mp4", ".webm", ".ogg", ".wav", ".m4a", ".dcm", ".json"];
    public static async Task<string> SaveUpload(Ctx c, UploadedFile file)
    {
        var ext = System.IO.Path.GetExtension(file.FileName).ToLowerInvariant();
        if (!Allowed.Contains(ext)) throw new UserError($"Files of type \"{ext}\" can't be uploaded.");
        var max = Val.Lng(await c.Site.Var("upload_mb", "25"));
        if (file.Length > max * 1024 * 1024) throw new UserError($"{file.FileName} is larger than {max} MB.");
        var name = EntityStore.Slug(System.IO.Path.GetFileNameWithoutExtension(file.FileName)); if (name == "") name = "file";
        var rel = $"{DateTime.Today:yyyy-MM}/{name}-{Passwords.Random(5)}{ext}";
        var full = System.IO.Path.Combine(c.Site.FilesDir, rel);
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(full)!);
        await using (var s = File.Create(full)) await file.CopyToAsync(s);
        await c.Db.Insert("file_managed", new Row { ["mime"] = file.ContentType, ["status"] = 1, ["name"] = file.FileName, ["path"] = rel, ["size"] = file.Length, ["uid"] = c.Uid, ["created"] = Site.Now });
        return "/files/" + rel;
    }

    /// <summary>Reads a posted record, its uploads and its line items (L.child.index.field).</summary>
    public static async Task<(Row Row, Dictionary<string, List<Row>> Lines)> Read(Ctx c, EntityDef e)
    {
        var row = new Row();
        foreach (var k in c.Form.Keys.Where(k => !k.StartsWith("L.") && !k.StartsWith('_')))
            if (e.F(k) != null || k is "published" or "lang" or "alias") row[k] = c.Form[k].LastOrDefault();
        foreach (var f in c.Form.Files.Where(f => f.Length > 0 && f.Name.EndsWith("__file")))
            if (e.F(f.Name[..^6]) != null) row[f.Name[..^6]] = await SaveUpload(c, f);
        var lines = new Dictionary<string, List<Row>>();
        foreach (var child in await c.Store.Children(e))
        {
            if (!c.Form.ContainsKey("_lines." + child.Name)) continue;
            var p = $"L.{child.Name}.";
            lines[child.Name] = c.Form.Keys.Where(k => k.StartsWith(p)).Select(k => k[p.Length..].Split('.')).Where(k => k.Length == 2).GroupBy(k => k[0]).OrderBy(g => int.TryParse(g.Key, out var i) ? i : 0)
                .Select(g => new Row(g.Where(k => k[1] == "id" || child.F(k[1]) != null).Select(k => new KeyValuePair<string, object?>(k[1], c.Form[$"{p}{g.Key}.{k[1]}"].LastOrDefault()))))
                .Where(r => r.Any(kv => kv.Key != "id" && Val.Str(kv.Value) is not ("" or "0") && child.F(kv.Key)?.Type is not ("select" or "status"))).ToList();
            foreach (var l in lines[child.Name]) foreach (var f in child.Fields) if (l.ContainsKey(f.Name) && !f.Computed) l[f.Name] = c.Store.Normalise(f, l[f.Name]);
        }
        return (row, lines);
    }
}
