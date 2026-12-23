namespace KarshRetailer.Shared.Models;

public class BillTemplate
{
    public int Id { get; set; }
    public string Name { get; set; } = "Default";
    public string HeaderText { get; set; } = "KARSH RETAILER";
    public string? SubHeaderText { get; set; }
    public string? AddressText { get; set; }
    public string? PhoneText { get; set; }
    public string? GSTNumber { get; set; }
    public string FooterText { get; set; } = "Thank you for shopping!";
    public string? TermsText { get; set; }
    public bool ShowLogo { get; set; }
    public int PaperWidth { get; set; } = 80; // 58 or 80 mm
    public bool IsDefault { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
}
