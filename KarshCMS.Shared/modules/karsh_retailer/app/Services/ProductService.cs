using KarshRetailer.Shared.Data.Repositories;
using KarshRetailer.Shared.Models;

namespace KarshRetailer.Shared.Services;

public interface IProductService
{
    Task<IEnumerable<Product>> GetAllAsync(int? categoryId = null, bool? isActive = null, string? searchTerm = null);
    Task<Product?> GetByIdAsync(int id);
    Task<int> CreateAsync(Product product);
    Task UpdateAsync(Product product);
    Task DeleteAsync(int id);
    Task<IEnumerable<Product>> GetLowStockProductsAsync();
    Task<int> GetTotalCountAsync();
}

public class ProductService : IProductService
{
    private readonly IProductRepository _repo;
    public ProductService(IProductRepository repo) => _repo = repo;

    public Task<IEnumerable<Product>> GetAllAsync(int? categoryId = null, bool? isActive = null, string? searchTerm = null)
        => _repo.GetAllAsync(categoryId, isActive, searchTerm);
    public Task<Product?> GetByIdAsync(int id) => _repo.GetByIdAsync(id);
    public Task<int> CreateAsync(Product product) => _repo.CreateAsync(product);
    public Task UpdateAsync(Product product) => _repo.UpdateAsync(product);
    public Task DeleteAsync(int id) => _repo.DeleteAsync(id);
    public Task<IEnumerable<Product>> GetLowStockProductsAsync() => _repo.GetLowStockProductsAsync();
    public Task<int> GetTotalCountAsync() => _repo.GetTotalCountAsync();
}
