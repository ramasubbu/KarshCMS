using KarshRetailer.Shared.Data.Repositories;
using KarshRetailer.Shared.Models;

namespace KarshRetailer.Shared.Services;

public interface IDashboardService
{
    Task<DashboardStats> GetStatsAsync();
    Task<IEnumerable<RevenueData>> GetRevenueDataAsync(DateTime fromDate, DateTime toDate, string groupBy = "day");
    Task<IEnumerable<TopProductData>> GetTopProductsAsync(DateTime? fromDate = null, DateTime? toDate = null, int limit = 10);
    Task<IEnumerable<CategoryRevenueData>> GetCategoryRevenueAsync(DateTime? fromDate = null, DateTime? toDate = null);
    Task<IEnumerable<PendingCustomerData>> GetPendingCustomersAsync(int limit = 10);
    Task<IEnumerable<StockAlertData>> GetStockAlertsAsync();
}

public class DashboardService : IDashboardService
{
    private readonly IDashboardRepository _repo;
    public DashboardService(IDashboardRepository repo) => _repo = repo;

    public Task<DashboardStats> GetStatsAsync() => _repo.GetDashboardStatsAsync();
    public Task<IEnumerable<RevenueData>> GetRevenueDataAsync(DateTime fromDate, DateTime toDate, string groupBy = "day")
        => _repo.GetRevenueDataAsync(fromDate, toDate, groupBy);
    public Task<IEnumerable<TopProductData>> GetTopProductsAsync(DateTime? fromDate = null, DateTime? toDate = null, int limit = 10)
        => _repo.GetTopProductsAsync(fromDate, toDate, limit);
    public Task<IEnumerable<CategoryRevenueData>> GetCategoryRevenueAsync(DateTime? fromDate = null, DateTime? toDate = null)
        => _repo.GetCategoryRevenueAsync(fromDate, toDate);
    public Task<IEnumerable<PendingCustomerData>> GetPendingCustomersAsync(int limit = 10)
        => _repo.GetPendingCustomersAsync(limit);
    public Task<IEnumerable<StockAlertData>> GetStockAlertsAsync() => _repo.GetStockAlertsAsync();
}
