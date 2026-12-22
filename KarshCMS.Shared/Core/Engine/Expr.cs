namespace KarshCMS.Core.Engine;

/// <summary>Small, side-effect-free expression language used by formulas, rules and visibility conditions.</summary>
public static class Expr
{
    public delegate object? Lookup(string name);
    private delegate object? Node(Lookup v);
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, Node> Cache = new();
    private static readonly Regex TokenRx = new(@"\s*(?:(\d+(?:\.\d+)?)|'([^']*)'|""([^""]*)""|([A-Za-z_][\w.]*)|(==|!=|<=|>=|[-+*/%()<>=,]))", RegexOptions.Compiled);

    public static object? Eval(string src, Lookup v) => Cache.GetOrAdd(src, s => new Parser(s).Parse())(v);

    /// <summary>Dotted names used by an expression, e.g. customer.discount.</summary>
    public static IEnumerable<string> Dotted(string src) =>
        Regex.Matches(Regex.Replace(src, @"'[^']*'|""[^""]*""", ""), @"\b[A-Za-z_]\w*\.\w+").Select(m => m.Value).Distinct();

    public static string? Check(string src)
    {
        try { new Parser(src).Parse(); return null; }
        catch (UserError e) { return e.Message; }
    }

    private sealed class Parser
    {
        private readonly List<(char Kind, string Text)> _t = [];
        private int _p;
        private readonly string _src;

        public Parser(string src)
        {
            _src = src;
            var i = 0;
            while (i < src.Length)
            {
                if (string.IsNullOrWhiteSpace(src[i..])) break;
                var m = TokenRx.Match(src, i);
                if (!m.Success || m.Index != i) throw new UserError($"Can't read the formula \"{src}\" near \"{src[i..]}\".");
                if (m.Groups[1].Success) _t.Add(('n', m.Groups[1].Value));
                else if (m.Groups[2].Success) _t.Add(('s', m.Groups[2].Value));
                else if (m.Groups[3].Success) _t.Add(('s', m.Groups[3].Value));
                else if (m.Groups[4].Success) _t.Add(('i', m.Groups[4].Value));
                else _t.Add(('o', m.Groups[5].Value));
                i = m.Index + m.Length;
            }
        }

        public Node Parse()
        {
            var n = Or();
            if (_p < _t.Count) throw new UserError($"Unexpected \"{_t[_p].Text}\" in \"{_src}\".");
            return n;
        }

        private bool Op(params string[] ops)
        {
            if (_p < _t.Count && (_t[_p].Kind == 'o' || _t[_p].Kind == 'i') && ops.Contains(_t[_p].Text.ToLowerInvariant())) { _p++; return true; }
            return false;
        }
        private string Prev => _t[_p - 1].Text.ToLowerInvariant();

        private Node Or() { var a = And(); while (Op("or")) { var l = a; var r = And(); a = v => Val.Bool(l(v)) || Val.Bool(r(v)); } return a; }
        private Node And() { var a = Not(); while (Op("and")) { var l = a; var r = Not(); a = v => Val.Bool(l(v)) && Val.Bool(r(v)); } return a; }
        private Node Not() { if (Op("not")) { var x = Not(); return v => !Val.Bool(x(v)); } return Cmp(); }

        private Node Cmp()
        {
            var l = Add();
            if (!Op("=", "==", "!=", "<", ">", "<=", ">=")) return l;
            var op = Prev; var r = Add();
            return v =>
            {
                var c = Compare(l(v), r(v));
                return op switch { "=" or "==" => c == 0, "!=" => c != 0, "<" => c < 0, ">" => c > 0, "<=" => c <= 0, _ => c >= 0 };
            };
        }

        private Node Add()
        {
            var a = Mul();
            while (Op("+", "-"))
            {
                var op = Prev; var l = a; var r = Mul();
                a = v =>
                {
                    object? x = l(v), y = r(v);
                    if (op == "+" && (x is string || y is string)) return Val.Str(x) + Val.Str(y);
                    return op == "+" ? Val.Dec(x) + Val.Dec(y) : Val.Dec(x) - Val.Dec(y);
                };
            }
            return a;
        }

        private Node Mul()
        {
            var a = Unary();
            while (Op("*", "/", "%"))
            {
                var op = Prev; var l = a; var r = Unary();
                a = v =>
                {
                    decimal x = Val.Dec(l(v)), y = Val.Dec(r(v));
                    return op == "*" ? x * y : y == 0 ? 0m : op == "/" ? x / y : x % y;
                };
            }
            return a;
        }

        private Node Unary() { if (Op("-")) { var x = Unary(); return v => -Val.Dec(x(v)); } return Atom(); }

        private Node Atom()
        {
            if (_p >= _t.Count) throw new UserError($"\"{_src}\" ends too early.");
            var (k, text) = _t[_p++];
            if (k == 'n') { var d = decimal.Parse(text, CultureInfo.InvariantCulture); return _ => d; }
            if (k == 's') return _ => text;
            if (k == 'o' && text == "(") { var e = Or(); Close(); return e; }
            if (k != 'i') throw new UserError($"Unexpected \"{text}\" in \"{_src}\".");
            if (!Op("(")) return text.ToLowerInvariant() switch { "true" => _ => true, "false" => _ => false, _ => v => v(text) };
            var args = new List<Node>();
            if (!Op(")"))
            {
                do args.Add(Or()); while (Op(","));
                Close();
            }
            return Call(text.ToLowerInvariant(), args);
        }

        private void Close() { if (!Op(")")) throw new UserError($"Missing \")\" in \"{_src}\"."); }

        private Node Call(string f, List<Node> a)
        {
            Node A(int i) => i < a.Count ? a[i] : throw new UserError($"{f}() needs more values in \"{_src}\".");
            static DateTime Dt(object? o) => DateTime.TryParse(Val.Str(o), CultureInfo.InvariantCulture, out var d) ? d : DateTime.Today;
            switch (f)
            {
                case "if": { Node c = A(0), x = A(1), y = A(2); return v => Val.Bool(c(v)) ? x(v) : y(v); }
                case "round": { var x = A(0); var n = a.Count > 1 ? a[1] : _ => 2m; return v => Math.Round(Val.Dec(x(v)), (int)Val.Lng(n(v)), MidpointRounding.AwayFromZero); }
                case "abs": { var x = A(0); return v => Math.Abs(Val.Dec(x(v))); }
                case "floor": { var x = A(0); return v => Math.Floor(Val.Dec(x(v))); }
                case "min": { Node x = A(0), y = A(1); return v => Math.Min(Val.Dec(x(v)), Val.Dec(y(v))); }
                case "max": { Node x = A(0), y = A(1); return v => Math.Max(Val.Dec(x(v)), Val.Dec(y(v))); }
                case "pow": { Node x = A(0), y = A(1); return v => (decimal)Math.Pow((double)Val.Dec(x(v)), (double)Val.Dec(y(v))); }
                case "today": return _ => DateTime.Today.ToString("yyyy-MM-dd");
                case "now": return _ => DateTime.Now.ToString("yyyy-MM-ddTHH:mm");
                case "days": { Node x = A(0), y = A(1); return v => (object)(decimal)(Dt(y(v)).Date - Dt(x(v)).Date).Days; }
                case "hours": { Node x = A(0), y = A(1); return v => (object)Math.Round((decimal)(Dt(y(v)) - Dt(x(v))).TotalHours, 2); }
                case "adddays": { Node x = A(0), y = A(1); return v => Dt(x(v)).AddDays((double)Val.Dec(y(v))).ToString("yyyy-MM-dd"); }
                case "age": { var x = A(0); return v => Val.Str(x(v)) == "" ? null : (object)Math.Floor((decimal)(DateTime.Today - Dt(x(v))).TotalDays / 365.25m); }
                case "upper": { var x = A(0); return v => Val.Str(x(v)).ToUpperInvariant(); }
                case "lower": { var x = A(0); return v => Val.Str(x(v)).ToLowerInvariant(); }
                case "len": { var x = A(0); return v => (object)(decimal)Val.Str(x(v)).Length; }
                case "monthname": { var x = A(0); return v => Dt(x(v)).ToString("MMMM yyyy", CultureInfo.InvariantCulture); }
                case "text": { var x = A(0); return v => Val.Str(x(v)); }
                case "contains": { Node x = A(0), y = A(1); return v => Val.Str(x(v)).Contains(Val.Str(y(v)), StringComparison.OrdinalIgnoreCase); }
                case "empty": { var x = A(0); return v => Val.Str(x(v)) is "" or "0"; }
                case "created": return v => Val.Bool(v("$new"));
                case "deleted": return v => Val.Bool(v("$deleted"));
                case "becomes":
                {
                    Node x = A(0), y = A(1);
                    return v => { var n = Val.Str(x(v)); var to = Val.Str(y(v)); return Val.Str(v(n)) == to && Val.Str(v("$old." + n)) != to; };
                }
                case "changed": { var x = A(0); return v => { var n = Val.Str(x(v)); return Val.Str(v(n)) != Val.Str(v("$old." + n)); }; }
                default: throw new UserError($"Unknown function {f}() in \"{_src}\".");
            }
        }

        private static int Compare(object? a, object? b)
        {
            if (a is string || b is string)
            {
                string x = Val.Str(a), y = Val.Str(b);
                if (a is string && b is string || !decimal.TryParse(x, out _) || !decimal.TryParse(y, out _))
                    return string.Compare(x, y, StringComparison.OrdinalIgnoreCase);
            }
            return Val.Dec(a).CompareTo(Val.Dec(b));
        }
    }
}
