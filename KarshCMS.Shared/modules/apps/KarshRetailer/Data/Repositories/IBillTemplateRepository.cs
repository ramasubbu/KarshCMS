using KarshRetailer.Shared.Models;

namespace KarshRetailer.Shared.Data.Repositories;

public interface IBillTemplateRepository
{
    Task<IEnumerable<BillTemplate>> GetAllAsync();
    Task<BillTemplate?> GetByIdAsync(int id);
    Task<BillTemplate?> GetDefaultAsync();
    Task<int> CreateAsync(BillTemplate template);
    Task UpdateAsync(BillTemplate template);
    Task SetDefaultAsync(int id);
    Task DeleteAsync(int id);
}
