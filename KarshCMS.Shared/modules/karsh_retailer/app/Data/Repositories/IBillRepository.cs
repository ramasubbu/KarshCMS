using KarshRetailer.Shared.Models;

namespace KarshRetailer.Shared.Data.Repositories;

public interface IBillRepository
{
    Task<IEnumerable<Bill>> GetAllAsync(DateTime? fromDate = null, DateTime? toDate = null,
        int? customerId = null, string? paymentStatus = null, string? paymentMethod = null,
        string? searchTerm = null);
    Task<Bill?> GetByIdAsync(int id);
    Task<Bill?> GetByBillNumberAsync(string billNumber);
    Task<int> CreateAsync(Bill bill);
    Task UpdatePaymentAsync(int billId, decimal paidAmount, string paymentStatus);
    Task<string> GetNextBillNumberAsync(string prefix, int length);
    Task<IEnumerable<Bill>> GetBillsByCustomerAsync(int customerId);
    Task<int> GetTodayBillCountAsync();
    Task DeleteAsync(int billId);
}
