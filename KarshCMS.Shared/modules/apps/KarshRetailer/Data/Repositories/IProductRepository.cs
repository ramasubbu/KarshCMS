using KarshRetailer.Shared.Models;

namespace KarshRetailer.Shared.Data.Repositories;

public interface IProductRepository
{
    Task<IEnumerable<Product>> GetAllAsync(int? categoryId = null, bool? isActive = null, string? searchTerm = null);
    Task<Product?> GetByIdAsync(int id);
    Task<int> CreateAsync(Product product);
    Task UpdateAsync(Product product);
    Task DeleteAsync(int id);
    Task UpdateStockAsync(int productId, int quantity);
    Task<IEnumerable<Product>> GetLowStockProductsAsync();
    Task<int> GetTotalCountAsync();
}
