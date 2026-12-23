using KarshRetailer.Shared.Data.Repositories;
using KarshRetailer.Shared.Models;

namespace KarshRetailer.Shared.Services;

public interface IAppSettingService
{
    Task<Dictionary<string, string>> GetAllAsync();
    Task<string?> GetValueAsync(string key);
    Task SetValueAsync(string key, string value, string category = "General");
}

public class AppSettingService : IAppSettingService
{
    private readonly IAppSettingRepository _repo;
    public AppSettingService(IAppSettingRepository repo) => _repo = repo;

    public Task<Dictionary<string, string>> GetAllAsync() => _repo.GetAllAsDictionaryAsync();
    public Task<string?> GetValueAsync(string key) => _repo.GetValueAsync(key);
    public Task SetValueAsync(string key, string value, string category = "General") => _repo.SetValueAsync(key, value, category);
}
