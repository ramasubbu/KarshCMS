using Dapper;
using KarshRetailer.Shared.Models;

namespace KarshRetailer.Shared.Data.Repositories.Impl;

public class BillRepository : IBillRepository
{
    private readonly IDbConnectionFactory _db;

    public BillRepository(IDbConnectionFactory db) => _db = db;

    public async Task<IEnumerable<Bill>> GetAllAsync(DateTime? fromDate = null, DateTime? toDate = null,
        int? customerId = null, string? paymentStatus = null, string? paymentMethod = null,
        string? searchTerm = null)
    {
        using var conn = await _db.CreateConnectionAsync();
        var sql = @"SELECT b.*, c.Name AS CustomerName, c.Phone AS CustomerPhone
                    FROM bills b
                    LEFT JOIN customers c ON b.CustomerId = c.Id
                    WHERE 1=1";
        var parameters = new DynamicParameters();

        if (fromDate.HasValue)
        {
            sql += " AND b.BillDate >= @FromDate";
            parameters.Add("FromDate", fromDate.Value.Date);
        }
        if (toDate.HasValue)
        {
            sql += " AND b.BillDate < @ToDate";
            parameters.Add("ToDate", toDate.Value.Date.AddDays(1));
        }
        if (customerId.HasValue)
        {
            sql += " AND b.CustomerId = @CustomerId";
            parameters.Add("CustomerId", customerId.Value);
        }
        if (!string.IsNullOrWhiteSpace(paymentStatus))
        {
            sql += " AND b.PaymentStatus = @PaymentStatus";
            parameters.Add("PaymentStatus", paymentStatus);
        }
        if (!string.IsNullOrWhiteSpace(paymentMethod))
        {
            sql += " AND b.PaymentMethod = @PaymentMethod";
            parameters.Add("PaymentMethod", paymentMethod);
        }
        if (!string.IsNullOrWhiteSpace(searchTerm))
        {
            sql += " AND (b.BillNumber LIKE @Search OR c.Name LIKE @Search)";
            parameters.Add("Search", $"%{searchTerm}%");
        }

        sql += " ORDER BY b.BillDate DESC, b.Id DESC";
        return await conn.QueryAsync<Bill>(sql, parameters);
    }

    public async Task<Bill?> GetByIdAsync(int id)
    {
        using var conn = await _db.CreateConnectionAsync();
        var bill = await conn.QueryFirstOrDefaultAsync<Bill>(
            @"SELECT b.*, c.Name AS CustomerName, c.Phone AS CustomerPhone
              FROM bills b
              LEFT JOIN customers c ON b.CustomerId = c.Id
              WHERE b.Id = @Id", new { Id = id });

        if (bill != null)
        {
            var items = await conn.QueryAsync<BillItem>(
                "SELECT * FROM bill_items WHERE BillId = @BillId", new { BillId = id });
            bill.Items = items.ToList();
        }

        return bill;
    }

    public async Task<Bill?> GetByBillNumberAsync(string billNumber)
    {
        using var conn = await _db.CreateConnectionAsync();
        var bill = await conn.QueryFirstOrDefaultAsync<Bill>(
            @"SELECT b.*, c.Name AS CustomerName, c.Phone AS CustomerPhone
              FROM bills b
              LEFT JOIN customers c ON b.CustomerId = c.Id
              WHERE b.BillNumber = @BillNumber", new { BillNumber = billNumber });

        if (bill != null)
        {
            var items = await conn.QueryAsync<BillItem>(
                "SELECT * FROM bill_items WHERE BillId = @BillId", new { BillId = bill.Id });
            bill.Items = items.ToList();
        }

        return bill;
    }

    public async Task<int> CreateAsync(Bill bill)
    {
        using var conn = await _db.CreateConnectionAsync();
        using var transaction = conn.BeginTransaction();

        try
        {
            var billId = await conn.ExecuteScalarAsync<int>(
                @"INSERT INTO bills (BillNumber, CustomerId, BillDate, SubTotal, TaxAmount, DiscountAmount, TotalAmount, PaidAmount, PaymentMethod, PaymentStatus, Notes)
                  VALUES (@BillNumber, @CustomerId, @BillDate, @SubTotal, @TaxAmount, @DiscountAmount, @TotalAmount, @PaidAmount, @PaymentMethod, @PaymentStatus, @Notes);
                  SELECT LAST_INSERT_ID();",
                bill, transaction);

            foreach (var item in bill.Items)
            {
                item.BillId = billId;
                await conn.ExecuteAsync(
                    @"INSERT INTO bill_items (BillId, ProductId, ProductName, Quantity, UnitPrice, TaxPercent, TaxAmount, DiscountPercent, TotalAmount)
                      VALUES (@BillId, @ProductId, @ProductName, @Quantity, @UnitPrice, @TaxPercent, @TaxAmount, @DiscountPercent, @TotalAmount)",
                    item, transaction);
            }

            transaction.Commit();
            return billId;
        }
        catch
        {
            transaction.Rollback();
            throw;
        }
    }

    public async Task UpdatePaymentAsync(int billId, decimal paidAmount, string paymentStatus)
    {
        using var conn = await _db.CreateConnectionAsync();
        await conn.ExecuteAsync(
            "UPDATE bills SET PaidAmount = @PaidAmount, PaymentStatus = @PaymentStatus WHERE Id = @BillId",
            new { BillId = billId, PaidAmount = paidAmount, PaymentStatus = paymentStatus });
    }

    public async Task<string> GetNextBillNumberAsync(string prefix, int length)
    {
        using var conn = await _db.CreateConnectionAsync();
        var lastNumber = await conn.ExecuteScalarAsync<string>(
            "SELECT BillNumber FROM bills ORDER BY Id DESC LIMIT 1");

        int nextNum = 1;
        if (!string.IsNullOrEmpty(lastNumber) && lastNumber.StartsWith(prefix))
        {
            var numPart = lastNumber[prefix.Length..];
            if (int.TryParse(numPart, out int parsed))
                nextNum = parsed + 1;
        }

        return $"{prefix}{nextNum.ToString().PadLeft(length, '0')}";
    }

    public async Task<IEnumerable<Bill>> GetBillsByCustomerAsync(int customerId)
    {
        using var conn = await _db.CreateConnectionAsync();
        return await conn.QueryAsync<Bill>(
            @"SELECT b.*, c.Name AS CustomerName, c.Phone AS CustomerPhone
              FROM bills b
              LEFT JOIN customers c ON b.CustomerId = c.Id
              WHERE b.CustomerId = @CustomerId
              ORDER BY b.BillDate DESC",
            new { CustomerId = customerId });
    }

    public async Task<int> GetTodayBillCountAsync()
    {
        using var conn = await _db.CreateConnectionAsync();
        return await conn.ExecuteScalarAsync<int>(
            "SELECT COUNT(*) FROM bills WHERE DATE(BillDate) = CURDATE()");
    }

    public async Task DeleteAsync(int billId)
    {
        using var conn = await _db.CreateConnectionAsync();
        using var transaction = conn.BeginTransaction();
        try
        {
            await conn.ExecuteAsync("DELETE FROM customer_payments WHERE BillId = @BillId", new { BillId = billId }, transaction);
            await conn.ExecuteAsync("DELETE FROM bill_items WHERE BillId = @BillId", new { BillId = billId }, transaction);
            await conn.ExecuteAsync("DELETE FROM bills WHERE Id = @BillId", new { BillId = billId }, transaction);
            transaction.Commit();
        }
        catch
        {
            transaction.Rollback();
            throw;
        }
    }
}
