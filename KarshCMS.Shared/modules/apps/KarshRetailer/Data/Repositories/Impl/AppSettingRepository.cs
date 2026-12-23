using Dapper;
using KarshRetailer.Shared.Models;

namespace KarshRetailer.Shared.Data.Repositories.Impl;

public class AppSettingRepository : IAppSettingRepository
{
    private readonly IDbConnectionFactory _db;

    public AppSettingRepository(IDbConnectionFactory db) => _db = db;

    public async Task<IEnumerable<AppSetting>> GetAllAsync()
    {
        using var conn = await _db.CreateConnectionAsync();
        return await conn.QueryAsync<AppSetting>("SELECT * FROM app_settings ORDER BY Category, `Key`");
    }

    public async Task<string?> GetValueAsync(string key)
    {
        using var conn = await _db.CreateConnectionAsync();
        return await conn.ExecuteScalarAsync<string>(
            "SELECT Value FROM app_settings WHERE `Key` = @Key", new { Key = key });
    }

    public async Task SetValueAsync(string key, string value, string category = "General")
    {
        using var conn = await _db.CreateConnectionAsync();
        var exists = await conn.ExecuteScalarAsync<int>(
            "SELECT COUNT(*) FROM app_settings WHERE `Key` = @Key", new { Key = key });

        if (exists > 0)
        {
            await conn.ExecuteAsync(
                "UPDATE app_settings SET Value = @Value WHERE `Key` = @Key",
                new { Key = key, Value = value });
        }
        else
        {
            await conn.ExecuteAsync(
                "INSERT INTO app_settings (`Key`, Value, Category) VALUES (@Key, @Value, @Category)",
                new { Key = key, Value = value, Category = category });
        }
    }

    public async Task<Dictionary<string, string>> GetAllAsDictionaryAsync()
    {
        using var conn = await _db.CreateConnectionAsync();
        var settings = await conn.QueryAsync<AppSetting>("SELECT * FROM app_settings");
        return settings.ToDictionary(s => s.Key, s => s.Value);
    }
}
