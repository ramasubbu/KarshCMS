using KarshRetailer.Shared.Models;

namespace KarshRetailer.Shared.Data.Repositories;

public interface IAppSettingRepository
{
    Task<IEnumerable<AppSetting>> GetAllAsync();
    Task<string?> GetValueAsync(string key);
    Task SetValueAsync(string key, string value, string category = "General");
    Task<Dictionary<string, string>> GetAllAsDictionaryAsync();
}
