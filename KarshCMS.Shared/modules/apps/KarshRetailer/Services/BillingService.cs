using KarshRetailer.Shared.Data.Repositories;
using KarshRetailer.Shared.Models;

namespace KarshRetailer.Shared.Services;

public interface IBillingService
{
    Task<Bill> CreateBillAsync(Bill bill);
    Task<IEnumerable<Bill>> GetBillsAsync(DateTime? fromDate = null, DateTime? toDate = null,
        int? customerId = null, string? paymentStatus = null, string? paymentMethod = null, string? searchTerm = null);
    Task<Bill?> GetBillByIdAsync(int id);
    Task<Bill?> GetBillByNumberAsync(string billNumber);
    Task<string> GenerateBillNumberAsync();
    Task<IEnumerable<Bill>> GetBillsByCustomerAsync(int customerId);
    Task DeleteBillAsync(int id);
    Task CollectPendingPaymentAsync(int billId, decimal amountPaidNow, string paymentMethod, string? notes = null);
    Task<IEnumerable<CustomerPayment>> GetPaymentsByBillAsync(int billId);
}

public class BillingService : IBillingService
{
    private readonly IBillRepository _billRepo;
    private readonly IProductRepository _productRepo;
    private readonly IStockTransactionRepository _stockRepo;
    private readonly ICustomerRepository _customerRepo;
    private readonly ICustomerPaymentRepository _paymentRepo;
    private readonly IAppSettingRepository _settingsRepo;

    public BillingService(IBillRepository billRepo, IProductRepository productRepo,
        IStockTransactionRepository stockRepo, ICustomerRepository customerRepo,
        ICustomerPaymentRepository paymentRepo,
        IAppSettingRepository settingsRepo)
    {
        _billRepo = billRepo;
        _productRepo = productRepo;
        _stockRepo = stockRepo;
        _customerRepo = customerRepo;
        _paymentRepo = paymentRepo;
        _settingsRepo = settingsRepo;
    }

    public async Task<Bill> CreateBillAsync(Bill bill)
    {
        // Generate bill number
        var prefix = await _settingsRepo.GetValueAsync("BillPrefix") ?? "KR";
        var lengthStr = await _settingsRepo.GetValueAsync("BillNumberLength") ?? "6";
        int.TryParse(lengthStr, out int length);
        if (length < 4) length = 6;

        bill.BillNumber = await _billRepo.GetNextBillNumberAsync(prefix, length);

        // Set payment status
        if (bill.PaymentMethod == PaymentMethods.Borrow || bill.PaidAmount <= 0)
        {
            bill.PaymentStatus = PaymentStatuses.Borrow;
            bill.PaidAmount = 0;
        }
        else if (bill.PaidAmount < bill.TotalAmount && bill.PaidAmount > 0)
        {
            bill.PaymentStatus = PaymentStatuses.Partial;
        }
        else
        {
            bill.PaymentStatus = PaymentStatuses.Paid;
            if (bill.PaidAmount < bill.TotalAmount)
            {
                bill.PaidAmount = bill.TotalAmount;
            }
        }

        // Create the bill
        var billId = await _billRepo.CreateAsync(bill);
        bill.Id = billId;

        // Deduct stock for each item
        foreach (var item in bill.Items)
        {
            await _productRepo.UpdateStockAsync(item.ProductId, -(int)item.Quantity);
            await _stockRepo.CreateAsync(new StockTransaction
            {
                ProductId = item.ProductId,
                TransactionType = StockTransactionTypes.Out,
                Quantity = (int)item.Quantity,
                Reference = $"Bill #{bill.BillNumber}",
                Notes = $"Sold via bill {bill.BillNumber}"
            });
        }

        // Update customer borrow totals and payment history if applicable
        if (bill.CustomerId.HasValue)
        {
            var customerId = bill.CustomerId.Value;

            var (borrowedDelta, paidDelta) = GetBorrowLedgerDeltas(bill.TotalAmount, bill.PaidAmount);
            await _customerRepo.UpdateBorrowTotalsAsync(customerId, borrowedDelta, paidDelta);

            if (bill.PaidAmount > 0)
            {
                await _paymentRepo.CreateAsync(new CustomerPayment
                {
                    CustomerId = customerId,
                    BillId = billId,
                    Amount = bill.PaidAmount,
                    PaymentDate = bill.BillDate,
                    PaymentMethod = bill.PaymentMethod,
                    Notes = $"Initial payment for Bill #{bill.BillNumber}"
                });
            }
        }

        return bill;
    }

    public Task<IEnumerable<Bill>> GetBillsAsync(DateTime? fromDate = null, DateTime? toDate = null,
        int? customerId = null, string? paymentStatus = null, string? paymentMethod = null, string? searchTerm = null)
        => _billRepo.GetAllAsync(fromDate, toDate, customerId, paymentStatus, paymentMethod, searchTerm);

    public Task<Bill?> GetBillByIdAsync(int id) => _billRepo.GetByIdAsync(id);
    public Task<Bill?> GetBillByNumberAsync(string billNumber) => _billRepo.GetByBillNumberAsync(billNumber);

    public async Task<string> GenerateBillNumberAsync()
    {
        var prefix = await _settingsRepo.GetValueAsync("BillPrefix") ?? "KR";
        var lengthStr = await _settingsRepo.GetValueAsync("BillNumberLength") ?? "6";
        int.TryParse(lengthStr, out int length);
        if (length < 4) length = 6;
        return await _billRepo.GetNextBillNumberAsync(prefix, length);
    }

    public Task<IEnumerable<Bill>> GetBillsByCustomerAsync(int customerId) => _billRepo.GetBillsByCustomerAsync(customerId);

    public async Task DeleteBillAsync(int id)
    {
        var bill = await _billRepo.GetByIdAsync(id);
        if (bill == null) return;

        // 1. Restore product stock for all bill items
        foreach (var item in bill.Items)
        {
            await _productRepo.UpdateStockAsync(item.ProductId, (int)item.Quantity);
            await _stockRepo.CreateAsync(new StockTransaction
            {
                ProductId = item.ProductId,
                TransactionType = StockTransactionTypes.In,
                Quantity = (int)item.Quantity,
                Reference = $"Cancelled #{bill.BillNumber}",
                Notes = $"Stock restored from deleted bill {bill.BillNumber}"
            });
        }

        // 2. Reverse customer totals if applicable
        if (bill.CustomerId.HasValue)
        {
            var (borrowedDelta, paidDelta) = GetBorrowLedgerDeltas(bill.TotalAmount, bill.PaidAmount);
            await _customerRepo.UpdateBorrowTotalsAsync(bill.CustomerId.Value, -borrowedDelta, -paidDelta);
        }

        // 3. Delete bill from database
        await _billRepo.DeleteAsync(id);
    }

    public async Task CollectPendingPaymentAsync(int billId, decimal amountPaidNow, string paymentMethod, string? notes = null)
    {
        if (amountPaidNow <= 0) return;

        var bill = await _billRepo.GetByIdAsync(billId);
        if (bill == null) return;

        var newTotalPaid = bill.PaidAmount + amountPaidNow;
        if (newTotalPaid > bill.TotalAmount) newTotalPaid = bill.TotalAmount;

        var collectedAmount = newTotalPaid - bill.PaidAmount;
        if (collectedAmount <= 0) return;

        var newStatus = newTotalPaid >= bill.TotalAmount
            ? PaymentStatuses.Paid
            : PaymentStatuses.Partial;

        await _billRepo.UpdatePaymentAsync(billId, newTotalPaid, newStatus);

        if (bill.CustomerId.HasValue)
        {
            var customerId = bill.CustomerId.Value;
            await _paymentRepo.CreateAsync(new CustomerPayment
            {
                CustomerId = customerId,
                BillId = billId,
                Amount = collectedAmount,
                PaymentDate = DateTime.Now,
                PaymentMethod = paymentMethod,
                Notes = string.IsNullOrWhiteSpace(notes) ? $"Collected pending payment for Bill #{bill.BillNumber}" : notes
            });

            await _customerRepo.UpdateBorrowTotalsAsync(customerId, 0, collectedAmount);
        }
    }

    private static (decimal borrowedDelta, decimal paidDelta) GetBorrowLedgerDeltas(decimal totalAmount, decimal paidAmount)
    {
        var netOutstanding = totalAmount - paidAmount;
        if (netOutstanding > 0)
        {
            return (netOutstanding, 0);
        }

        if (netOutstanding < 0)
        {
            return (0, Math.Abs(netOutstanding));
        }

        return (0, 0);
    }

    public Task<IEnumerable<CustomerPayment>> GetPaymentsByBillAsync(int billId)
        => _paymentRepo.GetByBillAsync(billId);
}
