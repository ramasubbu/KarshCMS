namespace KarshRetailer.Shared.Models;

public class BillItem
{
    public int Id { get; set; }
    public int BillId { get; set; }
    public int ProductId { get; set; }
    public string ProductName { get; set; } = string.Empty;
    public decimal Quantity { get; set; }
    public decimal UnitPrice { get; set; }
    public decimal TaxPercent { get; set; }
    public decimal TaxAmount { get; set; }
    public decimal DiscountPercent { get; set; }
    public decimal TotalAmount { get; set; }

    // Transient properties for billing UI
    public string? ProductSKU { get; set; }
    public int AvailableStock { get; set; }
    public string Unit { get; set; } = "pcs";
}
