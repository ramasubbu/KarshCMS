using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Tesseract;
using UglyToad.PdfPig;
using UglyToad.PdfPig.Content;

namespace KarshResto.Shared.Services;

/// <summary>
/// Service to parse restaurant menu documents (PDFs and Images) offline to extract categories, products, and prices using 2D layout coordinates.
/// </summary>
public sealed class MenuParserService
{
    private static readonly HttpClient HttpClient = new();
    private const string TessDataUrl = "https://github.com/tesseract-ocr/tessdata_fast/raw/main/eng.traineddata";
    private readonly string _tessDataDir;

    private static readonly Regex PriceRegex = new Regex(@"^(?:₹|rs\.?|inr|[?*tFf])?\s*(\d{1,5}(?:\.\d{1,2})?)$", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex MergedItemPriceRegex = new Regex(@"^(.*?)\s+(?:₹|rs\.?|inr)?\s*(\d{1,5}(?:\.\d{1,2})?)$", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex CategoryKeywords = new Regex(@"\b(starters?|soups?|rice|biryani|curr(?:y|ies)|desserts?|beverages?|drinks?|combos?|snacks?|veg|non\s*veg|tandoori|gravy|fried\s*rice|noodles?|continental|chinese|south\s*indian|north\s*indian|juice|milkshakes?|menu|appetizers?|main\s*course|breads?|roti|pizza|burger|pasta|sandwiches?|chaats?|ice\s*cream|omlettes?|maggi|mojitos?)\b", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex NoiseKeywords = new Regex(@"\b(total|grand total|subtotal|tax|gst|cgst|sgst|service charge|amount|bill|invoice|qty|quantity|rate|item|description|page|welcome|restaurant|menu|special|extra cheese|charged)\b", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    public MenuParserService()
    {
        // Store tessdata under the application base directory
        _tessDataDir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "tessdata");
    }

    /// <summary>
    /// Parses a menu from document bytes (PDF or Image) and returns the extracted products.
    /// </summary>
    public async Task<ScannedProductImportResult> ParseMenuAsync(byte[] fileBytes, string fileName)
    {
        var result = new ScannedProductImportResult();
        var allProducts = new List<ScannedProductItem>();

        try
        {
            var isPdf = fileName.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase);

            if (isPdf)
            {
                // 1. PDF Parsing using PdfPig
                using var document = PdfDocument.Open(fileBytes);
                bool hasSelectableText = false;

                foreach (var page in document.GetPages())
                {
                    var words = page.GetWords().ToList();
                    if (words.Count > 10)
                    {
                        hasSelectableText = true;
                        var pageWords = words.Select(w => new WordInfo
                        {
                            Text = w.Text,
                            X1 = w.BoundingBox.Left,
                            Y1 = page.Height - w.BoundingBox.Top,
                            X2 = w.BoundingBox.Right,
                            Y2 = page.Height - w.BoundingBox.Bottom
                        }).ToList();

                        allProducts.AddRange(ParseWords(pageWords));
                    }
                }

                // If little to no selectable text was found, treat it as scanned PDF pages (OCR)
                if (!hasSelectableText)
                {
                    var imageCount = 0;
                    foreach (var page in document.GetPages())
                    {
                        try
                        {
                            var pageImages = page.GetImages();
                            foreach (var img in pageImages)
                            {
                                if (img.TryGetPng(out var pngBytes))
                                {
                                    imageCount++;
                                    await EnsureTessDataPackAsync();
                                    var pageWords = await ExtractWordsFromOcrAsync(pngBytes);
                                    allProducts.AddRange(ParseWords(pageWords));
                                }
                            }
                        }
                        catch (Exception ex)
                        {
                            Console.WriteLine($"Error scanning page {page.Number} images: {ex.Message}");
                        }
                    }

                    if (imageCount == 0)
                    {
                        result.Error = "This PDF contains no selectable text and no embedded page images for OCR scan.";
                        return result;
                    }
                }
            }
            else
            {
                // 2. Image OCR using Tesseract
                await EnsureTessDataPackAsync();
                var imageWords = await ExtractWordsFromOcrAsync(fileBytes);
                allProducts.AddRange(ParseWords(imageWords));
            }

            // Deduplicate and filter empty
            result.Products = allProducts.GroupBy(p => $"{p.Category.ToLowerInvariant()}|{p.Name.ToLowerInvariant()}")
                                         .Select(g => g.First())
                                         .ToList();

            if (result.Products.Count == 0)
            {
                result.Error = "No menu items could be extracted. Please make sure the menu contains distinct item names and prices.";
            }
        }
        catch (Exception ex)
        {
            result.Error = $"Parsing error: {ex.Message}";
        }

        return result;
    }

    /// <summary>
    /// Performs OCR on image bytes and returns words with their layout bounding boxes.
    /// </summary>
    private async Task<List<WordInfo>> ExtractWordsFromOcrAsync(byte[] imageBytes)
    {
        var words = new List<WordInfo>();
        try
        {
            using var engine = new TesseractEngine(_tessDataDir, "eng", EngineMode.Default);
            using var pix = Pix.LoadFromMemory(imageBytes);
            using var page = engine.Process(pix);
            using var iter = page.GetIterator();
            iter.Begin();
            do
            {
                if (iter.TryGetBoundingBox(PageIteratorLevel.Word, out Rect rect))
                {
                    var text = iter.GetText(PageIteratorLevel.Word);
                    if (!string.IsNullOrWhiteSpace(text))
                    {
                        words.Add(new WordInfo
                        {
                            Text = text,
                            X1 = rect.X1,
                            Y1 = rect.Y1,
                            X2 = rect.X2,
                            Y2 = rect.Y2
                        });
                    }
                }
            } while (iter.Next(PageIteratorLevel.Word));
        }
        catch (Exception ex)
        {
            throw new Exception($"OCR Engine failed to initialize or extract words. Details: {ex.Message}");
        }
        return words;
    }

    /// <summary>
    /// Downloads the Tesseract language pack (eng.traineddata) if it is not present offline.
    /// </summary>
    private async Task EnsureTessDataPackAsync()
    {
        if (!Directory.Exists(_tessDataDir))
        {
            Directory.CreateDirectory(_tessDataDir);
        }

        var langFilePath = Path.Combine(_tessDataDir, "eng.traineddata");
        if (!File.Exists(langFilePath))
        {
            try
            {
                var responseBytes = await HttpClient.GetByteArrayAsync(TessDataUrl);
                await File.WriteAllBytesAsync(langFilePath, responseBytes);
            }
            catch (Exception ex)
            {
                throw new Exception($"Tesseract language data is missing offline. Please check your internet connection or manually place 'eng.traineddata' from {TessDataUrl} inside the folder '{_tessDataDir}'. Error: {ex.Message}");
            }
        }
    }

    /// <summary>
    /// Layout-aware parser to extract products & prices from word coordinates.
    /// </summary>
    private List<ScannedProductItem> ParseWords(List<WordInfo> words)
    {
        var blocks = GroupWordsIntoBlocks(words);
        return ParsePageTextBlocks(blocks);
    }

    private static List<TextBlock> GroupWordsIntoBlocks(List<WordInfo> words)
    {
        var blocks = new List<TextBlock>();
        if (words == null || words.Count == 0) return blocks;

        // Sort words: top-to-bottom, then left-to-right
        var sortedWords = words.OrderBy(w => w.Y1).ThenBy(w => w.X1).ToList();

        foreach (var word in sortedWords)
        {
            var wordHeight = word.Y2 - word.Y1;
            var wordCenterY = word.Y1 + wordHeight / 2;

            TextBlock? mergeTarget = null;
            foreach (var block in blocks)
            {
                var blockHeight = block.MaxY - block.MinY;
                
                // Check vertical alignment: centers are very close
                var verticalAlign = Math.Abs(block.CenterY - wordCenterY) < Math.Max(blockHeight, wordHeight) * 0.45;
                
                if (verticalAlign)
                {
                    // Check if the word is to the right of the block and the gap is small
                    var horizontalGap = word.X1 - block.MaxX;
                    
                    // Allow a gap of up to 3 times the word/block height (typical word spacing)
                    var maxAllowedGap = Math.Max(blockHeight, wordHeight) * 3.0;

                    // Merge if they are horizontally close
                    if (horizontalGap >= -8 && horizontalGap <= maxAllowedGap)
                    {
                        mergeTarget = block;
                        break;
                    }
                }
            }

            if (mergeTarget != null)
            {
                mergeTarget.Text += " " + word.Text;
                mergeTarget.MaxX = Math.Max(mergeTarget.MaxX, word.X2);
                mergeTarget.MinY = Math.Min(mergeTarget.MinY, word.Y1);
                mergeTarget.MaxY = Math.Max(mergeTarget.MaxY, word.Y2);
            }
            else
            {
                blocks.Add(new TextBlock
                {
                    Text = word.Text,
                    MinX = word.X1,
                    MaxX = word.X2,
                    MinY = word.Y1,
                    MaxY = word.Y2
                });
            }
        }

        return blocks;
    }

    private static List<ScannedProductItem> ParsePageTextBlocks(List<TextBlock> blocks)
    {
        var products = new List<ScannedProductItem>();
        if (blocks == null || blocks.Count == 0) return products;

        var priceBlocks = new List<TextBlock>();
        var otherBlocks = new List<TextBlock>();

        foreach (var b in blocks)
        {
            b.Text = b.Text.Trim();
            if (string.IsNullOrWhiteSpace(b.Text)) continue;

            // Differentiate standalone price from items
            var cleanText = b.Text.Replace("Rs", "", StringComparison.OrdinalIgnoreCase)
                                  .Replace("INR", "", StringComparison.OrdinalIgnoreCase)
                                  .Trim();
            
            bool hasOnlyDigitsAndSymbols = !cleanText.Any(char.IsLetter) && cleanText.Any(char.IsDigit);

            if (hasOnlyDigitsAndSymbols && PriceRegex.IsMatch(b.Text))
            {
                priceBlocks.Add(b);
            }
            else
            {
                otherBlocks.Add(b);
            }
        }

        var categoryHeaders = new List<TextBlock>();
        var itemCandidateBlocks = new List<TextBlock>();

        foreach (var b in otherBlocks)
        {
            if (NoiseKeywords.IsMatch(b.Text)) continue;

            if (CategoryKeywords.IsMatch(b.Text) && b.Text.Length < 35)
            {
                categoryHeaders.Add(b);
            }
            else
            {
                itemCandidateBlocks.Add(b);
            }
        }

        const string defaultCategory = "Scanned Menu";

        foreach (var itemBlock in itemCandidateBlocks)
        {
            string name = "";
            decimal price = 0;
            bool hasPrice = false;

            // Try matching merged format
            var mergedMatch = MergedItemPriceRegex.Match(itemBlock.Text);
            if (mergedMatch.Success)
            {
                name = mergedMatch.Groups[1].Value.Trim().Trim('.', '-', ':', '•', '*', ' ');
                var priceStr = mergedMatch.Groups[2].Value;
                if (decimal.TryParse(priceStr, out decimal parsedPrice) && parsedPrice > 0 && name.Length > 2)
                {
                    price = parsedPrice;
                    hasPrice = true;
                }
            }

            // Fallback: search for horizontally aligned separate price block to the right
            if (!hasPrice)
            {
                TextBlock? bestPriceBlock = null;
                double bestScore = double.MaxValue;

                foreach (var pb in priceBlocks)
                {
                    if (pb.MinX < itemBlock.MinX - 10) continue;

                    var verticalDist = Math.Abs(pb.CenterY - itemBlock.CenterY);
                    var maxAllowedYDiff = Math.Max(itemBlock.Height, pb.Height) * 1.5;
                    if (verticalDist > maxAllowedYDiff) continue;

                    var horizontalDist = pb.MinX - itemBlock.MaxX;
                    if (horizontalDist < -25) continue;

                    var score = verticalDist * 5 + Math.Max(0, horizontalDist);
                    if (score < bestScore)
                    {
                        bestScore = score;
                        bestPriceBlock = pb;
                    }
                }

                if (bestPriceBlock != null)
                {
                    name = itemBlock.Text.Trim('.', '-', ':', '•', '*', ' ');
                    var match = PriceRegex.Match(bestPriceBlock.Text);
                    if (match.Success && decimal.TryParse(match.Groups[1].Value, out decimal parsedPrice))
                    {
                        price = parsedPrice;
                        hasPrice = true;
                    }
                }
            }

            if (hasPrice && name.Length > 2 && !NoiseKeywords.IsMatch(name))
            {
                // Resolve nearest vertical category header above the item block
                string categoryName = defaultCategory;
                TextBlock? bestHeader = null;
                double bestHeaderScore = double.MaxValue;

                foreach (var ch in categoryHeaders)
                {
                    if (ch.MaxY > itemBlock.MinY + 12) continue;

                    var vertDist = itemBlock.MinY - ch.MaxY;
                    double horizDist = 0;
                    if (itemBlock.MinX > ch.MaxX)
                    {
                        horizDist = itemBlock.MinX - ch.MaxX;
                    }
                    else if (ch.MinX > itemBlock.MaxX)
                    {
                        horizDist = ch.MinX - itemBlock.MaxX;
                    }

                    if (horizDist > 400) continue;

                    var score = vertDist + horizDist * 2.5;
                    if (score < bestHeaderScore)
                    {
                        bestHeaderScore = score;
                        bestHeader = ch;
                    }
                }

                if (bestHeader != null)
                {
                    categoryName = CultureInfo.CurrentCulture.TextInfo.ToTitleCase(bestHeader.Text.ToLower().Trim(':', '-', '•', '*').Trim());
                }

                var isVeg = IsVegetarian(name);
                products.Add(new ScannedProductItem
                {
                    Category = categoryName,
                    Name = CultureInfo.CurrentCulture.TextInfo.ToTitleCase(name.ToLower()),
                    Description = "",
                    Price = price,
                    IsVeg = isVeg,
                    ImageUrl = ""
                });
            }
        }

        return products;
    }

    private static bool IsVegetarian(string name)
    {
        var lower = name.ToLowerInvariant();
        var vegKeywords = new[] { "veg", "paneer", "mushroom", "gobi", "aloo", "fresh lime", "coffee", "tea", "dal", "roti", "naan", "cheese", "rice", "salad" };
        var nonVegKeywords = new[] { "non veg", "non-veg", "chicken", "mutton", "fish", "prawn", "egg", "beef", "pork", "crab", "ham", "bacon", "sausage" };

        foreach (var nw in nonVegKeywords)
        {
            if (lower.Contains(nw)) return false;
        }
        foreach (var vw in vegKeywords)
        {
            if (lower.Contains(vw)) return true;
        }
        return true;
    }
}

public sealed class WordInfo
{
    public string Text { get; set; } = "";
    public double X1 { get; set; }
    public double Y1 { get; set; }
    public double X2 { get; set; }
    public double Y2 { get; set; }
}

public sealed class TextBlock
{
    public string Text { get; set; } = "";
    public double MinX { get; set; }
    public double MaxX { get; set; }
    public double MinY { get; set; }
    public double MaxY { get; set; }
    public double Height => MaxY - MinY;
    public double Width => MaxX - MinX;
    public double CenterY => MinY + Height / 2;
    public double CenterX => MinX + Width / 2;
}

public sealed class ScannedProductImportResult
{
    public List<ScannedProductItem> Products { get; set; } = [];
    public string Error { get; set; } = "";
}

public sealed class ScannedProductItem
{
    public string Category { get; set; } = "";
    public string Name { get; set; } = "";
    public string Description { get; set; } = "";
    public decimal Price { get; set; }
    public bool IsVeg { get; set; } = true;
    public string ImageUrl { get; set; } = "";
}
