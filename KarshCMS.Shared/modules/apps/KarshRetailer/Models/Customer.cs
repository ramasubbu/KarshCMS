namespace KarshRetailer.Shared.Models;

public class Customer
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public string? ReferenceName { get; set; }
    public string Phone { get; set; } = string.Empty;
    public string? Address { get; set; }
    public decimal TotalBorrowed { get; set; }
    public decimal TotalPaid { get; set; }
    public decimal OutstandingAmount => TotalBorrowed - TotalPaid;
    public decimal CustomerOwesAmount => OutstandingAmount > 0 ? OutstandingAmount : 0;
    public decimal ShopOwesAmount => OutstandingAmount < 0 ? Math.Abs(OutstandingAmount) : 0;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
}
