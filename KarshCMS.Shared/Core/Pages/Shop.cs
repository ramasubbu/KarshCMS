namespace KarshCMS.Core.Pages;

/// <summary>Storefront, cart, checkout and Razorpay payments for any record that has an amount to pay.</summary>
public static class Shop
{
    public static void Map()
    {
        Router.Get("shop", null, Store);
        Router.Get("cart", null, Cart);
        Router.Post("cart/add", null, Add);
        Router.Post("cart/update", null, Update);
        Router.Both("pay/{entity}/{id}", null, Pay);
        Router.Post("pay/verify", null, Verify);
        Router.Post("pay/webhook", null, Webhook);
        Router.Post("pay/webhook/{module}", null, Webhook);
        Router.Get("vendor/{alias}", null, Vendor);
    }
    private static async Task On(Ctx c) { if (!await c.Site.Feature("shop")) throw new NotFound(); }

    private static async Task<Page?> Store(Ctx c)
    {
        await On(c); var cats = await c.Db.Query("SELECT [id],[title] FROM {catalog_category} ORDER BY [title]");
        var q = new ListQuery { Search = c.Query("q"), Page = (int)Math.Max(1, Val.Lng(c.Query("page"))), Size = 24, Filters = { ["category"] = c.Query("category") } };
        if (c.Query("sort") is "low" or "high") { q.Sort = "price"; q.Desc = c.Query("sort") == "high"; }
        var form = $"<form class=\"filters\"><input type=\"search\" name=\"q\" value=\"{H(q.Search)}\" placeholder=\"{H(c.T("Search products"))}\" aria-label=\"{H(c.T("Search products"))}\"><select name=\"category\" aria-label=\"{H(c.T("Category"))}\"><option value=\"\">{H(c.T("All categories"))}</option>{Ui.Options(cats.Select(x => (x.S("id"), x.S("title"))), c.Query("category"))}</select><select name=\"sort\" aria-label=\"{H(c.T("Sort"))}\">{Ui.Options([("", c.T("Newest")), ("low", c.T("Lowest price")), ("high", c.T("Highest price"))], c.Query("sort"))}</select><button class=\"btn\">{H(c.T("Show"))}</button></form>";
        return new Page(c.T("Shop"), form + await Grid(c, q, true)) { Full = true };
    }

    public static async Task<string> Grid(Ctx c, ListQuery q, bool pager = false)
    {
        var e = await c.Store.Def("catalog_product"); q.PublishedOnly = true; q.Where = e.A("publicwhere");
        var (rows, total) = await c.Store.List(e, q); await Connect.Offers(c.Site, rows);
        if (rows.Count == 0) return $"<div class=\"empty\">{H(c.T("No products found."))}</div>";
        string Tile(Row r)
        {
            var pic = r.Has("image") ? $"<img src=\"{H(r.S("image"))}\" alt=\"\" loading=\"lazy\">" : $"<span class=\"noimg\" aria-hidden=\"true\">{H(r.S("title")[..1])}</span>";
            var buy = r.D("stock") > 0 ? $"<form method=\"post\" action=\"{c.U("cart/add")}\"><input type=\"hidden\" name=\"_token\" value=\"{c.Token()}\"><input type=\"hidden\" name=\"product\" value=\"{r.L("id")}\"><button class=\"btn btn-sm\">{H(c.T("Add to cart"))}</button></form>" : $"<small>{H(c.T("Out of stock"))}</small>";
            return $"<article class=\"tile product\"><a href=\"{c.U($"{e.Path}/{r.S("alias")}")}\">{pic}<b>{H(r.S("title"))}</b></a><span class=\"price\"><strong>{H(c.Money(r.D("price")))}</strong>{When(r.D("mrp") > r.D("price"), $" <s>{H(c.Money(r.D("mrp")))}</s>")}</span>{buy}</article>";
        }
        return $"<div class=\"cards products\">{Join(rows, Tile)}</div>" + (pager ? Ui.Pager(c, total, q.Page, q.Size) : "");
    }

    public static string BuyBox(Ctx c, Row r) => r.D("stock") <= 0 ? $"<p class=\"msg\">{H(c.T("Out of stock"))}</p>"
        : $"<form method=\"post\" class=\"buy\" action=\"{c.U("cart/add")}\"><input type=\"hidden\" name=\"_token\" value=\"{c.Token()}\"><input type=\"hidden\" name=\"product\" value=\"{r.L("id")}\"><label>{H(c.T("Quantity"))} <input type=\"number\" name=\"qty\" value=\"1\" min=\"1\" max=\"{Val.Str(Math.Floor(r.D("stock")))}\"></label><button class=\"btn btn-primary\">{H(c.T("Add to cart"))}</button></form>";

    public static async Task<List<Row>> Items(Ctx c) { if (c.Sid == "") return []; var l = await c.Db.Query("SELECT p.*, c.[product_id], c.[qty] FROM {cart} c JOIN {catalog_product} p ON p.[id]=c.[product_id] WHERE c.[sid]=@s AND p.[published]=1 AND p.[online]=1 ORDER BY c.[id]", new { s = c.Sid }); await Connect.Offers(c.Site, l); return l; }

    private static async Task<Page?> Add(Ctx c)
    {
        await On(c); var id = Val.Lng(c.F("product")); var qty = Math.Clamp(Val.Lng(c.F("qty")), 1, 999); var p = await c.Store.Load("catalog_product", id);
        if (p == null || !p.B("published") || !p.B("online")) throw new NotFound();
        if (await c.Db.Exec("UPDATE {cart} SET [qty]=[qty]+@q WHERE [sid]=@s AND [product_id]=@p", new { q = qty, s = c.Sid, p = id }) == 0)
            await c.Db.Insert("cart", new Row { ["sid"] = c.Sid, ["product_id"] = id, ["qty"] = qty, ["created"] = Site.Now });
        c.Msg(c.T("Added to your cart.")); return c.Redirect("cart");
    }

    private static async Task<Page?> Update(Ctx c)
    {
        foreach (var k in c.Form.Keys.Where(k => k.StartsWith('q')))
            if (long.TryParse(k[1..], out var id))
            {
                var n = Val.Lng(c.F(k));
                if (n <= 0) await c.Db.Exec("DELETE FROM {cart} WHERE [sid]=@s AND [product_id]=@p", new { s = c.Sid, p = id });
                else await c.Db.Exec("UPDATE {cart} SET [qty]=@q WHERE [sid]=@s AND [product_id]=@p", new { q = Math.Min(n, 999), s = c.Sid, p = id });
            }
        return c.Redirect("cart");
    }

    private static async Task<decimal> Shipping(Ctx c, decimal sub) => sub >= Val.Dec(await c.Site.Var("ship_free", "999")) ? 0 : Val.Dec(await c.Site.Var("ship_fee", "60"));

    private static string Totals(Ctx c, decimal sub, decimal ship) => $"<table class=\"totals\"><tr><th>{H(c.T("Items"))}</th><td>{H(c.Money(sub))}</td></tr><tr><th>{H(c.T("Delivery"))}</th><td>{(ship == 0 ? H(c.T("Free")) : H(c.Money(ship)))}</td></tr><tr><th>{H(c.T("Total"))}</th><td><b>{H(c.Money(sub + ship))}</b></td></tr></table>{When(c.Currency != c.BaseCurrency.S("code"), $"<p class=\"hint\">{H(c.T("You pay in"))} {H(c.BaseCurrency.S("code"))}: {H(c.BaseMoney(sub + ship))}</p>")}";

    private static async Task<Page?> Cart(Ctx c)
    {
        c.NoCache = true; await On(c); var items = await Items(c);
        if (items.Count == 0) return new Page(c.T("Your cart"), $"<div class=\"empty\"><p>{H(c.T("Your cart is empty."))}</p><a class=\"btn btn-primary\" href=\"{c.U("shop")}\">{H(c.T("Go to the shop"))}</a></div>");
        var sub = items.Sum(i => i.D("qty") * i.D("price"));
        var table = Ui.Table(new[] { "Product", "Price", "Quantity", "Amount" }.Select(c.T), items.Select(i => new[] { $"<b>{H(i.S("title"))}</b>", H(c.Money(i.D("price"))), $"<input type=\"number\" name=\"q{i.L("product_id")}\" value=\"{i.L("qty")}\" min=\"0\" aria-label=\"{H(c.T("Quantity"))}\" class=\"qty\">", H(c.Money(i.D("qty") * i.D("price"))) }), "");
        return new Page(c.T("Your cart"), Ui.Form(c, table, "Update cart", c.U("cart/update")) + Totals(c, sub, await Shipping(c, sub)) + $"<p><a class=\"btn btn-primary\" href=\"{c.U("checkout")}\">{H(c.T("Check out"))}</a></p>");
    }

    private static async Task<Page?> Vendor(Ctx c)
    {
        if (await c.Site.Entity("mv_vendor") == null || await c.Store.Find("mv_vendor", "alias", c.R["alias"]) is not { } v || v.S("status") != "Approved") throw new NotFound();
        return new Page(v.S("title"), $"<p>{H(v.S("about"))}</p>" + await Grid(c, new ListQuery { Size = 48, Filters = { ["vendor"] = v.S("id") } }));
    }

    // ---- payments -----------------------------------------------------------------------------------------
    public static bool CanPay(EntityDef e, Row r)
    {
        if (!e.Has("pay") || r.D(e.A("pay")) <= 0 || r.S(e.A("payfield", "payment_status")) is "Paid" or "Refunded") return false;
        return e.Status is not { } s || r.S(s.Name) is not ("Cancelled" or "Rejected" or "Draft");
    }

    private static async Task<Page?> Pay(Ctx c)
    {
        var e = await c.Store.Def(c.R["entity"]); if (!e.Has("pay")) throw new NotFound();
        if (c.Uid == 0 || !c.Can(e, "view") && !await c.Store.Owns(e, c.Id, c.Uid)) throw new Forbidden();
        var r = await c.Store.Load(e.Name, c.Id) ?? throw new NotFound(); var amount = r.D(e.A("pay")); var back = c.Can(e, "view") ? $"record/{e.Name}/{c.Id}" : $"my/{e.Name}/{c.Id}";
        if (!CanPay(e, r)) { c.Msg(c.T("There is nothing to pay on this one.")); return c.Redirect(back); }
        var intro = $"<p>{H(c.T(e.Label))} <b>{H(r.S("title"))}</b></p><p class=\"hero-number\">{H(c.BaseMoney(amount))}</p>";
        if (!c.IsPost) return new Page(c.T("Pay"), $"<div class=\"narrow\">{intro}{Ui.Button(c, $"pay/{e.Name}/{c.Id}", "Pay with Razorpay", "btn btn-primary")}</div>");
        var p = await Razorpay.Start(c.Site, e.Module, e.Name, c.Id, amount, c.BaseCurrency.S("code"), c.Uid);
        var opts = JsonSerializer.Serialize(new { key = p.S("key"), order_id = p.S("order_id"), amount = (long)Math.Round(amount * 100), currency = p.S("currency"), name = await c.Site.Var("site_name"), description = $"{e.Label} {r.S("title")}", prefill = new { name = c.User.Name, email = c.User.Email }, theme = new { color = await c.Site.Var("app_color", "#0b6e4f") } });
        return new Page(c.T("Pay"), $"<div class=\"narrow\">{intro}<form method=\"post\" action=\"{c.U("pay/verify")}\" id=\"rzp\" data-options=\"{H(opts)}\"><input type=\"hidden\" name=\"_token\" value=\"{c.Token()}\">{Ui.Hidden("_back", c.U(back))}{Ui.Hidden("razorpay_order_id", "")}{Ui.Hidden("razorpay_payment_id", "")}{Ui.Hidden("razorpay_signature", "")}<button type=\"button\" class=\"btn btn-primary\">{H(c.T("Open payment window"))}</button></form><script src=\"https://checkout.razorpay.com/v1/checkout.js\"></script></div>");
    }

    private static async Task<Page?> Verify(Ctx c)
    {
        var order = c.F("razorpay_order_id"); var pid = c.F("razorpay_payment_id"); var p = await c.Db.One("SELECT * FROM {payment} WHERE [order_id]=@o", new { o = order }) ?? throw new NotFound();
        var (_, secret) = await Razorpay.Keys(c.Site, p.S("module"));
        if (!Razorpay.Verify($"{order}|{pid}", c.F("razorpay_signature"), secret))
        {
            await c.Site.Log("payment", $"Signature check failed for {order}", c.Uid, "error");
            throw new UserError("We couldn't confirm that payment. If money was taken, contact us before paying again.");
        }
        await Razorpay.Complete(c.Site, p, pid); c.Msg(c.T("Payment received. Thank you.")); return c.Back("user");
    }

    private static async Task<Page?> Webhook(Ctx c)
    {
        using var rd = new StreamReader(c.Http.Request.Body); var body = await rd.ReadToEndAsync();
        if (!Razorpay.Verify(body, c.Http.Request.Headers["X-Razorpay-Signature"].ToString(), await c.Site.Setting("razorpay_webhook", c.R.GetValueOrDefault("module")))) { await c.Json(new { error = "signature" }, 400); return null; }
        var j = JsonNode.Parse(body); var pay = j?["payload"]?["payment"]?["entity"]; var order = pay?["order_id"]?.ToString() ?? "";
        if (j?["event"]?.ToString() is "payment.captured" or "order.paid" && order != "")
            if (await c.Db.One("SELECT * FROM {payment} WHERE [order_id]=@o", new { o = order }) is { } p) await Razorpay.Complete(c.Site, p, pay!["id"]!.ToString());
        await c.Json(new { ok = true }); return null;
    }
}
