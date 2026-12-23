using System.Text.RegularExpressions;
using KarshRetailer.Shared.Data.Repositories;
using KarshRetailer.Shared.Models;

namespace KarshRetailer.Shared.Services;

public class OcrAiImportService : IOcrAiImportService
{
    private readonly IProductRepository _productRepo;
    private readonly ICategoryRepository _categoryRepo;
    private readonly IInventoryService _inventoryService;

    // AI Retail Taxonomy Classifier Rules
    private static readonly Dictionary<string, string[]> CategoryKeywords = new(StringComparer.OrdinalIgnoreCase)
    {
        { "Beverages", new[] { "tea", "coffee", "juice", "soda", "coke", "pepsi", "water", "drink", "milk", "shake", "beverage", "syrup", "squash" } },
        { "Snacks & Foods", new[] { "biscuit", "chip", "cookie", "chocolate", "wafer", "snack", "noodle", "pasta", "maggie", "sauce", " नमकीन", "sweets", "cake" } },
        { "Grocery & Staples", new[] { "rice", "wheat", "flour", "sugar", "salt", "oil", "dal", "pulse", "spice", "grain", "atta", "basmati", "ghee", "masala" } },
        { "Personal Care", new[] { "soap", "shampoo", "cream", "lotion", "paste", "brush", "deodorant", "perfume", "wash", "beauty", "face", "hair" } },
        { "Household & Cleaning", new[] { "detergent", "cleaner", "tissue", "wiper", "mop", "disinfectant", "dish", "bleach", "phenyl", "spray" } },
        { "Electronics", new[] { "cable", "charger", "adapter", "battery", "usb", "phone", "headphone", "earphone", "mouse", "keyboard", "bulb", "led", "wire" } },
        { "Stationery", new[] { "pen", "pencil", "notebook", "paper", "stapler", "tape", "folder", "register", "ink", "file", "book" } },
        { "Apparel & Garments", new[] { "shirt", "pant", "t-shirt", "dress", "saree", "towel", "cloth", "sock", "jeans", "fabric" } }
    };

    public OcrAiImportService(IProductRepository productRepo, ICategoryRepository categoryRepo, IInventoryService inventoryService)
    {
        _productRepo = productRepo;
        _categoryRepo = categoryRepo;
        _inventoryService = inventoryService;
    }

    public async Task<List<ParsedProductDto>> ParseInvoiceOrLabelTextAsync(string rawText, string? imageBase64 = null)
    {
        var results = new List<ParsedProductDto>();
        if (string.IsNullOrWhiteSpace(rawText)) return results;

        var lines = rawText.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries)
                           .Select(l => l.Trim())
                           .Where(l => l.Length > 2)
                           .ToList();

        // Pass 1: Tabular Invoice Line Extractor
        results.AddRange(ParseTabularLines(lines));

        // Pass 2: Line-by-line price tokenization (for non-standard receipt formats)
        if (!results.Any())
        {
            results.AddRange(ParseLinesWithPrices(lines));
        }

        // Pass 3: Single Label / Block Fallback
        if (!results.Any())
        {
            var singleProduct = ParseSingleProductLabel(lines, imageBase64);
            if (singleProduct != null) results.Add(singleProduct);
        }

        // AI Post-Processing & Category Classification
        int index = 1;
        foreach (var p in results)
        {
            p.Name = CleanProductName(p.Name);
            p.CategoryName = ClassifyCategory(p.Name, p.Description);

            if (p.SellingPrice == 0 && p.CostPrice > 0)
            {
                p.SellingPrice = Math.Round(p.CostPrice * 1.20m, 2);
            }
            else if (p.CostPrice == 0 && p.SellingPrice > 0)
            {
                p.CostPrice = Math.Round(p.SellingPrice * 0.80m, 2);
            }

            if (string.IsNullOrEmpty(p.SKU))
            {
                p.SKU = $"SKU-{Math.Abs(p.Name.GetHashCode()) % 100000:D5}";
            }

            if (p.Quantity <= 0) p.Quantity = 1;
            p.ImageBase64 = imageBase64;
            index++;
        }

        return await Task.FromResult(results.Where(x => !string.IsNullOrWhiteSpace(x.Name) && x.Name.Length >= 2).ToList());
    }

    private List<ParsedProductDto> ParseTabularLines(List<string> lines)
    {
        var items = new List<ParsedProductDto>();

        foreach (var line in lines)
        {
            // Ignore header / footer keyword lines
            if (Regex.IsMatch(line, @"^(total|subtotal|tax|invoice|gstin|bill\s+no|date|page|sl\.?no|particulars|amount|balance|due)", RegexOptions.IgnoreCase))
                continue;

            // Pattern 1: Name ... Qty ... Price ... Total
            var match1 = Regex.Match(line, @"^(?:\d+[\.\)]\s*)?(?<name>[A-Za-z0-9\s\-\.\/\&\+]{2,40})\s+(?<qty>\d+)\s*(?<unit>pcs|kg|g|ltr|ml|box|pack)?\s+(?:₹|Rs\.?|\$)?\s*(?<price>\d+(?:\.\d{1,2})?)(?:\s+(?:₹|Rs\.?|\$)?\s*(?<total>\d+(?:\.\d{1,2})?))?", RegexOptions.IgnoreCase);
            if (match1.Success)
            {
                var name = match1.Groups["name"].Value.Trim();
                int.TryParse(match1.Groups["qty"].Value, out int qty);
                decimal.TryParse(match1.Groups["price"].Value, out decimal price);
                var unit = match1.Groups["unit"].Success ? match1.Groups["unit"].Value.ToLower() : "pcs";

                if (IsValidItemName(name) && price > 0)
                {
                    items.Add(new ParsedProductDto
                    {
                        Name = name,
                        Quantity = qty > 0 ? qty : 1,
                        SellingPrice = price,
                        CostPrice = Math.Round(price * 0.85m, 2),
                        Unit = NormalizeUnit(unit)
                    });
                    continue;
                }
            }

            // Pattern 2: Name ... Price (Simple receipt line)
            var match2 = Regex.Match(line, @"^(?:\d+[\.\)]\s*)?(?<name>[A-Za-z0-9\s\-\.\/\&\+]{3,40})\s+(?:₹|Rs\.?|\$)\s*(?<price>\d+(?:\.\d{1,2})?)$", RegexOptions.IgnoreCase);
            if (match2.Success)
            {
                var name = match2.Groups["name"].Value.Trim();
                decimal.TryParse(match2.Groups["price"].Value, out decimal price);

                if (IsValidItemName(name) && price > 0)
                {
                    items.Add(new ParsedProductDto
                    {
                        Name = name,
                        Quantity = 1,
                        SellingPrice = price,
                        CostPrice = Math.Round(price * 0.85m, 2),
                        Unit = "pcs"
                    });
                }
            }
        }

        return items;
    }

    private List<ParsedProductDto> ParseLinesWithPrices(List<string> lines)
    {
        var items = new List<ParsedProductDto>();

        foreach (var line in lines)
        {
            if (Regex.IsMatch(line, @"(invoice|subtotal|total|gst|tax|thank|address|tel|phone|customer|bill)", RegexOptions.IgnoreCase))
                continue;

            // Extract numeric price candidate at the end of line
            var matches = Regex.Matches(line, @"(?<price>\d+(?:\.\d{1,2})?)");
            if (matches.Count >= 1)
            {
                var lastMatch = matches[matches.Count - 1];
                if (decimal.TryParse(lastMatch.Value, out decimal price) && price > 0 && price < 1000000)
                {
                    string nameText = line.Substring(0, lastMatch.Index).Trim();
                    nameText = Regex.Replace(nameText, @"[\d\$\.₹,]+$", "").Trim();
                    nameText = Regex.Replace(nameText, @"^\d+[\.\)]\s*", "").Trim();

                    if (IsValidItemName(nameText))
                    {
                        items.Add(new ParsedProductDto
                        {
                            Name = nameText,
                            Quantity = 1,
                            SellingPrice = price,
                            CostPrice = Math.Round(price * 0.85m, 2),
                            Unit = "pcs"
                        });
                    }
                }
            }
        }

        return items;
    }

    private ParsedProductDto? ParseSingleProductLabel(List<string> lines, string? imageBase64)
    {
        string name = "";
        decimal costPrice = 0, sellingPrice = 0;
        string unit = "pcs";
        string? sku = null;

        foreach (var line in lines)
        {
            var priceMatch = Regex.Match(line, @"(?:MRP|Price|Rate|Rs\.?|₹|\$)\s*:?\s*(?:₹|Rs\.?)?\s*(\d+(?:\.\d{1,2})?)", RegexOptions.IgnoreCase);
            if (priceMatch.Success && decimal.TryParse(priceMatch.Groups[1].Value, out decimal p))
            {
                if (sellingPrice == 0) sellingPrice = p;
                else if (costPrice == 0) costPrice = p;
            }

            var skuMatch = Regex.Match(line, @"(?:SKU|Code|Barcode|P/N|Model)\s*:?\s*([A-Z0-9\-]{4,15})", RegexOptions.IgnoreCase);
            if (skuMatch.Success) sku = skuMatch.Groups[1].Value;

            var unitMatch = Regex.Match(line, @"\b(kg|grams|g|liters|ltr|ml|pieces|pcs|box|pack)\b", RegexOptions.IgnoreCase);
            if (unitMatch.Success) unit = NormalizeUnit(unitMatch.Groups[1].Value);

            if (string.IsNullOrEmpty(name) && IsValidItemName(line) && !Regex.IsMatch(line, @"^(mrp|price|rate|gst|tax|date|batch|exp|mfd|code|qty|weight|total)", RegexOptions.IgnoreCase))
            {
                name = line;
            }
        }

        if (string.IsNullOrWhiteSpace(name))
        {
            name = lines.FirstOrDefault(l => IsValidItemName(l)) ?? "Imported Product";
        }

        return new ParsedProductDto
        {
            Name = name,
            SellingPrice = sellingPrice,
            CostPrice = costPrice > 0 ? costPrice : Math.Round(sellingPrice * 0.85m, 2),
            Unit = unit,
            SKU = sku,
            ImageBase64 = imageBase64
        };
    }

    private bool IsValidItemName(string name)
    {
        if (string.IsNullOrWhiteSpace(name) || name.Length < 2) return false;
        if (Regex.IsMatch(name, @"^(total|subtotal|tax|invoice|gstin|date|page|thank|welcome|sl|no|amount)$", RegexOptions.IgnoreCase)) return false;
        return true;
    }

    private string CleanProductName(string raw)
    {
        var clean = Regex.Replace(raw, @"[^\w\s\-\.\/]", "").Trim();
        return Regex.Replace(clean, @"\s+", " ");
    }

    private string ClassifyCategory(string name, string? desc)
    {
        var text = $"{name} {desc}".ToLower();
        foreach (var kvp in CategoryKeywords)
        {
            if (kvp.Value.Any(k => text.Contains(k)))
            {
                return kvp.Key;
            }
        }
        return "General";
    }

    private string NormalizeUnit(string raw) => raw.ToLower() switch
    {
        "kilograms" or "kg" => "kg",
        "liters" or "ltr" => "ltr",
        "grams" or "g" => "g",
        "milliliters" or "ml" => "ml",
        "box" => "box",
        "pack" => "pack",
        _ => "pcs"
    };

    public async Task<int> ImportParsedProductsAsync(List<ParsedProductDto> products)
    {
        int count = 0;
        var existingCategories = (await _categoryRepo.GetAllAsync()).ToDictionary(c => c.Name, c => c.Id, StringComparer.OrdinalIgnoreCase);

        foreach (var p in products.Where(x => x.Selected && !string.IsNullOrWhiteSpace(x.Name)))
        {
            int categoryId;
            if (!existingCategories.TryGetValue(p.CategoryName, out categoryId))
            {
                var newCat = new Category { Name = p.CategoryName, Description = $"Auto-created from AI OCR Import" };
                categoryId = await _categoryRepo.CreateAsync(newCat);
                existingCategories[p.CategoryName] = categoryId;
            }

            var prod = new Product
            {
                Name = p.Name,
                CategoryId = categoryId,
                SKU = p.SKU,
                Description = p.Description,
                CostPrice = p.CostPrice,
                SellingPrice = p.SellingPrice,
                Unit = p.Unit,
                TaxPercent = p.TaxPercent,
                ImageBase64 = p.ImageBase64,
                CurrentStock = p.Quantity,
                IsActive = true
            };

            var prodId = await _productRepo.CreateAsync(prod);
            if (p.Quantity > 0)
            {
                await _inventoryService.AddStockAsync(prodId, p.Quantity, "AI OCR Import", "Initial stock imported from OCR invoice/label");
            }
            count++;
        }

        return count;
    }
}
