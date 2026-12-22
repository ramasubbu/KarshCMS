namespace KarshCMS.Core.Pages;

/// <summary>Accounting reports from posted double-entry vouchers, plus the GST summary.</summary>
public static class Books
{
    private const string Base = "books/";
    public static void Map()
    {
        Router.Get("books", null, c => Task.FromResult(c.Redirect(Base + "trial")));
        Router.Get("books/{report}", null, Show);
    }
    private static readonly (string Key, string Title)[] All = [("trial", "Trial balance"), ("pl", "Profit and loss"), ("bs", "Balance sheet"), ("daybook", "Day book"), ("ledger", "Ledger"), ("gst", "GST summary")];
    private sealed record Bal(long Id, string Ledger, string Group, string Nature, decimal Amount);

    private static async Task<Page?> Show(Ctx c)
    {
        var e = await c.Site.Entity("acc_voucher") ?? throw new NotFound(); if (!c.Can(e, "view")) throw new Forbidden();
        var r = c.R["report"]; if (!All.Any(a => a.Key == r)) throw new NotFound();
        var fy = new DateTime(DateTime.Today.Month >= 4 ? DateTime.Today.Year : DateTime.Today.Year - 1, 4, 1);
        string D(string k, DateTime d) => (DateTime.TryParse(c.Query(k), out var x) ? x : d).ToString("yyyy-MM-dd");
        var from = D("from", fy); var to = D("to", DateTime.Today); var ledgers = await c.Db.Query("SELECT [id],[title] FROM {acc_ledger} ORDER BY [title]");
        var pick = r == "ledger" ? $"<select name=\"id\" aria-label=\"{H(c.T("Ledger"))}\">{Ui.Options(ledgers.Select(l => (l.S("id"), l.S("title"))), c.Query("id"))}</select>" : "";
        var top = $"<div class=\"tabs\">{Join(All, a => $"<a href=\"{c.U(Base + a.Key)}?from={from}&amp;to={to}\"{When(a.Key == r, " aria-current=\"true\"")}>{H(c.T(a.Title))}</a>")}</div><form class=\"filters\">{pick}<input type=\"date\" name=\"from\" value=\"{from}\" aria-label=\"{H(c.T("From"))}\"><input type=\"date\" name=\"to\" value=\"{to}\" aria-label=\"{H(c.T("To"))}\"><button class=\"btn\">{H(c.T("Show"))}</button></form>";
        var body = r switch { "trial" => await Trial(c, to), "pl" => await Pl(c, from, to), "bs" => await Bs(c, to), "daybook" => await Day(c, from, to), "ledger" => await Ledger(c, ledgers, from, to), _ => await Gst(c, from, to) };
        return new Page(All.First(a => a.Key == r).Title, top + body) { Actions = $"<button class=\"btn\" onclick=\"print()\">{H(c.T("Print"))}</button>", Crumbs = [("Finance and Accounting", "app/accounts")] };
    }

    /// <summary>Balance per ledger, debit positive. An empty from date means everything so far, with opening balances.</summary>
    private static async Task<List<Bal>> Balances(Ctx c, string from, string to)
    {
        var args = new Row { ["to"] = to }; if (from != "") args["from"] = from;
        var rows = await c.Db.Query($"SELECT l.[id], l.[title], l.[opening], l.[opening_side], g.[title] AS grp, g.[nature], COALESCE((SELECT SUM(COALESCE(e.[debit],0)-COALESCE(e.[credit],0)) FROM {{acc_entry}} e JOIN {{acc_voucher}} v ON v.[id]=e.[parent_id] WHERE e.[ledger]=l.[id] AND v.[state]='Posted' AND v.[vdate]<=@to{When(from != "", " AND v.[vdate]>=@from")}),0) AS bal FROM {{acc_ledger}} l LEFT JOIN {{acc_group}} g ON g.[id]=l.[acc_group] ORDER BY g.[title], l.[title]", args);
        return rows.Select(r => new Bal(r.L("id"), r.S("title"), r.S("grp"), r.S("nature"), r.D("bal") + (from != "" ? 0 : r.S("opening_side") == "Credit" ? -r.D("opening") : r.D("opening")))).ToList();
    }
    private static string M(Ctx c, decimal v) => v == 0 ? "" : $"<span class=\"num\">{H(c.BaseMoney(v))}</span>";
    private static string Link(Ctx c, string name, long id) => id == 0 ? H(name) : $"<a href=\"{c.U(Base + "ledger")}?id={id}\">{H(name)}</a>";
    private static string Kpi(Ctx c, string label, decimal v) => $"<div class=\"kpi\"><span>{H(c.T(label))}</span><b>{H(c.BaseMoney(v))}</b></div>";

    private static async Task<string> Trial(Ctx c, string to)
    {
        var b = (await Balances(c, "", to)).Where(x => x.Amount != 0).ToList(); var dr = b.Where(x => x.Amount > 0).Sum(x => x.Amount); var cr = -b.Where(x => x.Amount < 0).Sum(x => x.Amount);
        var rows = b.Select(x => new[] { Link(c, x.Ledger, x.Id), H(x.Group), M(c, Math.Max(x.Amount, 0)), M(c, Math.Max(-x.Amount, 0)) }).ToList();
        if (rows.Count > 0) rows.Add([$"<b>{H(c.T("Total"))}</b>", "", $"<b>{M(c, dr)}</b>", $"<b>{M(c, cr)}</b>"]);
        return Ui.Table(new[] { "Ledger", "Group", "Debit", "Credit" }.Select(c.T), rows, c.T("No posted vouchers yet.")) + When(Math.Round(dr - cr, 2) != 0, $"<div class=\"msg msg-error\">{H(c.T("Opening balances don't agree. The difference is"))} {H(c.BaseMoney(Math.Abs(dr - cr)))}</div>");
    }

    private static string Side(Ctx c, string title, List<Bal> list)
    {
        var rows = new List<string[]>();
        foreach (var g in list.Where(x => x.Amount != 0).GroupBy(x => x.Group))
        {
            rows.Add([$"<b>{H(g.Key)}</b>", $"<b>{M(c, g.Sum(x => x.Amount))}</b>"]);
            foreach (var x in g) rows.Add(["&nbsp;&nbsp;" + Link(c, x.Ledger, x.Id), M(c, x.Amount)]);
        }
        rows.Add([$"<b>{H(c.T("Total"))}</b>", $"<b class=\"num\">{H(c.BaseMoney(list.Sum(x => x.Amount)))}</b>"]);
        return Ui.Card(c.T(title), Ui.Table(["", c.T("Amount")], rows, ""));
    }

    private static async Task<string> Pl(Ctx c, string from, string to)
    {
        var b = await Balances(c, from, to); var inc = b.Where(x => x.Nature == "Income").Select(x => x with { Amount = -x.Amount }).ToList(); var exp = b.Where(x => x.Nature == "Expense").ToList(); decimal i = inc.Sum(x => x.Amount), o = exp.Sum(x => x.Amount);
        return $"<div class=\"kpis\">{Kpi(c, "Income", i)}{Kpi(c, "Expenses", o)}{Kpi(c, i >= o ? "Net profit" : "Net loss", Math.Abs(i - o))}</div><div class=\"cols\">{Side(c, "Expenses", exp)}{Side(c, "Income", inc)}</div>";
    }

    private static async Task<string> Bs(Ctx c, string to)
    {
        var b = await Balances(c, "", to); var profit = -b.Where(x => x.Nature is "Income" or "Expense").Sum(x => x.Amount);
        var l = b.Where(x => x.Nature is "Liability" or "").Select(x => x with { Amount = -x.Amount }).Append(new Bal(0, c.T("Profit so far"), c.T("Reserves"), "", profit)).ToList();
        return $"<div class=\"cols\">{Side(c, "Liabilities", l)}{Side(c, "Assets", b.Where(x => x.Nature == "Asset").ToList())}</div>";
    }

    private static async Task<string> Day(Ctx c, string from, string to)
    {
        var rows = await c.Db.Query($"SELECT * FROM {{acc_voucher}} WHERE [vdate]>=@from AND [vdate]<=@to ORDER BY [vdate] DESC, [id] DESC{c.Db.Limit(500)}", new { from, to });
        return Ui.Table(new[] { "Date", "Voucher", "Type", "Narration", "State", "Amount" }.Select(c.T), rows.Select(r => new[] { H(r.S("vdate")), $"<a href=\"{c.U("record/acc_voucher/" + r.L("id"))}\">{H(r.S("title"))}</a>", H(r.S("vtype")), H(r.S("narration")), Ui.Badge(c, r.S("state")), M(c, r.D("total")) }), c.T("No vouchers in these dates."));
    }

    private static async Task<string> Ledger(Ctx c, List<Row> ledgers, string from, string to)
    {
        var id = Val.Lng(c.Query("id")); if (id == 0) id = ledgers.FirstOrDefault()?.L("id") ?? 0; if (id == 0) return $"<div class=\"empty\">{H(c.T("No ledgers yet."))}</div>";
        var open = (await Balances(c, "", DateTime.Parse(from, CultureInfo.InvariantCulture).AddDays(-1).ToString("yyyy-MM-dd"))).FirstOrDefault(x => x.Id == id) ?? throw new NotFound(); var bal = open.Amount;
        var rows = await c.Db.Query("SELECT v.[id],v.[title],v.[vdate],v.[narration],e.[debit],e.[credit] FROM {acc_entry} e JOIN {acc_voucher} v ON v.[id]=e.[parent_id] WHERE e.[ledger]=@id AND v.[state]='Posted' AND v.[vdate]>=@from AND v.[vdate]<=@to ORDER BY v.[vdate],v.[id]", new { id, from, to });
        string B(decimal v) => $"<span class=\"num\">{H(c.BaseMoney(Math.Abs(v)))} {(v >= 0 ? "Dr" : "Cr")}</span>";
        var list = new List<string[]> { new[] { H(from), H(c.T("Opening balance")), "", "", "", B(bal) } };
        foreach (var r in rows) { bal += r.D("debit") - r.D("credit"); list.Add([H(r.S("vdate")), $"<a href=\"{c.U("record/acc_voucher/" + r.L("id"))}\">{H(r.S("title"))}</a>", H(r.S("narration")), M(c, r.D("debit")), M(c, r.D("credit")), B(bal)]); }
        return $"<h2>{H(open.Ledger)}</h2>" + Ui.Table(new[] { "Date", "Voucher", "Narration", "Debit", "Credit", "Balance" }.Select(c.T), list, "");
    }

    private static async Task<string> Gst(Ctx c, string from, string to)
    {
        if (await c.Site.Entity("gst_invoice") == null) return $"<div class=\"empty\"><p>{H(c.T("Install GST Book to see tax by rate."))}</p></div>";
        Task<List<Row>> Sum(string head, string date) => c.Db.Query($"SELECT i.[gst_rate], SUM(i.[taxable]) AS tx, SUM(i.[cgst]) AS cg, SUM(i.[sgst]) AS sg, SUM(i.[igst]) AS ig FROM {{{head}_item}} i JOIN {{{head}}} h ON h.[id]=i.[parent_id] WHERE h.[{date}]>=@from AND h.[{date}]<=@to AND h.[status] NOT IN ('Draft','Cancelled') GROUP BY i.[gst_rate] ORDER BY i.[gst_rate]", new { from, to });
        static decimal Tax(Row r) => r.D("cg") + r.D("sg") + r.D("ig");
        string T(string t, List<Row> rows) => Ui.Card(c.T(t), Ui.Table(new[] { "Rate", "Taxable value", "CGST", "SGST", "IGST", "Total tax" }.Select(c.T), rows.Select(r => new[] { r.S("gst_rate") + "%", M(c, r.D("tx")), M(c, r.D("cg")), M(c, r.D("sg")), M(c, r.D("ig")), M(c, Tax(r)) }), c.T("Nothing in these dates.")));
        var s = await Sum("gst_invoice", "invoice_date"); var p = await Sum("gst_purchase", "bill_date"); decimal sold = s.Sum(Tax), bought = p.Sum(Tax), net = sold - bought;
        return $"<div class=\"kpis\">{Kpi(c, "Tax on sales", sold)}{Kpi(c, "Input tax credit", bought)}{Kpi(c, net >= 0 ? "To pay" : "Credit to carry forward", Math.Abs(net))}</div>" + T("Outward supplies (for GSTR-1)", s) + T("Inward supplies (for GSTR-3B)", p);
    }
}
