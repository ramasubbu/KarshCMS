namespace KarshRetailer.Shared.Models;

public class DashboardStats
{
    public decimal TodayRevenue { get; set; }
    public decimal MonthRevenue { get; set; }
    public decimal TotalRevenue { get; set; }
    public int TodayBillCount { get; set; }
    public int TotalProducts { get; set; }
    public int LowStockCount { get; set; }
    public int TotalCustomers { get; set; }
    public decimal TotalPendingAmount { get; set; }
    public decimal TodayProfit { get; set; }
    public decimal MonthProfit { get; set; }
}

public class RevenueData
{
    public string Label { get; set; } = string.Empty;
    public decimal Revenue { get; set; }
    public decimal Profit { get; set; }
    public int BillCount { get; set; }
}

public class TopProductData
{
    public string ProductName { get; set; } = string.Empty;
    public decimal TotalQuantity { get; set; }
    public decimal TotalRevenue { get; set; }
}

public class CategoryRevenueData
{
    public string CategoryName { get; set; } = string.Empty;
    public decimal Revenue { get; set; }
    public int ProductCount { get; set; }
}

public class PendingCustomerData
{
    public int CustomerId { get; set; }
    public string CustomerName { get; set; } = string.Empty;
    public string? Phone { get; set; }
    public decimal PendingAmount { get; set; }
    public DateTime? LastPaymentDate { get; set; }
}

public class StockAlertData
{
    public int ProductId { get; set; }
    public string ProductName { get; set; } = string.Empty;
    public string? CategoryName { get; set; }
    public int CurrentStock { get; set; }
    public int LowStockThreshold { get; set; }
    public string Unit { get; set; } = "pcs";
}
