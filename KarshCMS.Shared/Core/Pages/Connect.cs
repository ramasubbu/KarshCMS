namespace KarshCMS.Core.Pages;

/// <summary>Joins the parts of each product together: offers and coupons at the till and checkout, reviews and wish lists, the seller's desk, groups, stories, polls, broadcasts, study cards, job matching and booked meetings.</summary>
public static class Connect
{
    public static void Map()
    {
        Router.Both("checkout", null, Checkout); Router.Post("editor/upload", null, Upload); Router.Get("editor/files", null, Pictures);
        Router.Post("shop/wish/{id}", null, Wish); Router.Get("wishlist", null, WishList); Router.Post("shop/review/{id}", null, Review); Router.Post("my/shop_order/{id}/cancel", null, CancelOrder);
        Router.Get("sell", null, Desk); Router.Both("sell/product/new", null, SellProduct); Router.Both("sell/product/{id}", null, SellProduct);
        Router.Post("pos/hold", null, Hold); Router.Get("pos/held", null, Held); Router.Post("pos/held/{id}/take", null, TakeHeld); Router.Both("pos/close", null, CloseDay);
        Router.Post("group/{id}/join", null, Join1); Router.Post("group/{id}/post", null, GroupPost); Router.Post("event/{id}/reply", null, EventReply);
        Router.Get("poll/{entity}/{id}", null, PollPage); Router.Post("poll/{entity}/{id}", null, Vote);
        Router.Post("people/{id}/endorse", null, Endorse); Router.Post("people/{id}/recommend", null, Recommend); Router.Post("people/{id}/introduce", null, Introduce);
        Router.Post("campaign/{id}/send", null, SendCampaign); Router.Post("meet/booked/{entity}/{id}", null, StartBooked);
        Router.Both("notebook/{id}/cards", null, Cards); Router.Both("notebook/{id}/quiz", null, Quiz);
        Router.Post("job/{id}/save", null, SaveJob); Router.Post("applicant/{entity}/{id}", null, MoveApplicant); Router.Get("live", null, Live);
    }
    private static async Task<bool> Has(Ctx c, string entity) => await c.Site.Entity(entity) != null;
    private static void Me(Ctx c) { if (c.Uid == 0) throw new Forbidden(); }
    private static string Post(Ctx c, string path, string inner, string cls = "") => $"<form method=\"post\" class=\"{cls}\" action=\"{c.U(path)}\"><input type=\"hidden\" name=\"_token\" value=\"{c.Token()}\">{inner}</form>";
    private static string Stars(decimal n) => $"<span class=\"stars\" aria-label=\"{n:0.0} / 5\">{new string('★', (int)Math.Round(n))}{new string('☆', 5 - (int)Math.Round(n))}</span>";
    private static string Today => DateTime.Today.ToString("yyyy-MM-dd");

    // ---- the text editor ----------------------------------------------------------------------------------------------
    private static async Task<Page?> Upload(Ctx c)
    {
        Me(c); await Content.Flood(c, "upload", 300); var f = c.Form.Files.FirstOrDefault(x => x.Length > 0) ?? throw new UserError("Choose a file."); await c.Json(new { url = await Ui.SaveUpload(c, f), name = Path.GetFileName(f.FileName) }); return null;
    }
    private static async Task<Page?> Pictures(Ctx c)
    {
        Me(c); var all = c.Can("administer files") || c.User.Super; var rows = await c.Db.Query($"SELECT [name],[path] FROM {{file_managed}} WHERE [mime] LIKE 'image/%'{When(!all, " AND [uid]=@u")} ORDER BY [id] DESC{c.Db.Limit(40)}", all ? null : new { u = c.Uid }); await c.Json(rows.Select(r => new { name = r.S("name"), url = "/files/" + r.S("path") })); return null;
    }

    // ---- prices -------------------------------------------------------------------------------------------------
    /// <summary>Takes today's category offers off the prices of these products.</summary>
    public static async Task Offers(Site s, List<Row> products)
    {
        if (products.Count == 0 || await s.Entity("ret_offer") == null) return; var l = await s.Db.Query("SELECT [category],[off] FROM {ret_offer} WHERE [status]='Active' AND [starts]<=@d AND ([ends]>=@d OR [ends]='' OR [ends] IS NULL)", new { d = Today });
        foreach (var p in products) { var off = l.Where(o => o.L("category") == 0 || o.L("category") == p.L("category")).Select(o => o.D("off")).DefaultIfEmpty(0).Max(); if (off <= 0) continue; if (p.D("mrp") < p.D("price")) p["mrp"] = p.D("price"); p["price"] = Math.Round(p.D("price") * (100 - Math.Min(off, 100)) / 100, 2); }
    }

    private static async Task<(decimal Off, Row? Coupon, string Problem)> Coupon(Ctx c, string code, decimal sub)
    {
        code = code.Trim(); if (code == "" || !await Has(c, "shop_coupon")) return (0, null, ""); var k = await c.Db.One("SELECT * FROM {shop_coupon} WHERE LOWER([code])=@k", new { k = code.ToLowerInvariant() });
        if (k == null || k.S("status") != "Active" || k.Has("starts") && string.CompareOrdinal(k.S("starts"), Today) > 0 || k.Has("ends") && string.CompareOrdinal(k.S("ends"), Today) < 0 || k.L("uses_left") <= 0) return (0, null, "That coupon can't be used now."); if (sub < k.D("least")) return (0, null, $"That coupon needs an order of at least {c.Money(k.D("least"))}.");
        return (Math.Round(Math.Min(sub, k.S("kind") == "Percent" ? sub * k.D("value") / 100 : k.D("value")), 2), k, "");
    }

    /// <summary>The delivery charge for a place: a rate for its city, state or PIN range, or the shop's usual charge.</summary>
    private static async Task<(decimal Charge, int Days)> Delivery(Ctx c, decimal sub, string city, string pin)
    {
        if (await Has(c, "shop_rate"))
        {
            bool Fits(string area) { area = area.Trim(); if (area is "*" || area.Equals("everywhere", StringComparison.OrdinalIgnoreCase)) return true; var r = Regex.Match(area, @"^(\d{4,10})\s*(?:-|to)\s*(\d{4,10})$"); if (r.Success) return Val.Lng(pin) >= Val.Lng(r.Groups[1].Value) && Val.Lng(pin) <= Val.Lng(r.Groups[2].Value); return Regex.IsMatch(area, @"^\d+$") ? pin.StartsWith(area) : area.Equals(city.Trim(), StringComparison.OrdinalIgnoreCase); }
            var all = await c.Db.Query("SELECT * FROM {shop_rate} ORDER BY [id]"); var hit = all.Where(r => Fits(r.S("area"))).OrderBy(r => r.S("area").Trim() is "*" || r.S("area").Trim().Equals("everywhere", StringComparison.OrdinalIgnoreCase)).FirstOrDefault(); if (hit != null) return (hit.D("free_above") > 0 && sub >= hit.D("free_above") ? 0 : hit.D("charge"), (int)hit.L("days"));
        }
        return (sub >= Val.Dec(await c.Site.Var("ship_free", "999")) ? 0 : Val.Dec(await c.Site.Var("ship_fee", "60")), 0);
    }

    // ---- checkout in two steps: where to, then the exact total --------------------------------------------------------
    private static async Task<Page?> Checkout(Ctx c)
    {
        c.NoCache = true; if (!await c.Site.Feature("shop")) throw new NotFound(); var items = await Shop.Items(c); if (items.Count == 0) return c.Redirect("cart"); if (c.Uid == 0) return c.Redirect("user/login?back=/checkout");
        var sub = items.Sum(i => i.D("qty") * i.D("price")); var online = await c.Site.Setting("razorpay_key", (await c.Store.Def("shop_order")).Module) != ""; var last = await c.Db.One("SELECT * FROM {shop_order} WHERE [buyer]=@u ORDER BY [id] DESC", new { u = c.Uid }) ?? new Row(); string F(string k, string old = "") => c.IsPost ? c.F(k).Trim() : old; var (off, coupon, problem) = await Coupon(c, F("coupon", c.Query("coupon")), sub);
        var ways = new List<(string, string)> { ("Cash on delivery", c.T("Cash on delivery")) }; if (online) ways.Insert(0, ("Online", c.T("Card, UPI or net banking")));
        if (!c.IsPost || c.F("_step") == "edit" || problem != "")
        {
            var form = "<div class=\"fields\">" + Ui.Text(c, "name", "Name", F("name", last.Has("customer_name") ? last.S("customer_name") : c.User.Name), "", "text", true) + Ui.Text(c, "phone", "Phone", F("phone", last.S("phone")), "", "tel", true) + Ui.Area(c, "address", "Delivery address", F("address", last.S("address")), "", 3) + Ui.Text(c, "city", "City", F("city", last.S("city")), "", "text", true) + Ui.Text(c, "pin", "PIN code", F("pin", last.S("pin")), "", "text", true) + Ui.Select(c, "method", "Pay by", F("method"), ways) + When(await Has(c, "shop_coupon"), Ui.Text(c, "coupon", "Coupon code", F("coupon", c.Query("coupon")))) + "</div>";
            return new Page(c.T("Check out"), When(problem != "", $"<div class=\"msg msg-error\" role=\"alert\">{H(c.T(problem))}</div>") + $"<p>{H(c.T("Items"))}: <b>{H(c.Money(sub))}</b></p>" + Ui.Form(c, form, "Continue"));
        }
        if (F("address") == "" || F("name") == "" || F("phone") == "") throw new UserError("Fill in your name, phone and delivery address."); foreach (var i in items) if (i.D("stock") < i.D("qty")) throw new UserError($"Only {Val.Str(i.D("stock"))} of {i.S("title")} left. Change the quantity in your cart.");
        var (ship, days) = await Delivery(c, sub, F("city"), F("pin")); var total = sub - off + ship; var pay = F("method") == "Online" && online ? "Online" : "Cash on delivery";
        if (c.F("_step") != "place" || Val.Dec(c.F("_total")) != total)
        {
            var keep = Join(new[] { "name", "phone", "address", "city", "pin", "method", "coupon" }, k => Ui.Hidden(k, F(k))); string Tr(string l, string v) => $"<tr><th>{H(c.T(l))}</th><td>{v}</td></tr>";
            return new Page(c.T("Check your order"), Ui.Table(new[] { "Product", "Quantity", "Amount" }.Select(c.T), items.Select(i => new[] { H(i.S("title")), i.S("qty"), H(c.Money(i.D("qty") * i.D("price"))) }), "") + $"<table class=\"totals\">{Tr("Items", H(c.Money(sub)))}{When(off > 0, Tr("Coupon", "− " + H(c.Money(off))))}{Tr("Delivery", ship == 0 ? H(c.T("Free")) : H(c.Money(ship)))}{Tr("Total", $"<b>{H(c.Money(total))}</b>")}</table><p>{H(F("name"))}, {H(F("phone"))}<br>{H(F("address")).Replace("\n", "<br>")}<br>{H(F("city"))} {H(F("pin"))}<br>{H(c.T(pay))}{When(days > 0, $"<br>{H(c.T($"Arrives in about {days} days"))}")}</p><div class=\"btn-row\">{Post(c, "checkout", keep + Ui.Hidden("_step", "place") + Ui.Hidden("_total", total) + $"<button class=\"btn btn-primary\">{H(c.T("Place order"))}</button>")}{Post(c, "checkout", keep + Ui.Hidden("_step", "edit") + $"<button class=\"btn\">{H(c.T("Change"))}</button>")}</div>");
        }
        var vendors = await Has(c, "mv_vendor"); var lines = items.Select(i => { var l = new Row { ["product"] = i.L("product_id"), ["qty"] = i.D("qty"), ["price"] = i.D("price"), ["gst_rate"] = i.D("gst") }; if (vendors) l["vendor"] = i.L("vendor"); return l; }).ToList(); long id = 0;
        await c.Db.Tx(async () =>
        {
            id = await c.Store.Save("shop_order", new Row { ["customer_name"] = F("name"), ["email"] = c.User.Email, ["phone"] = F("phone"), ["address"] = F("address"), ["city"] = F("city"), ["pin"] = F("pin"), ["shipping"] = ship, ["coupon_off"] = off, ["coupon_code"] = coupon?.S("code") ?? "", ["method"] = pay, ["buyer"] = c.Uid }, 0, new() { ["shop_order_item"] = lines }, c.Uid);
            if (coupon != null) await c.Store.Save("shop_coupon", new Row { ["uses_left"] = coupon.L("uses_left") - 1 }, coupon.L("id"), null, c.Uid); await c.Db.Exec("DELETE FROM {cart} WHERE [sid]=@s", new { s = c.Sid });
        });
        if (pay == "Online") return c.Redirect("pay/shop_order/" + id); c.Msg(c.T("Order placed. Thank you.")); return c.Redirect("my/shop_order/" + id);
    }

    private static async Task<Page?> CancelOrder(Ctx c)
    {
        Me(c); var o = await c.Store.Load("shop_order", c.Id); if (o == null || o.L("buyer") != c.Uid) throw new NotFound(); if (o.S("status") != "New") throw new UserError("It's too late to cancel this order. You can return it after it arrives."); var paid = o.S("payment_status") == "Paid";
        await c.Store.Save("shop_order", new Row { ["status"] = "Cancelled" }, c.Id, null, c.Uid); if (paid && await Has(c, "shop_refund")) await c.Store.Save("shop_refund", new Row { ["order"] = c.Id, ["amount"] = o.D("total"), ["reason"] = "Cancelled by the buyer", ["method"] = "Razorpay" }, 0, null, c.Uid); c.Msg(c.T(paid ? "Order cancelled. We'll refund your payment." : "Order cancelled.")); return c.Redirect("my/shop_order/" + c.Id);
    }

    private static async Task<Page?> Wish(Ctx c)
    {
        if (c.Uid == 0) return c.Redirect("user/login?back=/shop"); if (!await Has(c, "shop_wish") || await c.Store.Load("catalog_product", c.Id) is not { } p) throw new NotFound(); var had = await c.Db.One("SELECT [id] FROM {shop_wish} WHERE [product]=@p AND [uid]=@u", new { p = c.Id, u = c.Uid });
        if (had != null) await c.Store.Delete("shop_wish", had.L("id"), c.Uid); else await c.Store.Save("shop_wish", new Row { ["product"] = c.Id, ["tell_me"] = 1, ["price_then"] = p.D("price") }, 0, null, c.Uid); c.Msg(c.T(had != null ? "Removed from your wish list." : "Saved. We'll tell you if the price drops.")); return c.Redirect("wishlist");
    }
    private static async Task<Page?> WishList(Ctx c)
    {
        Me(c); if (!await Has(c, "shop_wish")) throw new NotFound(); c.NoCache = true; var rows = await c.Db.Query("SELECT p.* FROM {shop_wish} w JOIN {catalog_product} p ON p.[id]=w.[product] WHERE w.[uid]=@u AND p.[published]=1 ORDER BY w.[id] DESC", new { u = c.Uid }); await Offers(c.Site, rows); var e = await c.Store.Def("catalog_product");
        return new Page(c.T("Wish list"), Ui.Table(new[] { "Product", "Price", "" }.Select(c.T), rows.Select(r => new[] { $"<a href=\"{c.U($"{e.Path}/{r.S("alias")}")}\">{H(r.S("title"))}</a>", H(c.Money(r.D("price"))), Ui.Button(c, "cart/add", "Add to cart", "btn btn-sm btn-primary", "", Ui.Hidden("product", r.L("id"))) + Ui.Button(c, "shop/wish/" + r.L("id"), "Remove", "btn btn-sm") }), c.T("Nothing saved yet.")));
    }
    private static async Task<bool> Bought(Ctx c, long product) => c.Uid > 0 && await c.Db.Scalar("SELECT i.[id] FROM {shop_order_item} i JOIN {shop_order} o ON o.[id]=i.[parent_id] WHERE i.[product]=@p AND o.[buyer]=@u AND o.[status]='Delivered'", new { p = product, u = c.Uid }) != null;
    private static async Task<Page?> Review(Ctx c)
    {
        Me(c); if (!await Has(c, "shop_review") || !await Bought(c, c.Id)) throw new UserError("You can review products after they are delivered to you."); var old = await c.Db.One("SELECT [id] FROM {shop_review} WHERE [product]=@p AND [uid]=@u", new { p = c.Id, u = c.Uid });
        await c.Store.Save("shop_review", new Row { ["product"] = c.Id, ["stars"] = Math.Clamp(Val.Lng(c.F("stars")), 1, 5).ToString(), ["body"] = c.F("body") }, old?.L("id") ?? 0, null, c.Uid); c.Msg(c.T("Thank you for your review.")); return c.Back("shop");
    }

    // ---- extra parts of public pages ---------------------------------------------------------------------------------------
    public static async Task<string> Public(Ctx c, EntityDef e, Row r)
    {
        var id = r.L("id"); var here = Ui.Hidden("_back", "/" + c.Path); var sb = new StringBuilder();
        switch (e.Name)
        {
            case "catalog_product":
                if (await Has(c, "shop_wish")) { var on = c.Uid > 0 && await c.Db.Scalar("SELECT [id] FROM {shop_wish} WHERE [product]=@p AND [uid]=@u", new { p = id, u = c.Uid }) != null; sb.Append($"<p>{Ui.Button(c, "shop/wish/" + id, on ? "On your wish list ✓" : "Save to wish list", "btn")}</p>"); }
                if (r.L("vendor") > 0 && await Has(c, "mv_vendor") && await c.Store.Load("mv_vendor", r.L("vendor")) is { } v) sb.Append($"<p>{H(c.T("Sold by"))} <a href=\"{c.U("vendor/" + v.S("alias"))}\">{H(v.S("title"))}</a> <a href=\"{c.U("form/mv_rating")}?vendor={v.L("id")}\">{H(c.T("Rate this seller"))}</a></p>");
                if (await Has(c, "shop_review"))
                {
                    var l = await c.Db.Query($"SELECT w.*, u.[name] AS who FROM {{shop_review}} w LEFT JOIN {{users}} u ON u.[id]=w.[uid] WHERE w.[product]=@p AND w.[published]=1 ORDER BY w.[id] DESC{c.Db.Limit(50)}", new { p = id }); var avg = l.Count == 0 ? 0 : l.Average(x => x.D("stars"));
                    sb.Append($"<section class=\"reviews\"><h2>{H(c.T("Reviews"))} {(l.Count > 0 ? $"{Stars(avg)} {avg.ToString("0.0", CultureInfo.InvariantCulture)} ({l.Count})" : "")}</h2>{Join(l, x => $"<div class=\"comment\">{Stars(x.D("stars"))} <b>{H(x.S("who"))}</b> <small>{Content.Ago(c, x.L("created"))}</small><p>{H(x.S("body"))}</p></div>")}{When(l.Count == 0, $"<p>{H(c.T("No reviews yet."))}</p>")}"); if (await Bought(c, id)) sb.Append(Post(c, "shop/review/" + id, here + "<div class=\"fields\">" + Ui.Select(c, "stars", "Stars", "5", [("5", "★★★★★"), ("4", "★★★★"), ("3", "★★★"), ("2", "★★"), ("1", "★")]) + Ui.Area(c, "body", "Your review", "", "", 3) + $"</div><button class=\"btn\">{H(c.T("Send review"))}</button>", "form")); sb.Append("</section>");
                }
                if (await Has(c, "shop_question")) { var l = await c.Db.Query($"SELECT * FROM {{shop_question}} WHERE [product]=@p AND [status]='Answered' ORDER BY [id] DESC{c.Db.Limit(30)}", new { p = id }); sb.Append($"<section><h2>{H(c.T("Questions"))}</h2>{Join(l, x => $"<div class=\"comment\"><b>{H(x.S("question"))}</b><p>{H(x.S("answer"))}</p></div>")}<p><a class=\"btn\" href=\"{c.U("form/shop_question")}?product={id}\">{H(c.T("Ask about this product"))}</a></p></section>"); }
                break;
            case "mv_vendor": sb.Append(await Shop.Grid(c, new ListQuery { Size = 24, Filters = { ["vendor"] = id.ToString() } })); break;
            case "fb_group": sb.Append(await Group(c, r)); break;
            case "fb_event":
            {
                var all = await c.Db.Query("SELECT [answer],COUNT(*) AS n,SUM([guests]) AS g FROM {fb_going} WHERE [event]=@e GROUP BY [answer]", new { e = id }); var mine = c.Uid == 0 ? "" : Val.Str(await c.Db.Scalar("SELECT [answer] FROM {fb_going} WHERE [event]=@e AND [uid]=@u", new { e = id, u = c.Uid }));
                sb.Append($"<p>{Join(all, x => $"<span class=\"badge\">{H(c.T(x.S("answer")))} {x.L("n") + x.L("g")}</span> ")}</p>" + (c.Uid == 0 ? "" : Post(c, $"event/{id}/reply", here + Join(new[] { "Going", "Maybe", "Can't go" }, a => $"<button class=\"btn{When(mine == a, " btn-primary")}\" name=\"answer\" value=\"{H(a)}\">{H(c.T(a))}</button> ")))); break;
            }
            case "vm_webinar": { var n = Val.Lng(await c.Db.Scalar("SELECT COUNT(*) FROM {vm_register} WHERE [webinar]=@w", new { w = id })); sb.Append($"<p>{H(c.T("Seats left"))}: <b>{Math.Max(0, r.L("seats") - n)}</b></p>"); break; }
            case "jb_job": if (c.Uid > 0) { var on = await c.Db.Scalar("SELECT [id] FROM {jb_saved} WHERE [job]=@j AND [uid]=@u", new { j = id, u = c.Uid }) != null; sb.Append($"<p>{Ui.Button(c, $"job/{id}/save", on ? "Saved ✓" : "Save this job", "btn", "", here)} <a class=\"btn\" href=\"{c.U("form/jb_alert")}?words={Url(r.S("name"))}&amp;city={Url(r.S("city"))}\">{H(c.T("Tell me about jobs like this"))}</a></p>"); } break;
            case "bc_show": { var l = await c.Db.Query($"SELECT * FROM {{bc_slot}} WHERE [show]=@s AND [starts]>=@d AND [status]<>'Cancelled' ORDER BY [starts]{c.Db.Limit(10)}", new { s = id, d = Today }); if (l.Count > 0) sb.Append($"<h2>{H(c.T("On air"))}</h2><ul>{Join(l, x => $"<li>{H(DateTime.TryParse(x.S("starts"), CultureInfo.InvariantCulture, out var t) ? t.ToString("ddd d MMM, h:mm tt", Locale.Now) : x.S("starts"))}</li>")}</ul>"); break; }
            case "ln_company": { var l = await c.Db.Query($"SELECT * FROM {{ln_job}} WHERE [company]=@n AND [status]='Open' ORDER BY [id] DESC{c.Db.Limit(20)}", new { n = r.S("name") }); if (l.Count > 0) sb.Append($"<h2>{H(c.T("Open jobs"))}</h2><ul>{Join(l, x => $"<li><a href=\"{c.U("network-jobs/" + x.S("alias"))}\">{H(x.S("title"))}</a> {H(x.S("city"))}</li>")}</ul>"); break; }
        }
        return sb.ToString();
    }

    /// <summary>What a person can do with their own record, on the page they see it.</summary>
    public static async Task<string> Mine(Ctx c, EntityDef e, Row r)
    {
        var id = r.L("id"); var sb = new StringBuilder();
        if (e.Name == "shop_order")
        {
            var steps = new[] { "New", "Processing", "Shipped", "Delivered" }; var at = Array.IndexOf(steps, r.S("status")); if (at >= 0) sb.Append($"<ol class=\"track\">{Join(steps.Select((s, i) => (s, i)), x => $"<li class=\"{When(x.i <= at, "on")}\">{H(c.T(x.s))}</li>")}</ol>"); if (r.S("status") == "New") sb.Append($"<p>{Ui.Button(c, $"my/shop_order/{id}/cancel", "Cancel this order", "btn", "Cancel this order?")}</p>");
            if (r.S("status") == "Delivered") sb.Append($"<p><a class=\"btn\" href=\"{c.U("form/shop_return")}?order_no={Url(r.S("number"))}\">{H(c.T("Return something"))}</a></p>");
        }
        if (e.Name == "mv_vendor") sb.Append($"<p><a class=\"btn btn-primary\" href=\"{c.U("sell")}\">{H(c.T("Open your seller's desk"))}</a></p>");
        if (e.Name is "vm_booking" && r.S("status") == "Booked") sb.Append($"<p>{Ui.Button(c, $"meet/booked/vm_booking/{id}", "Start meeting and invite guests", "btn btn-primary")}</p>");
        if (e.Name is "jb_job" or "ln_job" && await c.Store.Def(e.Name == "jb_job" ? "jb_application" : "ln_apply") is { } ap)
        {
            var l = await c.Db.Query($"SELECT * FROM {ap.From} WHERE [job]=@j ORDER BY [id] DESC{c.Db.Limit(200)}", new { j = id });
            sb.Append($"<h2>{H(c.T("People who applied"))} ({l.Count})</h2>" + Ui.Table(new[] { "Name", "Contact", "Resume", "Match", "Stage" }.Select(c.T), l.Select(x => new[] { $"<b>{H(x.S("name"))}</b><br>{H(x.S("cover"))}", $"<a href=\"mailto:{H(x.S("email"))}\">{H(x.S("email"))}</a><br>{H(x.S("phone"))}", x.Has("resume") ? $"<a href=\"{H(x.S("resume"))}\" target=\"_blank\">{H(c.T("Open"))}</a>" : "", x.L("match_score") > 0 ? x.L("match_score") + "%" : "", Post(c, $"applicant/{ap.Name}/{x.L("id")}", $"<select name=\"to\" aria-label=\"{H(c.T("Stage"))}\">{Ui.Options(ap.Status!.Options.Select(o => (o, c.T(o))), x.S("status"))}</select><button class=\"btn btn-sm\">{H(c.T("Save"))}</button>") }), c.T("Nobody yet.")));
        }
        // What belongs to a student's class, batch or course.
        foreach (var (who, entity, on, from) in new[] { ("sch_student", "sch_homework", "class", "class"), ("sch_student", "sch_timetable", "class", "class"), ("sch_student", "sch_exam", "class", "class"), ("ac_student", "ac_class", "batch", "batch"), ("ac_student", "ac_material", "batch", "batch"), ("ac_student", "ac_assignment", "batch", "batch"), ("col_student", "col_subject", "course", "course") })
        {
            if (who != e.Name || r.L(from) == 0 || await c.Site.Entity(entity) is not { } o) continue; var (rows, _) = await c.Store.List(o, new ListQuery { Filters = { [on] = r.S(from) }, Size = 40 }); if (rows.Count == 0) continue; var fs = o.ListFields().Where(f => f.Name != on && !f.Has("private")).Take(6).ToList();
            sb.Append($"<h2>{H(c.T(o.Plural))}</h2>" + Ui.Table(fs.Select(f => c.T(f.Label)).Append(""), rows.Select(x => fs.Select(f => Ui.Show(c, f, x, false)).Append(entity == "ac_assignment" ? $"<a class=\"btn btn-sm\" href=\"{c.U("form/ac_submission")}?assignment={x.L("id")}&amp;student={id}\">{H(c.T("Hand in"))}</a>" : o.F("file") is { } ff && x.Has("file") ? Ui.Show(c, ff, x) : "")), ""));
        }
        return sb.ToString();
    }

    /// <summary>Extra buttons for staff on some records.</summary>
    public static async Task<string> Staff(Ctx c, ModuleDef m, EntityDef e, Row r)
    {
        var id = r.L("id");
        if (e.Name is "tw_poll" or "vm_poll") return Ui.Card(c.T("Votes"), await PollHtml(c, e.Name, r) + $"<p class=\"hint\">{H(c.T("Share this page"))}: {H(c.BaseUrl)}/poll/{e.Name}/{id}</p>");
        if (e.Name == "ms_campaign" && r.S("status") != "Sent" && c.Can(e, "edit")) return $"<p>{Ui.Button(c, $"campaign/{id}/send", "Send now", "btn btn-primary", "Send this to everyone on the list?")}</p>";
        if (e.Name is "vm_booking" or "tw_meeting" && r.S("status") is "Booked" or "Planned" && c.Can(e, "edit")) return $"<p>{Ui.Button(c, $"meet/booked/{e.Name}/{id}", "Start meeting and invite guests", "btn btn-primary")}</p>"; await Task.CompletedTask; return "";
    }

    /// <summary>After someone sends a public form.</summary>
    public static async Task Submitted(Ctx c, EntityDef e, long id)
    {
        if (e.Name == "jb_application" && await c.Store.Load("jb_application", id) is { } a && await c.Store.Load("jb_job", a.L("job")) is { } j)
        {
            var cv = c.Uid == 0 ? null : await c.Db.One("SELECT * FROM {jb_resume} WHERE [uid]=@u ORDER BY [id] DESC", new { u = c.Uid }); var words = (cv?.S("skills") + "," + cv?.S("headline") + " " + a.S("cover")).ToLowerInvariant(); var want = j.S("skills").ToLowerInvariant().Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries); var row = new Row(); if (!a.Has("resume") && cv?.Has("file") == true) row["resume"] = cv.S("file");
            row["match_score"] = want.Length == 0 ? 50 : (int)Math.Round(want.Count(w => words.Contains(w)) * 80m / want.Length + (cv != null && cv.L("years") >= j.L("years") ? 20 : 0)); await c.Store.Save("jb_application", row, id, null, c.Uid); await Trail.Notify(c.Site, j.L("uid"), $"{a.S("name")} applied for {j.S("title")}", "my/jb_job/" + j.L("id"));
        }
        if (e.Name == "ln_apply" && await c.Store.Load("ln_apply", id) is { } n && await c.Store.Load("ln_job", n.L("job")) is { } lj) await Trail.Notify(c.Site, lj.L("uid"), $"{n.S("name")} applied for {lj.S("title")}", "my/ln_job/" + lj.L("id"));
    }

    // ---- the seller's desk ------------------------------------------------------------------------------------------------------
    private static async Task<Row?> Seller(Ctx c) { Me(c); if (!await Has(c, "mv_vendor")) throw new NotFound(); return await c.Db.One("SELECT * FROM {mv_vendor} WHERE [uid]=@u ORDER BY [id]", new { u = c.Uid }); }
    private static async Task<Page?> Desk(Ctx c)
    {
        c.NoCache = true; var v = await Seller(c); if (v == null) return c.Redirect("form/mv_vendor"); if (v.S("status") != "Approved") return new Page(c.T("Your shop"), $"<div class=\"empty\"><p>{H(c.T("Your shop is waiting for approval."))}</p><p><a class=\"btn\" href=\"{c.U("form/mv_kyc")}?vendor={v.L("id")}\">{H(c.T("Send your documents"))}</a></p></div>"); var id = v.L("id"); var p = await c.Db.Query("SELECT * FROM {catalog_product} WHERE [vendor]=@v ORDER BY [title]", new { v = id });
        var o = await c.Db.Query($"SELECT i.[title] AS item,i.[qty],i.[amount],i.[commission],i.[product],o.[number],o.[status],o.[created_on],o.[city] FROM {{shop_order_item}} i JOIN {{shop_order}} o ON o.[id]=i.[parent_id] WHERE i.[vendor]=@v ORDER BY i.[id] DESC{c.Db.Limit(60)}", new { v = id }); var names = p.ToDictionary(x => x.L("id"), x => x.S("title")); var pay = await c.Db.Query($"SELECT * FROM {{mv_payout}} WHERE [vendor]=@v ORDER BY [id] DESC{c.Db.Limit(20)}", new { v = id });
        string K(string l, string x) => $"<div class=\"kpi\"><span>{H(c.T(l))}</span><b>{H(x)}</b></div>";
        return new Page(v.S("title"), $"<div class=\"kpis\">{K("Products", p.Count.ToString())}{K("Orders to send", o.Count(x => x.S("status") is "New" or "Processing").ToString())}{K("Earned", c.BaseMoney(v.D("earned")))}{K("To be paid", c.BaseMoney(v.D("owed")))}</div>" + Ui.Card(c.T("Your products"), Ui.Table(new[] { "Product", "Price", "In stock", "In the shop" }.Select(c.T), p.Select(x => new[] { $"<a href=\"{c.U("sell/product/" + x.L("id"))}\">{H(x.S("title"))}</a>", H(c.BaseMoney(x.D("price"))), x.S("stock"), H(c.T(x.B("online") ? "Yes" : "No")) }), c.T("None yet.")), $"<a class=\"btn btn-primary btn-sm\" href=\"{c.U("sell/product/new")}\">{H(c.T("Add a product"))}</a>")
            + Ui.Card(c.T("Orders"), Ui.Table(new[] { "Order", "Product", "Quantity", "Amount", "Commission", "City", "Status" }.Select(c.T), o.Select(x => new[] { H(x.S("number")), H(names.GetValueOrDefault(x.L("product"), x.S("item"))), x.S("qty"), H(c.BaseMoney(x.D("amount"))), H(c.BaseMoney(x.D("commission"))), H(x.S("city")), Ui.Badge(c, x.S("status")) }), c.T("None yet."))) + Ui.Card(c.T("Payouts"), Ui.Table(new[] { "Date", "Amount", "Reference", "Status" }.Select(c.T), pay.Select(x => new[] { H(x.S("paid_on")), H(c.BaseMoney(x.D("amount"))), H(x.S("reference")), Ui.Badge(c, x.S("status")) }), c.T("None yet."))));
    }
    private static readonly string[] SellerFields = ["name", "sku", "image", "price", "mrp", "gst", "hsn", "unit", "stock", "reorder_level", "online", "description"];
    private static async Task<Page?> SellProduct(Ctx c)
    {
        var v = await Seller(c); if (v?.S("status") != "Approved") throw new Forbidden(); var e = await c.Store.Def("catalog_product"); var row = c.Id > 0 ? await c.Store.Load("catalog_product", c.Id) ?? throw new NotFound() : new Row { ["online"] = 1, ["gst"] = 18 }; if (c.Id > 0 && row.L("vendor") != v.L("id")) throw new NotFound(); var cats = (await c.Db.Query("SELECT [id],[title] FROM {catalog_category} ORDER BY [title]")).Select(x => (x.S("id"), x.S("title"))).Prepend(("", "")).ToList();
        if (c.IsPost) { var (post, _) = await Ui.Read(c, e); var save = new Row { ["vendor"] = v.L("id"), ["category"] = c.F("category") }; foreach (var k in SellerFields) if (post.ContainsKey(k)) save[k] = post[k]; if (Val.Dec(save.Get("price")) <= 0) throw new UserError("Enter a price."); await c.Store.Save("catalog_product", save, c.Id, null, c.Uid); c.Msg(c.T("Saved.")); return c.Redirect("sell"); }
        return new Page(c.T(c.Id > 0 ? "Edit product" : "Add a product"), Ui.Form(c, $"<div class=\"fields\">{Join(SellerFields.Select(e.F).OfType<FieldDef>(), f => Content.FieldHtml(c, f, row))}{Ui.Select(c, "category", "Category", row.S("category"), cats)}</div>", "Save", "", $"<a class=\"btn\" href=\"{c.U("sell")}\">{H(c.T("Cancel"))}</a>", true));
    }

    // ---- till ---------------------------------------------------------------------------------------------------------------------
    private static async Task Till(Ctx c) { if (await c.Site.Entity("pos_sale") is not { } e) throw new NotFound(); if (!c.Can(e, "create")) throw new Forbidden(); }
    private static async Task<Page?> Hold(Ctx c)
    {
        await Till(c); var j = await c.Body(); if (j?["items"] is not JsonArray { Count: > 0 } items) throw new UserError("Add an item first."); var name = j["name"]?.ToString().Trim() ?? "";
        await c.Store.Save("pos_hold", new Row { ["name"] = name == "" ? "Bill at " + DateTime.Now.ToString("HH:mm") : name, ["items"] = items.ToJsonString(), ["total"] = Val.Dec(j["total"]?.ToString()) }, 0, null, c.Uid); await c.Json(new { ok = true }); return null;
    }
    private static async Task<Page?> Held(Ctx c) { await Till(c); await c.Json((await c.Db.Query($"SELECT * FROM {{pos_hold}} WHERE [status]='Held' ORDER BY [id] DESC{c.Db.Limit(50)}")).Select(r => new { id = r.L("id"), name = r.S("title"), total = r.D("total") })); return null; }
    private static async Task<Page?> TakeHeld(Ctx c)
    {
        await Till(c); var h = await c.Store.Load("pos_hold", c.Id); if (h == null || h.S("status") != "Held") throw new UserError("That bill was already taken."); var list = new List<object>();
        foreach (var i in JsonNode.Parse(h.S("items"))?.AsArray() ?? []) if (await c.Store.Load("catalog_product", Val.Lng(i?["id"]?.ToString())) is { } p) { await Offers(c.Site, [p]); list.Add(new { id = p.L("id"), name = p.S("title"), price = p.D("price"), stock = p.D("stock"), qty = Val.Dec(i?["qty"]?.ToString()) }); }
        await c.Store.Save("pos_hold", new Row { ["status"] = "Billed" }, c.Id, null, c.Uid); await c.Json(new { items = list }); return null;
    }
    /// <summary>Checks a gift card and says how much of a bill it can pay.</summary>
    public static async Task<(Row? Card, decimal Use)> Gift(Ctx c, string code, decimal total)
    {
        if (code.Trim() == "" || !await Has(c, "pos_gift")) return (null, 0); var g = await c.Db.One("SELECT * FROM {pos_gift} WHERE LOWER([code])=@k", new { k = code.Trim().ToLowerInvariant() }); if (g == null || g.S("status") != "Active" || g.D("value") - g.D("used") <= 0 || g.Has("expires") && string.CompareOrdinal(g.S("expires"), Today) < 0) throw new UserError("That gift card can't be used."); return (g, Math.Min(total, g.D("value") - g.D("used")));
    }
    private static async Task<Page?> CloseDay(Ctx c)
    {
        await Till(c); var e = await c.Store.Def("pos_closing"); if (!c.Can(e, "create")) throw new Forbidden(); var args = new Row { ["d"] = Today, ["e"] = Today + "T99" }; var by = await c.Db.Query("SELECT [method],COUNT(*) AS n,SUM([total]) AS t,SUM([gift_used]) AS g,SUM([discount]) AS off FROM {pos_sale} WHERE [sold_on]>=@d AND [sold_on]<=@e AND [status]='Completed' GROUP BY [method]", args); var cash = by.Where(r => r.S("method") == "Cash").Sum(r => r.D("t") - r.D("g")); var petty = await Has(c, "pos_petty") ? Val.Dec(await c.Db.Scalar("SELECT SUM([amount]) FROM {pos_petty} WHERE [paid_on]=@d", new { d = Today })) : 0; var last = await c.Db.One("SELECT * FROM {pos_closing} ORDER BY [id] DESC");
        if (c.IsPost) { var id = await c.Store.Save("pos_closing", new Row { ["closed_on"] = Today, ["opening_cash"] = c.F("opening_cash"), ["cash_sales"] = cash, ["cash_out"] = c.F("cash_out"), ["counted"] = c.F("counted"), ["notes"] = c.F("notes") }, 0, null, c.Uid); var r = await c.Store.Load("pos_closing", id); c.Msg(r!.D("difference") == 0 ? c.T("Day closed. The cash is right.") : $"{c.T("Day closed. Difference in cash:")} {c.BaseMoney(r.D("difference"))}"); return c.Redirect("app/pos/pos_closing/" + id); }
        return new Page(c.T("Close the day"), Ui.Table(new[] { "Paid by", "Bills", "Discount", "Gift cards", "Total" }.Select(c.T), by.Select(r => new[] { H(c.T(r.S("method"))), r.S("n"), H(c.BaseMoney(r.D("off"))), H(c.BaseMoney(r.D("g"))), H(c.BaseMoney(r.D("t"))) }), c.T("No sales today.")) + $"<p>{H(c.T("Cash from sales today"))}: <b>{H(c.BaseMoney(cash))}</b></p>" + Ui.Form(c, "<div class=\"fields\">" + Ui.Text(c, "opening_cash", "Cash at opening", last == null ? 0 : last.D("counted") - last.D("cash_out"), "", "number", true) + Ui.Text(c, "cash_out", "Cash taken out", petty, "Includes today's petty cash.", "number") + Ui.Text(c, "counted", "Cash counted now", "", "", "number", true) + Ui.Area(c, "notes", "Notes", "", "", 2) + "</div>", "Close the day").Replace("type=\"number\"", "type=\"number\" step=\"any\"")) { Admin = true };
    }

    // ---- groups, events, stories --------------------------------------------------------------------------------------------------------
    private static async Task<bool> InGroup(Ctx c, long g) => c.Uid > 0 && await c.Db.Scalar("SELECT [id] FROM {fb_member} WHERE [group_name]=@g AND [person]=@u", new { g, u = c.Uid }) != null;
    private static async Task<string> Group(Ctx c, Row g)
    {
        var id = g.L("id"); var inside = await InGroup(c, id); var n = Val.Lng(await c.Db.Scalar("SELECT COUNT(*) FROM {fb_member} WHERE [group_name]=@g", new { g = id })); var sb = new StringBuilder($"<p>{n} {H(c.T("members"))} {(c.Uid == 0 ? $"<a class=\"btn\" href=\"{c.U("user/login")}?back=/{Url(c.Path)}\">{H(c.T("Sign in to join"))}</a>" : Ui.Button(c, $"group/{id}/join", inside ? "Leave group" : "Join group", inside ? "btn" : "btn btn-primary", "", Ui.Hidden("_back", "/" + c.Path)))}</p>"); if (g.S("privacy") == "Private" && !inside) return sb + $"<p class=\"hint\">{H(c.T("Only members see what is posted here."))}</p>";
        if (inside) sb.Append(Post(c, $"group/{id}/post", Ui.Hidden("_back", "/" + c.Path) + Ui.Area(c, "body", "Write to the group", "", "", 3) + $"<button class=\"btn btn-primary\">{H(c.T("Post"))}</button>", "form"));
        var l = await c.Db.Query($"SELECT p.*,u.[name] AS who FROM {{soc_post}} p LEFT JOIN {{users}} u ON u.[id]=p.[uid] WHERE p.[in_group]=@g AND p.[audience]='Group' ORDER BY p.[id] DESC{c.Db.Limit(50)}", new { g = id }); return sb + Join(l, p => $"<article class=\"post\"><header><b>{H(p.S("who"))}</b> <small>{Content.Ago(c, p.L("created"))}</small></header><p>{H(p.S("body")).Replace("\n", "<br>")}</p></article>");
    }
    private static async Task<Page?> Join1(Ctx c)
    {
        Me(c); if (!await Has(c, "fb_group") || await c.Store.Load("fb_group", c.Id) is not { } g) throw new NotFound(); if (await InGroup(c, c.Id)) { await c.Db.Exec("DELETE FROM {fb_member} WHERE [group_name]=@g AND [person]=@u", new { g = c.Id, u = c.Uid }); return c.Back("groups"); }
        if (g.S("privacy") == "Private") { await Trail.Notify(c.Site, g.L("uid"), $"{c.User.Name} would like to join {g.S("title")}", $"app/community/fb_member/new?group_name={c.Id}&person={c.Uid}"); c.Msg(c.T("We've asked the group's admin to let you in.")); return c.Back("groups"); } await c.Store.Save("fb_member", new Row { ["group_name"] = c.Id, ["person"] = c.Uid }, 0, null, c.Uid); c.Msg(c.T("Welcome to the group.")); return c.Back("groups");
    }
    private static async Task<Page?> GroupPost(Ctx c) { if (!await Has(c, "fb_group") || !await InGroup(c, c.Id)) throw new Forbidden(); if (c.F("body").Trim() == "") throw new UserError("Write something first."); await c.Store.Save("soc_post", new Row { ["body"] = c.F("body"), ["audience"] = "Group", ["in_group"] = c.Id }, 0, null, c.Uid); return c.Back("groups"); }
    private static async Task<Page?> EventReply(Ctx c)
    {
        Me(c); if (!await Has(c, "fb_event") || await c.Store.Load("fb_event", c.Id) == null) throw new NotFound(); var a = c.F("answer"); if (a is not ("Going" or "Maybe" or "Can't go")) throw new UserError("Choose an answer."); var old = await c.Db.One("SELECT [id] FROM {fb_going} WHERE [event]=@e AND [uid]=@u", new { e = c.Id, u = c.Uid }); await c.Store.Save("fb_going", new Row { ["event"] = c.Id, ["answer"] = a }, old?.L("id") ?? 0, null, c.Uid); return c.Back("events");
    }
    /// <summary>Photos and short updates that show for a day, above the feed and the chat list.</summary>
    public static async Task<string> Stories(Ctx c)
    {
        var l = new List<Row>(); if (await Has(c, "fb_story")) l.AddRange(await c.Db.Query($"SELECT s.[caption] AS t,s.[photo] AS pic,u.[name] AS who FROM {{fb_story}} s LEFT JOIN {{users}} u ON u.[id]=s.[uid] WHERE s.[ends]>=@d ORDER BY s.[id] DESC{c.Db.Limit(20)}", new { d = Today })); if (await Has(c, "ms_status")) l.AddRange(await c.Db.Query($"SELECT s.[body] AS t,s.[image] AS pic,u.[name] AS who FROM {{ms_status}} s LEFT JOIN {{users}} u ON u.[id]=s.[uid] WHERE s.[ends]>=@d ORDER BY s.[id] DESC{c.Db.Limit(20)}", new { d = Today })); var form = await Has(c, "fb_story") ? "fb_story" : await Has(c, "ms_status") ? "ms_status" : ""; if (form == "") return "";
        return $"<div class=\"stories\"><a class=\"story new\" href=\"{c.U("form/" + form)}\"><b>+</b><span>{H(c.T("Your story"))}</span></a>{Join(l, s => $"<details class=\"story\"><summary>{(s.Has("pic") ? $"<img src=\"{H(s.S("pic"))}\" alt=\"\">" : $"<b>{H(s.S("who") is { Length: > 0 } w ? w[..1] : "?")}</b>")}<span>{H(s.S("who"))}</span></summary><div>{(s.Has("pic") ? $"<img src=\"{H(s.S("pic"))}\" alt=\"\">" : "")}<p>{H(s.S("t"))}</p></div></details>")}</div>";
    }

    // ---- polls -----------------------------------------------------------------------------------------------------------------------------
    private static async Task<string> PollHtml(Ctx c, string entity, Row r)
    {
        var id = r.L("id"); var votes = await c.Db.Query("SELECT [choice],[uid] FROM {record_vote} WHERE [entity]=@e AND [record_id]=@i", new { e = entity, i = id }); var mine = votes.FirstOrDefault(v => v.L("uid") == c.Uid)?.S("choice"); var open = !r.Has("ends") || string.CompareOrdinal(r.S("ends"), Today) >= 0; var max = Math.Max(1, votes.Count);
        return $"<h3>{H(r.S("question"))}</h3>" + Join(r.S("choices").Replace("\r", "").Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries), x => { var n = votes.Count(v => v.S("choice") == x); return $"<div class=\"vote\"><span>{H(x)}{When(mine == x, " ✓")}</span><i style=\"--w:{n * 100 / max}%\"></i><b>{n}</b>{When(open && c.Uid > 0, Post(c, $"poll/{entity}/{id}", Ui.Hidden("choice", x) + Ui.Hidden("_back", "/" + c.Path) + $"<button class=\"btn btn-sm\">{H(c.T("Vote"))}</button>"))}</div>"; }) + When(!open, $"<p class=\"hint\">{H(c.T("This poll has closed."))}</p>");
    }
    private static async Task<Row> Poll(Ctx c) { Me(c); var e = c.R["entity"]; if (e is not ("tw_poll" or "vm_poll") || !await Has(c, e)) throw new NotFound(); return await c.Store.Load(e, c.Id) ?? throw new NotFound(); }
    private static async Task<Page?> PollPage(Ctx c) { var r = await Poll(c); c.NoCache = true; return new Page(c.T("Poll"), await PollHtml(c, c.R["entity"], r)); }
    private static async Task<Page?> Vote(Ctx c)
    {
        var r = await Poll(c); var e = c.R["entity"]; if (r.Has("ends") && string.CompareOrdinal(r.S("ends"), Today) < 0) throw new UserError("This poll has closed."); if (!r.S("choices").Replace("\r", "").Split('\n').Any(x => x.Trim() == c.F("choice"))) throw new UserError("Choose one of the answers.");
        await c.Db.Exec("DELETE FROM {record_vote} WHERE [entity]=@e AND [record_id]=@i AND [uid]=@u", new { e, i = c.Id, u = c.Uid }); await c.Db.Insert("record_vote", new Row { ["entity"] = e, ["record_id"] = c.Id, ["uid"] = c.Uid, ["choice"] = c.F("choice"), ["created"] = Site.Now }); return c.Back($"poll/{e}/{c.Id}");
    }

    // ---- professional profiles -------------------------------------------------------------------------------------------------------------------
    public static async Task<string> People(Ctx c, long who)
    {
        if (!await Has(c, "ln_endorse")) return ""; var other = who != c.Uid; var l = await c.Db.Query("SELECT [skill],COUNT(*) AS n FROM {ln_endorse} WHERE [person]=@p GROUP BY [skill] ORDER BY COUNT(*) DESC", new { p = who }); var rec = await c.Db.Query($"SELECT r.[body],u.[name] FROM {{ln_recommend}} r LEFT JOIN {{users}} u ON u.[id]=r.[uid] WHERE r.[about_person]=@p ORDER BY r.[id] DESC{c.Db.Limit(20)}", new { p = who });
        return Ui.Card(c.T("Endorsed for"), (l.Count == 0 ? $"<p class=\"hint\">{H(c.T("Nothing yet."))}</p>" : Join(l, x => other ? Ui.Button(c, $"people/{who}/endorse", $"{x.S("skill")} · {x.L("n")}", "btn btn-sm", "", Ui.Hidden("skill", x.S("skill"))) + " " : $"<span class=\"badge\">{H(x.S("skill"))} · {x.L("n")}</span> ")) + When(other, Post(c, $"people/{who}/endorse", $"<input name=\"skill\" required maxlength=\"60\" placeholder=\"{H(c.T("Another skill"))}\" aria-label=\"{H(c.T("Skill"))}\"><button class=\"btn btn-sm\">{H(c.T("Endorse"))}</button>", "note-form")))
            + Ui.Card(c.T("Recommendations"), Join(rec, x => $"<blockquote><p>{H(x.S("body"))}</p><small>{H(x.S("name"))}</small></blockquote>") + When(other, Post(c, $"people/{who}/recommend", Ui.Area(c, "body", "Write a recommendation", "", "", 3) + $"<button class=\"btn btn-sm\">{H(c.T("Send"))}</button>", "form"))) + When(other, Ui.Card(c.T("Ask for an introduction"), Post(c, $"people/{who}/introduce", Ui.Area(c, "note", "Why would you like to meet?", "", "", 2) + $"<button class=\"btn btn-sm\">{H(c.T("Ask"))}</button>", "form")));
    }
    private static async Task Other(Ctx c, string entity) { Me(c); if (!await Has(c, entity) || c.Id == c.Uid || (await c.Site.LoadUser(c.Id)).Id == 0) throw new NotFound(); }
    private static async Task<Page?> Endorse(Ctx c)
    {
        await Other(c, "ln_endorse"); var s = c.F("skill").Trim(); if (s == "") throw new UserError("Name the skill."); if (await c.Db.Scalar("SELECT [id] FROM {ln_endorse} WHERE [person]=@p AND [uid]=@u AND [skill]=@s", new { p = c.Id, u = c.Uid, s }) == null) await c.Store.Save("ln_endorse", new Row { ["person"] = c.Id, ["skill"] = s }, 0, null, c.Uid); return c.Redirect("people/" + c.Id);
    }
    private static async Task<Page?> Recommend(Ctx c) { await Other(c, "ln_recommend"); if (c.F("body").Trim() == "") throw new UserError("Write something first."); await c.Store.Save("ln_recommend", new Row { ["about_person"] = c.Id, ["body"] = c.F("body") }, 0, null, c.Uid); return c.Redirect("people/" + c.Id); }
    private static async Task<Page?> Introduce(Ctx c) { await Other(c, "ln_message"); if (c.F("note").Trim() == "") throw new UserError("Say why you'd like to meet."); await c.Store.Save("ln_message", new Row { ["person"] = c.Id, ["note"] = c.F("note") }, 0, null, c.Uid); c.Msg(c.T("Your request was sent.")); return c.Redirect("people/" + c.Id); }

    // ---- broadcasts and automatic answers ------------------------------------------------------------------------------------------------------------
    private static async Task<int> Deliver(Site s, Row k)
    {
        var list = await s.Store.Load("ms_list", k.L("list")); var n = 0; foreach (var to in (list?.S("people") ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var u = await s.Db.One("SELECT [id] FROM {users} WHERE LOWER([email])=@e AND [active]=1", new { e = to.ToLowerInvariant() }); if (u != null && u.L("id") != k.L("uid")) { await Talk.Say(s, k.L("uid"), u.L("id"), k.S("message"), k.S("image")); n++; } else if (to.Contains('@')) { await Mail.Queue(s, to, k.S("name"), k.S("message"), "messenger"); n++; }
        }
        await s.Store.Save("ms_campaign", new Row { ["status"] = "Sent", ["sent"] = n, ["send_on"] = DateTime.Now.ToString("yyyy-MM-ddTHH:mm") }, k.L("id"), null, k.L("uid")); return n;
    }
    private static async Task<Page?> SendCampaign(Ctx c)
    {
        var e = await c.Store.Def("ms_campaign"); if (!c.Can(e, "edit")) throw new Forbidden(); var k = await c.Store.Load("ms_campaign", c.Id) ?? throw new NotFound(); if (k.S("status") == "Sent") throw new UserError("This was already sent."); var n = await Deliver(c.Site, k); c.Msg(n == 0 ? c.T("Nobody was reached. The list needs email addresses.") : $"{c.T("Sent to")} {n}."); return c.Redirect($"app/messenger/ms_campaign/{c.Id}");
    }
    /// <summary>The first automatic answer whose words are in a message.</summary>
    public static async Task<string> Bot(Site s, string text)
    {
        if (await s.Entity("ms_bot") == null) return ""; var low = " " + text.ToLowerInvariant() + " "; return (await s.Db.Query("SELECT [words],[answer] FROM {ms_bot} WHERE [active]=1 ORDER BY [id]")).FirstOrDefault(b => b.S("words").ToLowerInvariant().Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Any(w => low.Contains(w)))?.S("answer") ?? "";
    }
    public static async Task<string> QuickReplies(Ctx c)
    {
        if (!await Has(c, "ms_template")) return ""; var l = await c.Db.Query("SELECT [name],[body] FROM {ms_template} ORDER BY [name]"); return l.Count == 0 ? "" : $"<select data-quick aria-label=\"{H(c.T("Quick replies"))}\"><option value=\"\">{H(c.T("Quick replies"))}</option>{Join(l, x => $"<option value=\"{H(x.S("body"))}\">{H(x.S("name"))}</option>")}</select>";
    }

    // ---- booked meetings --------------------------------------------------------------------------------------------------------------------------------------
    private static async Task<Page?> StartBooked(Ctx c)
    {
        Me(c); var name = c.R["entity"]; if (name is not ("vm_booking" or "tw_meeting") || !await c.Site.Feature("meet")) throw new NotFound(); var e = await c.Store.Def(name); var b = await c.Store.Load(name, c.Id) ?? throw new NotFound(); if (!c.Can(e, "edit") && b.L("uid") != c.Uid) throw new Forbidden(); var code = $"{Passwords.Random(2)}-{Passwords.Random(2)}-{Passwords.Random(2)}";
        await c.Store.Save("rt_meeting", new Row { ["name"] = b.S("name"), ["code"] = code, ["starts"] = DateTime.Now.ToString("yyyy-MM-ddTHH:mm"), ["host"] = c.Uid, ["mode"] = "Meeting" }, 0, null, c.Uid); var link = $"{c.BaseUrl}/meet/{code}"; foreach (var g in b.S("guests").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Where(g => g.Contains('@'))) { await Mail.Queue(c.Site, g, b.S("name"), $"{c.User.Name} has started the meeting \"{b.S("name")}\". Join here: {link}", e.Module); if (await c.Db.One("SELECT [id] FROM {users} WHERE LOWER([email])=@e", new { e = g.ToLowerInvariant() }) is { } u) await Trail.Notify(c.Site, u.L("id"), $"{b.S("name")} has started", "meet/" + code); }
        if (name == "vm_booking" && b.S("repeat") is "Daily" or "Weekly" or "Monthly" && DateTime.TryParse(b.S("starts"), CultureInfo.InvariantCulture, out var t)) { var next = new Row { ["starts"] = (b.S("repeat") switch { "Daily" => t.AddDays(1), "Weekly" => t.AddDays(7), _ => t.AddMonths(1) }).ToString("yyyy-MM-ddTHH:mm") }; await c.Store.Save(name, next, c.Id, null, c.Uid); } else await c.Store.Save(name, new Row { ["status"] = name == "vm_booking" ? "Done" : "Held" }, c.Id, null, c.Uid); return c.Redirect("meet/" + code);
    }

    // ---- study cards and quizzes ---------------------------------------------------------------------------------------------------------------------------------
    private static async Task<Row> Book(Ctx c) { Me(c); if (!await Has(c, "nb_card")) throw new NotFound(); return await c.Db.One("SELECT * FROM {nb_notebook} WHERE [id]=@i AND ([uid]=@u OR [id] IN (SELECT s.[notebook] FROM {nb_share} s WHERE s.[person]=@u))", new { i = c.Id, u = c.Uid }) ?? throw new NotFound(); }
    private static async Task<Page?> Cards(Ctx c)
    {
        var n = await Book(c); c.NoCache = true; var l = await c.Db.Query("SELECT * FROM {nb_card} WHERE [notebook]=@n AND [uid]=@u ORDER BY [known],[id]", new { n = c.Id, u = c.Uid });
        if (c.IsPost)
        {
            if (c.F("_act") == "known") { if (l.FirstOrDefault(x => x.L("id") == Val.Lng(c.F("id"))) is { } k) await c.Store.Save("nb_card", new Row { ["known"] = k.B("known") ? 0 : 1 }, k.L("id"), null, c.Uid); }
            else if (c.F("_act") == "ai")
            {
                var src = await c.Db.Query("SELECT [name],[body] FROM {nb_source} WHERE [notebook]=@n", new { n = c.Id }); if (src.Count == 0) throw new UserError("Add a source first."); var text = string.Join("\n\n", src.Select(s => s.S("name") + "\n" + s.S("body"))); var ans = await Ai.Ask(c.Site, "notebook_lm", "Make ten study cards from the text. Use only what it says. Reply with one card a line, written as question|answer. Nothing else.", text[..Math.Min(text.Length, 60000)]);
                foreach (var line in ans.Split('\n').Select(x => x.Split('|')).Where(x => x.Length == 2 && x[0].Trim() != "" && x[1].Trim() != "").Take(20)) await c.Store.Save("nb_card", new Row { ["notebook"] = c.Id, ["question"] = line[0].Trim(' ', '-', '*'), ["answer"] = line[1].Trim() }, 0, null, c.Uid);
            }
            else { if (c.F("question").Trim() == "" || c.F("answer").Trim() == "") throw new UserError("Write a question and its answer."); await c.Store.Save("nb_card", new Row { ["notebook"] = c.Id, ["question"] = c.F("question"), ["answer"] = c.F("answer") }, 0, null, c.Uid); }
            return c.Redirect($"notebook/{c.Id}/cards");
        }
        return new Page(n.S("name"), $"<p><a class=\"btn\" href=\"{c.U("notebook/" + c.Id)}\">{H(c.T("Back to the notebook"))}</a> {When(l.Count >= 3, $"<a class=\"btn btn-primary\" href=\"{c.U($"notebook/{c.Id}/quiz")}\">{H(c.T("Take the quiz"))}</a>")}</p><p>{l.Count(x => x.B("known"))} / {l.Count} {H(c.T("known"))}</p><div class=\"cards study\">{Join(l, x => $"<details class=\"tile{When(x.B("known"), " known")}\"><summary><b>{H(x.S("question"))}</b></summary><p>{H(x.S("answer"))}</p>{Post(c, $"notebook/{c.Id}/cards", Ui.Hidden("_act", "known") + Ui.Hidden("id", x.L("id")) + $"<button class=\"btn btn-sm\">{H(c.T(x.B("known") ? "Study again" : "I know this"))}</button>")}</details>")}</div>"
            + (await Ai.Ready(c.Site, "notebook_lm") ? Post(c, $"notebook/{c.Id}/cards", Ui.Hidden("_act", "ai") + $"<button class=\"btn\">{Icon("spark")} {H(c.T("Make cards from my sources"))}</button>") : "") + Ui.Card(c.T("Add a card"), Ui.Form(c, Ui.Text(c, "question", "Question", "", "", "text", true) + Ui.Area(c, "answer", "Answer", "", "", 3), "Add card")));
    }
    private static async Task<Page?> Quiz(Ctx c)
    {
        var n = await Book(c); c.NoCache = true; var l = await c.Db.Query("SELECT * FROM {nb_card} WHERE [notebook]=@n AND [uid]=@u ORDER BY [id]", new { n = c.Id, u = c.Uid }); if (l.Count < 3) return c.Redirect($"notebook/{c.Id}/cards");
        if (c.IsPost)
        {
            var asked = l.Where(x => c.Form.ContainsKey("q" + x.L("id"))).ToList(); var right = asked.Count(x => c.F("q" + x.L("id")) == x.S("answer")); var score = asked.Count == 0 ? 0 : right * 100 / asked.Count; var old = await c.Db.One("SELECT * FROM {nb_quiz} WHERE [notebook]=@n AND [uid]=@u", new { n = c.Id, u = c.Uid }); await c.Store.Save("nb_quiz", new Row { ["name"] = n.S("name"), ["notebook"] = c.Id, ["questions"] = asked.Count.ToString(), ["score"] = Math.Max(score, old?.L("score") ?? 0) }, old?.L("id") ?? 0, null, c.Uid);
            return new Page(n.S("name"), $"<p class=\"hero-number\">{right} / {asked.Count}</p>{Join(asked, x => { var ok = c.F("q" + x.L("id")) == x.S("answer"); return $"<div class=\"comment\"><b>{H(x.S("question"))}</b><p>{(ok ? "✓" : "✗")} {H(c.F("q" + x.L("id")))}{When(!ok, $"<br>{H(c.T("Right answer"))}: <b>{H(x.S("answer"))}</b>")}</p></div>"; })}<p><a class=\"btn btn-primary\" href=\"{c.U($"notebook/{c.Id}/quiz")}\">{H(c.T("Try again"))}</a></p>");
        }
        var rnd = Random.Shared; var ask = l.OrderBy(_ => rnd.Next()).Take(10).ToList(); return new Page(n.S("name"), Ui.Form(c, Join(ask, x => $"<fieldset><legend>{H(x.S("question"))}</legend>{Join(l.Where(o => o.S("answer") != x.S("answer")).OrderBy(_ => rnd.Next()).Select(o => o.S("answer")).Distinct().Take(3).Append(x.S("answer")).OrderBy(_ => rnd.Next()), a => $"<p><label><input type=\"radio\" name=\"q{x.L("id")}\" value=\"{H(a)}\" required> {H(a)}</label></p>")}</fieldset>"), "Check my answers"));
    }

    // ---- jobs and on air ----------------------------------------------------------------------------------------------------------------------------------------------
    private static async Task<Page?> SaveJob(Ctx c) { Me(c); if (!await Has(c, "jb_saved") || await c.Store.Load("jb_job", c.Id) == null) throw new NotFound(); if (await c.Db.Exec("DELETE FROM {jb_saved} WHERE [job]=@j AND [uid]=@u", new { j = c.Id, u = c.Uid }) == 0) await c.Store.Save("jb_saved", new Row { ["job"] = c.Id }, 0, null, c.Uid); return c.Back("jobs"); }
    private static async Task<Page?> MoveApplicant(Ctx c)
    {
        Me(c); var name = c.R["entity"]; if (name is not ("jb_application" or "ln_apply")) throw new NotFound(); var e = await c.Store.Def(name); var a = await c.Store.Load(name, c.Id) ?? throw new NotFound(); var job = await c.Store.Load(name == "jb_application" ? "jb_job" : "ln_job", a.L("job")) ?? throw new NotFound(); if (job.L("uid") != c.Uid && !c.Can(e, "edit")) throw new Forbidden(); if (!e.Status!.Options.Contains(c.F("to"))) throw new UserError("That stage isn't available.");
        await c.Store.Save(name, new Row { [e.Status.Name] = c.F("to") }, c.Id, null, c.Uid); c.Msg(c.T("Saved.")); return c.Redirect($"my/{(name == "jb_application" ? "jb_job" : "ln_job")}/{job.L("id")}");
    }
    private static async Task<Page?> Live(Ctx c)
    {
        if (!await Has(c, "bc_slot")) throw new NotFound(); c.NoCache = true; var l = await c.Db.Query($"SELECT s.*,w.[title] AS show_title,w.[alias] AS show_alias,ch.[title] AS channel,ch.[stream] FROM {{bc_slot}} s JOIN {{bc_show}} w ON w.[id]=s.[show] LEFT JOIN {{bc_channel}} ch ON ch.[id]=w.[channel] WHERE s.[starts]>=@a AND s.[status]<>'Cancelled' ORDER BY s.[starts]{c.Db.Limit(60)}", new { a = DateTime.Today.AddDays(-1).ToString("yyyy-MM-dd") }); DateTime At(Row r) => DateTime.TryParse(r.S("starts"), CultureInfo.InvariantCulture, out var d) ? d : DateTime.MinValue; var now = l.Where(r => r.S("status") == "Live" || At(r) <= DateTime.Now && At(r).AddMinutes(Math.Max(1, r.L("minutes"))) > DateTime.Now).ToList(); var next = l.Where(r => At(r) > DateTime.Now).Take(20).ToList();
        string Player(string u) => u == "" ? "" : Regex.IsMatch(u, @"\.(mp3|aac|ogg|m4a)(\?|$)", RegexOptions.IgnoreCase) ? $"<audio controls src=\"{H(u)}\"></audio>" : Regex.IsMatch(u, @"\.(mp4|webm|m3u8)(\?|$)", RegexOptions.IgnoreCase) ? $"<video controls playsinline src=\"{H(u)}\"></video>" : $"<p><a class=\"btn btn-primary\" href=\"{H(u)}\" target=\"_blank\" rel=\"noopener\">{H(c.T("Watch or listen"))}</a></p>"; string Row1(Row r) => $"<tr><td>{At(r):ddd d MMM, h:mm tt}</td><td><a href=\"{c.U("programmes-on-air/" + r.S("show_alias"))}\">{H(r.S("show_title"))}</a></td><td>{H(r.S("channel"))}</td></tr>";
        return new Page(c.T("On air"), (now.Count == 0 ? $"<div class=\"empty\">{H(c.T("Nothing is on air just now."))}</div>" : Join(now, r => $"<section class=\"card\"><div class=\"card-body\"><h2>{H(r.S("show_title"))}</h2><p>{H(r.S("channel"))}</p>{Player(r.S("stream"))}</div></section>")) + When(next.Count > 0, $"<h2>{H(c.T("Coming up"))}</h2><div class=\"table-wrap\"><table class=\"table\"><tbody>{Join(next, Row1)}</tbody></table></div>") + $"<p><a class=\"btn\" href=\"{c.U("form/bc_request")}\">{H(c.T("Send a request to the studio"))}</a></p>");
    }

    // ---- background work ------------------------------------------------------------------------------------------------------------------------------------------------------
    public static async Task Cron(Site s, List<string> done)
    {
        if (await s.Entity("ms_campaign") != null) foreach (var k in await s.Db.Query("SELECT * FROM {ms_campaign} WHERE [status]='Scheduled' AND [send_on]<=@n", new { n = DateTime.Now.ToString("yyyy-MM-ddTHH:mm") })) done.Add($"{k.S("title")}: sent to {await Deliver(s, k)}");
        if (await s.Entity("jb_alert") != null)
        {
            var from = Val.Lng(await s.Var("jobs_alert_last", (Site.Now - 86400).ToString())); if (Site.Now - from >= 86400)
            {
                await s.SetVar("jobs_alert_last", Site.Now.ToString()); var jobs = await s.Db.Query("SELECT * FROM {jb_job} WHERE [status]='Open' AND [published]=1 AND [created]>=@t", new { t = from });
                foreach (var a in jobs.Count == 0 ? [] : await s.Db.Query("SELECT * FROM {jb_alert}")) { var hit = jobs.Where(j => (a.S("city") == "" || j.S("city").Equals(a.S("city"), StringComparison.OrdinalIgnoreCase)) && a.S("words").ToLowerInvariant().Split([' ', ','], StringSplitOptions.RemoveEmptyEntries).Any(w => w.Length > 1 && (j.S("title") + " " + j.S("skills")).ToLowerInvariant().Contains(w))).ToList(); if (hit.Count == 0) continue; var url = await s.Var("site_url"); await Mail.Queue(s, a.S("email"), $"{hit.Count} new jobs for {a.S("words")}", string.Join("\n", hit.Take(15).Select(j => $"{j.S("title")}, {j.S("company")}, {j.S("city")} {url}/jobs/{j.S("alias")}")), "jobs"); }
            }
        }
        if (await s.Entity("shop_wish") != null) foreach (var w in await s.Db.Query($"SELECT w.[id],w.[uid],p.[title],p.[price],p.[alias] FROM {{shop_wish}} w JOIN {{catalog_product}} p ON p.[id]=w.[product] WHERE w.[tell_me]=1 AND p.[price]<w.[price_then]{""}")) { await Trail.Notify(s, w.L("uid"), $"The price of {w.S("title")} has dropped", $"{(await s.Store.Def("catalog_product")).Path}/{w.S("alias")}"); await s.Store.Save("shop_wish", new Row { ["price_then"] = w.D("price") }, w.L("id")); }
        if (await s.Entity("pos_gift") != null) await s.Db.Exec("UPDATE {pos_gift} SET [status]='Expired' WHERE [status]='Active' AND [expires]<>'' AND [expires]<@d", new { d = Today }); if (await s.Entity("shop_coupon") != null) await s.Db.Exec("UPDATE {shop_coupon} SET [status]='Ended' WHERE [status]='Active' AND ([uses_left]<=0 OR ([ends]<>'' AND [ends]<@d))", new { d = Today });
    }
}
