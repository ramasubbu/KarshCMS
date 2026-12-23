using Dapper;
using KarshRetailer.Shared.Models;

namespace KarshRetailer.Shared.Data.Repositories.Impl;

public class CustomerPaymentRepository : ICustomerPaymentRepository
{
    private readonly IDbConnectionFactory _db;

    public CustomerPaymentRepository(IDbConnectionFactory db) => _db = db;

    public async Task<IEnumerable<CustomerPayment>> GetAllAsync(DateTime? fromDate = null, DateTime? toDate = null,
        int? customerId = null, string? paymentMethod = null)
    {
        using var conn = await _db.CreateConnectionAsync();
        var sql = @"SELECT cp.*, c.Name AS CustomerName, b.BillNumber
                    FROM customer_payments cp
                    LEFT JOIN customers c ON cp.CustomerId = c.Id
                    LEFT JOIN bills b ON cp.BillId = b.Id
                    WHERE 1=1";
        var parameters = new DynamicParameters();

        if (fromDate.HasValue)
        {
            sql += " AND cp.PaymentDate >= @FromDate";
            parameters.Add("FromDate", fromDate.Value.Date);
        }
        if (toDate.HasValue)
        {
            sql += " AND cp.PaymentDate < @ToDate";
            parameters.Add("ToDate", toDate.Value.Date.AddDays(1));
        }
        if (customerId.HasValue)
        {
            sql += " AND cp.CustomerId = @CustomerId";
            parameters.Add("CustomerId", customerId.Value);
        }
        if (!string.IsNullOrWhiteSpace(paymentMethod))
        {
            sql += " AND cp.PaymentMethod = @PaymentMethod";
            parameters.Add("PaymentMethod", paymentMethod);
        }

        sql += " ORDER BY cp.PaymentDate DESC";
        return await conn.QueryAsync<CustomerPayment>(sql, parameters);
    }

    public async Task<IEnumerable<CustomerPayment>> GetByCustomerAsync(int customerId)
    {
        using var conn = await _db.CreateConnectionAsync();
        return await conn.QueryAsync<CustomerPayment>(
            @"SELECT cp.*, c.Name AS CustomerName, b.BillNumber
              FROM customer_payments cp
              LEFT JOIN customers c ON cp.CustomerId = c.Id
              LEFT JOIN bills b ON cp.BillId = b.Id
              WHERE cp.CustomerId = @CustomerId
              ORDER BY cp.PaymentDate DESC",
            new { CustomerId = customerId });
    }

    public async Task<IEnumerable<CustomerPayment>> GetByBillAsync(int billId)
    {
        using var conn = await _db.CreateConnectionAsync();
        return await conn.QueryAsync<CustomerPayment>(
            @"SELECT cp.*, c.Name AS CustomerName, b.BillNumber
              FROM customer_payments cp
              LEFT JOIN customers c ON cp.CustomerId = c.Id
              LEFT JOIN bills b ON cp.BillId = b.Id
              WHERE cp.BillId = @BillId
              ORDER BY cp.PaymentDate DESC",
            new { BillId = billId });
    }

    public async Task<int> CreateAsync(CustomerPayment payment)
    {
        using var conn = await _db.CreateConnectionAsync();
        return await conn.ExecuteScalarAsync<int>(
            @"INSERT INTO customer_payments (CustomerId, BillId, Amount, PaymentDate, PaymentMethod, Notes)
              VALUES (@CustomerId, @BillId, @Amount, @PaymentDate, @PaymentMethod, @Notes);
              SELECT LAST_INSERT_ID();",
            payment);
    }

    public async Task<decimal> GetTotalPaidByCustomerAsync(int customerId)
    {
        using var conn = await _db.CreateConnectionAsync();
        return await conn.ExecuteScalarAsync<decimal>(
            "SELECT COALESCE(SUM(Amount), 0) FROM customer_payments WHERE CustomerId = @CustomerId",
            new { CustomerId = customerId });
    }
}
