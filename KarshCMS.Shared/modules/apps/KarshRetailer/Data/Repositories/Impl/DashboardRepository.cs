using Dapper;
using KarshRetailer.Shared.Models;

namespace KarshRetailer.Shared.Data.Repositories.Impl;

public class DashboardRepository : IDashboardRepository
{
    private readonly IDbConnectionFactory _db;

    public DashboardRepository(IDbConnectionFactory db) => _db = db;

    public async Task<DashboardStats> GetDashboardStatsAsync()
    {
        try
        {
            using var conn = await _db.CreateConnectionAsync();
            var sql = @"
                SELECT
                    (SELECT COALESCE(SUM(TotalAmount), 0) FROM bills WHERE DATE(BillDate) = CURDATE()) AS TodayRevenue,
                    (SELECT COALESCE(SUM(TotalAmount), 0) FROM bills WHERE YEAR(BillDate) = YEAR(CURDATE()) AND MONTH(BillDate) = MONTH(CURDATE())) AS MonthRevenue,
                    (SELECT COALESCE(SUM(TotalAmount), 0) FROM bills) AS TotalRevenue,
                    (SELECT COUNT(*) FROM bills WHERE DATE(BillDate) = CURDATE()) AS TodayBillCount,
                    (SELECT COUNT(*) FROM products WHERE IsActive = 1) AS TotalProducts,
                    (SELECT COUNT(*) FROM products WHERE IsActive = 1 AND CurrentStock <= LowStockThreshold) AS LowStockCount,
                    (SELECT COUNT(*) FROM customers) AS TotalCustomers,
                    (SELECT COALESCE(SUM(TotalBorrowed - TotalPaid), 0) FROM customers WHERE (TotalBorrowed - TotalPaid) > 0) AS TotalPendingAmount,
                    (SELECT COALESCE(SUM(bi.Quantity * (bi.UnitPrice - p.CostPrice)), 0) FROM bill_items bi INNER JOIN bills b ON bi.BillId = b.Id INNER JOIN products p ON bi.ProductId = p.Id WHERE DATE(b.BillDate) = CURDATE()) AS TodayProfit,
                    (SELECT COALESCE(SUM(bi.Quantity * (bi.UnitPrice - p.CostPrice)), 0) FROM bill_items bi INNER JOIN bills b ON bi.BillId = b.Id INNER JOIN products p ON bi.ProductId = p.Id WHERE YEAR(b.BillDate) = YEAR(CURDATE()) AND MONTH(b.BillDate) = MONTH(CURDATE())) AS MonthProfit";

            var result = await conn.QueryFirstOrDefaultAsync<DashboardStats>(sql);
            return result ?? new DashboardStats();
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"GetDashboardStatsAsync error: {ex.Message}");
            return new DashboardStats();
        }
    }

    public async Task<IEnumerable<RevenueData>> GetRevenueDataAsync(DateTime fromDate, DateTime toDate, string groupBy = "day")
    {
        try
        {
            using var conn = await _db.CreateConnectionAsync();
            string dateFormat = groupBy switch
            {
                "month" => "%Y-%m",
                "week" => "%Y-W%v",
                _ => "%Y-%m-%d"
            };

            return await conn.QueryAsync<RevenueData>(
                $@"SELECT DATE_FORMAT(b.BillDate, '{dateFormat}') AS Label,
                          COALESCE(SUM(b.TotalAmount), 0) AS Revenue,
                          COALESCE(SUM(bi_profit.Profit), 0) AS Profit,
                          COUNT(DISTINCT b.Id) AS BillCount
                   FROM bills b
                   LEFT JOIN (
                       SELECT bi.BillId, SUM(bi.Quantity * (bi.UnitPrice - p.CostPrice)) AS Profit
                       FROM bill_items bi
                       INNER JOIN products p ON bi.ProductId = p.Id
                       GROUP BY bi.BillId
                   ) bi_profit ON b.Id = bi_profit.BillId
                   WHERE b.BillDate >= @FromDate AND b.BillDate < @ToDate
                   GROUP BY DATE_FORMAT(b.BillDate, '{dateFormat}')
                   ORDER BY Label",
                new { FromDate = fromDate.Date, ToDate = toDate.Date.AddDays(1) });
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"GetRevenueDataAsync error: {ex.Message}");
            return Enumerable.Empty<RevenueData>();
        }
    }

    public async Task<IEnumerable<TopProductData>> GetTopProductsAsync(DateTime? fromDate = null, DateTime? toDate = null, int limit = 10)
    {
        try
        {
            using var conn = await _db.CreateConnectionAsync();
            var sql = @"SELECT bi.ProductName, SUM(bi.Quantity) AS TotalQuantity, SUM(bi.TotalAmount) AS TotalRevenue
                        FROM bill_items bi
                        INNER JOIN bills b ON bi.BillId = b.Id
                        WHERE 1=1";
            var parameters = new DynamicParameters();

            if (fromDate.HasValue)
            {
                sql += " AND b.BillDate >= @FromDate";
                parameters.Add("FromDate", fromDate.Value.Date);
            }
            if (toDate.HasValue)
            {
                sql += " AND b.BillDate < @ToDate";
                parameters.Add("ToDate", toDate.Value.Date.AddDays(1));
            }

            sql += $" GROUP BY bi.ProductName ORDER BY TotalQuantity DESC LIMIT {limit}";
            return await conn.QueryAsync<TopProductData>(sql, parameters);
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"GetTopProductsAsync error: {ex.Message}");
            return Enumerable.Empty<TopProductData>();
        }
    }

    public async Task<IEnumerable<CategoryRevenueData>> GetCategoryRevenueAsync(DateTime? fromDate = null, DateTime? toDate = null)
    {
        try
        {
            using var conn = await _db.CreateConnectionAsync();
            var sql = @"SELECT COALESCE(c.Name, 'Uncategorized') AS CategoryName,
                               SUM(bi.TotalAmount) AS Revenue,
                               COUNT(DISTINCT bi.ProductId) AS ProductCount
                        FROM bill_items bi
                        INNER JOIN bills b ON bi.BillId = b.Id
                        LEFT JOIN products p ON bi.ProductId = p.Id
                        LEFT JOIN categories c ON p.CategoryId = c.Id
                        WHERE 1=1";
            var parameters = new DynamicParameters();

            if (fromDate.HasValue)
            {
                sql += " AND b.BillDate >= @FromDate";
                parameters.Add("FromDate", fromDate.Value.Date);
            }
            if (toDate.HasValue)
            {
                sql += " AND b.BillDate < @ToDate";
                parameters.Add("ToDate", toDate.Value.Date.AddDays(1));
            }

            sql += " GROUP BY COALESCE(c.Name, 'Uncategorized') ORDER BY Revenue DESC";
            return await conn.QueryAsync<CategoryRevenueData>(sql, parameters);
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"GetCategoryRevenueAsync error: {ex.Message}");
            return Enumerable.Empty<CategoryRevenueData>();
        }
    }

    public async Task<IEnumerable<PendingCustomerData>> GetPendingCustomersAsync(int limit = 10)
    {
        try
        {
            using var conn = await _db.CreateConnectionAsync();
            return await conn.QueryAsync<PendingCustomerData>(
                $@"SELECT c.Id AS CustomerId, c.Name AS CustomerName, c.Phone,
                          (c.TotalBorrowed - c.TotalPaid) AS PendingAmount,
                          (SELECT MAX(PaymentDate) FROM customer_payments WHERE CustomerId = c.Id) AS LastPaymentDate
                   FROM customers c
                   WHERE (c.TotalBorrowed - c.TotalPaid) > 0
                   ORDER BY PendingAmount DESC
                   LIMIT {limit}");
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"GetPendingCustomersAsync error: {ex.Message}");
            return Enumerable.Empty<PendingCustomerData>();
        }
    }

    public async Task<IEnumerable<StockAlertData>> GetStockAlertsAsync()
    {
        try
        {
            using var conn = await _db.CreateConnectionAsync();
            return await conn.QueryAsync<StockAlertData>(
                @"SELECT p.Id AS ProductId, p.Name AS ProductName, c.Name AS CategoryName,
                         p.CurrentStock, p.LowStockThreshold, p.Unit
                  FROM products p
                  LEFT JOIN categories c ON p.CategoryId = c.Id
                  WHERE p.IsActive = 1 AND p.CurrentStock <= p.LowStockThreshold
                  ORDER BY p.CurrentStock ASC");
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"GetStockAlertsAsync error: {ex.Message}");
            return Enumerable.Empty<StockAlertData>();
        }
    }
}
