namespace KarshCMS.Core.Cms;

public sealed class FieldInfo
{
    public string Name = "", Type = "text"; public int Cardinality = 1; public Dictionary<string, string> Settings = [];
    public string Set(string k, string d = "") => Settings.TryGetValue(k, out var v) && v != "" ? v : d;
    public string Table => "field_data_" + Name; public string RevTable => "field_revision_" + Name;
}
public sealed class DisplayInfo { public string Label { get; set; } = "above"; public string Type { get; set; } = ""; public int Weight { get; set; } public Dictionary<string, string> Settings { get; set; } = []; }
public sealed class InstanceData
{
    public string Label { get; set; } = ""; public string Description { get; set; } = ""; public bool Required { get; set; } public string Widget { get; set; } = ""; public int Weight { get; set; } public string Default { get; set; } = "";
    public Dictionary<string, string> Settings { get; set; } = []; public Dictionary<string, DisplayInfo> Display { get; set; } = [];
}
public sealed class Instance
{
    public long Id; public FieldInfo Field = new(); public string EntityType = "node", Bundle = ""; public InstanceData D = new();
    public string Set(string k, string d = "") => D.Settings.TryGetValue(k, out var v) && v != "" ? v : d;
    public DisplayInfo Show(string mode) => D.Display.GetValueOrDefault(mode) ?? D.Display.GetValueOrDefault("default") ?? new DisplayInfo { Weight = D.Weight };
}
public sealed record FieldType(string Title, string Module, string Columns, string[] Widgets, string[] Formatters, string Help);

/// <summary>Drupal's Field API: field types, form controls (widgets), display formatters, and one data table per field.</summary>
public static class Fields
{
    public static readonly Dictionary<string, FieldType> Types = new()
    {
        ["text"] = new("Text", "text", "value,format", ["text_textfield"], ["text_plain", "text_default", "text_trimmed"], "A single line of text."),
        ["text_long"] = new("Long text", "text", "value:text,format", ["text_textarea"], ["text_default", "text_plain", "text_trimmed"], "Several lines of text."),
        ["text_with_summary"] = new("Long text and summary", "text", "value:text,summary:text,format", ["text_textarea_with_summary"], ["text_default", "text_summary_or_trimmed", "text_trimmed", "text_plain"], "Long text with a separate short version for lists."),
        ["list_text"] = new("List (text)", "list", "value", ["options_select", "options_buttons"], ["list_default", "list_key"], "A choice from a list of texts."),
        ["list_integer"] = new("List (integer)", "list", "value:int", ["options_select", "options_buttons"], ["list_default", "list_key"], "A choice from a list of whole numbers."),
        ["list_float"] = new("List (float)", "list", "value:dec", ["options_select", "options_buttons"], ["list_default", "list_key"], "A choice from a list of decimal numbers."),
        ["list_boolean"] = new("Boolean", "list", "value:int", ["options_onoff", "options_buttons"], ["list_default", "list_key"], "One check box: on or off."),
        ["number_integer"] = new("Integer", "number", "value:int", ["number"], ["number_integer", "number_unformatted"], "A whole number."),
        ["number_decimal"] = new("Decimal", "number", "value:dec", ["number"], ["number_decimal", "number_unformatted"], "A number with decimals."),
        ["number_float"] = new("Float", "number", "value:dec", ["number"], ["number_decimal", "number_unformatted"], "A floating point number."),
        ["taxonomy_term_reference"] = new("Term reference", "taxonomy", "tid:int", ["options_select", "options_buttons", "taxonomy_autocomplete"], ["taxonomy_term_reference_link", "taxonomy_term_reference_plain"], "One or more terms from a vocabulary."),
        ["file"] = new("File", "file", "fid:int,description", ["file_generic"], ["file_default", "file_table", "file_url_plain"], "An uploaded file."),
        ["image"] = new("Image", "image", "fid:int,alt,title", ["image_image"], ["image"], "An uploaded image."),
        ["date"] = new("Date", "date", "value,value2", ["date_popup"], ["date_default", "date_plain"], "A date, with an optional end date."),
        ["datetime"] = new("Date and time", "date", "value,value2", ["date_popup"], ["date_default", "date_plain"], "A date with a time."),
        ["link_field"] = new("Link", "link", "url:text,title", ["link_field"], ["link_default", "link_plain"], "A web address with a title."),
        ["email"] = new("Email", "link", "value", ["email_textfield"], ["email_default", "email_plain"], "An email address."),
        ["phone"] = new("Phone", "link", "value", ["phone_textfield"], ["phone_default", "phone_plain"], "A phone number."),
        ["entityreference"] = new("Entity reference", "entityreference", "target_id:int", ["entityreference_autocomplete", "options_select", "options_buttons"], ["entityreference_label", "entityreference_teaser", "entityreference_id"], "Points to other content or to a user.")
    };
    public static readonly Dictionary<string, string> WidgetNames = new()
    {
        ["text_textfield"] = "Text field", ["text_textarea"] = "Text area (multiple rows)", ["text_textarea_with_summary"] = "Text area with a summary", ["options_select"] = "Select list", ["options_buttons"] = "Check boxes/radio buttons", ["options_onoff"] = "Single on/off checkbox", ["number"] = "Text field",
        ["taxonomy_autocomplete"] = "Autocomplete term widget (tagging)", ["file_generic"] = "File", ["image_image"] = "Image", ["date_popup"] = "Date picker", ["link_field"] = "Link", ["email_textfield"] = "Text field", ["phone_textfield"] = "Text field", ["entityreference_autocomplete"] = "Autocomplete"
    };
    public static readonly Dictionary<string, string> FormatterNames = new()
    {
        ["text_default"] = "Default", ["text_plain"] = "Plain text", ["text_trimmed"] = "Trimmed", ["text_summary_or_trimmed"] = "Summary or trimmed", ["list_default"] = "Default", ["list_key"] = "Key", ["number_integer"] = "Default", ["number_decimal"] = "Default", ["number_unformatted"] = "Unformatted",
        ["taxonomy_term_reference_link"] = "Link", ["taxonomy_term_reference_plain"] = "Plain text", ["file_default"] = "Generic file", ["file_table"] = "Table of files", ["file_url_plain"] = "URL to file", ["image"] = "Image", ["date_default"] = "Default", ["date_plain"] = "Plain", ["link_default"] = "Title, as link", ["link_plain"] = "URL, as plain text",
        ["email_default"] = "Email link", ["email_plain"] = "Plain text", ["phone_default"] = "Phone link", ["phone_plain"] = "Plain text", ["entityreference_label"] = "Label", ["entityreference_teaser"] = "Teaser", ["entityreference_id"] = "ID", ["hidden"] = "<Hidden>"
    };
    public static readonly string[] Modes = ["default", "teaser", "rss", "search_result"];

    private static Dictionary<string, string> Map(string json) => json == "" ? [] : JsonSerializer.Deserialize<Dictionary<string, string>>(json) ?? [];

    public static Task<Dictionary<string, FieldInfo>> All(Site s) => s.Cached("field_config", async () =>
        (await s.Db.Query("SELECT * FROM {field_config} ORDER BY [field_name]")).ToDictionary(r => r.S("field_name"), r => new FieldInfo { Name = r.S("field_name"), Type = r.S("type"), Cardinality = (int)r.L("cardinality"), Settings = Map(r.S("settings")) }));

    public static Task<List<Instance>> Instances(Site s) => s.Cached("field_instances", async () =>
    {
        var f = await All(s);
        return (await s.Db.Query("SELECT * FROM {field_config_instance}")).Where(r => f.ContainsKey(r.S("field_name"))).Select(r => new Instance { Id = r.L("id"), Field = f[r.S("field_name")], EntityType = r.S("entity_type"), Bundle = r.S("bundle"), D = JsonSerializer.Deserialize<InstanceData>(r.S("data")) ?? new() }).OrderBy(i => i.D.Weight).ThenBy(i => i.Id).ToList();
    });
    public static async Task<List<Instance>> Of(Site s, string type, string bundle) => (await Instances(s)).Where(i => i.EntityType == type && i.Bundle == bundle).ToList();

    private static (string, string)[] Cols(string type, string name) =>
        [("id", "pk"), ("entity_type", "str"), ("bundle", "str"), ("deleted", "int"), ("entity_id", "int"), ("revision_id", "int"), ("language", "str"), ("delta", "int"), .. Types[type].Columns.Split(',').Select(c => c.Split(':')).Select(c => ($"{name}_{c[0]}", c.Length > 1 ? c[1] : "str"))];
    public static string[] Columns(FieldInfo f) => Types[f.Type].Columns.Split(',').Select(c => c.Split(':')[0]).ToArray();

    public static async Task Create(Site s, FieldInfo f)
    {
        if (!Regex.IsMatch(f.Name, "^[a-z][a-z0-9_]{0,31}$")) throw new UserError("The machine name can only use small letters, numbers and underscores, up to 32 characters.");
        if ((await All(s)).ContainsKey(f.Name)) throw new UserError($"There is already a field called {f.Name}.");
        foreach (var t in new[] { f.Table, f.RevTable }) await s.Db.Ensure(t, Cols(f.Type, f.Name), ["entity_id"]);
        await s.Db.Insert("field_config", new Row { ["field_name"] = f.Name, ["type"] = f.Type, ["cardinality"] = f.Cardinality, ["settings"] = JsonSerializer.Serialize(f.Settings) }); s.Invalidate();
    }
    public static async Task Attach(Site s, string field, string type, string bundle, InstanceData d)
    {
        var f = (await All(s))[field]; if (d.Widget == "") d.Widget = Types[f.Type].Widgets[0];
        if (d.Display.Count == 0) d.Display["default"] = new() { Type = Types[f.Type].Formatters[0], Weight = d.Weight };
        await s.Db.Insert("field_config_instance", new Row { ["field_name"] = field, ["entity_type"] = type, ["bundle"] = bundle, ["data"] = JsonSerializer.Serialize(d) }); s.Invalidate();
    }
    public static async Task Save(Site s, Instance i) { await s.Db.Update("field_config_instance", i.Id, new Row { ["data"] = JsonSerializer.Serialize(i.D) }); s.Invalidate(); }
    public static async Task SaveField(Site s, FieldInfo f) { await s.Db.Exec("UPDATE {field_config} SET [cardinality]=@c,[settings]=@s WHERE [field_name]=@n", new { c = f.Cardinality, s = JsonSerializer.Serialize(f.Settings), n = f.Name }); s.Invalidate(); }
    public static async Task Detach(Site s, Instance i)
    {
        await s.Db.Exec($"DELETE FROM {{{i.Field.Table}}} WHERE [entity_type]=@t AND [bundle]=@b", new { t = i.EntityType, b = i.Bundle }); await s.Db.Exec($"DELETE FROM {{{i.Field.RevTable}}} WHERE [entity_type]=@t AND [bundle]=@b", new { t = i.EntityType, b = i.Bundle });
        await s.Db.Exec("DELETE FROM {field_config_instance} WHERE [id]=@id", new { id = i.Id });
        if (Val.Lng(await s.Db.Scalar("SELECT COUNT(*) FROM {field_config_instance} WHERE [field_name]=@n", new { n = i.Field.Name })) == 0) { await s.Db.Exec("DELETE FROM {field_config} WHERE [field_name]=@n", new { n = i.Field.Name }); await s.Db.Exec($"DROP TABLE {{{i.Field.Table}}}"); await s.Db.Exec($"DROP TABLE {{{i.Field.RevTable}}}"); }
        s.Invalidate();
    }

    // ---- values: field name → list of items, each item a row of columns (value, format, tid, fid …) --------------------
    public static async Task<Dictionary<string, List<Row>>> Load(Site s, string type, string bundle, long id, long revision = 0)
    {
        var d = new Dictionary<string, List<Row>>(); if (id == 0) return d;
        foreach (var i in await Of(s, type, bundle))
        {
            var rows = await s.Db.Query($"SELECT * FROM {{{(revision > 0 ? i.Field.RevTable : i.Field.Table)}}} WHERE [entity_type]=@t AND [entity_id]=@id{When(revision > 0, " AND [revision_id]=@r")} ORDER BY [delta]", revision > 0 ? new Row { ["t"] = type, ["id"] = id, ["r"] = revision } : new Row { ["t"] = type, ["id"] = id });
            d[i.Field.Name] = rows.Select(r => new Row(Columns(i.Field).Select(c => new KeyValuePair<string, object?>(c, r.Get(i.Field.Name + "_" + c))))).ToList();
        }
        return d;
    }

    public static async Task<Dictionary<long, Dictionary<string, List<Row>>>> LoadMany(Site s, string type, string bundle, List<long> ids)
    {
        var d = ids.ToDictionary(i => i, _ => new Dictionary<string, List<Row>>()); if (ids.Count == 0) return d;
        foreach (var i in await Of(s, type, bundle))
        {
            foreach (var x in d.Values) x[i.Field.Name] = []; var cols = Columns(i.Field);
            foreach (var part in ids.Chunk(500)) foreach (var r in await s.Db.Query($"SELECT * FROM {{{i.Field.Table}}} WHERE [entity_id] IN ({string.Join(",", part)}) AND [entity_type]=@t ORDER BY [entity_id],[delta]", new { t = type }))
                if (d.TryGetValue(r.L("entity_id"), out var to)) to[i.Field.Name].Add(new Row(cols.Select(c => new KeyValuePair<string, object?>(c, r.Get(i.Field.Name + "_" + c)))));
        }
        return d;
    }

    public static async Task Store(Site s, string type, string bundle, long id, long revision, Dictionary<string, List<Row>> values, string lang = "und", bool live = true)
    {
        foreach (var i in await Of(s, type, bundle))
        {
            if (!values.TryGetValue(i.Field.Name, out var items)) continue; var f = i.Field;
            if (live) await s.Db.Exec($"DELETE FROM {{{f.Table}}} WHERE [entity_type]=@t AND [entity_id]=@id", new { t = type, id }); await s.Db.Exec($"DELETE FROM {{{f.RevTable}}} WHERE [entity_type]=@t AND [entity_id]=@id AND [revision_id]=@r", new { t = type, id, r = revision }); var n = 0;
            foreach (var it in items)
            {
                var row = new Row { ["entity_type"] = type, ["bundle"] = bundle, ["deleted"] = 0, ["entity_id"] = id, ["revision_id"] = revision, ["language"] = lang, ["delta"] = n++ };
                foreach (var c in Types[f.Type].Columns.Split(',').Select(c => c.Split(':'))) { var v = it.Get(c[0]); row[$"{f.Name}_{c[0]}"] = Val.Str(v) == "" ? null : (c.ElementAtOrDefault(1)) switch { "int" => Val.Lng(v), "dec" => Val.Dec(v), "text" => Val.Str(v), _ => Val.Str(v) is var x && x.Length > 255 ? x[..255] : x }; }
                if (live) await s.Db.Insert(f.Table, row); await s.Db.Insert(f.RevTable, row);
            }
        }
    }
    public static async Task Erase(Site s, string type, string bundle, long id) { foreach (var i in await Of(s, type, bundle)) foreach (var t in new[] { i.Field.Table, i.Field.RevTable }) await s.Db.Exec($"DELETE FROM {{{t}}} WHERE [entity_type]=@t AND [entity_id]=@id", new { t = type, id }); }

    public static List<(string Key, string Label)> Allowed(FieldInfo f) => f.Set("allowed_values").Replace("\r", "").Split('\n').Select(l => l.Trim()).Where(l => l != "").Select(l => l.Split('|', 2)).Select(p => (p[0].Trim(), p.Length > 1 ? p[1].Trim() : p[0].Trim())).ToList();

    private static async Task<List<(string, string)>> Options(Ctx c, Instance i)
    {
        var f = i.Field;
        if (f.Type == "taxonomy_term_reference") return (await Taxonomy.Tree(c.Site, f.Set("vocabulary"))).Select(t => (t.R.S("id"), new string('-', t.Depth) + t.R.S("name"))).ToList();
        if (f.Type == "entityreference") return f.Set("target", "node") == "user" ? (await c.Db.Query($"SELECT [id],[name] FROM {{users}} WHERE [active]=1 ORDER BY [name]{c.Db.Limit(300)}")).Select(r => (r.S("id"), r.S("name"))).ToList() : (await c.Db.Query($"SELECT [id],[title] FROM {{node}} WHERE [status]=1{When(f.Set("bundles") != "", " AND [type] IN (" + string.Join(",", f.Set("bundles").Split(',').Where(b => Regex.IsMatch(b, @"^\w+$")).Select(b => $"'{b}'")) + ")")} ORDER BY [title]{c.Db.Limit(300)}")).Select(r => (r.S("id"), r.S("title"))).ToList();
        if (f.Type == "list_boolean" && f.Set("allowed_values") == "") return [("0", c.T("No")), ("1", c.T("Yes"))];
        return Allowed(f).Select(o => (o.Key, c.T(o.Label))).ToList();
    }

    // ---- form -------------------------------------------------------------------------------------------------------------
    public static async Task<string> Form(Ctx c, string type, string bundle, Dictionary<string, List<Row>> values, bool isNew)
    {
        var sb = new StringBuilder(); foreach (var i in await Of(c.Site, type, bundle)) sb.Append(await Control(c, i, values.GetValueOrDefault(i.Field.Name) ?? [], isNew)); return sb.ToString();
    }

    public static async Task<string> Control(Ctx c, Instance i, List<Row> items, bool isNew)
    {
        var f = i.Field; var n = f.Name; var w = i.D.Widget; if (isNew && items.Count == 0 && i.D.Default != "") items = i.D.Default.Split('\n').Take(f.Cardinality < 0 ? 50 : f.Cardinality).Select(v => new Row { [Columns(f)[0]] = v switch { "today" => DateTime.Today.ToString("yyyy-MM-dd"), "now" => DateTime.Now.ToString("yyyy-MM-ddTHH:mm"), _ => v } }).ToList();
        var multi = f.Cardinality != 1; var req = When(i.D.Required, " required"); var key = Columns(f)[0]; string body;
        if (w is "options_select" or "options_buttons" or "options_onoff")
        {
            var opts = await Options(c, i); var on = items.Select(x => x.S(key)).ToHashSet();
            if (w == "options_onoff") return $"<div class=\"field check\">{Ui.Hidden(n + "__sent", 1)}<label><input type=\"checkbox\" name=\"{n}\" value=\"1\"{When(on.Contains("1"), " checked")}> {H(c.Say("field", I18n.FieldId(i), "label", i.D.Label))}</label>{Help(c, i)}</div>";
            if (w == "options_select") body = $"<select id=\"f-{n}\" name=\"{n}\"{When(multi, " multiple size=\"6\"")}{req}>{When(!multi, $"<option value=\"\">{H(c.T(i.D.Required ? "- Select a value -" : "- None -"))}</option>")}{Join(opts, o => $"<option value=\"{H(o.Item1)}\"{When(on.Contains(o.Item1), " selected")}>{H(o.Item2)}</option>")}</select>";
            else return $"<fieldset class=\"field choices\">{Ui.Hidden(n + "__sent", 1)}<legend>{H(c.Say("field", I18n.FieldId(i), "label", i.D.Label))}{When(i.D.Required, " <b class=\"req\">*</b>")}</legend>{When(!multi && !i.D.Required, $"<label><input type=\"radio\" name=\"{n}\" value=\"\"{When(on.Count == 0, " checked")}> {H(c.T("N/A"))}</label>")}{Join(opts, o => $"<label><input type=\"{(multi ? "checkbox" : "radio")}\" name=\"{n}\" value=\"{H(o.Item1)}\"{When(on.Contains(o.Item1), " checked")}> {H(o.Item2)}</label>")}{Help(c, i)}</fieldset>";
        }
        else if (w is "taxonomy_autocomplete" or "entityreference_autocomplete")
        {
            var names = new List<string>(); foreach (var x in items) { var id = x.L(key); if (id == 0) continue; var t = f.Type == "taxonomy_term_reference" ? await c.Db.Scalar("SELECT [name] FROM {taxonomy_term_data} WHERE [id]=@id", new { id }) : f.Set("target", "node") == "user" ? await c.Db.Scalar("SELECT [name] FROM {users} WHERE [id]=@id", new { id }) : await c.Db.Scalar("SELECT [title] FROM {node} WHERE [id]=@id", new { id }); var nm = Val.Str(t).Replace(",", " "); names.Add(f.Type == "taxonomy_term_reference" ? nm : $"{nm} ({id})"); }
            body = $"<input type=\"text\" id=\"f-{n}\" name=\"{n}\" value=\"{H(string.Join(", ", names))}\" data-autocomplete=\"/autocomplete/{n}\"{When(multi, " data-multiple")} autocomplete=\"off\"{req}>";
        }
        else
        {
            var count = f.Cardinality > 0 ? f.Cardinality : Math.Max(items.Count + (items.Count == 0 ? 1 : f.Type is "file" or "image" ? 1 : 0), 1); if (f.Cardinality > 0 && f.Type is "file" or "image") count = Math.Min(items.Count + 1, Math.Max(f.Cardinality, 1));
            var rows = new List<string>(); for (var k = 0; k < count; k++) rows.Add(await One(c, i, items.ElementAtOrDefault(k) ?? new Row(), $"{n}.{k}", k == 0)); body = multi ? $"<div class=\"multi\" data-multi=\"{n}\"><div class=\"multi-items\">{Join(rows, r => $"<div class=\"multi-item\"><span class=\"handle\" aria-hidden=\"true\">⠿</span><div>{r}</div></div>")}</div>{When(f.Cardinality < 0, $"<template>{await One(c, i, new Row(), n + ".__k__", false)}</template><button type=\"button\" class=\"btn btn-sm\" data-another>{H(c.T("Add another item"))}</button>")}</div>" : rows[0];
        }
        return $"<div class=\"field {When(w.Contains("textarea") || multi, "wide")}\"><label for=\"f-{n}{When(!w.StartsWith("options") && !w.EndsWith("autocomplete"), "-0")}\">{H(c.Say("field", I18n.FieldId(i), "label", i.D.Label))}{When(i.D.Required, $" <b class=\"req\" title=\"{H(c.T("This field is required."))}\">*</b>")}</label>{Ui.Hidden(n + "__sent", 1)}{body}{Help(c, i)}</div>";
    }
    private static string Help(Ctx c, Instance i) => When(i.D.Description != "", $"<small>{Clean(c.Say("field", I18n.FieldId(i), "description", i.D.Description))}</small>");

    private static async Task<string> One(Ctx c, Instance i, Row v, string name, bool first)
    {
        var f = i.Field; var id = "f-" + name.Replace('.', '-'); var req = When(i.D.Required && first, " required"); string N(string col) => $"{name}.{col}"; var ph = H(i.Set("placeholder"));
        switch (f.Type)
        {
            case "text": return $"<input type=\"text\" id=\"{id}\" name=\"{N("value")}\" value=\"{H(v.S("value"))}\" maxlength=\"{f.Set("max_length", "255")}\" size=\"{i.Set("size", "60")}\" placeholder=\"{ph}\"{req}>{When(i.Set("text_processing") == "1", await Filters.Picker(c, N("format"), v.S("format")))}";
            case "text_long" or "text_with_summary":
            {
                var rich = i.Set("text_processing", "1") == "1"; var fmt = rich ? await Filters.Picker(c, N("format"), v.S("format")) : ""; var sum = f.Type == "text_with_summary" ? $"<details class=\"summary\"{When(v.Has("summary") || i.Set("show_summary") == "1", " open")}><summary>{H(c.T("Edit summary"))}</summary><textarea name=\"{N("summary")}\" rows=\"3\" aria-label=\"{H(c.T("Summary"))}\">{H(v.S("summary"))}</textarea><small>{H(c.T("Leave blank to use a trimmed version of the full text as the summary."))}</small></details>" : "";
                return $"{sum}<textarea id=\"{id}\" name=\"{N("value")}\" rows=\"{i.Set("rows", "12")}\" placeholder=\"{ph}\"{When(rich, " data-rich")}{req}>{H(v.S("value"))}</textarea>{fmt}";
            }
            case "number_integer" or "number_decimal" or "number_float": return $"<span class=\"affix\">{H(i.Set("prefix"))}<input type=\"number\" id=\"{id}\" name=\"{N("value")}\" value=\"{H(v.S("value"))}\" step=\"{(f.Type == "number_integer" ? "1" : "any")}\"{When(i.Set("min") != "", $" min=\"{H(i.Set("min"))}\"")}{When(i.Set("max") != "", $" max=\"{H(i.Set("max"))}\"")}{req}>{H(i.Set("suffix"))}</span>";
            case "date" or "datetime": { var t = f.Type == "date" ? "date" : "datetime-local"; return $"<span class=\"affix\"><input type=\"{t}\" id=\"{id}\" name=\"{N("value")}\" value=\"{H(v.S("value"))}\"{req}>{When(f.Set("todate") == "1", $" {H(c.T("to"))} <input type=\"{t}\" name=\"{N("value2")}\" value=\"{H(v.S("value2"))}\" aria-label=\"{H(c.T("End date"))}\">")}</span>"; }
            case "link_field": return $"<div class=\"pair\"><input type=\"text\" id=\"{id}\" name=\"{N("url")}\" value=\"{H(v.S("url"))}\" placeholder=\"https://\"{req}>{When(i.Set("link_title", "optional") != "none", $"<input type=\"text\" name=\"{N("title")}\" value=\"{H(v.S("title"))}\" placeholder=\"{H(c.T("Title"))}\" aria-label=\"{H(c.T("Title"))}\">")}</div>";
            case "email": return $"<input type=\"email\" id=\"{id}\" name=\"{N("value")}\" value=\"{H(v.S("value"))}\" placeholder=\"{ph}\"{req}>";
            case "phone": return $"<input type=\"tel\" id=\"{id}\" name=\"{N("value")}\" value=\"{H(v.S("value"))}\" placeholder=\"{ph}\"{req}>";
            default:
            {
                var img = f.Type == "image"; var file = v.L("fid") > 0 ? await c.Db.One("SELECT * FROM {file_managed} WHERE [id]=@id", new { id = v.L("fid") }) : null; var ext = i.Set("file_extensions", img ? "png gif jpg jpeg webp" : "txt pdf doc docx xls xlsx");
                var had = file == null ? "" : $"<div class=\"had\">{(img ? $"<img class=\"thumb\" src=\"/files/{H(file.S("path"))}\" alt=\"\">" : $"<a href=\"/files/{H(file.S("path"))}\" target=\"_blank\">{H(file.S("name"))}</a>")} <label><input type=\"checkbox\" name=\"{N("remove")}\" value=\"1\"> {H(c.T("Remove"))}</label></div>{Ui.Hidden(N("fid"), v.L("fid"))}";
                return $"{had}<input type=\"file\" id=\"{id}\" name=\"{N("upload")}\" accept=\"{H(string.Join(",", ext.Split(' ').Select(e => "." + e)))}\"{When(file == null, req)}>{When(img && i.Set("alt_field", "1") == "1", $"<input type=\"text\" name=\"{N("alt")}\" value=\"{H(v.S("alt"))}\" placeholder=\"{H(c.T("Alternate text"))}\" aria-label=\"{H(c.T("Alternate text"))}\">")}{When(img && i.Set("title_field") == "1", $"<input type=\"text\" name=\"{N("title")}\" value=\"{H(v.S("title"))}\" placeholder=\"{H(c.T("Title"))}\" aria-label=\"{H(c.T("Title"))}\">")}{When(!img && i.Set("description_field") == "1", $"<input type=\"text\" name=\"{N("description")}\" value=\"{H(v.S("description"))}\" placeholder=\"{H(c.T("Description"))}\" aria-label=\"{H(c.T("Description"))}\">")}<small>{H(c.T("Files must be less than"))} {H(i.Set("max_filesize", await c.Site.Var("upload_mb", "25")))} MB. {H(c.T("Allowed file types:"))} {H(ext)}.</small>";
            }
        }
    }

    /// <summary>Reads posted values, checks them against the field's settings, and saves uploads.</summary>
    public static async Task<Dictionary<string, List<Row>>> Read(Ctx c, string type, string bundle, List<string> errors)
    {
        var all = new Dictionary<string, List<Row>>();
        foreach (var i in await Of(c.Site, type, bundle))
        {
            var f = i.Field; var n = f.Name; if (!c.Form.ContainsKey(n + "__sent")) continue; var items = new List<Row>(); var key = Columns(f)[0]; void Bad(string m) => errors.Add($"{i.D.Label}: {c.T(m)}");
            if (i.D.Widget is "options_select" or "options_buttons" or "options_onoff")
            {
                var ok = i.D.Widget == "options_onoff" ? ["0", "1"] : (await Options(c, i)).Select(o => o.Item1).ToHashSet();
                foreach (var v in c.Form[n].Where(v => !string.IsNullOrEmpty(v))) if (ok.Contains(v!)) items.Add(new Row { [key] = v }); else Bad("An illegal choice has been detected.");
                if (i.D.Widget == "options_onoff" && items.Count == 0) items.Add(new Row { [key] = 0L });
            }
            else if (i.D.Widget == "taxonomy_autocomplete") foreach (var t in c.F(n).Split(',').Select(t => t.Trim()).Where(t => t != "").Distinct(StringComparer.OrdinalIgnoreCase)) items.Add(new Row { [key] = await Taxonomy.FindOrMake(c.Site, f.Set("vocabulary"), t) });
            else if (i.D.Widget == "entityreference_autocomplete")
                foreach (var t in c.F(n).Split(',').Select(t => t.Trim()).Where(t => t != "")) { var id = Regex.Match(t, @"\((\d+)\)$") is { Success: true } m ? long.Parse(m.Groups[1].Value) : Val.Lng(f.Set("target", "node") == "user" ? await c.Db.Scalar("SELECT [id] FROM {users} WHERE [name]=@t", new { t }) : await c.Db.Scalar("SELECT [id] FROM {node} WHERE [title]=@t", new { t })); if (id > 0) items.Add(new Row { [key] = id }); else Bad($"\"{t}\" wasn't found."); }
            else
                foreach (var g in c.Form.Keys.Concat(c.Form.Files.Select(x => x.Name)).Where(k => k.StartsWith(n + ".")).Select(k => k.Split('.')).Where(k => k.Length == 3).Select(k => k[1]).Distinct().OrderBy(k => int.TryParse(c.F($"{n}.{k}._weight"), out var wt) ? wt : int.TryParse(k, out var kn) ? kn : 999))
                {
                    var r = new Row(); foreach (var col in Columns(f)) r[col] = c.F($"{n}.{g}.{col}");
                    if (f.Type is "file" or "image")
                    {
                        if (c.F($"{n}.{g}.remove") == "1") r["fid"] = null;
                        if (c.Form.Files[$"{n}.{g}.upload"] is { Length: > 0 } up)
                        {
                            var ext = i.Set("file_extensions", f.Type == "image" ? "png gif jpg jpeg webp" : "txt pdf doc docx xls xlsx").Split(' '); if (!ext.Contains(Path.GetExtension(up.FileName).TrimStart('.').ToLowerInvariant())) { Bad($"{up.FileName} can't be uploaded. Allowed file types: {string.Join(" ", ext)}."); continue; }
                            var max = Val.Dec(i.Set("max_filesize", "0")); if (max > 0 && up.Length > max * 1048576) { Bad($"{up.FileName} is larger than {max} MB."); continue; }
                            var url = await Ui.SaveUpload(c, up); r["fid"] = await c.Db.Scalar("SELECT [id] FROM {file_managed} WHERE [path]=@p", new { p = url[7..] });
                        }
                        if (r.L("fid") > 0) items.Add(r); continue;
                    }
                    var v = r.S(key).Trim(); if (v == "" && !r.Has("summary")) continue;
                    switch (f.Type)
                    {
                        case "text": if (v.Length > Val.Lng(f.Set("max_length", "255"))) Bad($"cannot be longer than {f.Set("max_length", "255")} characters."); if (i.Set("pattern") != "" && !Matches(i.Set("pattern"), v)) Bad(i.Set("pattern_message", "isn't in the right form.")); break;
                        case "number_integer" or "number_decimal" or "number_float": if (!decimal.TryParse(v, NumberStyles.Number, CultureInfo.InvariantCulture, out var num)) Bad("must be a number."); else { if (i.Set("min") != "" && num < Val.Dec(i.Set("min"))) Bad($"the value may be no less than {i.Set("min")}."); if (i.Set("max") != "" && num > Val.Dec(i.Set("max"))) Bad($"the value may be no greater than {i.Set("max")}."); if (f.Type == "number_integer") r[key] = Math.Truncate(num); } break;
                        case "email": if (!Regex.IsMatch(v, @"^[^@\s]+@[^@\s]+\.[^@\s]+$")) Bad($"\"{v}\" isn't an email address."); break;
                        case "link_field": if (!Regex.IsMatch(v, @"^(https?://|/|mailto:|tel:)", RegexOptions.IgnoreCase)) r[key] = Regex.IsMatch(v, @"^[a-z]+:", RegexOptions.IgnoreCase) ? null : "https://" + v; break;
                        case "date" or "datetime": if (!DateTime.TryParse(v, CultureInfo.InvariantCulture, out _)) Bad("isn't a valid date."); break;
                    }
                    if (r.ContainsKey("format") && !await Filters.CanUse(c, r.S("format"))) r["format"] = await Filters.Fallback(c.Site);
                    if (r.Has(key) || r.Has("summary")) items.Add(r);
                }
            if (f.Cardinality > 0 && items.Count > f.Cardinality) { Bad($"this field can hold only {f.Cardinality}."); items = items.Take(f.Cardinality).ToList(); }
            if (i.D.Required && !items.Any(x => x.S(key) is not ("" or "0") || f.Type.StartsWith("number") && x.Has(key))) errors.Add($"{i.D.Label} {c.T("field is required.")}");
            all[n] = items;
        }
        return all;
    }
    public static bool Matches(string pattern, string v) { try { return Regex.IsMatch(v, "^(?:" + pattern + ")$", RegexOptions.None, TimeSpan.FromMilliseconds(250)); } catch (Exception e) when (e is ArgumentException or RegexMatchTimeoutException) { return true; } }

    // ---- display --------------------------------------------------------------------------------------------------------------
    public static async Task<string> Render(Ctx c, string type, string bundle, Dictionary<string, List<Row>> values, string mode)
    {
        var sb = new StringBuilder();
        foreach (var i in (await Of(c.Site, type, bundle)).OrderBy(i => i.Show(mode).Weight))
        {
            var d = i.Show(mode); if (d.Type is "hidden" || values.GetValueOrDefault(i.Field.Name) is not { Count: > 0 } items) continue; var html = await Format(c, i, d, items); if (html.Count == 0) continue;
            sb.Append($"<div class=\"field-out field-name-{i.Field.Name.Replace('_', '-')} field-type-{i.Field.Type.Replace('_', '-')} label-{d.Label}\">{When(d.Label != "hidden", $"<div class=\"field-label\">{H(c.Say("field", I18n.FieldId(i), "label", i.D.Label))}:</div>")}<div class=\"field-items\">{Join(html, x => $"<div class=\"field-item\">{x}</div>")}</div></div>");
        }
        return sb.ToString();
    }

    public static async Task<List<string>> Format(Ctx c, Instance i, DisplayInfo d, List<Row> items)
    {
        var f = i.Field; var fm = d.Type == "" ? Types[f.Type].Formatters[0] : d.Type; var o = new List<string>(); string S(string k, string def = "") => d.Settings.TryGetValue(k, out var v) && v != "" ? v : def;
        if (fm == "file_table") { var fs = new List<Row>(); foreach (var x in items) if (await c.Db.One("SELECT * FROM {file_managed} WHERE [id]=@id", new { id = x.L("fid") }) is { } r) fs.Add(r); return [Ui.Table([c.T("Attachment"), c.T("Size")], fs.Select(r => new[] { $"<a href=\"/files/{H(r.S("path"))}\">{H(r.S("name"))}</a>", $"{Math.Max(1, r.L("size") / 1024)} KB" }), "")]; }
        foreach (var x in items)
            switch (fm)
            {
                case "text_plain": o.Add(H(Plain(x.S("value"))).Replace("\n", "<br>")); break;
                case "text_default": o.Add(i.Set("text_processing", f.Type == "text" ? "0" : "1") == "1" ? await Filters.Apply(c.Site, x.S("value"), x.S("format")) : H(x.S("value")).Replace("\n", "<br>")); break;
                case "text_trimmed" or "text_summary_or_trimmed": if (fm == "text_summary_or_trimmed" && x.Has("summary")) o.Add(await Filters.Apply(c.Site, x.S("summary"), x.S("format"))); else { var len = (int)Val.Lng(S("trim_length", "600")); var br = x.S("value").IndexOf("<!--break-->", StringComparison.Ordinal); o.Add(br > 0 ? await Filters.Apply(c.Site, x.S("value")[..br], x.S("format")) : Trim(await Filters.Apply(c.Site, x.S("value"), x.S("format")), len)); } break;
                case "list_default": o.Add(H((await Options(c, i)).FirstOrDefault(p => p.Item1 == x.S("value")).Item2 ?? x.S("value"))); break;
                case "list_key": o.Add(H(x.S("value"))); break;
                case "number_integer" or "number_decimal": { var v = x.D("value"); var dec = f.Type == "number_integer" ? "0" : S("scale", "2"); o.Add(H(i.Set("prefix")) + v.ToString((S("thousand", "1") == "1" ? "N" : "F") + dec, CultureInfo.InvariantCulture) + H(i.Set("suffix"))); break; }
                case "number_unformatted": o.Add(H(x.S("value"))); break;
                case "taxonomy_term_reference_link" or "taxonomy_term_reference_plain": if (await c.Db.One("SELECT [name] FROM {taxonomy_term_data} WHERE [id]=@id", new { id = x.L("tid") }) is { } t) o.Add(fm.EndsWith("plain") ? H(c.Say("term", x.L("tid"), "name", t.S("name"), true)) : $"<a href=\"{await Paths.Url(c, "taxonomy/term/" + x.L("tid"))}\">{H(c.Say("term", x.L("tid"), "name", t.S("name"), true))}</a>"); break;
                case "image" or "file_default" or "file_url_plain":
                    if (await c.Db.One("SELECT * FROM {file_managed} WHERE [id]=@id", new { id = x.L("fid") }) is { } file)
                    {
                        var url = "/files/" + file.S("path"); if (fm == "file_url_plain") { o.Add(H(c.BaseUrl + url)); break; } if (fm == "file_default") { o.Add($"<a class=\"file\" href=\"{H(url)}\">{Icon("file")} {H(x.Has("description") ? x.S("description") : file.S("name"))}</a>"); break; }
                        var img = $"<img src=\"{H(S("image_style") == "" ? url : $"/styles/{S("image_style")}/{file.S("path")}")}\" alt=\"{H(x.S("alt"))}\"{When(x.Has("title"), $" title=\"{H(x.S("title"))}\"")} loading=\"lazy\">"; o.Add(S("image_link") switch { "file" => $"<a href=\"{H(url)}\">{img}</a>", "content" => $"<a href=\"{H(c.R.GetValueOrDefault("_entity_url", ""))}\">{img}</a>", _ => img });
                    }
                    break;
                case "date_default" or "date_plain": { async Task<string> One(string v) => fm == "date_plain" ? H(v) : DateTime.TryParse(v, CultureInfo.InvariantCulture, out var dt) ? H(await Dates.Format(c.Site, dt, S("format", f.Type == "date" ? "date_only" : "medium"))) : H(v); o.Add(await One(x.S("value")) + (x.Has("value2") ? " – " + await One(x.S("value2")) : "")); break; }
                case "link_default": o.Add($"<a href=\"{H(x.S("url"))}\"{When(i.Set("target") == "_blank", " target=\"_blank\" rel=\"noopener\"")}>{H(x.Has("title") ? x.S("title") : x.S("url"))}</a>"); break;
                case "link_plain": o.Add(H(x.S("url"))); break;
                case "email_default": o.Add($"<a href=\"mailto:{H(x.S("value"))}\">{H(x.S("value"))}</a>"); break;
                case "phone_default": o.Add($"<a href=\"tel:{H(x.S("value"))}\">{H(x.S("value"))}</a>"); break;
                case "entityreference_label" or "entityreference_teaser" or "entityreference_id":
                    if (fm == "entityreference_id") { o.Add(x.S("target_id")); break; }
                    if (f.Set("target", "node") == "user") { if (await c.Db.One("SELECT [id],[name] FROM {users} WHERE [id]=@id", new { id = x.L("target_id") }) is { } u) o.Add($"<a href=\"{c.U("user/" + u.L("id"))}\">{H(u.S("name"))}</a>"); break; }
                    if (await Nodes.Load(c.Site, x.L("target_id")) is { } nd && Nodes.CanView(c, nd)) o.Add(fm == "entityreference_teaser" ? await NodeView.Render(c, nd, "teaser") : $"<a href=\"{await Paths.Url(c, "node/" + nd.Id)}\">{H(nd.Title)}</a>"); break;
                default: o.Add(H(x.S(Columns(f)[0]))); break;
            }
        return o;
    }

    /// <summary>Cuts HTML at a sentence or word near the limit without leaving tags open.</summary>
    public static string Trim(string html, int len)
    {
        if (len <= 0 || Plain(html).Length <= len) return html; var doc = new AngleSharp.Html.Parser.HtmlParser().ParseDocument("<body>" + html + "</body>"); var left = len;
        void Walk(AngleSharp.Dom.INode n) { foreach (var ch in n.ChildNodes.ToList()) { if (left <= 0) { n.RemoveChild(ch); continue; } if (ch is AngleSharp.Dom.IText t) { if (t.Data.Length > left) { var cut = t.Data[..left]; var at = Math.Max(cut.LastIndexOf(". ", StringComparison.Ordinal) + 1, 0); if (at < left / 2) at = cut.LastIndexOf(' '); t.Data = (at > 0 ? cut[..at] : cut).TrimEnd() + "…"; left = 0; } else left -= t.Data.Length; } else Walk(ch); } }
        Walk(doc.Body!); return doc.Body!.InnerHtml;
    }
}
