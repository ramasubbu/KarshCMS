using System.Collections;

namespace KarshCMS.Core.Engine;

/// <summary>
/// Theme template engine. Syntax: {{ value }} (escaped), {{{ value }}} (raw), {{ value|filter:arg }},
/// {% if a.b %} … {% else %} … {% endif %}, {% for x in list %} … {% endfor %}.
/// </summary>
public static class Template
{
    private abstract record Node;
    private sealed record Text(string Value) : Node;
    private sealed record Out(string Expr, bool Raw) : Node;
    private sealed record If(string Expr, List<Node> Then, List<Node> Else) : Node;
    private sealed record For(string Var, string Expr, List<Node> Body) : Node;

    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, List<Node>> Cache = new();
    private static readonly Regex Rx = new(@"\{\{\{(.+?)\}\}\}|\{\{(.+?)\}\}|\{%\s*(.+?)\s*%\}", RegexOptions.Compiled | RegexOptions.Singleline);

    public static string Render(string src, IDictionary<string, object?> data)
    {
        if (Cache.Count > 500) Cache.Clear();
        var sb = new StringBuilder();
        Write(Cache.GetOrAdd(src, Parse), new Scope(data, null), sb);
        return sb.ToString();
    }

    private sealed class Scope(IDictionary<string, object?> vars, Scope? parent)
    {
        public object? Get(string n) => vars.TryGetValue(n, out var v) ? v : parent?.Get(n);
    }

    private static List<Node> Parse(string src)
    {
        var root = new List<Node>();
        var stack = new Stack<(List<Node> Into, Node? Owner)>();
        stack.Push((root, null));
        var i = 0;
        foreach (Match m in Rx.Matches(src))
        {
            if (m.Index > i) stack.Peek().Into.Add(new Text(src[i..m.Index]));
            i = m.Index + m.Length;
            if (m.Groups[1].Success) stack.Peek().Into.Add(new Out(m.Groups[1].Value.Trim(), true));
            else if (m.Groups[2].Success) stack.Peek().Into.Add(new Out(m.Groups[2].Value.Trim(), false));
            else
            {
                var t = m.Groups[3].Value;
                if (t.StartsWith("if ")) { var n = new If(t[3..].Trim(), [], []); stack.Peek().Into.Add(n); stack.Push((n.Then, n)); }
                else if (t == "else" && stack.Peek().Owner is If f) { stack.Pop(); stack.Push((f.Else, f)); }
                else if (t.StartsWith("for ") && Regex.Match(t, @"^for\s+(\w+)\s+in\s+(.+)$") is { Success: true } fm)
                { var n = new For(fm.Groups[1].Value, fm.Groups[2].Value.Trim(), []); stack.Peek().Into.Add(n); stack.Push((n.Body, n)); }
                else if (t is "endif" or "endfor" && stack.Count > 1) stack.Pop();
            }
        }
        if (i < src.Length) root.Add(new Text(src[i..]));
        return root;
    }

    private static void Write(List<Node> nodes, Scope s, StringBuilder sb)
    {
        foreach (var n in nodes)
            switch (n)
            {
                case Text t: sb.Append(t.Value); break;
                case Out o: var v = Val.Str(Eval(o.Expr, s)); sb.Append(o.Raw ? v : H(v)); break;
                case If f: Write(Truthy(f.Expr, s) ? f.Then : f.Else, s, sb); break;
                case For f:
                    if (Eval(f.Expr, s) is IEnumerable list and not string)
                        foreach (var item in list) Write(f.Body, new Scope(new Dictionary<string, object?> { [f.Var] = item }, s), sb);
                    break;
            }
    }

    private static bool Truthy(string expr, Scope s)
    {
        if (expr.StartsWith("not ")) return !Truthy(expr[4..], s);
        var m = Regex.Match(expr, @"^(.+?)\s*(==|!=)\s*['""]?([^'""]*)['""]?$");
        if (m.Success) return Val.Str(Eval(m.Groups[1].Value, s)) == m.Groups[3].Value == (m.Groups[2].Value == "==");
        return Eval(expr, s) switch { null => false, string x => x is not ("" or "0"), IEnumerable e => e.Cast<object?>().Any(), var x => Val.Bool(x) };
    }

    private static object? Eval(string expr, Scope s)
    {
        var parts = expr.Split('|');
        object? v = null;
        var path = parts[0].Trim().Split('.');
        for (var i = 0; i < path.Length; i++)
            v = i == 0 ? s.Get(path[0]) : v switch
            {
                IDictionary<string, object?> d => d.TryGetValue(path[i], out var x) ? x : null,
                IList l when int.TryParse(path[i], out var ix) && ix < l.Count => l[ix],
                _ => null
            };
        foreach (var f in parts.Skip(1))
        {
            var a = f.Trim().Split(':', 2);
            var str = Val.Str(v);
            v = a[0] switch
            {
                "upper" => str.ToUpperInvariant(),
                "lower" => str.ToLowerInvariant(),
                "strip" => Regex.Replace(str, "<[^>]+>", " "),
                "truncate" => int.TryParse(a.ElementAtOrDefault(1), out var n) && str.Length > n ? str[..n].TrimEnd() + "…" : str,
                "date" => DateTime.TryParse(str, out var d) ? d.ToString(a.ElementAtOrDefault(1) ?? "d MMM yyyy") : str,
                "default" => str == "" ? a.ElementAtOrDefault(1) : v,
                "url" => Uri.EscapeDataString(str),
                _ => v
            };
        }
        return v;
    }

    /// <summary>Turns JSON into the dictionaries and lists templates can walk.</summary>
    public static object? FromJson(JsonElement e) => e.ValueKind switch
    {
        JsonValueKind.Object => e.EnumerateObject().GroupBy(p => p.Name).ToDictionary(g => g.Key, g => FromJson(g.Last().Value)),
        JsonValueKind.Array => e.EnumerateArray().Select(FromJson).ToList(),
        JsonValueKind.String => e.GetString(),
        JsonValueKind.Number => e.TryGetDecimal(out var d) ? d : e.GetDouble(),
        JsonValueKind.True => true,
        JsonValueKind.False => false,
        _ => null
    };

    public static object? Walk(object? v, string path)
    {
        foreach (var p in path.Split('.', StringSplitOptions.RemoveEmptyEntries))
            v = v switch
            {
                IDictionary<string, object?> d => d.TryGetValue(p, out var x) ? x : null,
                IList l when int.TryParse(p, out var ix) && ix < l.Count => l[ix],
                _ => null
            };
        return v;
    }
}
