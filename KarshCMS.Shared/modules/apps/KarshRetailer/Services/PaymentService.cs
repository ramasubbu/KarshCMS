using KarshRetailer.Shared.Data.Repositories;
using KarshRetailer.Shared.Models;

namespace KarshRetailer.Shared.Services;

public interface IPaymentService
{
    Task<CustomerPayment> RecordPaymentAsync(CustomerPayment payment);
    Task<IEnumerable<CustomerPayment>> GetPaymentsAsync(DateTime? fromDate = null, DateTime? toDate = null,
        int? customerId = null, string? paymentMethod = null);
    Task<IEnumerable<CustomerPayment>> GetPaymentsByCustomerAsync(int customerId);
    Task<decimal> GetTotalPaidByCustomerAsync(int customerId);
}

public class PaymentService : IPaymentService
{
    private readonly ICustomerPaymentRepository _paymentRepo;
    private readonly ICustomerRepository _customerRepo;
    private readonly IBillRepository _billRepo;

    public PaymentService(ICustomerPaymentRepository paymentRepo, ICustomerRepository customerRepo, IBillRepository billRepo)
    {
        _paymentRepo = paymentRepo;
        _customerRepo = customerRepo;
        _billRepo = billRepo;
    }

    public async Task<CustomerPayment> RecordPaymentAsync(CustomerPayment payment)
    {
        var paymentId = await _paymentRepo.CreateAsync(payment);
        payment.Id = paymentId;

        // Update customer totals
        await _customerRepo.UpdateBorrowTotalsAsync(payment.CustomerId, 0, payment.Amount);

        // Update bill payment status if bill is specified
        if (payment.BillId.HasValue)
        {
            var bill = await _billRepo.GetByIdAsync(payment.BillId.Value);
            if (bill != null)
            {
                var newPaidAmount = bill.PaidAmount + payment.Amount;
                var newStatus = newPaidAmount >= bill.TotalAmount ? PaymentStatuses.Paid : PaymentStatuses.Partial;
                await _billRepo.UpdatePaymentAsync(bill.Id, newPaidAmount, newStatus);
            }
        }

        return payment;
    }

    public Task<IEnumerable<CustomerPayment>> GetPaymentsAsync(DateTime? fromDate = null, DateTime? toDate = null,
        int? customerId = null, string? paymentMethod = null)
        => _paymentRepo.GetAllAsync(fromDate, toDate, customerId, paymentMethod);

    public Task<IEnumerable<CustomerPayment>> GetPaymentsByCustomerAsync(int customerId)
        => _paymentRepo.GetByCustomerAsync(customerId);

    public Task<decimal> GetTotalPaidByCustomerAsync(int customerId)
        => _paymentRepo.GetTotalPaidByCustomerAsync(customerId);
}
