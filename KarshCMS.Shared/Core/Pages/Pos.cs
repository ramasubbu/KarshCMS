namespace KarshCMS.Core.Pages;

/// <summary>The till: product tiles, barcode search, cart, discount, payment method and receipt.</summary>
public static class Pos
{
    public static void Map()
    {
        Router.Get("pos", null, Till);
        Router.Get("pos/items", null, Items);
        Router.Post("pos/sale", null, Sale);
    }
    private static async Task Need(Ctx c) { if (await c.Site.Entity("pos_sale") is not { } e) throw new NotFound(); if (!c.Can(e, "create")) throw new Forbidden(); }

    private static async Task<Page?> Till(Ctx c)
    {
        await Need(c); var cats = await c.Db.Query("SELECT [id],[title] FROM {catalog_category} ORDER BY [title]");
        var tables = await c.Site.Entity("rest_table") != null ? await c.Db.Query("SELECT [id],[title] FROM {rest_table} ORDER BY [title]") : [];
        var name = await c.Site.Var("site_name"); var v = await c.Site.Var("asset_version", "1"); var sym = c.BaseCurrency.S("symbol"); if (sym == "") sym = "₹";
        var tableBox = tables.Count == 0 ? "" : $"<label>{H(c.T("Table"))}<select name=\"table_no\"><option value=\"\">{H(c.T("Takeaway"))}</option>{Ui.Options(tables.Select(t => (t.S("id"), t.S("title"))), "")}</select></label>";
        return new Page("Till", $"""
<!DOCTYPE html><html lang="{c.Lang}"><head><meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1"><title>{H(c.T("Till"))} | {H(name)}</title>{await Themes.Icons(c)}<link rel="manifest" href="/manifest.webmanifest"><link rel="stylesheet" href="/theme/_core/karsh.css?v={v}"><link rel="stylesheet" href="/theme/_core/admin.css?v={v}"></head>
<body class="till" data-till="{c.U("pos")}" data-token="{c.Token()}" data-symbol="{H(sym)}">
<header><a class="btn btn-sm" href="{c.U("admin")}" aria-label="{H(c.T("Back"))}">←</a><b>{H(name)}</b><input type="search" id="till-q" placeholder="{H(c.T("Scan a barcode or search"))}" aria-label="{H(c.T("Scan a barcode or search"))}" autofocus autocomplete="off"><a class="btn btn-sm" href="{c.U("pos/close")}">{H(c.T("Close the day"))}</a><span>{H(c.User.Name)}</span></header>
<main><section class="till-items"><div class="chips"><button data-cat="" aria-pressed="true">{H(c.T("All"))}</button>{Join(cats, x => $"<button data-cat=\"{x.L("id")}\" aria-pressed=\"false\">{H(x.S("title"))}</button>")}</div><div class="till-grid"></div></section>
<section class="till-cart"><h1>{H(c.T("Current sale"))}</h1><ul></ul><div class="till-form"><label>{H(c.T("Customer"))}<span class="lookup" data-entity="party_customer"><input type="hidden" name="customer"><input type="text" autocomplete="off" placeholder="{H(c.T("Walk-in"))}"></span></label>{tableBox}
<label>{H(c.T("Discount"))}<input type="number" name="discount" min="0" step="any" value="0"></label><label>{H(c.T("Paid by"))}<select name="method"><option value="Cash">{H(c.T("Cash"))}</option><option value="UPI">UPI</option><option value="Card">{H(c.T("Card"))}</option><option value="Credit">{H(c.T("Credit"))}</option></select></label><label>{H(c.T("Gift card"))}<input name="gift" autocomplete="off"></label><label class="cash">{H(c.T("Cash given"))}<input type="number" name="given" min="0" step="any"></label></div>
<div class="till-total"><span>{H(c.T("Total"))}</span><b id="till-total">0.00</b></div><div class="till-change" hidden><span>{H(c.T("Change"))}</span><b></b></div><div class="till-actions"><button class="btn" id="till-hold">{H(c.T("Hold"))}</button><button class="btn" id="till-held">{H(c.T("Held bills"))}</button><button class="btn" id="till-clear">{H(c.T("Clear"))}</button><button class="btn btn-primary" id="till-pay" disabled>{H(c.T("Complete sale"))}</button></div></section></main><script src="/theme/_core/karsh.js?v={v}" defer></script></body></html>
""") { Bare = true };
    }

    private static object One(Row r) => new { id = r.L("id"), name = r.S("title"), price = r.D("price"), stock = r.D("stock"), image = r.S("image") };

    private static async Task<Page?> Items(Ctx c)
    {
        await Need(c); var e = await c.Store.Def("catalog_product"); var q = c.Query("q").Trim();
        if (q != "" && await c.Db.One("SELECT * FROM {catalog_product} WHERE ([barcode]=@q OR [sku]=@q) AND [published]=1", new { q }) is { } hit) { await Connect.Offers(c.Site, [hit]); await c.Json(new { exact = true, items = new[] { One(hit) } }); return null; }
        var (rows, _) = await c.Store.List(e, new ListQuery { Search = q, Filters = { ["category"] = c.Query("cat") }, Size = 60, Sort = "title", Desc = false, PublishedOnly = true }); await Connect.Offers(c.Site, rows);
        await c.Json(new { exact = false, items = rows.Select(One) }); return null;
    }

    private static async Task<Page?> Sale(Ctx c)
    {
        await Need(c); var j = await c.Body(); if (j?["items"] is not JsonArray { Count: > 0 } items) throw new UserError("Add an item first."); var lines = new List<Row>();
        foreach (var i in items)
        {
            var p = await c.Store.Load("catalog_product", Val.Lng(i?["id"]?.ToString())) ?? throw new UserError("One of the items no longer exists."); await Connect.Offers(c.Site, [p]); var qty = Val.Dec(i?["qty"]?.ToString());
            if (qty <= 0) throw new UserError("Quantities must be more than zero.");
            lines.Add(new Row { ["product"] = p.L("id"), ["qty"] = qty, ["price"] = p.D("price"), ["gst_rate"] = p.D("gst") });
        }
        var row = new Row { ["cashier"] = c.Uid }; foreach (var k in new[] { "customer", "discount", "method", "table_no" }) row[k] = j[k]?.ToString();
        if (row.S("method") == "Credit" && row.L("customer") == 0) throw new UserError("Choose a customer for a credit sale.");
        if (row.D("discount") < 0) throw new UserError("The discount can't be negative.");
        var due = Math.Max(0, lines.Sum(l => Math.Round(l.D("qty") * l.D("price"), 2)) - row.D("discount")); var (gift, use) = await Connect.Gift(c, j["gift"]?.ToString() ?? "", due); if (gift != null) { row["gift_code"] = gift.S("code"); row["gift_used"] = use; } long id = 0;
        await c.Db.Tx(async () => { id = await c.Store.Save("pos_sale", row, 0, new() { ["pos_sale_item"] = lines }, c.Uid); if (gift != null) await c.Store.Save("pos_gift", new Row { ["used"] = gift.D("used") + use, ["status"] = gift.D("used") + use >= gift.D("value") ? "Used" : "Active" }, gift.L("id"), null, c.Uid); }); var s = await c.Store.Load("pos_sale", id);
        await c.Json(new { id, number = s!.S("title"), total = s.D("total"), gift = use, print = c.U($"app/pos/pos_sale/{id}/print") }); return null;
    }
}
