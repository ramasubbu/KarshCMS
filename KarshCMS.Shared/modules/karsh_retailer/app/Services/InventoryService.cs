using KarshRetailer.Shared.Data.Repositories;
using KarshRetailer.Shared.Models;

namespace KarshRetailer.Shared.Services;

public interface IInventoryService
{
    Task AddStockAsync(int productId, int quantity, string? reference = null, string? notes = null);
    Task RemoveStockAsync(int productId, int quantity, string? reference = null, string? notes = null);
    Task AdjustStockAsync(int productId, int newQuantity, string? notes = null);
    Task<IEnumerable<StockTransaction>> GetHistoryAsync(int? productId = null, string? transactionType = null,
        DateTime? fromDate = null, DateTime? toDate = null);
}

public class InventoryService : IInventoryService
{
    private readonly IStockTransactionRepository _stockRepo;
    private readonly IProductRepository _productRepo;

    public InventoryService(IStockTransactionRepository stockRepo, IProductRepository productRepo)
    {
        _stockRepo = stockRepo;
        _productRepo = productRepo;
    }

    public async Task AddStockAsync(int productId, int quantity, string? reference = null, string? notes = null)
    {
        await _stockRepo.CreateAsync(new StockTransaction
        {
            ProductId = productId,
            TransactionType = StockTransactionTypes.In,
            Quantity = quantity,
            Reference = reference,
            Notes = notes
        });
        await _productRepo.UpdateStockAsync(productId, quantity);
    }

    public async Task RemoveStockAsync(int productId, int quantity, string? reference = null, string? notes = null)
    {
        await _stockRepo.CreateAsync(new StockTransaction
        {
            ProductId = productId,
            TransactionType = StockTransactionTypes.Out,
            Quantity = quantity,
            Reference = reference,
            Notes = notes
        });
        await _productRepo.UpdateStockAsync(productId, -quantity);
    }

    public async Task AdjustStockAsync(int productId, int newQuantity, string? notes = null)
    {
        var product = await _productRepo.GetByIdAsync(productId);
        if (product == null) return;

        int diff = newQuantity - product.CurrentStock;
        await _stockRepo.CreateAsync(new StockTransaction
        {
            ProductId = productId,
            TransactionType = StockTransactionTypes.Adjustment,
            Quantity = Math.Abs(diff),
            Reference = diff >= 0 ? "Stock Increase" : "Stock Decrease",
            Notes = notes ?? $"Adjusted from {product.CurrentStock} to {newQuantity}"
        });
        await _productRepo.UpdateStockAsync(productId, diff);
    }

    public Task<IEnumerable<StockTransaction>> GetHistoryAsync(int? productId = null, string? transactionType = null,
        DateTime? fromDate = null, DateTime? toDate = null)
        => _stockRepo.GetAllAsync(productId, transactionType, fromDate, toDate);
}
