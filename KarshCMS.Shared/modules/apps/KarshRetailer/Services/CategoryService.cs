using KarshRetailer.Shared.Data.Repositories;
using KarshRetailer.Shared.Models;

namespace KarshRetailer.Shared.Services;

public interface ICategoryService
{
    Task<IEnumerable<Category>> GetAllAsync();
    Task<Category?> GetByIdAsync(int id);
    Task<int> CreateAsync(Category category);
    Task UpdateAsync(Category category);
    Task DeleteAsync(int id);
    Task<IEnumerable<Category>> SearchAsync(string searchTerm);
}

public class CategoryService : ICategoryService
{
    private readonly ICategoryRepository _repo;
    public CategoryService(ICategoryRepository repo) => _repo = repo;

    public Task<IEnumerable<Category>> GetAllAsync() => _repo.GetAllAsync();
    public Task<Category?> GetByIdAsync(int id) => _repo.GetByIdAsync(id);
    public Task<int> CreateAsync(Category category) => _repo.CreateAsync(category);
    public Task UpdateAsync(Category category) => _repo.UpdateAsync(category);
    public Task DeleteAsync(int id) => _repo.DeleteAsync(id);
    public Task<IEnumerable<Category>> SearchAsync(string searchTerm) => _repo.SearchAsync(searchTerm);
}
