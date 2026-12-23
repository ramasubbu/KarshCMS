using Dapper;
using KarshRetailer.Shared.Models;

namespace KarshRetailer.Shared.Data.Repositories.Impl;

public class CustomerRepository : ICustomerRepository
{
    private readonly IDbConnectionFactory _db;

    public CustomerRepository(IDbConnectionFactory db) => _db = db;

    public async Task<IEnumerable<Customer>> GetAllAsync(string? searchTerm = null)
    {
        using var conn = await _db.CreateConnectionAsync();
        var sql = "SELECT * FROM customers WHERE 1=1";
        var parameters = new DynamicParameters();

        if (!string.IsNullOrWhiteSpace(searchTerm))
        {
            sql += " AND (Name LIKE @Search OR Phone LIKE @Search OR ReferenceName LIKE @Search)";
            parameters.Add("Search", $"%{searchTerm}%");
        }

        sql += " ORDER BY Name";
        return await conn.QueryAsync<Customer>(sql, parameters);
    }

    public async Task<Customer?> GetByIdAsync(int id)
    {
        using var conn = await _db.CreateConnectionAsync();
        return await conn.QueryFirstOrDefaultAsync<Customer>("SELECT * FROM customers WHERE Id = @Id", new { Id = id });
    }

    public async Task<int> CreateAsync(Customer customer)
    {
        using var conn = await _db.CreateConnectionAsync();
        return await conn.ExecuteScalarAsync<int>(
            @"INSERT INTO customers (Name, ReferenceName, Phone, Address)
              VALUES (@Name, @ReferenceName, @Phone, @Address);
              SELECT LAST_INSERT_ID();",
            customer);
    }

    public async Task UpdateAsync(Customer customer)
    {
        using var conn = await _db.CreateConnectionAsync();
        await conn.ExecuteAsync(
            @"UPDATE customers SET Name = @Name, ReferenceName = @ReferenceName,
              Phone = @Phone, Address = @Address, UpdatedAt = NOW()
              WHERE Id = @Id",
            customer);
    }

    public async Task DeleteAsync(int id)
    {
        using var conn = await _db.CreateConnectionAsync();
        await conn.ExecuteAsync("DELETE FROM customers WHERE Id = @Id", new { Id = id });
    }

    public async Task UpdateBorrowTotalsAsync(int customerId, decimal borrowedAmount, decimal paidAmount)
    {
        using var conn = await _db.CreateConnectionAsync();
        await conn.ExecuteAsync(
            @"UPDATE customers SET
              TotalBorrowed = TotalBorrowed + @BorrowedAmount,
              TotalPaid = TotalPaid + @PaidAmount,
              UpdatedAt = NOW()
              WHERE Id = @CustomerId",
            new { CustomerId = customerId, BorrowedAmount = borrowedAmount, PaidAmount = paidAmount });
    }

    public async Task<IEnumerable<Customer>> GetCustomersWithPendingAsync()
    {
        using var conn = await _db.CreateConnectionAsync();
        return await conn.QueryAsync<Customer>(
            "SELECT * FROM customers WHERE (TotalBorrowed - TotalPaid) > 0 ORDER BY (TotalBorrowed - TotalPaid) DESC");
    }
}
