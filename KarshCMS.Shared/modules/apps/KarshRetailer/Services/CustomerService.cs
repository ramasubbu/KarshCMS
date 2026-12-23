using KarshRetailer.Shared.Data.Repositories;
using KarshRetailer.Shared.Models;

namespace KarshRetailer.Shared.Services;

public interface ICustomerService
{
    Task<IEnumerable<Customer>> GetAllAsync(string? searchTerm = null);
    Task<Customer?> GetByIdAsync(int id);
    Task<int> CreateAsync(Customer customer);
    Task UpdateAsync(Customer customer);
    Task DeleteAsync(int id);
    Task<IEnumerable<Customer>> GetCustomersWithPendingAsync();
    Task UpdateBorrowTotalsAsync(int customerId, decimal borrowedAmount, decimal paidAmount);
}

public class CustomerService : ICustomerService
{
    private readonly ICustomerRepository _repo;
    public CustomerService(ICustomerRepository repo) => _repo = repo;

    public Task<IEnumerable<Customer>> GetAllAsync(string? searchTerm = null) => _repo.GetAllAsync(searchTerm);
    public Task<Customer?> GetByIdAsync(int id) => _repo.GetByIdAsync(id);
    public Task<int> CreateAsync(Customer customer) => _repo.CreateAsync(customer);
    public Task UpdateAsync(Customer customer) => _repo.UpdateAsync(customer);
    public Task DeleteAsync(int id) => _repo.DeleteAsync(id);
    public Task<IEnumerable<Customer>> GetCustomersWithPendingAsync() => _repo.GetCustomersWithPendingAsync();
    public Task UpdateBorrowTotalsAsync(int customerId, decimal borrowedAmount, decimal paidAmount) => _repo.UpdateBorrowTotalsAsync(customerId, borrowedAmount, paidAmount);
}
