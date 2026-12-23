using KarshRetailer.Shared.Models;

namespace KarshRetailer.Shared.Data.Repositories;

public interface IStockTransactionRepository
{
    Task<IEnumerable<StockTransaction>> GetAllAsync(int? productId = null, string? transactionType = null,
        DateTime? fromDate = null, DateTime? toDate = null);
    Task<int> CreateAsync(StockTransaction transaction);
}
