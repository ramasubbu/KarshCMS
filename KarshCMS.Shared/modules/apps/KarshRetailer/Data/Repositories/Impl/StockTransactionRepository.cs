using Dapper;
using KarshRetailer.Shared.Models;

namespace KarshRetailer.Shared.Data.Repositories.Impl;

public class StockTransactionRepository : IStockTransactionRepository
{
    private readonly IDbConnectionFactory _db;

    public StockTransactionRepository(IDbConnectionFactory db) => _db = db;

    public async Task<IEnumerable<StockTransaction>> GetAllAsync(int? productId = null, string? transactionType = null,
        DateTime? fromDate = null, DateTime? toDate = null)
    {
        using var conn = await _db.CreateConnectionAsync();
        var sql = @"SELECT st.*, p.Name AS ProductName
                    FROM stock_transactions st
                    LEFT JOIN products p ON st.ProductId = p.Id
                    WHERE 1=1";
        var parameters = new DynamicParameters();

        if (productId.HasValue)
        {
            sql += " AND st.ProductId = @ProductId";
            parameters.Add("ProductId", productId.Value);
        }
        if (!string.IsNullOrWhiteSpace(transactionType))
        {
            sql += " AND st.TransactionType = @TransactionType";
            parameters.Add("TransactionType", transactionType);
        }
        if (fromDate.HasValue)
        {
            sql += " AND st.CreatedAt >= @FromDate";
            parameters.Add("FromDate", fromDate.Value.Date);
        }
        if (toDate.HasValue)
        {
            sql += " AND st.CreatedAt < @ToDate";
            parameters.Add("ToDate", toDate.Value.Date.AddDays(1));
        }

        sql += " ORDER BY st.CreatedAt DESC";
        return await conn.QueryAsync<StockTransaction>(sql, parameters);
    }

    public async Task<int> CreateAsync(StockTransaction transaction)
    {
        using var conn = await _db.CreateConnectionAsync();
        return await conn.ExecuteScalarAsync<int>(
            @"INSERT INTO stock_transactions (ProductId, TransactionType, Quantity, Reference, Notes)
              VALUES (@ProductId, @TransactionType, @Quantity, @Reference, @Notes);
              SELECT LAST_INSERT_ID();",
            transaction);
    }
}
