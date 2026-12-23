using KarshRetailer.Shared.Models;

namespace KarshRetailer.Shared.Data.Repositories;

public interface ICustomerPaymentRepository
{
    Task<IEnumerable<CustomerPayment>> GetAllAsync(DateTime? fromDate = null, DateTime? toDate = null,
        int? customerId = null, string? paymentMethod = null);
    Task<IEnumerable<CustomerPayment>> GetByCustomerAsync(int customerId);
    Task<IEnumerable<CustomerPayment>> GetByBillAsync(int billId);
    Task<int> CreateAsync(CustomerPayment payment);
    Task<decimal> GetTotalPaidByCustomerAsync(int customerId);
}
