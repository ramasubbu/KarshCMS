using Dapper;
using KarshRetailer.Shared.Models;

namespace KarshRetailer.Shared.Data.Repositories.Impl;

public class CategoryRepository : ICategoryRepository
{
    private readonly IDbConnectionFactory _db;

    public CategoryRepository(IDbConnectionFactory db) => _db = db;

    public async Task<IEnumerable<Category>> GetAllAsync()
    {
        using var conn = await _db.CreateConnectionAsync();
        return await conn.QueryAsync<Category>("SELECT * FROM categories ORDER BY Name");
    }

    public async Task<Category?> GetByIdAsync(int id)
    {
        using var conn = await _db.CreateConnectionAsync();
        return await conn.QueryFirstOrDefaultAsync<Category>("SELECT * FROM categories WHERE Id = @Id", new { Id = id });
    }

    public async Task<int> CreateAsync(Category category)
    {
        using var conn = await _db.CreateConnectionAsync();
        var id = await conn.ExecuteScalarAsync<int>(
            "INSERT INTO categories (Name, Description) VALUES (@Name, @Description); SELECT LAST_INSERT_ID();",
            category);
        return id;
    }

    public async Task UpdateAsync(Category category)
    {
        using var conn = await _db.CreateConnectionAsync();
        await conn.ExecuteAsync(
            "UPDATE categories SET Name = @Name, Description = @Description WHERE Id = @Id",
            category);
    }

    public async Task DeleteAsync(int id)
    {
        using var conn = await _db.CreateConnectionAsync();
        await conn.ExecuteAsync("DELETE FROM categories WHERE Id = @Id", new { Id = id });
    }

    public async Task<IEnumerable<Category>> SearchAsync(string searchTerm)
    {
        using var conn = await _db.CreateConnectionAsync();
        return await conn.QueryAsync<Category>(
            "SELECT * FROM categories WHERE Name LIKE @Search ORDER BY Name",
            new { Search = $"%{searchTerm}%" });
    }
}
