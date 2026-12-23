namespace KarshRetailer.Shared.Models;

public class Bill
{
    public int Id { get; set; }
    public string BillNumber { get; set; } = string.Empty;
    public int? CustomerId { get; set; }
    public string? CustomerName { get; set; }
    public string? CustomerPhone { get; set; }
    public DateTime BillDate { get; set; } = DateTime.Now;
    public decimal SubTotal { get; set; }
    public decimal TaxAmount { get; set; }
    public decimal DiscountAmount { get; set; }
    public decimal TotalAmount { get; set; }
    public decimal PaidAmount { get; set; }
    public string PaymentMethod { get; set; } = "Cash"; // Cash, UPI, Card, Borrow
    public string PaymentStatus { get; set; } = "PAID"; // PAID, PARTIAL, BORROW
    public string? Notes { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    public List<BillItem> Items { get; set; } = new();

    public decimal BalanceAmount => TotalAmount - PaidAmount;
}

public static class PaymentStatuses
{
    public const string Paid = "PAID";
    public const string Partial = "PARTIAL";
    public const string Borrow = "BORROW";
}

public static class PaymentMethods
{
    public const string Cash = "Cash";
    public const string UPI = "UPI";
    public const string Card = "Card";
    public const string Borrow = "Borrow";
}
