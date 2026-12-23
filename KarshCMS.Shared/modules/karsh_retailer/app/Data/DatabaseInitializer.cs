using Dapper;

namespace KarshRetailer.Shared.Data;

public class DatabaseInitializer
{
    private readonly IDbConnectionFactory _connectionFactory;

    public DatabaseInitializer(IDbConnectionFactory connectionFactory)
    {
        _connectionFactory = connectionFactory;
    }

    public async Task InitializeAsync()
    {
        using var connection = await _connectionFactory.CreateConnectionAsync();

        // Create tables
        await connection.ExecuteAsync(@"
            CREATE TABLE IF NOT EXISTS categories (
                Id INT AUTO_INCREMENT PRIMARY KEY,
                Name VARCHAR(100) NOT NULL,
                Description VARCHAR(500),
                CreatedAt DATETIME DEFAULT CURRENT_TIMESTAMP
            )");

        await connection.ExecuteAsync(@"
            CREATE TABLE IF NOT EXISTS products (
                Id INT AUTO_INCREMENT PRIMARY KEY,
                Name VARCHAR(200) NOT NULL,
                CategoryId INT,
                SKU VARCHAR(50),
                Description VARCHAR(500),
                CostPrice DECIMAL(12,2) NOT NULL DEFAULT 0,
                SellingPrice DECIMAL(12,2) NOT NULL DEFAULT 0,
                Unit VARCHAR(20) DEFAULT 'pcs',
                PackageSize VARCHAR(100) NULL,
                TaxPercent DECIMAL(5,2) DEFAULT 0,
                LowStockThreshold INT DEFAULT 10,
                ImageUrl VARCHAR(500),
                ImageBase64 LONGTEXT,
                IsActive TINYINT(1) DEFAULT 1,
                CurrentStock INT DEFAULT 0,
                CreatedAt DATETIME DEFAULT CURRENT_TIMESTAMP,
                UpdatedAt DATETIME DEFAULT CURRENT_TIMESTAMP ON UPDATE CURRENT_TIMESTAMP,
                INDEX idx_products_category (CategoryId),
                INDEX idx_products_name (Name),
                INDEX idx_products_active (IsActive)
            )");

        // Ensure ImageBase64 & PackageSize columns exist on products if table already created
        try
        {
            await connection.ExecuteAsync("ALTER TABLE products ADD COLUMN ImageBase64 LONGTEXT NULL");
        }
        catch { /* Column already exists */ }

        try
        {
            await connection.ExecuteAsync("ALTER TABLE products ADD COLUMN PackageSize VARCHAR(100) NULL");
        }
        catch { /* Column already exists */ }

        await connection.ExecuteAsync(@"
            CREATE TABLE IF NOT EXISTS stock_transactions (
                Id INT AUTO_INCREMENT PRIMARY KEY,
                ProductId INT NOT NULL,
                TransactionType VARCHAR(20) NOT NULL,
                Quantity INT NOT NULL,
                Reference VARCHAR(200),
                Notes VARCHAR(500),
                CreatedAt DATETIME DEFAULT CURRENT_TIMESTAMP,
                INDEX idx_stock_product (ProductId),
                INDEX idx_stock_date (CreatedAt)
            )");

        await connection.ExecuteAsync(@"
            CREATE TABLE IF NOT EXISTS customers (
                Id INT AUTO_INCREMENT PRIMARY KEY,
                Name VARCHAR(200) NOT NULL,
                ReferenceName VARCHAR(200),
                Phone VARCHAR(20) NOT NULL,
                Address VARCHAR(500),
                TotalBorrowed DECIMAL(12,2) DEFAULT 0,
                TotalPaid DECIMAL(12,2) DEFAULT 0,
                CreatedAt DATETIME DEFAULT CURRENT_TIMESTAMP,
                UpdatedAt DATETIME DEFAULT CURRENT_TIMESTAMP ON UPDATE CURRENT_TIMESTAMP,
                INDEX idx_customers_name (Name),
                INDEX idx_customers_phone (Phone)
            )");

        await connection.ExecuteAsync(@"
            CREATE TABLE IF NOT EXISTS bills (
                Id INT AUTO_INCREMENT PRIMARY KEY,
                BillNumber VARCHAR(50) NOT NULL,
                CustomerId INT,
                BillDate DATETIME NOT NULL,
                SubTotal DECIMAL(12,2) NOT NULL DEFAULT 0,
                TaxAmount DECIMAL(12,2) DEFAULT 0,
                DiscountAmount DECIMAL(12,2) DEFAULT 0,
                TotalAmount DECIMAL(12,2) NOT NULL DEFAULT 0,
                PaidAmount DECIMAL(12,2) DEFAULT 0,
                PaymentMethod VARCHAR(20) DEFAULT 'Cash',
                PaymentStatus VARCHAR(20) DEFAULT 'PAID',
                Notes VARCHAR(500),
                CreatedAt DATETIME DEFAULT CURRENT_TIMESTAMP,
                INDEX idx_bills_number (BillNumber),
                INDEX idx_bills_customer (CustomerId),
                INDEX idx_bills_date (BillDate),
                INDEX idx_bills_status (PaymentStatus)
            )");

        await connection.ExecuteAsync(@"
            CREATE TABLE IF NOT EXISTS bill_items (
                Id INT AUTO_INCREMENT PRIMARY KEY,
                BillId INT NOT NULL,
                ProductId INT NOT NULL,
                ProductName VARCHAR(200) NOT NULL,
                Quantity DECIMAL(10,2) NOT NULL,
                UnitPrice DECIMAL(12,2) NOT NULL,
                TaxPercent DECIMAL(5,2) DEFAULT 0,
                TaxAmount DECIMAL(12,2) DEFAULT 0,
                DiscountPercent DECIMAL(5,2) DEFAULT 0,
                TotalAmount DECIMAL(12,2) NOT NULL,
                INDEX idx_billitems_bill (BillId),
                INDEX idx_billitems_product (ProductId)
            )");

        await connection.ExecuteAsync(@"
            CREATE TABLE IF NOT EXISTS customer_payments (
                Id INT AUTO_INCREMENT PRIMARY KEY,
                CustomerId INT NOT NULL,
                BillId INT,
                Amount DECIMAL(12,2) NOT NULL,
                PaymentDate DATETIME NOT NULL,
                PaymentMethod VARCHAR(20) DEFAULT 'Cash',
                Notes VARCHAR(500),
                CreatedAt DATETIME DEFAULT CURRENT_TIMESTAMP,
                INDEX idx_payments_customer (CustomerId),
                INDEX idx_payments_date (PaymentDate)
            )");

        await connection.ExecuteAsync(@"
            CREATE TABLE IF NOT EXISTS bill_templates (
                Id INT AUTO_INCREMENT PRIMARY KEY,
                Name VARCHAR(100) NOT NULL,
                HeaderText VARCHAR(500) DEFAULT 'KARSH RETAILER',
                SubHeaderText VARCHAR(500),
                AddressText VARCHAR(500),
                PhoneText VARCHAR(100),
                GSTNumber VARCHAR(50),
                FooterText VARCHAR(500) DEFAULT 'Thank you for shopping!',
                TermsText VARCHAR(1000),
                ShowLogo TINYINT(1) DEFAULT 0,
                PaperWidth INT DEFAULT 80,
                IsDefault TINYINT(1) DEFAULT 0,
                CreatedAt DATETIME DEFAULT CURRENT_TIMESTAMP,
                UpdatedAt DATETIME DEFAULT CURRENT_TIMESTAMP ON UPDATE CURRENT_TIMESTAMP
            )");

        await connection.ExecuteAsync(@"
            CREATE TABLE IF NOT EXISTS app_settings (
                Id INT AUTO_INCREMENT PRIMARY KEY,
                `Key` VARCHAR(100) NOT NULL UNIQUE,
                Value VARCHAR(1000) NOT NULL,
                Category VARCHAR(50) DEFAULT 'General'
            )");

        // Seed default data
        var settingsCount = await connection.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM app_settings");
        if (settingsCount == 0)
        {
            await connection.ExecuteAsync(@"
                INSERT INTO app_settings (`Key`, Value, Category) VALUES
                ('ShopName', 'Karsh Retailer', 'General'),
                ('Currency', '₹', 'General'),
                ('TaxEnabled', 'true', 'Tax'),
                ('DefaultTaxPercent', '0', 'Tax'),
                ('LowStockThreshold', '10', 'Inventory'),
                ('BillPrefix', 'KR', 'Billing'),
                ('BillNumberLength', '6', 'Billing')");
        }

        var templateCount = await connection.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM bill_templates");
        if (templateCount == 0)
        {
            await connection.ExecuteAsync(@"
                INSERT INTO bill_templates (Name, HeaderText, FooterText, PaperWidth, IsDefault) VALUES
                ('Default', 'KARSH RETAILER', 'Thank you for shopping with us!', 80, 1)");
        }

        // Sync and recalculate customer TotalBorrowed and TotalPaid balances from actual bills and payments ledger
        try
        {
            await connection.ExecuteAsync(@"
                UPDATE customers SET
                    TotalBorrowed = COALESCE((SELECT SUM(b.TotalAmount) FROM bills b WHERE b.CustomerId = customers.Id), 0),
                    TotalPaid = COALESCE((SELECT SUM(p.Amount) FROM customer_payments p WHERE p.CustomerId = customers.Id), 0)");
        }
        catch { /* Ignore if empty */ }
    }
}
