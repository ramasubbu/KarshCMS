using KarshRetailer.Shared.Models;

namespace KarshRetailer.Shared.Data.Repositories;

public interface IDashboardRepository
{
    Task<DashboardStats> GetDashboardStatsAsync();
    Task<IEnumerable<RevenueData>> GetRevenueDataAsync(DateTime fromDate, DateTime toDate, string groupBy = "day");
    Task<IEnumerable<TopProductData>> GetTopProductsAsync(DateTime? fromDate = null, DateTime? toDate = null, int limit = 10);
    Task<IEnumerable<CategoryRevenueData>> GetCategoryRevenueAsync(DateTime? fromDate = null, DateTime? toDate = null);
    Task<IEnumerable<PendingCustomerData>> GetPendingCustomersAsync(int limit = 10);
    Task<IEnumerable<StockAlertData>> GetStockAlertsAsync();
}
