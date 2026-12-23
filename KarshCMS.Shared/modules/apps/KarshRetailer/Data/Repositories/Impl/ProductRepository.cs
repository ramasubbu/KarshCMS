using Dapper;
using KarshRetailer.Shared.Models;

namespace KarshRetailer.Shared.Data.Repositories.Impl;

public class ProductRepository : IProductRepository
{
    private readonly IDbConnectionFactory _db;

    public ProductRepository(IDbConnectionFactory db) => _db = db;

    public async Task<IEnumerable<Product>> GetAllAsync(int? categoryId = null, bool? isActive = null, string? searchTerm = null)
    {
        using var conn = await _db.CreateConnectionAsync();
        var sql = @"SELECT p.*, c.Name AS CategoryName
                    FROM products p
                    LEFT JOIN categories c ON p.CategoryId = c.Id
                    WHERE 1=1";
        var parameters = new DynamicParameters();

        if (categoryId.HasValue)
        {
            sql += " AND p.CategoryId = @CategoryId";
            parameters.Add("CategoryId", categoryId.Value);
        }
        if (isActive.HasValue)
        {
            sql += " AND p.IsActive = @IsActive";
            parameters.Add("IsActive", isActive.Value);
        }
        if (!string.IsNullOrWhiteSpace(searchTerm))
        {
            sql += " AND (p.Name LIKE @Search OR p.SKU LIKE @Search)";
            parameters.Add("Search", $"%{searchTerm}%");
        }

        sql += " ORDER BY p.Name";
        return await conn.QueryAsync<Product>(sql, parameters);
    }

    public async Task<Product?> GetByIdAsync(int id)
    {
        using var conn = await _db.CreateConnectionAsync();
        return await conn.QueryFirstOrDefaultAsync<Product>(
            @"SELECT p.*, c.Name AS CategoryName
              FROM products p
              LEFT JOIN categories c ON p.CategoryId = c.Id
              WHERE p.Id = @Id", new { Id = id });
    }

    public async Task<int> CreateAsync(Product product)
    {
        using var conn = await _db.CreateConnectionAsync();
        return await conn.ExecuteScalarAsync<int>(
            @"INSERT INTO products (Name, CategoryId, SKU, Description, CostPrice, SellingPrice, Unit, PackageSize, TaxPercent, LowStockThreshold, ImageUrl, ImageBase64, IsActive, CurrentStock)
              VALUES (@Name, @CategoryId, @SKU, @Description, @CostPrice, @SellingPrice, @Unit, @PackageSize, @TaxPercent, @LowStockThreshold, @ImageUrl, @ImageBase64, @IsActive, @CurrentStock);
              SELECT LAST_INSERT_ID();",
            product);
    }

    public async Task UpdateAsync(Product product)
    {
        using var conn = await _db.CreateConnectionAsync();
        await conn.ExecuteAsync(
            @"UPDATE products SET
                Name = @Name, CategoryId = @CategoryId, SKU = @SKU, Description = @Description,
                CostPrice = @CostPrice, SellingPrice = @SellingPrice, Unit = @Unit, PackageSize = @PackageSize,
                TaxPercent = @TaxPercent, LowStockThreshold = @LowStockThreshold,
                ImageUrl = @ImageUrl, ImageBase64 = @ImageBase64, IsActive = @IsActive, UpdatedAt = NOW()
              WHERE Id = @Id",
            product);
    }

    public async Task DeleteAsync(int id)
    {
        using var conn = await _db.CreateConnectionAsync();
        await conn.ExecuteAsync("UPDATE products SET IsActive = 0 WHERE Id = @Id", new { Id = id });
    }

    public async Task UpdateStockAsync(int productId, int quantity)
    {
        using var conn = await _db.CreateConnectionAsync();
        await conn.ExecuteAsync(
            "UPDATE products SET CurrentStock = CurrentStock + @Quantity, UpdatedAt = NOW() WHERE Id = @ProductId",
            new { ProductId = productId, Quantity = quantity });
    }

    public async Task<IEnumerable<Product>> GetLowStockProductsAsync()
    {
        using var conn = await _db.CreateConnectionAsync();
        return await conn.QueryAsync<Product>(
            @"SELECT p.*, c.Name AS CategoryName
              FROM products p
              LEFT JOIN categories c ON p.CategoryId = c.Id
              WHERE p.IsActive = 1 AND p.CurrentStock <= p.LowStockThreshold
              ORDER BY p.CurrentStock ASC");
    }

    public async Task<int> GetTotalCountAsync()
    {
        using var conn = await _db.CreateConnectionAsync();
        return await conn.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM products WHERE IsActive = 1");
    }
}
