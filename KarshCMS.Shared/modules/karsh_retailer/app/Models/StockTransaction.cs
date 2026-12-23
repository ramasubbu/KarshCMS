namespace KarshRetailer.Shared.Models;

public class StockTransaction
{
    public int Id { get; set; }
    public int ProductId { get; set; }
    public string? ProductName { get; set; }
    public string TransactionType { get; set; } = "IN"; // IN, OUT, ADJUSTMENT
    public int Quantity { get; set; }
    public string? Reference { get; set; }
    public string? Notes { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

public static class StockTransactionTypes
{
    public const string In = "IN";
    public const string Out = "OUT";
    public const string Adjustment = "ADJUSTMENT";
}
