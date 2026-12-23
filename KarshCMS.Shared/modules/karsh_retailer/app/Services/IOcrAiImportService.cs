using KarshRetailer.Shared.Models;

namespace KarshRetailer.Shared.Services;

public class ParsedProductDto
{
    public string Name { get; set; } = string.Empty;
    public string CategoryName { get; set; } = "General";
    public string? SKU { get; set; }
    public decimal CostPrice { get; set; }
    public decimal SellingPrice { get; set; }
    public string Unit { get; set; } = "pcs";
    public int Quantity { get; set; } = 1;
    public decimal TaxPercent { get; set; } = 0;
    public string? ImageBase64 { get; set; }
    public string? Description { get; set; }
    public bool Selected { get; set; } = true;
}

public interface IOcrAiImportService
{
    Task<List<ParsedProductDto>> ParseInvoiceOrLabelTextAsync(string rawText, string? imageBase64 = null);
    Task<int> ImportParsedProductsAsync(List<ParsedProductDto> products);
}
