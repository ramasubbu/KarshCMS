using KarshRetailer.Shared.Models;

namespace KarshRetailer.Shared.Data.Repositories;

public interface ICustomerRepository
{
    Task<IEnumerable<Customer>> GetAllAsync(string? searchTerm = null);
    Task<Customer?> GetByIdAsync(int id);
    Task<int> CreateAsync(Customer customer);
    Task UpdateAsync(Customer customer);
    Task DeleteAsync(int id);
    Task UpdateBorrowTotalsAsync(int customerId, decimal borrowedAmount, decimal paidAmount);
    Task<IEnumerable<Customer>> GetCustomersWithPendingAsync();
}
