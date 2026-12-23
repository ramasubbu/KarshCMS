using KarshRetailer.Shared.Data.Repositories;
using KarshRetailer.Shared.Models;

namespace KarshRetailer.Shared.Services;

public interface IBillTemplateService
{
    Task<IEnumerable<BillTemplate>> GetAllAsync();
    Task<BillTemplate?> GetByIdAsync(int id);
    Task<BillTemplate?> GetDefaultAsync();
    Task<int> CreateAsync(BillTemplate template);
    Task UpdateAsync(BillTemplate template);
    Task SetDefaultAsync(int id);
    Task DeleteAsync(int id);
}

public class BillTemplateService : IBillTemplateService
{
    private readonly IBillTemplateRepository _repo;
    public BillTemplateService(IBillTemplateRepository repo) => _repo = repo;

    public Task<IEnumerable<BillTemplate>> GetAllAsync() => _repo.GetAllAsync();
    public Task<BillTemplate?> GetByIdAsync(int id) => _repo.GetByIdAsync(id);
    public Task<BillTemplate?> GetDefaultAsync() => _repo.GetDefaultAsync();
    public Task<int> CreateAsync(BillTemplate template) => _repo.CreateAsync(template);
    public Task UpdateAsync(BillTemplate template) => _repo.UpdateAsync(template);
    public Task SetDefaultAsync(int id) => _repo.SetDefaultAsync(id);
    public Task DeleteAsync(int id) => _repo.DeleteAsync(id);
}
