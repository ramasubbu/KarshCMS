using System.Data.Common;
using System.Security.Cryptography;
using System.Text;
using KarshCMS.Core.Products;
using KarshCMS.Core.Products.Sql;
using KarshResto.Shared.Models;
using KarshResto.Shared.Services;

namespace KarshResto.Shared.Data;

public sealed record RazorpaySettingsStorage(
    string Mode,
    string PayoutAccountNumber,
    string SandboxKeyId,
    string? ProtectedSandboxKeySecret,
    string LiveKeyId,
    string? ProtectedLiveKeySecret);

public sealed class KarshRestoDataService
{
    private int? _cachedAnonymousServerEmployeeId;
    private int? _cachedParcelCounterTableId;
    private int? _cachedOnlineDeliveryTableId;

    private List<MenuCategory>? _cachedCategoriesAll;
    private List<MenuCategory>? _cachedCategoriesActive;
    private List<Product>? _cachedProductsAll;
    private List<Product>? _cachedProductsActive;
    private List<ParcelOption>? _cachedParcelOptionsAll;
    private List<ParcelOption>? _cachedParcelOptionsActive;
    private List<Employee>? _cachedEmployees;
    private List<DiningTable>? _cachedTables;
    private List<DiscountOffer>? _cachedDiscountOffers;
    private AppConfig? _cachedAppConfig;
    private PrintTemplate? _cachedPrintTemplate;

    private static MenuCategory CloneCategory(MenuCategory c) => new()
    {
        Id = c.Id,
        Name = c.Name,
        Description = c.Description,
        IsActive = c.IsActive
    };

    private static Product CloneProduct(Product p) => new()
    {
        Id = p.Id,
        CategoryId = p.CategoryId,
        CategoryName = p.CategoryName,
        Name = p.Name,
        Description = p.Description,
        Price = p.Price,
        IsVeg = p.IsVeg,
        IsActive = p.IsActive,
        ImageUrl = p.ImageUrl
    };

    private static ParcelOption CloneParcelOption(ParcelOption o) => new()
    {
        Id = o.Id,
        Name = o.Name,
        Amount = o.Amount,
        IsActive = o.IsActive
    };

    private static Employee CloneEmployee(Employee e) => new()
    {
        Id = e.Id,
        Name = e.Name,
        Username = e.Username,
        Phone = e.Phone,
        Email = e.Email,
        Salary = e.Salary,
        IsActive = e.IsActive,
        RoleNames = new List<string>(e.RoleNames),
        AssignedTableIds = new List<int>(e.AssignedTableIds),
        AssignedTableNames = new List<string>(e.AssignedTableNames)
    };

    private static AppConfig CloneAppConfig(AppConfig c) => new()
    {
        Id = c.Id,
        AppName = c.AppName,
        LogoUrl = c.LogoUrl,
        HeroTitle = c.HeroTitle,
        HeroSubtitle = c.HeroSubtitle,
        AboutContent = c.AboutContent,
        ServicesContent = c.ServicesContent,
        ContactPhone = c.ContactPhone,
        ContactEmail = c.ContactEmail,
        Address = c.Address,
        UpiId = c.UpiId,
        UpiPayeeName = c.UpiPayeeName,
        TaxPercent = c.TaxPercent,
        ServiceChargePercent = c.ServiceChargePercent,
        DeliveryCharge = c.DeliveryCharge,
        GuestParcelOrderingEnabled = c.GuestParcelOrderingEnabled,
    };

    private static DiningTable CloneDiningTable(DiningTable t) => new()
    {
        Id = t.Id,
        TableName = t.TableName,
        Seats = t.Seats,
        Status = t.Status,
        AssignedEmployeeId = t.AssignedEmployeeId,
        AssignedEmployeeName = t.AssignedEmployeeName
    };

    private static DiscountOffer CloneDiscountOffer(DiscountOffer o) => new()
    {
        Id = o.Id,
        Title = o.Title,
        DiscountPercent = o.DiscountPercent,
        StartsOn = o.StartsOn,
        EndsOn = o.EndsOn,
        IsActive = o.IsActive
    };

    private void InvalidateProductCache()
    {
        _cachedProductsAll = null;
        _cachedProductsActive = null;
    }

    private void InvalidateCategoryCache()
    {
        _cachedCategoriesAll = null;
        _cachedCategoriesActive = null;
        InvalidateProductCache();
    }

    private void InvalidateParcelOptionsCache()
    {
        _cachedParcelOptionsAll = null;
        _cachedParcelOptionsActive = null;
    }

    private void InvalidateTablesCache()
    {
        _cachedTables = null;
    }

    private void InvalidateDiscountOffersCache()
    {
        _cachedDiscountOffers = null;
    }

    private void InvalidateEmployeeCache()
    {
        _cachedEmployees = null;
    }

    private void InvalidateAppConfigCache()
    {
        _cachedAppConfig = null;
    }

    private void InvalidatePrintTemplateCache()
    {
        _cachedPrintTemplate = null;
    }

    private readonly ProductAccount _account;
    private readonly CatalogStore _people;
    private readonly UpiQrCodeService _upiQrCodeService;

    public KarshRestoDataService(ProductAccount account, CatalogStore people, UpiQrCodeService upiQrCodeService)
    {
        _account = account;
        _people = people;
        _upiQrCodeService = upiQrCodeService;
    }

    /// <summary>Makes the tables, a sample menu and tables. Runs once for each site.</summary>
    public async Task InitializeAsync()
    {
        await using var connection = new MySqlConnection(_account.Database("krest"));
        await connection.OpenAsync();
        if (!await QuickDbCheckAsync())
        {
            await using var schema = connection.CreateCommand();
            schema.CommandText = SchemaSql;
            await schema.ExecuteNonQueryAsync();
        }
        await EnsureColumnsAsync(connection);
    }

    private async Task<bool> QuickDbCheckAsync()
    {
        try
        {
            await using var connection = new MySqlConnection(_account.Database("krest"));
            await connection.OpenAsync();
            await using var command = connection.CreateCommand();
            command.CommandText = "SELECT COUNT(*) FROM information_schema.TABLES WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'products';";
            var count = Convert.ToInt32(await command.ExecuteScalarAsync() ?? 0);
            return count > 0;
        }
        catch
        {
            return false;
        }
    }

    public async Task<List<int>> SplitBillAsync(int orderId, int splitCount, int employeeId)
    {
        if (splitCount < 2)
        {
            throw new InvalidOperationException("Split count must be at least 2.");
        }

        await using var connection = await OpenDatabaseConnectionAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        try
        {
            var sourceOrder = await GetOrderForUpdateAsync(connection, transaction, orderId);
            EnsureBillEditable(sourceOrder.Status);

            var sourceItems = await GetOrderItemsAsync(connection, orderId, transaction);
            if (sourceItems.Count == 0)
            {
                throw new InvalidOperationException("Cannot split a bill that has no items.");
            }

            var childOrderIds = new List<int>();
            for (var index = 0; index < splitCount; index++)
            {
                var childOrderId = await CreateChildOrderAsync(connection, transaction, sourceOrder, index + 1, splitCount);
                childOrderIds.Add(childOrderId);
            }

            foreach (var item in sourceItems)
            {
                var qtyParts = Distribute(item.Quantity, splitCount);
                var parcelParts = Distribute(item.ParcelQuantity, splitCount);
                for (var index = 0; index < splitCount; index++)
                {
                    var qty = qtyParts[index];
                    if (qty <= 0)
                    {
                        continue;
                    }

                    var parcelQty = Math.Min(parcelParts[index], qty);
                    await ExecuteInTransactionAsync(
                        connection,
                        transaction,
                        """
                        INSERT INTO order_items (order_id, product_id, product_name, category_name, quantity, unit_price, line_total, parcel_quantity, parcel_option_id, parcel_option_name, parcel_unit_amount, notes)
                        VALUES (@order_id, @product_id, @product_name, @category_name, @quantity, @unit_price, @line_total, @parcel_quantity, @parcel_option_id, @parcel_option_name, @parcel_unit_amount, @notes);
                        """,
                        new (string, object?)[] {
                            ("@order_id", childOrderIds[index]),
                            ("@product_id", item.ProductId),
                            ("@product_name", item.ProductName),
                            ("@category_name", item.CategoryName),
                            ("@quantity", qty),
                            ("@unit_price", item.UnitPrice),
                            ("@line_total", decimal.Round(item.UnitPrice * qty, 2)),
                            ("@parcel_quantity", parcelQty),
                            ("@parcel_option_id", item.ParcelOptionId),
                            ("@parcel_option_name", item.ParcelOptionName),
                            ("@parcel_unit_amount", item.ParcelUnitAmount),
                            ("@notes", item.Notes)
                        });
                }
            }

            foreach (var childOrderId in childOrderIds)
            {
                await RecalculateOrderTotalsAsync(connection, transaction, childOrderId);
                await AddHistoryAsync(connection, transaction, childOrderId, sourceOrder.Status, employeeId, $"Bill split from {sourceOrder.OrderNumber}.");
            }

            await ExecuteInTransactionAsync(
                connection,
                transaction,
                """
                UPDATE orders
                SET status = @status,
                    manager_justification = @comment,
                    updated_at = CURRENT_TIMESTAMP
                WHERE id = @order_id;
                """,
                ("@status", OrderStatuses.Cancelled),
                ("@comment", $"Split into {splitCount} bills."),
                ("@order_id", orderId));

            await AddHistoryAsync(connection, transaction, orderId, "Bill Split", employeeId, $"Split into {splitCount} bills.");
            await transaction.CommitAsync();
            return childOrderIds;
        }
        catch
        {
            await transaction.RollbackAsync();
            throw;
        }
    }

    public async Task<int> SplitBillByAmountAsync(int orderId, decimal splitAmount, int employeeId)
    {
        if (splitAmount <= 0)
        {
            throw new InvalidOperationException("Split amount must be greater than zero.");
        }

        await using var connection = await OpenDatabaseConnectionAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        try
        {
            var sourceOrder = await GetOrderForUpdateAsync(connection, transaction, orderId);
            EnsureBillEditable(sourceOrder.Status);

            var sourceItems = await GetOrderItemsAsync(connection, orderId, transaction);
            if (sourceItems.Count == 0)
            {
                throw new InvalidOperationException("Cannot split a bill that has no items.");
            }

            var config = await GetAppConfigAsync();
            var taxAndServiceRate = 1 + (config.TaxPercent + config.ServiceChargePercent) / 100;
            var splitSubTotal = decimal.Round(splitAmount / taxAndServiceRate, 2);

            decimal currentTotal = 0;
            await using (var cmd = connection.CreateCommand())
            {
                cmd.Transaction = (MySqlTransaction)transaction;
                cmd.CommandText = "SELECT total_amount FROM orders WHERE id = @id;";
                cmd.Parameters.AddWithValue("@id", orderId);
                currentTotal = Convert.ToDecimal(await cmd.ExecuteScalarAsync() ?? 0m);
            }

            if (splitAmount >= currentTotal)
            {
                throw new InvalidOperationException($"Split amount (INR {splitAmount:0.00}) must be less than the total bill amount (INR {currentTotal:0.00}).");
            }

            // Create new child order
            var childOrderId = await CreateChildOrderAsync(connection, transaction, sourceOrder, 1, 2);

            var refItem = sourceItems[0];

            // 1. Add positive item to the child order
            await ExecuteInTransactionAsync(
                connection,
                transaction,
                """
                INSERT INTO order_items (order_id, product_id, product_name, category_name, quantity, unit_price, line_total, parcel_quantity, notes)
                VALUES (@order_id, @product_id, @product_name, @category_name, 1, @unit_price, @line_total, 0, @notes);
                """,
                new (string, object?)[] {
                    ("@order_id", childOrderId),
                    ("@product_id", refItem.ProductId),
                    ("@product_name", $"Split Portion from {sourceOrder.OrderNumber}"),
                    ("@category_name", refItem.CategoryName),
                    ("@unit_price", splitSubTotal),
                    ("@line_total", splitSubTotal),
                    ("@notes", $"Split amount: INR {splitAmount:0.00}")
                });

            // 2. Add negative offset item to the original order
            await ExecuteInTransactionAsync(
                connection,
                transaction,
                """
                INSERT INTO order_items (order_id, product_id, product_name, category_name, quantity, unit_price, line_total, parcel_quantity, notes)
                VALUES (@order_id, @product_id, @product_name, @category_name, 1, @unit_price, @line_total, 0, @notes);
                """,
                new (string, object?)[] {
                    ("@order_id", orderId),
                    ("@product_id", refItem.ProductId),
                    ("@product_name", $"Split Offset to child bill"),
                    ("@category_name", refItem.CategoryName),
                    ("@unit_price", -splitSubTotal),
                    ("@line_total", -splitSubTotal),
                    ("@notes", $"Split amount: -INR {splitAmount:0.00}")
                });

            await RecalculateOrderTotalsAsync(connection, transaction, childOrderId);
            await RecalculateOrderTotalsAsync(connection, transaction, orderId);

            await AddHistoryAsync(connection, transaction, childOrderId, sourceOrder.Status, employeeId, $"Split bill of INR {splitAmount:0.00} created from {sourceOrder.OrderNumber}.");
            await AddHistoryAsync(connection, transaction, orderId, sourceOrder.Status, employeeId, $"Split off INR {splitAmount:0.00} to child bill.");

            await transaction.CommitAsync();
            return childOrderId;
        }
        catch
        {
            await transaction.RollbackAsync();
            throw;
        }
    }

    public async Task MergeBillsAsync(int primaryOrderId, IReadOnlyCollection<int> mergeOrderIds, int employeeId)
    {
        var sourceOrderIds = mergeOrderIds
            .Where(id => id != primaryOrderId)
            .Distinct()
            .ToList();
        if (sourceOrderIds.Count == 0)
        {
            throw new InvalidOperationException("Select at least one additional bill to merge.");
        }

        await using var connection = await OpenDatabaseConnectionAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        try
        {
            var primary = await GetOrderForUpdateAsync(connection, transaction, primaryOrderId);
            EnsureBillEditable(primary.Status);

            foreach (var sourceOrderId in sourceOrderIds)
            {
                var source = await GetOrderForUpdateAsync(connection, transaction, sourceOrderId);
                EnsureBillEditable(source.Status);

                if (source.TableId != primary.TableId)
                {
                    throw new InvalidOperationException("Only bills from the same table can be merged.");
                }

                await ExecuteInTransactionAsync(
                    connection,
                    transaction,
                    """
                    INSERT INTO order_items (order_id, product_id, product_name, category_name, quantity, unit_price, line_total, parcel_quantity, parcel_option_id, parcel_option_name, parcel_unit_amount, notes)
                    SELECT @target_order_id, product_id, product_name, category_name, quantity, unit_price, line_total, parcel_quantity, parcel_option_id, parcel_option_name, parcel_unit_amount, notes
                    FROM order_items
                    WHERE order_id = @source_order_id;
                    """,
                    ("@target_order_id", primaryOrderId),
                    ("@source_order_id", sourceOrderId));

                await ExecuteInTransactionAsync(
                    connection,
                    transaction,
                    """
                    UPDATE orders
                    SET status = @status,
                        manager_justification = @comment,
                        updated_at = CURRENT_TIMESTAMP
                    WHERE id = @source_order_id;
                    """,
                    ("@status", OrderStatuses.Cancelled),
                    ("@comment", $"Merged into {primary.OrderNumber}."),
                    ("@source_order_id", sourceOrderId));

                await AddHistoryAsync(connection, transaction, sourceOrderId, "Bill Merged", employeeId, $"Merged into {primary.OrderNumber}.");
            }

            await RecalculateOrderTotalsAsync(connection, transaction, primaryOrderId);
            await AddHistoryAsync(connection, transaction, primaryOrderId, "Bill Merged", employeeId, $"Merged {sourceOrderIds.Count} bill(s) into this order.");
            await transaction.CommitAsync();
        }
        catch
        {
            await transaction.RollbackAsync();
            throw;
        }
    }

    public async Task AddItemToBillAsync(int orderId, int productId, int quantity, int employeeId)
    {
        if (quantity <= 0)
        {
            throw new InvalidOperationException("Quantity must be greater than zero.");
        }

        await using var connection = await OpenDatabaseConnectionAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        try
        {
            var order = await GetOrderForUpdateAsync(connection, transaction, orderId);
            EnsureBillEditable(order.Status);

            await using var productCmd = connection.CreateCommand();
            productCmd.Transaction = (MySqlTransaction)transaction;
            productCmd.CommandText = "SELECT id, name, category_id, price FROM products WHERE id = @id LIMIT 1;";
            Add(productCmd, "@id", productId);

            int foundProductId;
            string productName;
            int categoryId;
            decimal unitPrice;
            await using (var reader = await productCmd.ExecuteReaderAsync())
            {
                if (!await reader.ReadAsync())
                {
                    throw new InvalidOperationException("Selected product not found.");
                }

                foundProductId = ReadInt(reader, "id");
                productName = ReadText(reader, "name");
                categoryId = ReadInt(reader, "category_id");
                unitPrice = ReadDecimal(reader, "price");
            }

            string categoryName;
            await using (var categoryCmd = connection.CreateCommand())
            {
                categoryCmd.Transaction = (MySqlTransaction)transaction;
                categoryCmd.CommandText = "SELECT name FROM menu_categories WHERE id = @id LIMIT 1;";
                Add(categoryCmd, "@id", categoryId);
                var categoryObj = await categoryCmd.ExecuteScalarAsync();
                categoryName = categoryObj is null || categoryObj is DBNull ? "Unknown" : categoryObj.ToString() ?? "Unknown";
            }

            await ExecuteInTransactionAsync(
                connection,
                transaction,
                """
                INSERT INTO order_items (order_id, product_id, product_name, category_name, quantity, unit_price, line_total, parcel_quantity, parcel_option_id, parcel_option_name, parcel_unit_amount, notes)
                VALUES (@order_id, @product_id, @product_name, @category_name, @quantity, @unit_price, @line_total, 0, NULL, '', 0, '');
                """,
                ("@order_id", orderId),
                ("@product_id", foundProductId),
                ("@product_name", productName),
                ("@category_name", categoryName),
                ("@quantity", quantity),
                ("@unit_price", unitPrice),
                ("@line_total", decimal.Round(unitPrice * quantity, 2)));

            await RecalculateOrderTotalsAsync(connection, transaction, orderId);
            await AddHistoryAsync(connection, transaction, orderId, "Item Added", employeeId, $"Added {quantity} x {productName}.");
            await transaction.CommitAsync();
        }
        catch
        {
            await transaction.RollbackAsync();
            throw;
        }
    }

    public async Task RemoveItemFromBillAsync(int orderId, int orderItemId, int quantityToRemove, int employeeId)
    {
        if (quantityToRemove <= 0)
        {
            quantityToRemove = int.MaxValue;
        }

        await using var connection = await OpenDatabaseConnectionAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        try
        {
            var order = await GetOrderForUpdateAsync(connection, transaction, orderId);
            EnsureBillEditable(order.Status);

            await using var itemCmd = connection.CreateCommand();
            itemCmd.Transaction = (MySqlTransaction)transaction;
            itemCmd.CommandText = "SELECT id, quantity, product_name, unit_price, parcel_quantity FROM order_items WHERE id = @id AND order_id = @order_id LIMIT 1;";
            Add(itemCmd, "@id", orderItemId);
            Add(itemCmd, "@order_id", orderId);

            int currentQty;
            int currentParcelQty;
            decimal unitPrice;
            string productName;
            await using (var reader = await itemCmd.ExecuteReaderAsync())
            {
                if (!await reader.ReadAsync())
                {
                    throw new InvalidOperationException("Order item not found.");
                }

                currentQty = ReadInt(reader, "quantity");
                currentParcelQty = ReadInt(reader, "parcel_quantity");
                unitPrice = ReadDecimal(reader, "unit_price");
                productName = ReadText(reader, "product_name");
            }

            var newQty = Math.Max(0, currentQty - quantityToRemove);
            if (newQty == 0)
            {
                await ExecuteInTransactionAsync(
                    connection,
                    transaction,
                    "DELETE FROM order_items WHERE id = @id AND order_id = @order_id;",
                    ("@id", orderItemId),
                    ("@order_id", orderId));
            }
            else
            {
                var newParcelQty = Math.Min(currentParcelQty, newQty);
                await ExecuteInTransactionAsync(
                    connection,
                    transaction,
                    """
                    UPDATE order_items
                    SET quantity = @quantity,
                        line_total = @line_total,
                        parcel_quantity = @parcel_quantity
                    WHERE id = @id AND order_id = @order_id;
                    """,
                    ("@quantity", newQty),
                    ("@line_total", decimal.Round(unitPrice * newQty, 2)),
                    ("@parcel_quantity", newParcelQty),
                    ("@id", orderItemId),
                    ("@order_id", orderId));
            }

            await RecalculateOrderTotalsAsync(connection, transaction, orderId);
            await AddHistoryAsync(connection, transaction, orderId, "Item Removed", employeeId, $"Removed item {productName}.");
            await transaction.CommitAsync();
        }
        catch
        {
            await transaction.RollbackAsync();
            throw;
        }
    }

    public async Task PreloadDynamicDataAsync()
    {
        if (_cachedAppConfig != null && _cachedProductsActive != null && _cachedParcelOptionsActive != null && _cachedTables != null && _cachedDiscountOffers != null)
        {
            return;
        }

        await using var connection = await OpenDatabaseConnectionAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = """
            -- 0: AppConfig
            SELECT * FROM app_config WHERE id = 1;

            -- 1: Products
            SELECT p.*, c.name AS category_name
            FROM products p
            INNER JOIN menu_categories c ON c.id = p.category_id
            WHERE p.is_active = TRUE AND c.is_active = TRUE
            ORDER BY c.name, p.name;

            -- 2: DiscountOffers
            SELECT * FROM discount_offers ORDER BY is_active DESC, id DESC;

            -- 3: ParcelOptions
            SELECT * FROM parcel_options WHERE is_active = TRUE ORDER BY name;

            -- 4: Tables
            SELECT rt.id,
                   rt.table_name,
                   rt.seats,
                   rt.status,
                   rt.assigned_employee_id,
                   COALESCE(e.name, '') AS assigned_employee_name
            FROM restaurant_tables rt
            LEFT JOIN employees e ON e.id = rt.assigned_employee_id
            ORDER BY rt.table_name;
            """;

        await using var reader = await command.ExecuteReaderAsync();

        if (await reader.ReadAsync())
        {
            _cachedAppConfig = new AppConfig
            {
                Id = ReadInt(reader, "id"),
                AppName = ReadText(reader, "app_name"),
                LogoUrl = ReadText(reader, "logo_url"),
                HeroTitle = ReadText(reader, "hero_title"),
                HeroSubtitle = ReadText(reader, "hero_subtitle"),
                AboutContent = ReadText(reader, "about_content"),
                ServicesContent = ReadText(reader, "services_content"),
                ContactPhone = ReadText(reader, "contact_phone"),
                ContactEmail = ReadText(reader, "contact_email"),
                Address = ReadText(reader, "address"),
                UpiId = ReadText(reader, "upi_id"),
                UpiPayeeName = ReadText(reader, "upi_payee_name"),
                TaxPercent = ReadDecimal(reader, "tax_percent"),
                ServiceChargePercent = ReadDecimal(reader, "service_charge_percent"),
                DeliveryCharge = ReadDecimal(reader, "delivery_charge"),
            };
        }
        else
        {
            _cachedAppConfig = new AppConfig();
        }

        await reader.NextResultAsync();
        var products = new List<Product>();
        while (await reader.ReadAsync())
        {
            products.Add(new Product
            {
                Id = ReadInt(reader, "id"),
                CategoryId = ReadInt(reader, "category_id"),
                CategoryName = ReadText(reader, "category_name"),
                Name = ReadText(reader, "name"),
                Description = ReadText(reader, "description"),
                Price = ReadDecimal(reader, "price"),
                IsVeg = ReadBool(reader, "is_veg"),
                IsActive = ReadBool(reader, "is_active"),
                ImageUrl = ReadText(reader, "image_url")
            });
        }
        _cachedProductsActive = products;

        await reader.NextResultAsync();
        var offers = new List<DiscountOffer>();
        while (await reader.ReadAsync())
        {
            offers.Add(new DiscountOffer
            {
                Id = ReadInt(reader, "id"),
                Title = ReadText(reader, "title"),
                DiscountPercent = ReadDecimal(reader, "discount_percent"),
                StartsOn = ReadNullableDateTime(reader, "starts_on"),
                EndsOn = ReadNullableDateTime(reader, "ends_on"),
                IsActive = ReadBool(reader, "is_active")
            });
        }
        _cachedDiscountOffers = offers;

        await reader.NextResultAsync();
        var parcelOptions = new List<ParcelOption>();
        while (await reader.ReadAsync())
        {
            parcelOptions.Add(new ParcelOption
            {
                Id = ReadInt(reader, "id"),
                Name = ReadText(reader, "name"),
                Amount = ReadDecimal(reader, "amount"),
                IsActive = ReadBool(reader, "is_active")
            });
        }
        _cachedParcelOptionsActive = parcelOptions;

        await reader.NextResultAsync();
        var tables = new List<DiningTable>();
        while (await reader.ReadAsync())
        {
            tables.Add(new DiningTable
            {
                Id = ReadInt(reader, "id"),
                TableName = ReadText(reader, "table_name"),
                Seats = ReadInt(reader, "seats"),
                Status = ReadText(reader, "status"),
                AssignedEmployeeId = ReadNullableInt(reader, "assigned_employee_id"),
                AssignedEmployeeName = ReadText(reader, "assigned_employee_name")
            });
        }
        _cachedTables = tables;
    }

    public async Task<AppConfig> GetAppConfigAsync()
    {
        if (_cachedAppConfig == null)
        {
            await using var connection = await OpenDatabaseConnectionAsync();
            await using var command = connection.CreateCommand();
            command.CommandText = "SELECT * FROM app_config WHERE id = 1;";
            await using var reader = await command.ExecuteReaderAsync();

            if (await reader.ReadAsync())
            {
                _cachedAppConfig = MapAppConfig(reader);
            }
            else
            {
                _cachedAppConfig = new AppConfig();
            }
        }

        return CloneAppConfig(_cachedAppConfig);
    }

    public async Task<RazorpaySettingsStorage?> GetRazorpaySettingsAsync()
    {
        await using var connection = await OpenDatabaseConnectionAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT mode, payout_account_number, sandbox_key_id, sandbox_key_secret, live_key_id, live_key_secret FROM razorpay_settings WHERE id = 1;";
        await using var reader = await command.ExecuteReaderAsync();
        if (!await reader.ReadAsync())
        {
            return null;
        }

        return new RazorpaySettingsStorage(
            ReadText(reader, "mode"),
            ReadText(reader, "payout_account_number"),
            ReadText(reader, "sandbox_key_id"),
            ReadNullableText(reader, "sandbox_key_secret"),
            ReadText(reader, "live_key_id"),
            ReadNullableText(reader, "live_key_secret"));
    }

    public async Task SaveRazorpaySettingsAsync(RazorpaySettingsStorage settings)
    {
        await using var connection = await OpenDatabaseConnectionAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = """
            INSERT INTO razorpay_settings
                (id, mode, payout_account_number, sandbox_key_id, sandbox_key_secret, live_key_id, live_key_secret)
            VALUES
                (1, @mode, @payout_account_number, @sandbox_key_id, @sandbox_key_secret, @live_key_id, @live_key_secret)
            ON DUPLICATE KEY UPDATE
                mode = VALUES(mode),
                payout_account_number = VALUES(payout_account_number),
                sandbox_key_id = VALUES(sandbox_key_id),
                sandbox_key_secret = VALUES(sandbox_key_secret),
                live_key_id = VALUES(live_key_id),
                live_key_secret = VALUES(live_key_secret);
            """;
        Add(command, "@mode", settings.Mode);
        Add(command, "@payout_account_number", settings.PayoutAccountNumber);
        Add(command, "@sandbox_key_id", settings.SandboxKeyId);
        Add(command, "@sandbox_key_secret", settings.ProtectedSandboxKeySecret);
        Add(command, "@live_key_id", settings.LiveKeyId);
        Add(command, "@live_key_secret", settings.ProtectedLiveKeySecret);
        await command.ExecuteNonQueryAsync();
    }

    public async Task SaveAppConfigAsync(AppConfig config)
    {
        InvalidateAppConfigCache();
        await using var connection = await OpenDatabaseConnectionAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = """
            UPDATE app_config
            SET app_name = @app_name,
                logo_url = @logo_url,
                hero_title = @hero_title,
                hero_subtitle = @hero_subtitle,
                about_content = @about_content,
                services_content = @services_content,
                contact_phone = @contact_phone,
                contact_email = @contact_email,
                address = @address,
                upi_id = @upi_id,
                upi_payee_name = @upi_payee_name,
                tax_percent = @tax_percent,
                service_charge_percent = @service_charge_percent,
                delivery_charge = @delivery_charge,
                guest_parcel_ordering_enabled = @guest_parcel_ordering_enabled
            WHERE id = 1;
            """;
        Add(command, "@app_name", config.AppName);
        Add(command, "@logo_url", config.LogoUrl);
        Add(command, "@hero_title", config.HeroTitle);
        Add(command, "@hero_subtitle", config.HeroSubtitle);
        Add(command, "@about_content", config.AboutContent);
        Add(command, "@services_content", config.ServicesContent);
        Add(command, "@contact_phone", config.ContactPhone);
        Add(command, "@contact_email", config.ContactEmail);
        Add(command, "@address", config.Address);
        Add(command, "@upi_id", config.UpiId);
        Add(command, "@upi_payee_name", config.UpiPayeeName);
        Add(command, "@tax_percent", config.TaxPercent);
        Add(command, "@service_charge_percent", config.ServiceChargePercent);
        Add(command, "@delivery_charge", config.DeliveryCharge);
        Add(command, "@guest_parcel_ordering_enabled", config.GuestParcelOrderingEnabled);
        await command.ExecuteNonQueryAsync();
    }

    public async Task<PrintTemplate> GetPrintTemplateAsync()
    {
        if (_cachedPrintTemplate == null)
        {
            await using var connection = await OpenDatabaseConnectionAsync();
            await using var command = connection.CreateCommand();
            command.CommandText = "SELECT * FROM print_template WHERE id = 1;";
            await using var reader = await command.ExecuteReaderAsync();

            if (await reader.ReadAsync())
            {
                _cachedPrintTemplate = MapPrintTemplate(reader);
            }
            else
            {
                _cachedPrintTemplate = new PrintTemplate();
            }
        }

        return new PrintTemplate
        {
            Id = _cachedPrintTemplate.Id,
            HeaderText = _cachedPrintTemplate.HeaderText,
            AddressText = _cachedPrintTemplate.AddressText,
            PhoneText = _cachedPrintTemplate.PhoneText,
            FooterText = _cachedPrintTemplate.FooterText,
            ShowLogo = _cachedPrintTemplate.ShowLogo,
            LogoDataUrl = _cachedPrintTemplate.LogoDataUrl,
            PaperWidthMm = _cachedPrintTemplate.PaperWidthMm,
            FontSizePx = _cachedPrintTemplate.FontSizePx,
            ShowTaxBreakup = _cachedPrintTemplate.ShowTaxBreakup,
            ShowServiceCharge = _cachedPrintTemplate.ShowServiceCharge,
            GstinNumber = _cachedPrintTemplate.GstinNumber
        };
    }

    public async Task SavePrintTemplateAsync(PrintTemplate template)
    {
        InvalidatePrintTemplateCache();
        await using var connection = await OpenDatabaseConnectionAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = """
            INSERT INTO print_template (id, header_text, address_text, phone_text, footer_text, show_logo, logo_data_url, paper_width_mm, font_size_px, show_tax_breakup, show_service_charge, gstin_number)
            VALUES (1, @header_text, @address_text, @phone_text, @footer_text, @show_logo, @logo_data_url, @paper_width_mm, @font_size_px, @show_tax_breakup, @show_service_charge, @gstin_number)
            ON DUPLICATE KEY UPDATE
                header_text = @header_text,
                address_text = @address_text,
                phone_text = @phone_text,
                footer_text = @footer_text,
                show_logo = @show_logo,
                logo_data_url = @logo_data_url,
                paper_width_mm = @paper_width_mm,
                font_size_px = @font_size_px,
                show_tax_breakup = @show_tax_breakup,
                show_service_charge = @show_service_charge,
                gstin_number = @gstin_number;
            """;
        Add(command, "@header_text", template.HeaderText);
        Add(command, "@address_text", template.AddressText);
        Add(command, "@phone_text", template.PhoneText);
        Add(command, "@footer_text", template.FooterText);
        Add(command, "@show_logo", template.ShowLogo);
        Add(command, "@logo_data_url", template.LogoDataUrl);
        Add(command, "@paper_width_mm", template.PaperWidthMm);
        Add(command, "@font_size_px", template.FontSizePx);
        Add(command, "@show_tax_breakup", template.ShowTaxBreakup);
        Add(command, "@show_service_charge", template.ShowServiceCharge);
        Add(command, "@gstin_number", template.GstinNumber);
        await command.ExecuteNonQueryAsync();
    }

    public async Task<Employee?> SignedInEmployeeAsync()
    {
        // The person is the KarshCMS account. The first visit makes the staff record that tables, attendance and salaries belong to.
        if (_account.User == null) return null;
        var mine = (await GetEmployeesAsync()).FirstOrDefault(e => e.Username.Equals(_account.Email, StringComparison.OrdinalIgnoreCase));
        if (mine == null)
        {
            mine = new Employee { Name = _account.FullName, Username = _account.Email, Email = _account.Email, Phone = "", IsActive = true, RoleNames = [_account.Admin ? RestoRoles.SuperAdmin : _account.Manager ? RestoRoles.Manager : RestoRoles.Server] };
            await SaveRecordAsync(mine);
            mine = (await GetEmployeesAsync()).First(e => e.Id == mine.Id);
        }
        if (_account.Admin && !mine.RoleNames.Contains(RestoRoles.SuperAdmin)) mine.RoleNames.Add(RestoRoles.SuperAdmin);
        return mine.IsActive || _account.Admin ? mine : null;
    }

    public async Task<List<Employee>> GetEmployeesAsync()
    {
        if (_cachedEmployees == null)
        {
            await using var connection = await OpenDatabaseConnectionAsync();
            await using var command = connection.CreateCommand();
            command.CommandText = """
                SELECT e.id,
                       e.name,
                       e.username,
                       e.phone,
                       e.email,
                       e.salary,
                       e.is_active,
                       COALESCE(GROUP_CONCAT(DISTINCT r.name ORDER BY r.name SEPARATOR '|'), '') AS roles,
                       COALESCE(GROUP_CONCAT(DISTINCT rt.id ORDER BY rt.table_name SEPARATOR '|'), '') AS table_ids,
                       COALESCE(GROUP_CONCAT(DISTINCT rt.table_name ORDER BY rt.table_name SEPARATOR '|'), '') AS table_names
                FROM employees e
                LEFT JOIN employee_roles er ON er.employee_id = e.id
                LEFT JOIN roles r ON r.id = er.role_id
                LEFT JOIN restaurant_tables rt ON rt.assigned_employee_id = e.id
                GROUP BY e.id, e.name, e.username, e.phone, e.email, e.salary, e.is_active
                ORDER BY e.name;
                """;

            var employees = new List<Employee>();
            await using var reader = await command.ExecuteReaderAsync();
            while (await reader.ReadAsync())
            {
                employees.Add(new Employee
                {
                    Id = ReadInt(reader, "id"),
                    Name = ReadText(reader, "name"),
                    Username = ReadText(reader, "username"),
                    Phone = ReadText(reader, "phone"),
                    Email = ReadText(reader, "email"),
                    Salary = ReadDecimal(reader, "salary"),
                    IsActive = ReadBool(reader, "is_active"),
                    RoleNames = SplitText(ReadText(reader, "roles")),
                    AssignedTableIds = SplitText(ReadText(reader, "table_ids")).Select(int.Parse).ToList(),
                    AssignedTableNames = SplitText(ReadText(reader, "table_names"))
                });
            }
            _cachedEmployees = employees;
        }

        return _cachedEmployees.Select(CloneEmployee).ToList();
    }

    /// <summary>Saves a member of staff. A new one also gets a KarshCMS account, and an email to choose a password.</summary>
    public async Task SaveEmployeeAsync(Employee employee)
    {
        if (string.IsNullOrWhiteSpace(employee.Email)) throw new InvalidOperationException("Enter the person's email address. They sign in with it.");
        employee.Email = employee.Email.Trim().ToLowerInvariant();
        var known = employee.Id == 0 ? null : (await GetEmployeesAsync()).FirstOrDefault(e => e.Id == employee.Id);
        if (known?.Username == "server") { await SaveRecordAsync(employee); return; }
        if ((known == null || !known.Email.Equals(employee.Email, StringComparison.OrdinalIgnoreCase)) && await _account.PersonAsync(employee.Email) == 0)
            try { await _people.Save(_account.Module, "krest", new CatalogList("users", []), 0, new() { ["Name"] = employee.Name, ["Email"] = employee.Email, ["Role"] = employee.RoleNames.Contains(RestoRoles.SuperAdmin) ? "Admin" : employee.RoleNames.Contains(RestoRoles.Manager) ? "Manager" : "Staff" }); }
            catch (KarshCMS.Core.Engine.UserError e) { throw new InvalidOperationException(e.Message); }
        employee.Username = employee.Email;
        await SaveRecordAsync(employee);
    }

    private async Task SaveRecordAsync(Employee employee)
    {
        InvalidateEmployeeCache();
        await using var connection = await OpenDatabaseConnectionAsync();
        await using var transaction = await connection.BeginTransactionAsync();

        try
        {
            if (employee.Id == 0)
            {
                await using var insert = connection.CreateCommand();
                insert.Transaction = transaction;
                insert.CommandText = """
                    INSERT INTO employees (name, username, password_hash, phone, email, salary, is_active)
                    VALUES (@name, @username, @password_hash, @phone, @email, @salary, @is_active);
                    SELECT LAST_INSERT_ID();
                    """;
                Add(insert, "@name", employee.Name.Trim());
                Add(insert, "@username", employee.Username.Trim());
                Add(insert, "@password_hash", "-");
                Add(insert, "@phone", employee.Phone);
                Add(insert, "@email", employee.Email);
                Add(insert, "@salary", employee.Salary);
                Add(insert, "@is_active", employee.IsActive);
                employee.Id = Convert.ToInt32(await insert.ExecuteScalarAsync());
            }
            else
            {
                await using var update = connection.CreateCommand();
                update.Transaction = transaction;
                update.CommandText = true
                    ? """
                        UPDATE employees
                        SET name = @name,
                            username = @username,
                            phone = @phone,
                            email = @email,
                            salary = @salary,
                            is_active = @is_active
                        WHERE id = @id;
                        """
                    : """
                        UPDATE employees
                        SET name = @name,
                            username = @username,
                            password_hash = @password_hash,
                            phone = @phone,
                            email = @email,
                            salary = @salary,
                            is_active = @is_active
                        WHERE id = @id;
                        """;
                Add(update, "@id", employee.Id);
                Add(update, "@name", employee.Name.Trim());
                Add(update, "@username", employee.Username.Trim());
                Add(update, "@phone", employee.Phone);
                Add(update, "@email", employee.Email);
                Add(update, "@salary", employee.Salary);
                Add(update, "@is_active", employee.IsActive);
                await update.ExecuteNonQueryAsync();
            }

            await ExecuteInTransactionAsync(connection, transaction, "DELETE FROM employee_roles WHERE employee_id = @employee_id;", ("@employee_id", employee.Id));

            foreach (var role in employee.RoleNames.Distinct(StringComparer.OrdinalIgnoreCase))
            {
                await ExecuteInTransactionAsync(
                    connection,
                    transaction,
                    """
                    INSERT IGNORE INTO employee_roles (employee_id, role_id)
                    SELECT @employee_id, id FROM roles WHERE name = @role;
                    """,
                    ("@employee_id", employee.Id),
                    ("@role", role));
            }

            await ExecuteInTransactionAsync(connection, transaction, "UPDATE restaurant_tables SET assigned_employee_id = NULL WHERE assigned_employee_id = @employee_id;", ("@employee_id", employee.Id));

            foreach (var tableId in employee.AssignedTableIds.Distinct())
            {
                await ExecuteInTransactionAsync(
                    connection,
                    transaction,
                    "UPDATE restaurant_tables SET assigned_employee_id = @employee_id WHERE id = @table_id;",
                    ("@employee_id", employee.Id),
                    ("@table_id", tableId));
            }

            await transaction.CommitAsync();
        }
        catch
        {
            await transaction.RollbackAsync();
            throw;
        }
    }

    public async Task<List<DiningTable>> GetTablesAsync()
    {
        if (_cachedTables == null)
        {
            await using var connection = await OpenDatabaseConnectionAsync();
            await using var command = connection.CreateCommand();
            command.CommandText = """
                SELECT rt.id,
                       rt.table_name,
                       rt.seats,
                       rt.status,
                       rt.assigned_employee_id,
                       COALESCE(e.name, '') AS assigned_employee_name
                FROM restaurant_tables rt
                LEFT JOIN employees e ON e.id = rt.assigned_employee_id
                ORDER BY rt.table_name;
                """;

            var tables = new List<DiningTable>();
            await using var reader = await command.ExecuteReaderAsync();
            while (await reader.ReadAsync())
            {
                tables.Add(new DiningTable
                {
                    Id = ReadInt(reader, "id"),
                    TableName = ReadText(reader, "table_name"),
                    Seats = ReadInt(reader, "seats"),
                    Status = ReadText(reader, "status"),
                    AssignedEmployeeId = ReadNullableInt(reader, "assigned_employee_id"),
                    AssignedEmployeeName = ReadText(reader, "assigned_employee_name")
                });
            }
            _cachedTables = tables;
        }

        return _cachedTables.Select(CloneDiningTable).ToList();
    }

    public async Task SaveTableAsync(DiningTable table)
    {
        InvalidateTablesCache();
        await using var connection = await OpenDatabaseConnectionAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = table.Id == 0
            ? """
                INSERT INTO restaurant_tables (table_name, seats, status, assigned_employee_id)
                VALUES (@table_name, @seats, @status, @assigned_employee_id);
                """
            : """
                UPDATE restaurant_tables
                SET table_name = @table_name,
                    seats = @seats,
                    status = @status,
                    assigned_employee_id = @assigned_employee_id
                WHERE id = @id;
                """;
        Add(command, "@id", table.Id);
        Add(command, "@table_name", table.TableName.Trim());
        Add(command, "@seats", table.Seats);
        Add(command, "@status", table.Status);
        Add(command, "@assigned_employee_id", table.AssignedEmployeeId);
        await command.ExecuteNonQueryAsync();
    }

    public async Task<TableReservation> CreateTableReservationAsync(TableReservation reservation)
    {
        if (string.IsNullOrWhiteSpace(reservation.GuestName) || string.IsNullOrWhiteSpace(reservation.GuestPhone))
        {
            throw new InvalidOperationException("Guest name and phone are required.");
        }

        if (reservation.GuestName.Trim().Length > 160 || reservation.GuestPhone.Trim().Length > 40)
        {
            throw new InvalidOperationException("Name must be at most 160 characters and phone at most 40 characters.");
        }

        if (reservation.ReservationAt <= DateTime.Now)
        {
            throw new InvalidOperationException("Please choose a future reservation time.");
        }

        if (reservation.GuestCount is < 1 or > 50)
        {
            throw new InvalidOperationException("Guest count must be between 1 and 50.");
        }

        if (reservation.TableId.HasValue)
        {
            await using var validationConnection = await OpenDatabaseConnectionAsync();
            await using var validationCommand = validationConnection.CreateCommand();
            validationCommand.CommandText = "SELECT seats FROM restaurant_tables WHERE id = @table_id;";
            Add(validationCommand, "@table_id", reservation.TableId.Value);
            var seatsValue = await validationCommand.ExecuteScalarAsync();
            if (seatsValue is null)
            {
                throw new InvalidOperationException("The selected table does not exist.");
            }

            if (reservation.GuestCount > Convert.ToInt32(seatsValue))
            {
                throw new InvalidOperationException("Guest count exceeds the selected table's seating capacity.");
            }
        }

        await using var connection = await OpenDatabaseConnectionAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = """
            INSERT INTO table_reservations
                (table_id, guest_name, guest_phone, reservation_at, guest_count, notes, status)
            VALUES
                (@table_id, @guest_name, @guest_phone, @reservation_at, @guest_count, @notes, 'Pending');
            """;
        Add(command, "@table_id", reservation.TableId);
        Add(command, "@guest_name", reservation.GuestName.Trim());
        Add(command, "@guest_phone", reservation.GuestPhone.Trim());
        Add(command, "@reservation_at", reservation.ReservationAt);
        Add(command, "@guest_count", reservation.GuestCount);
        Add(command, "@notes", string.IsNullOrWhiteSpace(reservation.Notes) ? null : reservation.Notes.Trim());

        await command.ExecuteNonQueryAsync();
        reservation.Id = checked((int)command.LastInsertedId);
        reservation.Status = "Pending";
        reservation.CreatedAt = DateTime.Now;
        return reservation;
    }

    public async Task<List<TableReservation>> GetTableReservationsAsync(int? assignedEmployeeId = null, bool pendingOnly = false)
    {
        await using var connection = await OpenDatabaseConnectionAsync();
        await using var command = connection.CreateCommand();
        var filters = new List<string>();
        if (assignedEmployeeId.HasValue)
        {
            filters.Add("tr.assigned_employee_id = @assigned_employee_id AND tr.status = 'Confirmed'");
            Add(command, "@assigned_employee_id", assignedEmployeeId.Value);
        }
        else if (pendingOnly)
        {
            filters.Add("tr.status = 'Pending'");
        }

        command.CommandText = $"""
            SELECT tr.id,
                   tr.table_id,
                   COALESCE(rt.table_name, '') AS table_name,
                   tr.assigned_employee_id,
                   COALESCE(e.name, '') AS assigned_employee_name,
                   tr.guest_name,
                   tr.guest_phone,
                   tr.reservation_at,
                   tr.guest_count,
                   COALESCE(tr.notes, '') AS notes,
                   tr.status,
                   tr.created_at
            FROM table_reservations tr
            LEFT JOIN restaurant_tables rt ON rt.id = tr.table_id
            LEFT JOIN employees e ON e.id = tr.assigned_employee_id
            {(filters.Count == 0 ? "" : $"WHERE {string.Join(" AND ", filters)}")}
            ORDER BY tr.reservation_at, tr.created_at;
            """;

        var reservations = new List<TableReservation>();
        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            reservations.Add(new TableReservation
            {
                Id = ReadInt(reader, "id"),
                TableId = ReadNullableInt(reader, "table_id"),
                TableName = ReadText(reader, "table_name"),
                AssignedEmployeeId = ReadNullableInt(reader, "assigned_employee_id"),
                AssignedEmployeeName = ReadText(reader, "assigned_employee_name"),
                GuestName = ReadText(reader, "guest_name"),
                GuestPhone = ReadText(reader, "guest_phone"),
                ReservationAt = ReadDateTime(reader, "reservation_at"),
                GuestCount = ReadInt(reader, "guest_count"),
                Notes = ReadText(reader, "notes"),
                Status = ReadText(reader, "status"),
                CreatedAt = ReadDateTime(reader, "created_at")
            });
        }

        return reservations;
    }

    public async Task AssignTableReservationAsync(int reservationId, int tableId, int serverEmployeeId)
    {
        await using var connection = await OpenDatabaseConnectionAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        try
        {
            int guestCount;
            string reservationStatus;
            await using (var reservationCommand = connection.CreateCommand())
            {
                reservationCommand.Transaction = transaction;
                reservationCommand.CommandText = "SELECT guest_count, status FROM table_reservations WHERE id = @reservation_id FOR UPDATE;";
                Add(reservationCommand, "@reservation_id", reservationId);
                await using var reader = await reservationCommand.ExecuteReaderAsync();
                if (!await reader.ReadAsync())
                {
                    throw new InvalidOperationException("Reservation not found.");
                }

                guestCount = ReadInt(reader, "guest_count");
                reservationStatus = ReadText(reader, "status");
            }

            if (!string.Equals(reservationStatus, "Pending", StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException("This reservation has already been assigned.");
            }

            int tableSeats;
            string tableStatus;
            await using (var tableCommand = connection.CreateCommand())
            {
                tableCommand.Transaction = transaction;
                tableCommand.CommandText = "SELECT seats, status FROM restaurant_tables WHERE id = @table_id FOR UPDATE;";
                Add(tableCommand, "@table_id", tableId);
                await using var reader = await tableCommand.ExecuteReaderAsync();
                if (!await reader.ReadAsync())
                {
                    throw new InvalidOperationException("The selected table does not exist.");
                }

                tableSeats = ReadInt(reader, "seats");
                tableStatus = ReadText(reader, "status");
            }

            if (guestCount > tableSeats)
            {
                throw new InvalidOperationException("Guest count exceeds the selected table's seating capacity.");
            }

            if (!string.Equals(tableStatus, "Available", StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException("The selected table is no longer available.");
            }

            await using (var serverCommand = connection.CreateCommand())
            {
                serverCommand.Transaction = transaction;
                serverCommand.CommandText = """
                    SELECT COUNT(*)
                    FROM employees e
                    INNER JOIN employee_roles er ON er.employee_id = e.id
                    INNER JOIN roles r ON r.id = er.role_id
                    WHERE e.id = @employee_id
                      AND e.is_active = TRUE
                      AND r.name = @role_name;
                    """;
                Add(serverCommand, "@employee_id", serverEmployeeId);
                Add(serverCommand, "@role_name", RestoRoles.Server);
                if (Convert.ToInt32(await serverCommand.ExecuteScalarAsync() ?? 0) == 0)
                {
                    throw new InvalidOperationException("Choose an active employee with the Server role.");
                }
            }

            await ExecuteInTransactionAsync(
                connection,
                transaction,
                """
                UPDATE restaurant_tables
                SET status = 'Reserved', assigned_employee_id = @employee_id
                WHERE id = @table_id;
                """,
                ("@employee_id", serverEmployeeId),
                ("@table_id", tableId));
            await ExecuteInTransactionAsync(
                connection,
                transaction,
                """
                UPDATE table_reservations
                SET table_id = @table_id,
                    assigned_employee_id = @employee_id,
                    status = 'Confirmed'
                WHERE id = @reservation_id AND status = 'Pending';
                """,
                ("@table_id", tableId),
                ("@employee_id", serverEmployeeId),
                ("@reservation_id", reservationId));

            await transaction.CommitAsync();
            InvalidateTablesCache();
        }
        catch
        {
            await transaction.RollbackAsync();
            throw;
        }
    }

    public async Task<List<MenuCategory>> GetCategoriesAsync(bool activeOnly = false)
    {
        if (activeOnly)
        {
            if (_cachedCategoriesActive == null)
            {
                await using var connection = await OpenDatabaseConnectionAsync();
                await using var command = connection.CreateCommand();
                command.CommandText = "SELECT * FROM menu_categories WHERE is_active = TRUE ORDER BY name;";

                var categories = new List<MenuCategory>();
                await using var reader = await command.ExecuteReaderAsync();
                while (await reader.ReadAsync())
                {
                    categories.Add(new MenuCategory
                    {
                        Id = ReadInt(reader, "id"),
                        Name = ReadText(reader, "name"),
                        Description = ReadText(reader, "description"),
                        IsActive = ReadBool(reader, "is_active")
                    });
                }
                _cachedCategoriesActive = categories;
            }
            return _cachedCategoriesActive.Select(CloneCategory).ToList();
        }
        else
        {
            if (_cachedCategoriesAll == null)
            {
                await using var connection = await OpenDatabaseConnectionAsync();
                await using var command = connection.CreateCommand();
                command.CommandText = "SELECT * FROM menu_categories ORDER BY name;";

                var categories = new List<MenuCategory>();
                await using var reader = await command.ExecuteReaderAsync();
                while (await reader.ReadAsync())
                {
                    categories.Add(new MenuCategory
                    {
                        Id = ReadInt(reader, "id"),
                        Name = ReadText(reader, "name"),
                        Description = ReadText(reader, "description"),
                        IsActive = ReadBool(reader, "is_active")
                    });
                }
                _cachedCategoriesAll = categories;
            }
            return _cachedCategoriesAll.Select(CloneCategory).ToList();
        }
    }

    public async Task SaveCategoryAsync(MenuCategory category)
    {
        InvalidateCategoryCache();
        await using var connection = await OpenDatabaseConnectionAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = category.Id == 0
            ? """
                INSERT INTO menu_categories (name, description, is_active)
                VALUES (@name, @description, @is_active);
                """
            : """
                UPDATE menu_categories
                SET name = @name,
                    description = @description,
                    is_active = @is_active
                WHERE id = @id;
                """;
        Add(command, "@id", category.Id);
        Add(command, "@name", category.Name.Trim());
        Add(command, "@description", category.Description);
        Add(command, "@is_active", category.IsActive);
        await command.ExecuteNonQueryAsync();
    }

    public async Task DeleteTableAsync(int id)
    {
        InvalidateTablesCache();
        await using var connection = await OpenDatabaseConnectionAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = "DELETE FROM restaurant_tables WHERE id = @id;";
        Add(command, "@id", id);
        await command.ExecuteNonQueryAsync();
    }

    public async Task DeleteCategoryAsync(int id)
    {
        InvalidateCategoryCache();
        await using var connection = await OpenDatabaseConnectionAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = "DELETE FROM menu_categories WHERE id = @id;";
        Add(command, "@id", id);
        await command.ExecuteNonQueryAsync();
    }

    public async Task DeleteProductAsync(int id)
    {
        InvalidateProductCache();
        await using var connection = await OpenDatabaseConnectionAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = "DELETE FROM products WHERE id = @id;";
        Add(command, "@id", id);
        await command.ExecuteNonQueryAsync();
    }

    public async Task<(int DeletedCount, int FailedCount)> DeleteCategoriesAsync(IEnumerable<int> ids)
    {
        int deleted = 0;
        int failed = 0;
        foreach (var id in ids)
        {
            try
            {
                await DeleteCategoryAsync(id);
                deleted++;
            }
            catch
            {
                failed++;
            }
        }
        return (deleted, failed);
    }

    public async Task<(int DeletedCount, int FailedCount)> DeleteProductsAsync(IEnumerable<int> ids)
    {
        int deleted = 0;
        int failed = 0;
        foreach (var id in ids)
        {
            try
            {
                await DeleteProductAsync(id);
                deleted++;
            }
            catch
            {
                failed++;
            }
        }
        return (deleted, failed);
    }

    public async Task DeleteEmployeeAsync(int id)
    {
        InvalidateEmployeeCache();
        await using var connection = await OpenDatabaseConnectionAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = "DELETE FROM employees WHERE id = @id;";
        Add(command, "@id", id);
        await command.ExecuteNonQueryAsync();
    }

    public async Task DeleteParcelOptionAsync(int id)
    {
        InvalidateParcelOptionsCache();
        await using var connection = await OpenDatabaseConnectionAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = "DELETE FROM parcel_options WHERE id = @id;";
        Add(command, "@id", id);
        await command.ExecuteNonQueryAsync();
    }

    public async Task DeleteSalaryPaymentAsync(int id)
    {
        await using var connection = await OpenDatabaseConnectionAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = "DELETE FROM salary_payments WHERE id = @id;";
        Add(command, "@id", id);
        await command.ExecuteNonQueryAsync();
    }


    public async Task<List<Product>> GetProductsAsync(bool activeOnly = false)
    {
        if (activeOnly)
        {
            if (_cachedProductsActive == null)
            {
                await using var connection = await OpenDatabaseConnectionAsync();
                await using var command = connection.CreateCommand();
                command.CommandText = """
                    SELECT p.*, c.name AS category_name
                    FROM products p
                    INNER JOIN menu_categories c ON c.id = p.category_id
                    WHERE p.is_active = TRUE AND c.is_active = TRUE
                    ORDER BY c.name, p.name;
                    """;

                var products = new List<Product>();
                await using var reader = await command.ExecuteReaderAsync();
                while (await reader.ReadAsync())
                {
                    products.Add(new Product
                    {
                        Id = ReadInt(reader, "id"),
                        CategoryId = ReadInt(reader, "category_id"),
                        CategoryName = ReadText(reader, "category_name"),
                        Name = ReadText(reader, "name"),
                        Description = ReadText(reader, "description"),
                        Price = ReadDecimal(reader, "price"),
                        IsVeg = ReadBool(reader, "is_veg"),
                        IsActive = ReadBool(reader, "is_active"),
                        ImageUrl = ReadText(reader, "image_url")
                    });
                }
                _cachedProductsActive = products;
            }
            return _cachedProductsActive.Select(CloneProduct).ToList();
        }
        else
        {
            if (_cachedProductsAll == null)
            {
                await using var connection = await OpenDatabaseConnectionAsync();
                await using var command = connection.CreateCommand();
                command.CommandText = """
                    SELECT p.*, c.name AS category_name
                    FROM products p
                    INNER JOIN menu_categories c ON c.id = p.category_id
                    ORDER BY c.name, p.name;
                    """;

                var products = new List<Product>();
                await using var reader = await command.ExecuteReaderAsync();
                while (await reader.ReadAsync())
                {
                    products.Add(new Product
                    {
                        Id = ReadInt(reader, "id"),
                        CategoryId = ReadInt(reader, "category_id"),
                        CategoryName = ReadText(reader, "category_name"),
                        Name = ReadText(reader, "name"),
                        Description = ReadText(reader, "description"),
                        Price = ReadDecimal(reader, "price"),
                        IsVeg = ReadBool(reader, "is_veg"),
                        IsActive = ReadBool(reader, "is_active"),
                        ImageUrl = ReadText(reader, "image_url")
                    });
                }
                _cachedProductsAll = products;
            }
            return _cachedProductsAll.Select(CloneProduct).ToList();
        }
    }

    public async Task SaveProductAsync(Product product)
    {
        InvalidateProductCache();
        await using var connection = await OpenDatabaseConnectionAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = product.Id == 0
            ? """
                INSERT INTO products (category_id, name, description, price, is_veg, is_active, image_url)
                VALUES (@category_id, @name, @description, @price, @is_veg, @is_active, @image_url);
                """
            : """
                UPDATE products
                SET category_id = @category_id,
                    name = @name,
                    description = @description,
                    price = @price,
                    is_veg = @is_veg,
                    is_active = @is_active,
                    image_url = @image_url
                WHERE id = @id;
                """;
        Add(command, "@id", product.Id);
        Add(command, "@category_id", product.CategoryId);
        Add(command, "@name", product.Name.Trim());
        Add(command, "@description", product.Description);
        Add(command, "@price", product.Price);
        Add(command, "@is_veg", product.IsVeg);
        Add(command, "@is_active", product.IsActive);
        Add(command, "@image_url", product.ImageUrl);
        await command.ExecuteNonQueryAsync();
    }

    public async Task<List<DiscountOffer>> GetDiscountOffersAsync()
    {
        if (_cachedDiscountOffers == null)
        {
            await using var connection = await OpenDatabaseConnectionAsync();
            await using var command = connection.CreateCommand();
            command.CommandText = "SELECT * FROM discount_offers ORDER BY is_active DESC, id DESC;";

            var offers = new List<DiscountOffer>();
            await using var reader = await command.ExecuteReaderAsync();
            while (await reader.ReadAsync())
            {
                offers.Add(new DiscountOffer
                {
                    Id = ReadInt(reader, "id"),
                    Title = ReadText(reader, "title"),
                    DiscountPercent = ReadDecimal(reader, "discount_percent"),
                    StartsOn = ReadNullableDateTime(reader, "starts_on"),
                    EndsOn = ReadNullableDateTime(reader, "ends_on"),
                    IsActive = ReadBool(reader, "is_active")
                });
            }
            _cachedDiscountOffers = offers;
        }

        return _cachedDiscountOffers.Select(CloneDiscountOffer).ToList();
    }

    public async Task SaveDiscountOfferAsync(DiscountOffer offer)
    {
        InvalidateDiscountOffersCache();
        await using var connection = await OpenDatabaseConnectionAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = offer.Id == 0
            ? """
                INSERT INTO discount_offers (title, discount_percent, starts_on, ends_on, is_active)
                VALUES (@title, @discount_percent, @starts_on, @ends_on, @is_active);
                """
            : """
                UPDATE discount_offers
                SET title = @title,
                    discount_percent = @discount_percent,
                    starts_on = @starts_on,
                    ends_on = @ends_on,
                    is_active = @is_active
                WHERE id = @id;
                """;
        Add(command, "@id", offer.Id);
        Add(command, "@title", offer.Title.Trim());
        Add(command, "@discount_percent", offer.DiscountPercent);
        Add(command, "@starts_on", offer.StartsOn?.Date);
        Add(command, "@ends_on", offer.EndsOn?.Date);
        Add(command, "@is_active", offer.IsActive);
        await command.ExecuteNonQueryAsync();
    }

    public async Task<List<ParcelOption>> GetParcelOptionsAsync(bool activeOnly = false)
    {
        if (activeOnly)
        {
            if (_cachedParcelOptionsActive == null)
            {
                await using var connection = await OpenDatabaseConnectionAsync();
                await using var command = connection.CreateCommand();
                command.CommandText = "SELECT * FROM parcel_options WHERE is_active = TRUE ORDER BY amount, name;";

                var options = new List<ParcelOption>();
                await using var reader = await command.ExecuteReaderAsync();
                while (await reader.ReadAsync())
                {
                    options.Add(new ParcelOption
                    {
                        Id = ReadInt(reader, "id"),
                        Name = ReadText(reader, "name"),
                        Amount = ReadDecimal(reader, "amount"),
                        IsActive = ReadBool(reader, "is_active")
                    });
                }
                _cachedParcelOptionsActive = options;
            }
            return _cachedParcelOptionsActive.Select(CloneParcelOption).ToList();
        }
        else
        {
            if (_cachedParcelOptionsAll == null)
            {
                await using var connection = await OpenDatabaseConnectionAsync();
                await using var command = connection.CreateCommand();
                command.CommandText = "SELECT * FROM parcel_options ORDER BY is_active DESC, amount, name;";

                var options = new List<ParcelOption>();
                await using var reader = await command.ExecuteReaderAsync();
                while (await reader.ReadAsync())
                {
                    options.Add(new ParcelOption
                    {
                        Id = ReadInt(reader, "id"),
                        Name = ReadText(reader, "name"),
                        Amount = ReadDecimal(reader, "amount"),
                        IsActive = ReadBool(reader, "is_active")
                    });
                }
                _cachedParcelOptionsAll = options;
            }
            return _cachedParcelOptionsAll.Select(CloneParcelOption).ToList();
        }
    }

    public async Task SaveParcelOptionAsync(ParcelOption option)
    {
        InvalidateParcelOptionsCache();
        await using var connection = await OpenDatabaseConnectionAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = option.Id == 0
            ? """
                INSERT INTO parcel_options (name, amount, is_active)
                VALUES (@name, @amount, @is_active);
                """
            : """
                UPDATE parcel_options
                SET name = @name,
                    amount = @amount,
                    is_active = @is_active
                WHERE id = @id;
                """;
        Add(command, "@id", option.Id);
        Add(command, "@name", option.Name.Trim());
        Add(command, "@amount", option.Amount);
        Add(command, "@is_active", option.IsActive);
        await command.ExecuteNonQueryAsync();
    }

    public async Task<List<AttendanceRecord>> GetAttendanceAsync(DateTime date)
    {
        await using var connection = await OpenDatabaseConnectionAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT a.*, e.name AS employee_name
            FROM attendance_records a
            INNER JOIN employees e ON e.id = a.employee_id
            WHERE a.attendance_date = @attendance_date
            ORDER BY e.name;
            """;
        Add(command, "@attendance_date", date.Date);

        var attendance = new List<AttendanceRecord>();
        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            attendance.Add(new AttendanceRecord
            {
                Id = ReadInt(reader, "id"),
                EmployeeId = ReadInt(reader, "employee_id"),
                EmployeeName = ReadText(reader, "employee_name"),
                AttendanceDate = ReadDateTime(reader, "attendance_date"),
                Status = ReadText(reader, "status"),
                CheckIn = ReadNullableTime(reader, "check_in"),
                CheckOut = ReadNullableTime(reader, "check_out"),
                Notes = ReadText(reader, "notes")
            });
        }

        return attendance;
    }

    public async Task SaveAttendanceAsync(AttendanceRecord attendance)
    {
        await using var connection = await OpenDatabaseConnectionAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = """
            INSERT INTO attendance_records (employee_id, attendance_date, status, check_in, check_out, notes)
            VALUES (@employee_id, @attendance_date, @status, @check_in, @check_out, @notes)
            ON DUPLICATE KEY UPDATE status = VALUES(status),
                                    check_in = VALUES(check_in),
                                    check_out = VALUES(check_out),
                                    notes = VALUES(notes);
            """;
        Add(command, "@employee_id", attendance.EmployeeId);
        Add(command, "@attendance_date", attendance.AttendanceDate.Date);
        Add(command, "@status", attendance.Status);
        Add(command, "@check_in", attendance.CheckIn);
        Add(command, "@check_out", attendance.CheckOut);
        Add(command, "@notes", attendance.Notes);
        await command.ExecuteNonQueryAsync();
    }

    public async Task<List<SalaryPayment>> GetSalaryPaymentsAsync()
    {
        await using var connection = await OpenDatabaseConnectionAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT s.*, e.name AS employee_name
            FROM salary_payments s
            INNER JOIN employees e ON e.id = s.employee_id
            ORDER BY s.paid_on DESC, e.name;
            """;

        var salaries = new List<SalaryPayment>();
        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            salaries.Add(new SalaryPayment
            {
                Id = ReadInt(reader, "id"),
                EmployeeId = ReadInt(reader, "employee_id"),
                EmployeeName = ReadText(reader, "employee_name"),
                SalaryMonth = ReadDateTime(reader, "salary_month"),
                GrossSalary = ReadDecimal(reader, "gross_salary"),
                Deductions = ReadDecimal(reader, "deductions"),
                NetPaid = ReadDecimal(reader, "net_paid"),
                PaidOn = ReadDateTime(reader, "paid_on"),
                Notes = ReadText(reader, "notes")
            });
        }

        return salaries;
    }

    public async Task SaveSalaryPaymentAsync(SalaryPayment salary)
    {
        await using var connection = await OpenDatabaseConnectionAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = salary.Id == 0
            ? """
                INSERT INTO salary_payments (employee_id, salary_month, gross_salary, deductions, net_paid, paid_on, notes)
                VALUES (@employee_id, @salary_month, @gross_salary, @deductions, @net_paid, @paid_on, @notes);
                """
            : """
                UPDATE salary_payments
                SET employee_id = @employee_id,
                    salary_month = @salary_month,
                    gross_salary = @gross_salary,
                    deductions = @deductions,
                    net_paid = @net_paid,
                    paid_on = @paid_on,
                    notes = @notes
                WHERE id = @id;
                """;
        Add(command, "@id", salary.Id);
        Add(command, "@employee_id", salary.EmployeeId);
        Add(command, "@salary_month", new DateTime(salary.SalaryMonth.Year, salary.SalaryMonth.Month, 1));
        Add(command, "@gross_salary", salary.GrossSalary);
        Add(command, "@deductions", salary.Deductions);
        Add(command, "@net_paid", salary.NetPaid);
        Add(command, "@paid_on", salary.PaidOn.Date);
        Add(command, "@notes", salary.Notes);
        await command.ExecuteNonQueryAsync();
    }

    public async Task<RestaurantOrder> CreateOrderAsync(int serverEmployeeId, int tableId, IReadOnlyCollection<OrderDraftItem> draftItems, string customerName = "", string customerPhone = "", string customerEmail = "", string initialStatus = OrderStatuses.Confirmed, int? reservationId = null)
    {
        var config = await GetAppConfigAsync();
        var activeProducts = await GetProductsAsync(activeOnly: true);
        var productMap = activeProducts.ToDictionary(product => product.Id);
        var parcelOptions = await GetParcelOptionsAsync(activeOnly: true);
        var parcelOptionMap = parcelOptions.ToDictionary(option => option.Id);

        var items = draftItems
            .Where(item => item.Quantity > 0 && productMap.ContainsKey(item.ProductId))
            .Select(item =>
            {
                var product = productMap[item.ProductId];
                var parcelOptionId = item.ParcelOptionId;
                var parcelOption = parcelOptionId.HasValue && parcelOptionMap.TryGetValue(parcelOptionId.Value, out var found)
                    ? found
                    : null;

                return new OrderDraftItem
                {
                    ProductId = product.Id,
                    ProductName = product.Name,
                    CategoryName = product.CategoryName,
                    Quantity = item.Quantity,
                    UnitPrice = product.Price,
                    ParcelQuantity = Math.Max(0, item.ParcelQuantity),
                    ParcelOptionId = parcelOption?.Id,
                    Notes = item.Notes
                };
            })
            .ToList();

        if (items.Count == 0)
        {
            throw new InvalidOperationException("Select at least one menu item before confirming the order.");
        }

        var subtotal = items.Sum(item => item.LineTotal);
        var parcelAmount = decimal.Round(
            draftItems.Sum(item =>
            {
                if (item.ParcelQuantity <= 0 || item.ParcelOptionId is null)
                {
                    return 0m;
                }

                return parcelOptionMap.TryGetValue(item.ParcelOptionId.Value, out var option)
                    ? option.Amount * Math.Max(0, item.ParcelQuantity)
                    : 0m;
            }),
            2);
        var discountPercent = await GetActiveDiscountPercentAsync();
        var discountAmount = decimal.Round(subtotal * discountPercent / 100, 2);
        var taxableAmount = Math.Max(0, subtotal - discountAmount) + parcelAmount;
        var taxAmount = decimal.Round(taxableAmount * config.TaxPercent / 100, 2);
        var serviceCharge = decimal.Round(taxableAmount * config.ServiceChargePercent / 100, 2);
        var deliveryTableId = await GetOnlineDeliveryTableIdAsync();
        var deliveryCharge = (tableId == deliveryTableId) ? config.DeliveryCharge : 0m;
        var total = decimal.Round(taxableAmount + taxAmount + serviceCharge + deliveryCharge, 2);
        var orderNumber = $"RB{DateTime.Now:yyyyMMddHHmmssfff}";

        await using var connection = await OpenDatabaseConnectionAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        try
        {
            if (reservationId.HasValue)
            {
                await using var reservationCommand = connection.CreateCommand();
                reservationCommand.Transaction = transaction;
                reservationCommand.CommandText = """
                    SELECT table_id, assigned_employee_id, status
                    FROM table_reservations
                    WHERE id = @reservation_id
                    FOR UPDATE;
                    """;
                Add(reservationCommand, "@reservation_id", reservationId.Value);
                await using var reservationReader = await reservationCommand.ExecuteReaderAsync();
                if (!await reservationReader.ReadAsync()
                    || ReadNullableInt(reservationReader, "table_id") != tableId
                    || ReadNullableInt(reservationReader, "assigned_employee_id") != serverEmployeeId
                    || !string.Equals(ReadText(reservationReader, "status"), "Confirmed", StringComparison.OrdinalIgnoreCase))
                {
                    throw new InvalidOperationException("This reservation is no longer assigned to you. Refresh the reservation list and try again.");
                }
            }

            if (initialStatus == OrderStatuses.PaymentPending)
            {
                await using var tableCheck = connection.CreateCommand();
                tableCheck.Transaction = transaction;
                tableCheck.CommandText = "SELECT table_name, status FROM restaurant_tables WHERE id = @table_id FOR UPDATE;";
                Add(tableCheck, "@table_id", tableId);
                await using var tableReader = await tableCheck.ExecuteReaderAsync();
                if (!await tableReader.ReadAsync())
                {
                    throw new InvalidOperationException("The selected table does not exist.");
                }

                var tableName = ReadText(tableReader, "table_name");
                var tableStatus = ReadText(tableReader, "status");
                if (!tableName.Equals("Parcel Counter", StringComparison.OrdinalIgnoreCase)
                    && !tableName.Equals("Online Delivery", StringComparison.OrdinalIgnoreCase)
                    && !tableStatus.Equals("Available", StringComparison.OrdinalIgnoreCase))
                {
                    throw new InvalidOperationException("The selected table is no longer available. Please choose another table.");
                }
            }

            await using var insertOrder = connection.CreateCommand();
            insertOrder.Transaction = transaction;
            insertOrder.CommandText = """
                INSERT INTO orders
                    (order_number, table_id, server_employee_id, status, sub_total, discount_amount, parcel_amount, tax_amount, service_charge_amount, delivery_charge, total_amount, customer_name, customer_phone, customer_email)
                VALUES
                    (@order_number, @table_id, @server_employee_id, @status, @sub_total, @discount_amount, @parcel_amount, @tax_amount, @service_charge_amount, @delivery_charge, @total_amount, @customer_name, @customer_phone, @customer_email);
                SELECT LAST_INSERT_ID();
                """;
            Add(insertOrder, "@order_number", orderNumber);
            Add(insertOrder, "@table_id", tableId);
            Add(insertOrder, "@server_employee_id", serverEmployeeId);
            Add(insertOrder, "@status", initialStatus);
            Add(insertOrder, "@sub_total", subtotal);
            Add(insertOrder, "@discount_amount", discountAmount);
            Add(insertOrder, "@parcel_amount", parcelAmount);
            Add(insertOrder, "@tax_amount", taxAmount);
            Add(insertOrder, "@service_charge_amount", serviceCharge);
            Add(insertOrder, "@delivery_charge", deliveryCharge);
            Add(insertOrder, "@total_amount", total);
            Add(insertOrder, "@customer_name", string.IsNullOrWhiteSpace(customerName) ? null : customerName.Trim());
            Add(insertOrder, "@customer_phone", string.IsNullOrWhiteSpace(customerPhone) ? null : customerPhone.Trim());
            Add(insertOrder, "@customer_email", string.IsNullOrWhiteSpace(customerEmail) ? null : customerEmail.Trim());
            var orderId = Convert.ToInt32(await insertOrder.ExecuteScalarAsync());

            foreach (var item in items)
            {
                var parcelOptionId = draftItems.First(d => d.ProductId == item.ProductId).ParcelOptionId;
                var parcelOption = parcelOptionId.HasValue && parcelOptionMap.TryGetValue(parcelOptionId.Value, out var found)
                    ? found
                    : null;

                await ExecuteInTransactionAsync(
                    connection,
                    transaction,
                    """
                    INSERT INTO order_items (order_id, product_id, product_name, category_name, quantity, unit_price, line_total, parcel_quantity, parcel_option_id, parcel_option_name, parcel_unit_amount, notes)
                    VALUES (@order_id, @product_id, @product_name, @category_name, @quantity, @unit_price, @line_total, @parcel_quantity, @parcel_option_id, @parcel_option_name, @parcel_unit_amount, @notes);
                    """,
                    ("@order_id", orderId),
                    ("@product_id", item.ProductId),
                    ("@product_name", item.ProductName),
                    ("@category_name", item.CategoryName),
                    ("@quantity", item.Quantity),
                    ("@unit_price", item.UnitPrice),
                    ("@line_total", item.LineTotal),
                    ("@parcel_quantity", item.ParcelQuantity),
                    ("@parcel_option_id", parcelOption?.Id),
                    ("@parcel_option_name", parcelOption?.Name ?? ""),
                    ("@parcel_unit_amount", parcelOption?.Amount ?? 0m),
                    ("@notes", item.Notes));
            }

            await ExecuteInTransactionAsync(
                connection,
                transaction,
                "UPDATE restaurant_tables SET status = 'Occupied' WHERE id = @table_id;",
                ("@table_id", tableId));

            if (reservationId.HasValue)
            {
                await ExecuteInTransactionAsync(
                    connection,
                    transaction,
                    "UPDATE table_reservations SET status = 'Seated' WHERE id = @reservation_id AND status = 'Confirmed';",
                    ("@reservation_id", reservationId.Value));
            }

            await AddHistoryAsync(
                connection,
                transaction,
                orderId,
                initialStatus,
                serverEmployeeId,
                initialStatus == OrderStatuses.PaymentPending ? "Guest order created and is awaiting Razorpay payment." : "Order confirmed by server.");
            await transaction.CommitAsync();
            InvalidateTablesCache();

            return (await GetOrderAsync(orderId))!;
        }
        catch
        {
            await transaction.RollbackAsync();
            throw;
        }
    }

    public async Task<RestaurantOrder> CreateAnonymousParcelOrderAsync(IReadOnlyCollection<OrderDraftItem> draftItems, string customerName, string customerPhone, string customerEmail)
    {
        ValidateGuestOrderDetails(draftItems, customerName, customerPhone, customerEmail);
        await EnsureGuestParcelOrderingEnabledAsync();
        var serverEmployeeId = await GetAnonymousServerEmployeeIdAsync();
        var parcelTableId = await GetParcelCounterTableIdAsync();
        return await CreateOrderAsync(serverEmployeeId, parcelTableId, draftItems, customerName, customerPhone, customerEmail, OrderStatuses.PaymentPending);
    }

    private async Task EnsureGuestParcelOrderingEnabledAsync()
    {
        await using var connection = await OpenDatabaseConnectionAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT guest_parcel_ordering_enabled FROM app_config WHERE id = 1;";
        var enabled = await command.ExecuteScalarAsync();
        if (enabled is not null && enabled is not DBNull && !Convert.ToBoolean(enabled))
        {
            throw new InvalidOperationException("Online parcel ordering is currently unavailable.");
        }
    }

    public async Task<RestaurantOrder> CreateAnonymousOnlineDeliveryOrderAsync(IReadOnlyCollection<OrderDraftItem> draftItems, string customerName, string customerPhone, string customerEmail)
    {
        ValidateGuestOrderDetails(draftItems, customerName, customerPhone, customerEmail);
        var serverEmployeeId = await GetAnonymousServerEmployeeIdAsync();
        var deliveryTableId = await GetOnlineDeliveryTableIdAsync();
        return await CreateOrderAsync(serverEmployeeId, deliveryTableId, draftItems, customerName, customerPhone, customerEmail, OrderStatuses.PaymentPending);
    }

    public async Task<RestaurantOrder> CreateAnonymousDiningOrderAsync(IReadOnlyCollection<OrderDraftItem> draftItems, int tableId, string customerName, string customerPhone, string customerEmail)
    {
        ValidateGuestOrderDetails(draftItems, customerName, customerPhone, customerEmail);
        var serverEmployeeId = await GetAnonymousServerEmployeeIdAsync();
        if (tableId <= 0)
        {
            throw new InvalidOperationException("Choose a table before placing the order.");
        }

        return await CreateOrderAsync(serverEmployeeId, tableId, draftItems, customerName, customerPhone, customerEmail, OrderStatuses.PaymentPending);
    }

    private static void ValidateGuestOrderDetails(IReadOnlyCollection<OrderDraftItem> draftItems, string customerName, string customerPhone, string customerEmail)
    {
        if (draftItems.Count == 0)
        {
            throw new InvalidOperationException("Add at least one menu item before continuing.");
        }

        if (string.IsNullOrWhiteSpace(customerName) || string.IsNullOrWhiteSpace(customerPhone))
        {
            throw new InvalidOperationException("Name and phone number are required.");
        }

        if (!System.Net.Mail.MailAddress.TryCreate(customerEmail, out var address)
            || !string.Equals(address.Address, customerEmail.Trim(), StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException("Enter a valid email address.");
        }
    }

    private async Task<int> GetAnonymousServerEmployeeIdAsync()
    {
        if (_cachedAnonymousServerEmployeeId.HasValue)
        {
            return _cachedAnonymousServerEmployeeId.Value;
        }

        await using var connection = await OpenDatabaseConnectionAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT id FROM employees WHERE username = 'server' LIMIT 1;";
        var idObj = await command.ExecuteScalarAsync();
        var id = idObj is null || idObj is DBNull ? 0 : Convert.ToInt32(idObj);
        if (id == 0)
        {
            throw new InvalidOperationException("Seed employee 'server' not found. Re-import the schema seed data.");
        }

        _cachedAnonymousServerEmployeeId = id;
        return id;
    }

    private async Task<int> GetParcelCounterTableIdAsync()
    {
        if (_cachedParcelCounterTableId.HasValue)
        {
            return _cachedParcelCounterTableId.Value;
        }

        await using var connection = await OpenDatabaseConnectionAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT id FROM restaurant_tables WHERE table_name = 'Parcel Counter' LIMIT 1;";
        var idObj = await command.ExecuteScalarAsync();
        var id = idObj is null || idObj is DBNull ? 0 : Convert.ToInt32(idObj);
        if (id == 0)
        {
            throw new InvalidOperationException("Seed table 'Parcel Counter' not found. Re-import the schema seed data.");
        }

        _cachedParcelCounterTableId = id;
        return id;
    }

    private async Task<int> GetOnlineDeliveryTableIdAsync()
    {
        if (_cachedOnlineDeliveryTableId.HasValue)
        {
            return _cachedOnlineDeliveryTableId.Value;
        }

        await using var connection = await OpenDatabaseConnectionAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT id FROM restaurant_tables WHERE table_name = 'Online Delivery' LIMIT 1;";
        var idObj = await command.ExecuteScalarAsync();
        var id = idObj is null || idObj is DBNull ? 0 : Convert.ToInt32(idObj);
        if (id == 0)
        {
            throw new InvalidOperationException("Seed table 'Online Delivery' not found. Re-import the schema seed data.");
        }

        _cachedOnlineDeliveryTableId = id;
        return id;
    }

    public async Task<List<RestaurantOrder>> GetOrdersAsync(
        string[]? statuses = null,
        int? serverEmployeeId = null,
        bool includeParcelHandoverQueue = false)
    {
        await using var connection = await OpenDatabaseConnectionAsync();
        var where = new List<string>();
        var handoverQueueFilter = "(o.status = @handover_settled_status AND rt.table_name = @parcel_table AND o.fulfillment_status = @pending_fulfillment)";

        if (statuses is { Length: > 0 })
        {
            var statusFilter = $"o.status IN ({string.Join(", ", statuses.Select((_, index) => $"@status{index}"))})";
            where.Add(includeParcelHandoverQueue
                ? $"(({statusFilter} AND NOT (o.status = @parcel_waiting_status AND rt.table_name = @parcel_table)) OR {handoverQueueFilter})"
                : statusFilter);
        }
        else if (includeParcelHandoverQueue)
        {
            where.Add(handoverQueueFilter);
        }

        if (serverEmployeeId.HasValue)
        {
            where.Add("o.server_employee_id = @server_employee_id");
        }

        var sql = """
            SELECT o.*,
                   rt.table_name,
                   e.name AS server_name
            FROM orders o
            INNER JOIN restaurant_tables rt ON rt.id = o.table_id
            INNER JOIN employees e ON e.id = o.server_employee_id
            """;

        if (where.Count > 0)
        {
            sql += " WHERE " + string.Join(" AND ", where);
        }

        sql += " ORDER BY o.updated_at DESC, o.id DESC;";

        await using var command = connection.CreateCommand();
        command.CommandText = sql;

        if (includeParcelHandoverQueue)
        {
            Add(command, "@handover_settled_status", OrderStatuses.BillSettled);
            Add(command, "@parcel_waiting_status", OrderStatuses.PaymentSubmitted);
            Add(command, "@parcel_table", "Parcel Counter");
            Add(command, "@pending_fulfillment", "Pending");
        }

        if (statuses is { Length: > 0 })
        {
            for (var i = 0; i < statuses.Length; i++)
            {
                Add(command, $"@status{i}", statuses[i]);
            }
        }

        if (serverEmployeeId.HasValue)
        {
            Add(command, "@server_employee_id", serverEmployeeId.Value);
        }

        var orders = new List<RestaurantOrder>();
        await using (var reader = await command.ExecuteReaderAsync())
        {
            while (await reader.ReadAsync())
            {
                orders.Add(MapOrder(reader));
            }
        }

        foreach (var order in orders)
        {
            order.Items = await GetOrderItemsAsync(connection, order.Id);
        }

        return orders;
    }

    public async Task<RestaurantOrder?> GetOrderAsync(int orderId)
    {
        var orders = await GetOrdersBySqlAsync("WHERE o.id = @order_id", ("@order_id", orderId));
        return orders.FirstOrDefault();
    }

    public async Task<bool> IsAnonymousGuestOrderAsync(int orderId)
    {
        var order = await GetOrderAsync(orderId);
        return order is not null && order.ServerEmployeeId == await GetAnonymousServerEmployeeIdAsync();
    }

    public async Task<string?> GetRazorpayOrderIdAsync(int orderId)
    {
        await using var connection = await OpenDatabaseConnectionAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT razorpay_order_id FROM orders WHERE id = @order_id LIMIT 1;";
        Add(command, "@order_id", orderId);
        var value = await command.ExecuteScalarAsync();
        return value is null or DBNull ? null : Convert.ToString(value);
    }

    public async Task SetRazorpayOrderIdAsync(int orderId, string razorpayOrderId)
    {
        await using var connection = await OpenDatabaseConnectionAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = """
            UPDATE orders
            SET razorpay_order_id = @razorpay_order_id
            WHERE id = @order_id
              AND (razorpay_order_id IS NULL OR razorpay_order_id = @razorpay_order_id);
            """;
        Add(command, "@razorpay_order_id", razorpayOrderId);
        Add(command, "@order_id", orderId);
        if (await command.ExecuteNonQueryAsync() == 0)
        {
            var existingOrderId = await GetRazorpayOrderIdAsync(orderId);
            if (!string.Equals(existingOrderId, razorpayOrderId, StringComparison.Ordinal))
            {
                throw new InvalidOperationException("A different Razorpay order is already associated with this bill.");
            }
        }
    }

    public async Task<Dictionary<int, string>> PollOrderStatusesAsync(List<int> orderIds)
    {
        var result = new Dictionary<int, string>();
        if (orderIds == null || orderIds.Count == 0) return result;

        await using var connection = await OpenDatabaseConnectionAsync();
        await using var command = connection.CreateCommand();
        
        var idParams = string.Join(",", orderIds.Select((id, index) => $"@id{index}"));
        command.CommandText = $"SELECT id, status FROM orders WHERE id IN ({idParams})";
        
        for (int i = 0; i < orderIds.Count; i++)
        {
            Add(command, $"@id{i}", orderIds[i]);
        }

        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            result[ReadInt(reader, "id")] = ReadText(reader, "status");
        }

        return result;
    }

    public async Task UpdateOrderStatusAsync(int orderId, string status, int employeeId, string comment = "")
    {
        if (!OrderStatuses.BeforeCashier.Contains(status, StringComparer.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException("This status is not available in the preparation workflow.");
        }

        await using var connection = await OpenDatabaseConnectionAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        try
        {
            await ExecuteInTransactionAsync(
                connection,
                transaction,
                "UPDATE orders SET status = @status, updated_at = CURRENT_TIMESTAMP WHERE id = @order_id;",
                ("@status", status),
                ("@order_id", orderId));

            if (status == OrderStatuses.ReadyToBill)
            {
                await ExecuteInTransactionAsync(
                    connection,
                    transaction,
                    """
                    UPDATE restaurant_tables rt
                    INNER JOIN orders o ON o.table_id = rt.id
                    SET rt.status = 'Billing'
                    WHERE o.id = @order_id;
                    """,
                    ("@order_id", orderId));
            }

            await AddHistoryAsync(connection, transaction, orderId, status, employeeId, comment);
            await transaction.CommitAsync();
        }
        catch
        {
            await transaction.RollbackAsync();
            throw;
        }
    }

    public async Task UpdateManagerOrderStatusAsync(int orderId, string status, int managerEmployeeId)
    {
        if (!OrderStatuses.BeforeCashier.Contains(status, StringComparer.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException("Managers can move orders only through the cashier queue.");
        }

        await using var connection = await OpenDatabaseConnectionAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        try
        {
            await using (var roleCommand = connection.CreateCommand())
            {
                roleCommand.Transaction = transaction;
                roleCommand.CommandText = """
                    SELECT COUNT(*)
                    FROM employees e
                    INNER JOIN employee_roles er ON er.employee_id = e.id
                    INNER JOIN roles r ON r.id = er.role_id
                    WHERE e.id = @employee_id
                      AND e.is_active = TRUE
                      AND r.name IN (@manager_role, @admin_role);
                    """;
                Add(roleCommand, "@employee_id", managerEmployeeId);
                Add(roleCommand, "@manager_role", RestoRoles.Manager);
                Add(roleCommand, "@admin_role", RestoRoles.SuperAdmin);
                if (Convert.ToInt32(await roleCommand.ExecuteScalarAsync() ?? 0) == 0)
                {
                    throw new InvalidOperationException("Only an active manager can change order status.");
                }
            }

            await using (var orderCommand = connection.CreateCommand())
            {
                orderCommand.Transaction = transaction;
                orderCommand.CommandText = "SELECT status FROM orders WHERE id = @order_id FOR UPDATE;";
                Add(orderCommand, "@order_id", orderId);
                var currentStatus = Convert.ToString(await orderCommand.ExecuteScalarAsync());
                if (currentStatus is null)
                {
                    throw new InvalidOperationException("Order not found.");
                }

                if (string.Equals(currentStatus, OrderStatuses.BillSettled, StringComparison.OrdinalIgnoreCase)
                    || string.Equals(currentStatus, OrderStatuses.Cancelled, StringComparison.OrdinalIgnoreCase)
                    || string.Equals(currentStatus, OrderStatuses.PaymentPending, StringComparison.OrdinalIgnoreCase))
                {
                    throw new InvalidOperationException("Unpaid, completed, or cancelled orders cannot be moved into the manager workflow.");
                }
            }

            await ExecuteInTransactionAsync(
                connection,
                transaction,
                "UPDATE orders SET status = @status, updated_at = CURRENT_TIMESTAMP WHERE id = @order_id;",
                ("@status", status),
                ("@order_id", orderId));

            if (string.Equals(status, OrderStatuses.ReadyToBill, StringComparison.OrdinalIgnoreCase))
            {
                await ExecuteInTransactionAsync(
                    connection,
                    transaction,
                    """
                    UPDATE restaurant_tables rt
                    INNER JOIN orders o ON o.table_id = rt.id
                    SET rt.status = 'Billing'
                    WHERE o.id = @order_id;
                    """,
                    ("@order_id", orderId));
            }

            await AddHistoryAsync(connection, transaction, orderId, status, managerEmployeeId, "Order status updated by manager.");
            await transaction.CommitAsync();
        }
        catch
        {
            await transaction.RollbackAsync();
            throw;
        }
    }

    public async Task MarkGuestPaymentSubmittedAsync(int orderId, string customerNote = "")
    {
        var employeeId = await GetAnonymousServerEmployeeIdAsync();
        await using var connection = await OpenDatabaseConnectionAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        try
        {
            await ExecuteInTransactionAsync(
                connection,
                transaction,
                """
                UPDATE orders
                SET status = @status,
                    payment_method = @payment_method,
                    paid_amount = total_amount,
                    updated_at = CURRENT_TIMESTAMP
                WHERE id = @order_id;
                """,
                ("@status", OrderStatuses.PaymentSubmitted),
                ("@payment_method", "Razorpay"),
                ("@order_id", orderId));

            await AddHistoryAsync(connection, transaction, orderId, OrderStatuses.PaymentSubmitted, employeeId, string.IsNullOrWhiteSpace(customerNote) ? "Guest submitted payment confirmation." : customerNote);
            await transaction.CommitAsync();
        }
        catch
        {
            await transaction.RollbackAsync();
            throw;
        }
    }

    public async Task CleanupStaleGuestOrdersAsync()
    {
        var guestServerId = await GetAnonymousServerEmployeeIdAsync();
        await using var connection = await OpenDatabaseConnectionAsync();
        var staleTableIds = new List<int>();
        await using (var findStale = connection.CreateCommand())
        {
            findStale.CommandText = """
                SELECT DISTINCT table_id
                FROM orders
                WHERE server_employee_id = @guest_server_id
                  AND status = @payment_pending
                  AND created_at < (CURRENT_TIMESTAMP - INTERVAL 10 MINUTE);
                """;
            Add(findStale, "@guest_server_id", guestServerId);
            Add(findStale, "@payment_pending", OrderStatuses.PaymentPending);
            await using var reader = await findStale.ExecuteReaderAsync();
            while (await reader.ReadAsync())
            {
                staleTableIds.Add(ReadInt(reader, "table_id"));
            }
        }

        await using (var deleteStale = connection.CreateCommand())
        {
            deleteStale.CommandText = """
                DELETE FROM orders
                WHERE server_employee_id = @guest_server_id
                  AND status = @payment_pending
                  AND created_at < (CURRENT_TIMESTAMP - INTERVAL 10 MINUTE);
                """;
            Add(deleteStale, "@guest_server_id", guestServerId);
            Add(deleteStale, "@payment_pending", OrderStatuses.PaymentPending);
            await deleteStale.ExecuteNonQueryAsync();
        }

        foreach (var tableId in staleTableIds)
        {
            await using var releaseTable = connection.CreateCommand();
            releaseTable.CommandText = """
                UPDATE restaurant_tables
                SET status = 'Available'
                WHERE id = @table_id
                  AND NOT EXISTS (
                      SELECT 1 FROM orders
                      WHERE table_id = @table_id
                        AND status NOT IN ('Cancelled', 'Bill Settled')
                  );
                """;
            Add(releaseTable, "@table_id", tableId);
            await releaseTable.ExecuteNonQueryAsync();
        }

        if (staleTableIds.Count > 0)
        {
            InvalidateTablesCache();
        }
    }

    public async Task RequestCancellationAsync(int orderId, int cashierEmployeeId, string reason)
    {
        await using var connection = await OpenDatabaseConnectionAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        try
        {
            await ExecuteInTransactionAsync(
                connection,
                transaction,
                """
                UPDATE orders
                SET status = @status,
                    cancellation_reason = @reason,
                    cashier_employee_id = @cashier_employee_id,
                    updated_at = CURRENT_TIMESTAMP
                WHERE id = @order_id;
                """,
                ("@status", OrderStatuses.CancellationRequested),
                ("@reason", reason),
                ("@cashier_employee_id", cashierEmployeeId),
                ("@order_id", orderId));

            await AddHistoryAsync(connection, transaction, orderId, OrderStatuses.CancellationRequested, cashierEmployeeId, reason);
            await transaction.CommitAsync();
        }
        catch
        {
            await transaction.RollbackAsync();
            throw;
        }
    }

    public async Task ManagerCancelOrderAsync(int orderId, int managerEmployeeId, string justification)
    {
        await using var connection = await OpenDatabaseConnectionAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        try
        {
            await ExecuteInTransactionAsync(
                connection,
                transaction,
                """
                UPDATE orders
                SET status = @status,
                    manager_employee_id = @manager_employee_id,
                    manager_justification = @justification,
                    updated_at = CURRENT_TIMESTAMP
                WHERE id = @order_id;
                """,
                ("@status", OrderStatuses.Cancelled),
                ("@manager_employee_id", managerEmployeeId),
                ("@justification", justification),
                ("@order_id", orderId));

            await ExecuteInTransactionAsync(
                connection,
                transaction,
                """
                UPDATE restaurant_tables rt
                INNER JOIN orders o ON o.table_id = rt.id
                SET rt.status = 'Available'
                WHERE o.id = @order_id;
                """,
                ("@order_id", orderId));

            await AddHistoryAsync(connection, transaction, orderId, OrderStatuses.Cancelled, managerEmployeeId, justification);
            await transaction.CommitAsync();
        }
        catch
        {
            await transaction.RollbackAsync();
            throw;
        }
    }

    public async Task SettleBillAsync(int orderId, int cashierEmployeeId, string paymentMethod, decimal paidAmount)
    {
        var order = await GetOrderAsync(orderId) ?? throw new InvalidOperationException("Order not found.");
        if (paymentMethod is not (PaymentMethods.Upi or PaymentMethods.Cash or PaymentMethods.Card or "Razorpay"))
        {
            throw new InvalidOperationException("Choose a supported payment method.");
        }

        await using var connection = await OpenDatabaseConnectionAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        try
        {
            await EnsureActiveEmployeeRoleAsync(connection, transaction, cashierEmployeeId, RestoRoles.Cashier);
            await using (var orderCommand = connection.CreateCommand())
            {
                orderCommand.Transaction = (MySqlTransaction)transaction;
                orderCommand.CommandText = "SELECT status, total_amount, table_id FROM orders WHERE id = @order_id FOR UPDATE;";
                Add(orderCommand, "@order_id", orderId);
                await using var reader = await orderCommand.ExecuteReaderAsync();
                if (!await reader.ReadAsync())
                {
                    throw new InvalidOperationException("Order not found.");
                }

                var status = ReadText(reader, "status");
                if (status != OrderStatuses.ReadyToBill && status != OrderStatuses.PaymentSubmitted)
                {
                    throw new InvalidOperationException("Only orders sent to the cashier can be completed.");
                }

                order.TotalAmount = ReadDecimal(reader, "total_amount");
                order.TableId = ReadInt(reader, "table_id");
            }

            var normalizedPaidAmount = paymentMethod == PaymentMethods.Cash ? paidAmount : order.TotalAmount;
            if (normalizedPaidAmount < order.TotalAmount)
            {
                throw new InvalidOperationException("Payment received is less than the bill amount.");
            }

            var returnAmount = paymentMethod == PaymentMethods.Cash ? Math.Max(0, normalizedPaidAmount - order.TotalAmount) : 0;
            await ExecuteInTransactionAsync(
                connection,
                transaction,
                """
                UPDATE orders
                SET status = @status,
                    payment_method = @payment_method,
                    paid_amount = @paid_amount,
                    return_amount = @return_amount,
                    cashier_employee_id = @cashier_employee_id,
                    updated_at = CURRENT_TIMESTAMP
                WHERE id = @order_id;
                """,
                ("@status", OrderStatuses.BillSettled),
                ("@payment_method", paymentMethod),
                ("@paid_amount", normalizedPaidAmount),
                ("@return_amount", returnAmount),
                ("@cashier_employee_id", cashierEmployeeId),
                ("@order_id", orderId));

            await ExecuteInTransactionAsync(
                connection,
                transaction,
                "UPDATE restaurant_tables SET status = 'Available' WHERE id = @table_id;",
                ("@table_id", order.TableId));

            await AddHistoryAsync(connection, transaction, orderId, OrderStatuses.BillSettled, cashierEmployeeId, $"Payment settled by {paymentMethod}.");
            await transaction.CommitAsync();
        }
        catch
        {
            await transaction.RollbackAsync();
            throw;
        }
    }

    public async Task MarkParcelDeliveredAsync(int orderId, int cashierEmployeeId)
    {
        await using var connection = await OpenDatabaseConnectionAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        try
        {
            await EnsureActiveEmployeeRoleAsync(connection, transaction, cashierEmployeeId, RestoRoles.Cashier, allowSuperAdmin: true);

            string status;
            string tableName;
            string fulfillmentStatus;
            string paymentMethod;
            decimal paidAmount;
            decimal totalAmount;
            await using (var orderCommand = connection.CreateCommand())
            {
                orderCommand.Transaction = transaction;
                orderCommand.CommandText = """
                    SELECT o.status,
                           rt.table_name,
                           o.fulfillment_status,
                           COALESCE(o.payment_method, '') AS payment_method,
                           o.paid_amount,
                           o.total_amount
                    FROM orders o
                    INNER JOIN restaurant_tables rt ON rt.id = o.table_id
                    WHERE o.id = @order_id
                    FOR UPDATE;
                    """;
                Add(orderCommand, "@order_id", orderId);
                await using var reader = await orderCommand.ExecuteReaderAsync();
                if (!await reader.ReadAsync())
                {
                    throw new InvalidOperationException("Order not found.");
                }

                status = ReadText(reader, "status");
                tableName = ReadText(reader, "table_name");
                fulfillmentStatus = ReadText(reader, "fulfillment_status");
                paymentMethod = ReadText(reader, "payment_method");
                paidAmount = ReadDecimal(reader, "paid_amount");
                totalAmount = ReadDecimal(reader, "total_amount");
            }

            if (!string.Equals(tableName, "Parcel Counter", StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException("Only parcel orders can be marked delivered.");
            }

            if (!string.Equals(fulfillmentStatus, "Pending", StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException("This parcel has already been handed over.");
            }

            var isSettledParcel = string.Equals(status, OrderStatuses.BillSettled, StringComparison.OrdinalIgnoreCase);
            var isPrepaidParcel = string.Equals(status, OrderStatuses.ReadyToBill, StringComparison.OrdinalIgnoreCase)
                && string.Equals(paymentMethod, "Razorpay", StringComparison.OrdinalIgnoreCase);
            if ((!isSettledParcel && !isPrepaidParcel) || paidAmount < totalAmount)
            {
                throw new InvalidOperationException("Verify and settle payment before handing over the parcel.");
            }

            await ExecuteInTransactionAsync(
                connection,
                transaction,
                """
                UPDATE orders
                SET status = @settled_status,
                    fulfillment_status = 'Delivered',
                    cashier_employee_id = @cashier_employee_id,
                    updated_at = CURRENT_TIMESTAMP
                WHERE id = @order_id;
                """,
                ("@settled_status", OrderStatuses.BillSettled),
                ("@cashier_employee_id", cashierEmployeeId),
                ("@order_id", orderId));
            await ExecuteInTransactionAsync(
                connection,
                transaction,
                "UPDATE restaurant_tables SET status = 'Available' WHERE id = (SELECT table_id FROM orders WHERE id = @order_id);",
                ("@order_id", orderId));
            await AddHistoryAsync(connection, transaction, orderId, "Delivered", cashierEmployeeId, "Cashier verified payment and handed the parcel to the guest.");
            await transaction.CommitAsync();
        }
        catch
        {
            await transaction.RollbackAsync();
            throw;
        }
    }

    public async Task<UpiPaymentRequest> BuildUpiPaymentAsync(int orderId)
    {
        var order = await GetOrderAsync(orderId) ?? throw new InvalidOperationException("Order not found.");
        var config = await GetAppConfigAsync();
        return _upiQrCodeService.BuildPaymentRequest(order, config);
    }

    public async Task UpdateOrderItemParcelQuantityAsync(int orderId, int orderItemId, int parcelQuantity, int cashierEmployeeId)
    {
        await using var connection = await OpenDatabaseConnectionAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        try
        {
            await ExecuteInTransactionAsync(
                connection,
                transaction,
                """
                UPDATE order_items
                SET parcel_quantity = @parcel_quantity
                WHERE id = @order_item_id AND order_id = @order_id;
                """,
                ("@parcel_quantity", Math.Max(0, parcelQuantity)),
                ("@order_item_id", orderItemId),
                ("@order_id", orderId));

            // Recalculate amounts
            await using var totalsCmd = connection.CreateCommand();
            totalsCmd.Transaction = (MySqlTransaction)transaction;
            totalsCmd.CommandText = """
                SELECT
                  COALESCE(SUM(line_total), 0) AS sub_total,
                  COALESCE(SUM(parcel_quantity * parcel_unit_amount), 0) AS parcel_amount
                FROM order_items
                WHERE order_id = @order_id;
                """;
            Add(totalsCmd, "@order_id", orderId);
            decimal subTotal = 0;
            decimal parcelAmount = 0;
            await using (var reader = await totalsCmd.ExecuteReaderAsync())
            {
                if (await reader.ReadAsync())
                {
                    subTotal = ReadDecimal(reader, "sub_total");
                    parcelAmount = ReadDecimal(reader, "parcel_amount");
                }
            }

            var config = await GetAppConfigAsync();
            var discountPercent = await GetActiveDiscountPercentAsync();
            var discountAmount = decimal.Round(subTotal * discountPercent / 100, 2);
            var taxableAmount = Math.Max(0, subTotal - discountAmount) + parcelAmount;
            var taxAmount = decimal.Round(taxableAmount * config.TaxPercent / 100, 2);
            var serviceCharge = decimal.Round(taxableAmount * config.ServiceChargePercent / 100, 2);
            var totalAmount = decimal.Round(taxableAmount + taxAmount + serviceCharge, 2);

            await ExecuteInTransactionAsync(
                connection,
                transaction,
                """
                UPDATE orders
                SET sub_total = @sub_total,
                    discount_amount = @discount_amount,
                    parcel_amount = @parcel_amount,
                    tax_amount = @tax_amount,
                    service_charge_amount = @service_charge_amount,
                    total_amount = @total_amount,
                    updated_at = CURRENT_TIMESTAMP
                WHERE id = @order_id;
                """,
                ("@sub_total", subTotal),
                ("@discount_amount", discountAmount),
                ("@parcel_amount", parcelAmount),
                ("@tax_amount", taxAmount),
                ("@service_charge_amount", serviceCharge),
                ("@total_amount", totalAmount),
                ("@order_id", orderId));

            await AddHistoryAsync(connection, transaction, orderId, "Parcel Updated", cashierEmployeeId, "Parcel updated by cashier.");
            await transaction.CommitAsync();
        }
        catch
        {
            await transaction.RollbackAsync();
            throw;
        }
    }

    public async Task UpdateOrderItemParcelAsync(int orderId, int orderItemId, int? parcelOptionId, int parcelQuantity, int cashierEmployeeId)
    {
        await using var connection = await OpenDatabaseConnectionAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        try
        {
            string optionName = "";
            decimal optionAmount = 0;
            if (parcelOptionId.HasValue)
            {
                await using var optionCmd = connection.CreateCommand();
                optionCmd.Transaction = (MySqlTransaction)transaction;
                optionCmd.CommandText = "SELECT name, amount FROM parcel_options WHERE id = @id LIMIT 1;";
                Add(optionCmd, "@id", parcelOptionId.Value);
                await using var reader = await optionCmd.ExecuteReaderAsync();
                if (await reader.ReadAsync())
                {
                    optionName = ReadText(reader, "name");
                    optionAmount = ReadDecimal(reader, "amount");
                }
                else
                {
                    parcelOptionId = null;
                }
            }

            await ExecuteInTransactionAsync(
                connection,
                transaction,
                """
                UPDATE order_items
                SET parcel_quantity = @parcel_quantity,
                    parcel_option_id = @parcel_option_id,
                    parcel_option_name = @parcel_option_name,
                    parcel_unit_amount = @parcel_unit_amount
                WHERE id = @order_item_id AND order_id = @order_id;
                """,
                ("@parcel_quantity", Math.Max(0, parcelQuantity)),
                ("@parcel_option_id", parcelOptionId),
                ("@parcel_option_name", optionName),
                ("@parcel_unit_amount", optionAmount),
                ("@order_item_id", orderItemId),
                ("@order_id", orderId));

            // Recalculate and persist order totals.
            await RecalculateOrderTotalsAsync(connection, transaction, orderId);

            await AddHistoryAsync(connection, transaction, orderId, "Parcel Updated", cashierEmployeeId, "Parcel option/qty updated by cashier.");
            await transaction.CommitAsync();
        }
        catch
        {
            await transaction.RollbackAsync();
            throw;
        }
    }

    public async Task<DashboardStats> GetDashboardStatsAsync()
    {
        await using var connection = await OpenDatabaseConnectionAsync();
        return new DashboardStats
        {
            ActiveOrders = Convert.ToInt32(await ScalarAsync(connection, "SELECT COUNT(*) FROM orders WHERE status IN ('Confirmed', 'Food Preparing', 'Ready to Serve', 'Ready to Bill', 'Payment Submitted', 'Cancellation Requested');")),
            KitchenQueue = Convert.ToInt32(await ScalarAsync(connection, "SELECT COUNT(*) FROM orders WHERE status IN ('Confirmed', 'Food Preparing');")),
            ReadyToServe = Convert.ToInt32(await ScalarAsync(connection, "SELECT COUNT(*) FROM orders WHERE status = 'Ready to Serve';")),
            ReadyToBill = Convert.ToInt32(await ScalarAsync(connection, "SELECT COUNT(*) FROM orders WHERE status IN ('Ready to Bill', 'Payment Submitted');")),
            CancellationRequests = Convert.ToInt32(await ScalarAsync(connection, "SELECT COUNT(*) FROM orders WHERE status = 'Cancellation Requested';")),
            TodayRevenue = Convert.ToDecimal(await ScalarAsync(connection, "SELECT COALESCE(SUM(total_amount), 0) FROM orders WHERE status = 'Bill Settled' AND DATE(updated_at) = CURRENT_DATE();")),
            TodaySettledBills = Convert.ToInt32(await ScalarAsync(connection, "SELECT COUNT(*) FROM orders WHERE status = 'Bill Settled' AND DATE(updated_at) = CURRENT_DATE();"))
        };
    }

    public async Task<RevenueReport> GetRevenueReportAsync(DateTime fromDate, DateTime toDate, string paymentMethod = "", int? serverEmployeeId = null)
    {
        var where = new List<string>
        {
            "o.status = @status",
            "DATE(o.updated_at) BETWEEN @from_date AND @to_date"
        };

        if (!string.IsNullOrWhiteSpace(paymentMethod))
        {
            where.Add("o.payment_method = @payment_method");
        }

        if (serverEmployeeId.HasValue)
        {
            where.Add("o.server_employee_id = @server_employee_id");
        }

        var parameters = new List<(string Name, object? Value)>
        {
            ("@status", OrderStatuses.BillSettled),
            ("@from_date", fromDate.Date),
            ("@to_date", toDate.Date)
        };

        if (!string.IsNullOrWhiteSpace(paymentMethod))
        {
            parameters.Add(("@payment_method", paymentMethod));
        }

        if (serverEmployeeId.HasValue)
        {
            parameters.Add(("@server_employee_id", serverEmployeeId.Value));
        }

        var orders = await GetOrdersBySqlAsync($"WHERE {string.Join(" AND ", where)}", parameters.ToArray());

        return new RevenueReport
        {
            FromDate = fromDate.Date,
            ToDate = toDate.Date,
            GrossRevenue = orders.Sum(order => order.TotalAmount),
            Discounts = orders.Sum(order => order.DiscountAmount),
            TaxCollected = orders.Sum(order => order.TaxAmount),
            ServiceCharges = orders.Sum(order => order.ServiceChargeAmount),
            SettledBills = orders.Count,
            Orders = orders
        };
    }

    public async Task<SuperAdminDashboardReport> GetSuperAdminDashboardReportAsync(
        DateTime fromDate,
        DateTime toDate,
        string paymentMethod = "",
        int? serverEmployeeId = null)
    {
        await using var connection = await OpenDatabaseConnectionAsync();

        var where = new List<string>
        {
            "o.status = @status",
            "DATE(o.updated_at) BETWEEN @from_date AND @to_date"
        };

        if (!string.IsNullOrWhiteSpace(paymentMethod))
        {
            where.Add("o.payment_method = @payment_method");
        }

        if (serverEmployeeId.HasValue)
        {
            where.Add("o.server_employee_id = @server_employee_id");
        }

        var whereSql = $"WHERE {string.Join(" AND ", where)}";

        await using var kpiCmd = connection.CreateCommand();
        kpiCmd.CommandText = $"""
            SELECT
              COUNT(*) AS bills,
              COALESCE(SUM(o.total_amount), 0) AS gross_revenue,
              COALESCE(SUM(o.discount_amount), 0) AS discounts,
              COALESCE(SUM(o.parcel_amount), 0) AS parcel_revenue,
              COALESCE(SUM(o.tax_amount), 0) AS tax_collected,
              COALESCE(SUM(o.service_charge_amount), 0) AS service_charges
            FROM orders o
            {whereSql};
            """;
        Add(kpiCmd, "@status", OrderStatuses.BillSettled);
        Add(kpiCmd, "@from_date", fromDate.Date);
        Add(kpiCmd, "@to_date", toDate.Date);
        if (!string.IsNullOrWhiteSpace(paymentMethod))
        {
            Add(kpiCmd, "@payment_method", paymentMethod);
        }

        if (serverEmployeeId.HasValue)
        {
            Add(kpiCmd, "@server_employee_id", serverEmployeeId.Value);
        }

        int bills = 0;
        decimal gross = 0;
        decimal discounts = 0;
        decimal parcel = 0;
        decimal tax = 0;
        decimal service = 0;
        await using (var reader = await kpiCmd.ExecuteReaderAsync())
        {
            if (await reader.ReadAsync())
            {
                bills = ReadInt(reader, "bills");
                gross = ReadDecimal(reader, "gross_revenue");
                discounts = ReadDecimal(reader, "discounts");
                parcel = ReadDecimal(reader, "parcel_revenue");
                tax = ReadDecimal(reader, "tax_collected");
                service = ReadDecimal(reader, "service_charges");
            }
        }

        // Daily revenue
        await using var dailyCmd = connection.CreateCommand();
        dailyCmd.CommandText = $"""
            SELECT
              DATE(o.updated_at) AS day,
              COUNT(*) AS bills,
              COALESCE(SUM(o.total_amount), 0) AS revenue
            FROM orders o
            {whereSql}
            GROUP BY DATE(o.updated_at)
            ORDER BY DATE(o.updated_at);
            """;
        Add(dailyCmd, "@status", OrderStatuses.BillSettled);
        Add(dailyCmd, "@from_date", fromDate.Date);
        Add(dailyCmd, "@to_date", toDate.Date);
        if (!string.IsNullOrWhiteSpace(paymentMethod))
        {
            Add(dailyCmd, "@payment_method", paymentMethod);
        }

        if (serverEmployeeId.HasValue)
        {
            Add(dailyCmd, "@server_employee_id", serverEmployeeId.Value);
        }

        var daily = new List<SuperAdminDailyPoint>();
        await using (var reader = await dailyCmd.ExecuteReaderAsync())
        {
            while (await reader.ReadAsync())
            {
                daily.Add(new SuperAdminDailyPoint
                {
                    Day = ReadDate(reader, "day"),
                    Bills = ReadInt(reader, "bills"),
                    Revenue = ReadDecimal(reader, "revenue")
                });
            }
        }

        // Payment breakdown
        await using var payCmd = connection.CreateCommand();
        payCmd.CommandText = $"""
            SELECT
              COALESCE(o.payment_method, '') AS payment_method,
              COUNT(*) AS bills,
              COALESCE(SUM(o.total_amount), 0) AS revenue
            FROM orders o
            {whereSql}
            GROUP BY COALESCE(o.payment_method, '')
            ORDER BY revenue DESC;
            """;
        Add(payCmd, "@status", OrderStatuses.BillSettled);
        Add(payCmd, "@from_date", fromDate.Date);
        Add(payCmd, "@to_date", toDate.Date);
        if (!string.IsNullOrWhiteSpace(paymentMethod))
        {
            Add(payCmd, "@payment_method", paymentMethod);
        }

        if (serverEmployeeId.HasValue)
        {
            Add(payCmd, "@server_employee_id", serverEmployeeId.Value);
        }

        var payments = new List<SuperAdminPaymentBreakdown>();
        await using (var reader = await payCmd.ExecuteReaderAsync())
        {
            while (await reader.ReadAsync())
            {
                var method = ReadText(reader, "payment_method");
                payments.Add(new SuperAdminPaymentBreakdown
                {
                    PaymentMethod = string.IsNullOrWhiteSpace(method) ? "Unknown" : method,
                    Bills = ReadInt(reader, "bills"),
                    Revenue = ReadDecimal(reader, "revenue")
                });
            }
        }

        // Top selling items
        await using var topCmd = connection.CreateCommand();
        topCmd.CommandText = $"""
            SELECT
              oi.product_name AS product_name,
              COALESCE(SUM(oi.quantity), 0) AS qty,
              COALESCE(SUM(oi.line_total), 0) AS revenue
            FROM order_items oi
            INNER JOIN orders o ON o.id = oi.order_id
            {whereSql}
            GROUP BY oi.product_name
            ORDER BY revenue DESC
            LIMIT 8;
            """;
        Add(topCmd, "@status", OrderStatuses.BillSettled);
        Add(topCmd, "@from_date", fromDate.Date);
        Add(topCmd, "@to_date", toDate.Date);
        if (!string.IsNullOrWhiteSpace(paymentMethod))
        {
            Add(topCmd, "@payment_method", paymentMethod);
        }

        if (serverEmployeeId.HasValue)
        {
            Add(topCmd, "@server_employee_id", serverEmployeeId.Value);
        }

        var topItems = new List<SuperAdminTopItem>();
        await using (var reader = await topCmd.ExecuteReaderAsync())
        {
            while (await reader.ReadAsync())
            {
                topItems.Add(new SuperAdminTopItem
                {
                    ProductName = ReadText(reader, "product_name"),
                    Quantity = ReadInt(reader, "qty"),
                    Revenue = ReadDecimal(reader, "revenue")
                });
            }
        }

        return new SuperAdminDashboardReport
        {
            FromDate = fromDate.Date,
            ToDate = toDate.Date,
            SettledBills = bills,
            GrossRevenue = gross,
            Discounts = discounts,
            ParcelRevenue = parcel,
            TaxCollected = tax,
            ServiceCharges = service,
            Daily = daily,
            Payments = payments,
            TopItems = topItems
        };
    }

    private async Task<List<RestaurantOrder>> GetOrdersBySqlAsync(string whereSql, params (string Name, object? Value)[] parameters)
    {
        await using var connection = await OpenDatabaseConnectionAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = $"""
            SELECT o.*,
                   rt.table_name,
                   e.name AS server_name
            FROM orders o
            INNER JOIN restaurant_tables rt ON rt.id = o.table_id
            INNER JOIN employees e ON e.id = o.server_employee_id
            {whereSql}
            ORDER BY o.updated_at DESC, o.id DESC;
            """;
        foreach (var parameter in parameters)
        {
            Add(command, parameter.Name, parameter.Value);
        }

        var orders = new List<RestaurantOrder>();
        await using (var reader = await command.ExecuteReaderAsync())
        {
            while (await reader.ReadAsync())
            {
                orders.Add(MapOrder(reader));
            }
        }

        if (orders.Count > 0)
        {
            var itemsMap = await GetOrderItemsBatchedAsync(connection, orders.Select(o => o.Id).ToList());
            foreach (var order in orders)
            {
                if (itemsMap.TryGetValue(order.Id, out var items))
                {
                    order.Items = items;
                }
                else
                {
                    order.Items = new List<OrderItem>();
                }
            }
        }

        return orders;
    }

    private async Task<Dictionary<int, List<OrderItem>>> GetOrderItemsBatchedAsync(MySqlConnection connection, List<int> orderIds)
    {
        var result = new Dictionary<int, List<OrderItem>>();
        if (orderIds == null || orderIds.Count == 0) return result;

        await using var command = connection.CreateCommand();
        var idParams = string.Join(",", orderIds.Select((id, index) => $"@id{index}"));
        command.CommandText = $"""
            SELECT *
            FROM order_items
            WHERE order_id IN ({idParams})
            ORDER BY order_id, id;
            """;
        
        for (int i = 0; i < orderIds.Count; i++)
        {
            Add(command, $"@id{i}", orderIds[i]);
            result[orderIds[i]] = new List<OrderItem>();
        }

        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            var orderId = ReadInt(reader, "order_id");
            if (result.TryGetValue(orderId, out var items))
            {
                items.Add(new OrderItem
                {
                    Id = ReadInt(reader, "id"),
                    OrderId = orderId,
                    ProductId = ReadInt(reader, "product_id"),
                    ProductName = ReadText(reader, "product_name"),
                    CategoryName = ReadText(reader, "category_name"),
                    Quantity = ReadInt(reader, "quantity"),
                    UnitPrice = ReadDecimal(reader, "unit_price"),
                    LineTotal = ReadDecimal(reader, "line_total"),
                    ParcelQuantity = ReadInt(reader, "parcel_quantity"),
                    ParcelOptionId = ReadNullableInt(reader, "parcel_option_id"),
                    ParcelOptionName = ReadText(reader, "parcel_option_name"),
                    ParcelUnitAmount = ReadDecimal(reader, "parcel_unit_amount"),
                    Notes = ReadText(reader, "notes")
                });
            }
        }

        return result;
    }

    private async Task<List<OrderItem>> GetOrderItemsAsync(MySqlConnection connection, int orderId, DbTransaction? transaction = null)
    {
        await using var command = connection.CreateCommand();
        if (transaction != null)
        {
            command.Transaction = (MySqlTransaction)transaction;
        }
        
        command.CommandText = """
            SELECT *
            FROM order_items
            WHERE order_id = @order_id
            ORDER BY id;
            """;
        Add(command, "@order_id", orderId);

        var items = new List<OrderItem>();
        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            items.Add(new OrderItem
            {
                Id = ReadInt(reader, "id"),
                OrderId = ReadInt(reader, "order_id"),
                ProductId = ReadInt(reader, "product_id"),
                ProductName = ReadText(reader, "product_name"),
                CategoryName = ReadText(reader, "category_name"),
                Quantity = ReadInt(reader, "quantity"),
                UnitPrice = ReadDecimal(reader, "unit_price"),
                LineTotal = ReadDecimal(reader, "line_total"),
                ParcelQuantity = ReadInt(reader, "parcel_quantity"),
                ParcelOptionId = ReadNullableInt(reader, "parcel_option_id"),
                ParcelOptionName = ReadText(reader, "parcel_option_name"),
                ParcelUnitAmount = ReadDecimal(reader, "parcel_unit_amount"),
                Notes = ReadText(reader, "notes")
            });
        }

        return items;
    }

    private async Task<decimal> GetActiveDiscountPercentAsync()
    {
        await using var connection = await OpenDatabaseConnectionAsync();
        var value = await ScalarAsync(
            connection,
            """
            SELECT COALESCE(MAX(discount_percent), 0)
            FROM discount_offers
            WHERE is_active = TRUE
              AND (starts_on IS NULL OR starts_on <= CURRENT_DATE())
              AND (ends_on IS NULL OR ends_on >= CURRENT_DATE());
            """);

        return Convert.ToDecimal(value);
    }

    private async Task RecalculateOrderTotalsAsync(MySqlConnection connection, DbTransaction transaction, int orderId)
    {
        var config = await GetAppConfigAsync();

        await using var totalsCmd = connection.CreateCommand();
        totalsCmd.Transaction = (MySqlTransaction)transaction;
        totalsCmd.CommandText = """
            SELECT
              COALESCE(SUM(line_total), 0) AS sub_total,
              COALESCE(SUM(parcel_quantity * parcel_unit_amount), 0) AS parcel_amount
            FROM order_items
            WHERE order_id = @order_id;
            """;
        Add(totalsCmd, "@order_id", orderId);

        decimal subTotal = 0;
        decimal parcelAmount = 0;
        await using (var reader = await totalsCmd.ExecuteReaderAsync())
        {
            if (await reader.ReadAsync())
            {
                subTotal = ReadDecimal(reader, "sub_total");
                parcelAmount = ReadDecimal(reader, "parcel_amount");
            }
        }

        int tableId = 0;
        decimal orderDeliveryCharge = 0m;
        await using (var cmd = connection.CreateCommand())
        {
            cmd.Transaction = (MySqlTransaction)transaction;
            cmd.CommandText = "SELECT table_id, delivery_charge FROM orders WHERE id = @order_id;";
            cmd.Parameters.AddWithValue("@order_id", orderId);
            await using var reader = await cmd.ExecuteReaderAsync();
            if (await reader.ReadAsync())
            {
                tableId = ReadInt(reader, "table_id");
                orderDeliveryCharge = ReadDecimal(reader, "delivery_charge");
            }
        }

        var deliveryTableId = await GetOnlineDeliveryTableIdAsync();
        var deliveryCharge = (tableId == deliveryTableId) ? orderDeliveryCharge : 0m;
        if (tableId == deliveryTableId && deliveryCharge == 0m)
        {
            deliveryCharge = config.DeliveryCharge;
        }

        var discountPercent = await GetActiveDiscountPercentAsync();
        var discountAmount = decimal.Round(subTotal * discountPercent / 100, 2);
        var taxableAmount = Math.Max(0, subTotal - discountAmount) + parcelAmount;
        var taxAmount = decimal.Round(taxableAmount * config.TaxPercent / 100, 2);
        var serviceCharge = decimal.Round(taxableAmount * config.ServiceChargePercent / 100, 2);
        var totalAmount = decimal.Round(taxableAmount + taxAmount + serviceCharge + deliveryCharge, 2);

        await ExecuteInTransactionAsync(
            connection,
            transaction,
            """
            UPDATE orders
            SET sub_total = @sub_total,
                discount_amount = @discount_amount,
                parcel_amount = @parcel_amount,
                tax_amount = @tax_amount,
                service_charge_amount = @service_charge_amount,
                delivery_charge = @delivery_charge,
                total_amount = @total_amount,
                updated_at = CURRENT_TIMESTAMP
            WHERE id = @order_id;
            """,
            ("@sub_total", subTotal),
            ("@discount_amount", discountAmount),
            ("@parcel_amount", parcelAmount),
            ("@tax_amount", taxAmount),
            ("@service_charge_amount", serviceCharge),
            ("@delivery_charge", deliveryCharge),
            ("@total_amount", totalAmount),
            ("@order_id", orderId));
    }

    private static List<int> Distribute(int total, int parts)
    {
        if (parts <= 0)
        {
            return [];
        }

        var baseValue = total / parts;
        var remainder = total % parts;
        var values = new List<int>(parts);
        for (var index = 0; index < parts; index++)
        {
            values.Add(baseValue + (index < remainder ? 1 : 0));
        }

        return values;
    }

    private static void EnsureBillEditable(string status)
    {
        if (string.Equals(status, OrderStatuses.BillSettled, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException("Bill is already settled and cannot be modified.");
        }
    }

    private async Task<(int Id, int TableId, int ServerEmployeeId, string Status, string OrderNumber, string CustomerName, string CustomerPhone, string CustomerEmail)> GetOrderForUpdateAsync(
        MySqlConnection connection,
        DbTransaction transaction,
        int orderId)
    {
        await using var command = connection.CreateCommand();
        command.Transaction = (MySqlTransaction)transaction;
        command.CommandText = "SELECT id, table_id, server_employee_id, status, order_number, customer_name, customer_phone, customer_email FROM orders WHERE id = @order_id LIMIT 1;";
        Add(command, "@order_id", orderId);

        await using var reader = await command.ExecuteReaderAsync();
        if (!await reader.ReadAsync())
        {
            throw new InvalidOperationException("Order not found.");
        }

        return (
            ReadInt(reader, "id"),
            ReadInt(reader, "table_id"),
            ReadInt(reader, "server_employee_id"),
            ReadText(reader, "status"),
            ReadText(reader, "order_number"),
            ReadText(reader, "customer_name"),
            ReadText(reader, "customer_phone"),
            ReadText(reader, "customer_email"));
    }

    private async Task<int> CreateChildOrderAsync(
        MySqlConnection connection,
        DbTransaction transaction,
        (int Id, int TableId, int ServerEmployeeId, string Status, string OrderNumber, string CustomerName, string CustomerPhone, string CustomerEmail) sourceOrder,
        int sequence,
        int totalParts)
    {
        await using var insertOrder = connection.CreateCommand();
        insertOrder.Transaction = (MySqlTransaction)transaction;
        insertOrder.CommandText = """
            INSERT INTO orders
                (order_number, table_id, server_employee_id, status, sub_total, discount_amount, parcel_amount, tax_amount, service_charge_amount, total_amount, customer_name, customer_phone, customer_email)
            VALUES
                (@order_number, @table_id, @server_employee_id, @status, 0, 0, 0, 0, 0, 0, @customer_name, @customer_phone, @customer_email);
            SELECT LAST_INSERT_ID();
            """;
        Add(insertOrder, "@order_number", $"RB{DateTime.Now:yyyyMMddHHmmssfff}{sequence:D2}{Guid.NewGuid().ToString("N")[..4]}");
        Add(insertOrder, "@table_id", sourceOrder.TableId);
        Add(insertOrder, "@server_employee_id", sourceOrder.ServerEmployeeId);
        Add(insertOrder, "@status", sourceOrder.Status);
        Add(insertOrder, "@customer_name", string.IsNullOrWhiteSpace(sourceOrder.CustomerName) ? null : sourceOrder.CustomerName);
        Add(insertOrder, "@customer_phone", string.IsNullOrWhiteSpace(sourceOrder.CustomerPhone) ? null : sourceOrder.CustomerPhone);
        Add(insertOrder, "@customer_email", string.IsNullOrWhiteSpace(sourceOrder.CustomerEmail) ? null : sourceOrder.CustomerEmail);
        var childOrderId = Convert.ToInt32(await insertOrder.ExecuteScalarAsync());

        await ExecuteInTransactionAsync(
            connection,
            transaction,
            """
            UPDATE orders
            SET manager_justification = @comment,
                updated_at = CURRENT_TIMESTAMP
            WHERE id = @order_id;
            """,
            ("@comment", $"Split part {sequence} of {totalParts} from {sourceOrder.OrderNumber}."),
            ("@order_id", childOrderId));

        return childOrderId;
    }

    private async Task<MySqlConnection> OpenDatabaseConnectionAsync()
    {
        var connection = new MySqlConnection(_account.Database("krest"));
        await connection.OpenAsync();
        return connection;
    }

    private static async Task ExecuteInTransactionAsync(MySqlConnection connection, DbTransaction transaction, string sql, params (string Name, object? Value)[] parameters)
    {
        await using var command = connection.CreateCommand();
        command.Transaction = (MySqlTransaction)transaction;
        command.CommandText = sql;
        foreach (var parameter in parameters)
        {
            Add(command, parameter.Name, parameter.Value);
        }

        await command.ExecuteNonQueryAsync();
    }

    private static async Task AddHistoryAsync(MySqlConnection connection, DbTransaction transaction, int orderId, string status, int employeeId, string comment)
    {
        await ExecuteInTransactionAsync(
            connection,
            transaction,
            """
            INSERT INTO order_status_history (order_id, status, changed_by_employee_id, comment)
            VALUES (@order_id, @status, @employee_id, @comment);
            """,
            ("@order_id", orderId),
            ("@status", status),
            ("@employee_id", employeeId),
            ("@comment", comment));
    }

    private static async Task<object> ScalarAsync(MySqlConnection connection, string sql)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        return await command.ExecuteScalarAsync() ?? 0;
    }

    private static void Add(MySqlCommand command, string name, object? value)
    {
        command.Parameters.AddWithValue(name, value ?? DBNull.Value);
    }

    private static async Task EnsureActiveEmployeeRoleAsync(
        MySqlConnection connection,
        DbTransaction transaction,
        int employeeId,
        string roleName,
        bool allowSuperAdmin = false)
    {
        await using var command = connection.CreateCommand();
        command.Transaction = (MySqlTransaction)transaction;
        command.CommandText = """
            SELECT COUNT(*)
            FROM employees e
            INNER JOIN employee_roles er ON er.employee_id = e.id
            INNER JOIN roles r ON r.id = er.role_id
            WHERE e.id = @employee_id
              AND e.is_active = TRUE
              AND (r.name = @role_name OR (@allow_super_admin = TRUE AND r.name = @admin_role));
            """;
        Add(command, "@employee_id", employeeId);
        Add(command, "@role_name", roleName);
        Add(command, "@allow_super_admin", allowSuperAdmin);
        Add(command, "@admin_role", RestoRoles.SuperAdmin);
        if (Convert.ToInt32(await command.ExecuteScalarAsync() ?? 0) == 0)
        {
            throw new InvalidOperationException($"Only an active {roleName} can complete this action.");
        }
    }

    private static AppConfig MapAppConfig(DbDataReader reader)
    {
        return new AppConfig
        {
            Id = ReadInt(reader, "id"),
            AppName = ReadText(reader, "app_name"),
            LogoUrl = ReadText(reader, "logo_url"),
            HeroTitle = ReadText(reader, "hero_title"),
            HeroSubtitle = ReadText(reader, "hero_subtitle"),
            AboutContent = ReadText(reader, "about_content"),
            ServicesContent = ReadText(reader, "services_content"),
            ContactPhone = ReadText(reader, "contact_phone"),
            ContactEmail = ReadText(reader, "contact_email"),
            Address = ReadText(reader, "address"),
            UpiId = ReadText(reader, "upi_id"),
            UpiPayeeName = ReadText(reader, "upi_payee_name"),
            TaxPercent = ReadDecimal(reader, "tax_percent"),
            ServiceChargePercent = ReadDecimal(reader, "service_charge_percent"),
            DeliveryCharge = ReadDecimal(reader, "delivery_charge"),
            GuestParcelOrderingEnabled = ReadBool(reader, "guest_parcel_ordering_enabled"),
        };
    }

    private static PrintTemplate MapPrintTemplate(DbDataReader reader)
    {
        return new PrintTemplate
        {
            Id = ReadInt(reader, "id"),
            HeaderText = ReadText(reader, "header_text"),
            AddressText = ReadText(reader, "address_text"),
            PhoneText = ReadText(reader, "phone_text"),
            FooterText = ReadText(reader, "footer_text"),
            ShowLogo = ReadBool(reader, "show_logo"),
            LogoDataUrl = ReadText(reader, "logo_data_url"),
            PaperWidthMm = ReadInt(reader, "paper_width_mm"),
            FontSizePx = ReadInt(reader, "font_size_px"),
            ShowTaxBreakup = ReadBool(reader, "show_tax_breakup"),
            ShowServiceCharge = ReadBool(reader, "show_service_charge"),
            GstinNumber = ReadText(reader, "gstin_number")
        };
    }

    private static RestaurantOrder MapOrder(DbDataReader reader)
    {
        return new RestaurantOrder
        {
            Id = ReadInt(reader, "id"),
            OrderNumber = ReadText(reader, "order_number"),
            TableId = ReadInt(reader, "table_id"),
            TableName = ReadText(reader, "table_name"),
            ServerEmployeeId = ReadInt(reader, "server_employee_id"),
            ServerName = ReadText(reader, "server_name"),
            Status = ReadText(reader, "status"),
            FulfillmentStatus = ReadText(reader, "fulfillment_status"),
            SubTotal = ReadDecimal(reader, "sub_total"),
            DiscountAmount = ReadDecimal(reader, "discount_amount"),
            ParcelAmount = ReadDecimal(reader, "parcel_amount"),
            TaxAmount = ReadDecimal(reader, "tax_amount"),
            ServiceChargeAmount = ReadDecimal(reader, "service_charge_amount"),
            TotalAmount = ReadDecimal(reader, "total_amount"),
            DeliveryCharge = ReadDecimal(reader, "delivery_charge"),
            PaymentMethod = ReadText(reader, "payment_method"),
            PaidAmount = ReadDecimal(reader, "paid_amount"),
            ReturnAmount = ReadDecimal(reader, "return_amount"),
            CancellationReason = ReadText(reader, "cancellation_reason"),
            ManagerJustification = ReadText(reader, "manager_justification"),
            CustomerName = ReadText(reader, "customer_name"),
            CustomerPhone = ReadText(reader, "customer_phone"),
            CustomerEmail = ReadText(reader, "customer_email"),
            CreatedAt = ReadDateTime(reader, "created_at"),
            UpdatedAt = ReadDateTime(reader, "updated_at")
        };
    }

    private static List<string> SplitText(string value)
    {
        return string.IsNullOrWhiteSpace(value)
            ? []
            : value.Split('|', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();
    }

    private static string ReadText(DbDataReader reader, string column)
    {
        var value = reader[column];
        return value is DBNull ? "" : Convert.ToString(value) ?? "";
    }

    private static string? ReadNullableText(DbDataReader reader, string column)
    {
        var value = reader[column];
        return value is DBNull ? null : Convert.ToString(value);
    }

    private static int ReadInt(DbDataReader reader, string column)
    {
        var value = reader[column];
        return value is DBNull ? 0 : Convert.ToInt32(value);
    }

    private static int? ReadNullableInt(DbDataReader reader, string column)
    {
        var value = reader[column];
        return value is DBNull ? null : Convert.ToInt32(value);
    }

    private static decimal ReadDecimal(DbDataReader reader, string column)
    {
        var value = reader[column];
        return value is DBNull ? 0 : Convert.ToDecimal(value);
    }

    private static bool ReadBool(DbDataReader reader, string column)
    {
        var value = reader[column];
        return value is not DBNull && Convert.ToBoolean(value);
    }

    private static DateTime ReadDateTime(DbDataReader reader, string column)
    {
        var value = reader[column];
        return value is DBNull ? DateTime.MinValue : Convert.ToDateTime(value);
    }

    private static DateTime ReadDate(DbDataReader reader, string column)
    {
        var value = reader[column];
        if (value is DBNull)
        {
            return DateTime.MinValue;
        }

        if (value is DateTime dt)
        {
            return dt.Date;
        }

        return Convert.ToDateTime(value).Date;
    }

    private static DateTime? ReadNullableDateTime(DbDataReader reader, string column)
    {
        var value = reader[column];
        return value is DBNull ? null : Convert.ToDateTime(value);
    }

    private static TimeSpan? ReadNullableTime(DbDataReader reader, string column)
    {
        var value = reader[column];
        return value is DBNull ? null : (TimeSpan)value;
    }

    private const string SchemaSql = """
        CREATE TABLE IF NOT EXISTS app_config (
            id INT PRIMARY KEY,
            app_name VARCHAR(120) NOT NULL,
            logo_url LONGTEXT NULL,
            hero_title VARCHAR(220) NOT NULL,
            hero_subtitle TEXT NOT NULL,
            about_content TEXT NOT NULL,
            services_content TEXT NOT NULL,
            contact_phone VARCHAR(40) NOT NULL,
            contact_email VARCHAR(160) NOT NULL,
            address VARCHAR(300) NOT NULL,
            upi_id VARCHAR(120) NOT NULL,
            upi_payee_name VARCHAR(160) NOT NULL,
            tax_percent DECIMAL(6,2) NOT NULL DEFAULT 0,
            service_charge_percent DECIMAL(6,2) NOT NULL DEFAULT 0,
            delivery_charge DECIMAL(12,2) NOT NULL DEFAULT 0.00,
            guest_parcel_ordering_enabled BOOLEAN NOT NULL DEFAULT TRUE
        );

        CREATE TABLE IF NOT EXISTS razorpay_settings (
            id INT PRIMARY KEY,
            mode VARCHAR(20) NOT NULL DEFAULT 'Sandbox',
            payout_account_number VARCHAR(80) NOT NULL DEFAULT '',
            sandbox_key_id VARCHAR(120) NOT NULL DEFAULT '',
            sandbox_key_secret TEXT NULL,
            live_key_id VARCHAR(120) NOT NULL DEFAULT '',
            live_key_secret TEXT NULL
        );

        CREATE TABLE IF NOT EXISTS roles (
            id INT AUTO_INCREMENT PRIMARY KEY,
            name VARCHAR(60) NOT NULL UNIQUE
        );

        CREATE TABLE IF NOT EXISTS employees (
            id INT AUTO_INCREMENT PRIMARY KEY,
            name VARCHAR(160) NOT NULL,
            username VARCHAR(80) NOT NULL UNIQUE,
            password_hash CHAR(64) NOT NULL,
            phone VARCHAR(40) NULL,
            email VARCHAR(160) NULL,
            salary DECIMAL(12,2) NOT NULL DEFAULT 0,
            is_active BOOLEAN NOT NULL DEFAULT TRUE,
            created_at DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP
        );

        CREATE TABLE IF NOT EXISTS employee_roles (
            employee_id INT NOT NULL,
            role_id INT NOT NULL,
            PRIMARY KEY (employee_id, role_id),
            CONSTRAINT fk_employee_roles_employee FOREIGN KEY (employee_id) REFERENCES employees(id) ON DELETE CASCADE,
            CONSTRAINT fk_employee_roles_role FOREIGN KEY (role_id) REFERENCES roles(id) ON DELETE CASCADE
        );

        CREATE TABLE IF NOT EXISTS restaurant_tables (
            id INT AUTO_INCREMENT PRIMARY KEY,
            table_name VARCHAR(80) NOT NULL UNIQUE,
            seats INT NOT NULL DEFAULT 4,
            status VARCHAR(40) NOT NULL DEFAULT 'Available',
            assigned_employee_id INT NULL,
            CONSTRAINT fk_tables_employee FOREIGN KEY (assigned_employee_id) REFERENCES employees(id) ON DELETE SET NULL
        );

        CREATE TABLE IF NOT EXISTS menu_categories (
            id INT AUTO_INCREMENT PRIMARY KEY,
            name VARCHAR(255) NOT NULL UNIQUE,
            description TEXT NULL,
            is_active BOOLEAN NOT NULL DEFAULT TRUE
        );

        CREATE TABLE IF NOT EXISTS products (
            id INT AUTO_INCREMENT PRIMARY KEY,
            category_id INT NOT NULL,
            name VARCHAR(255) NOT NULL UNIQUE,
            description TEXT NULL,
            price DECIMAL(12,2) NOT NULL DEFAULT 0,
            is_veg BOOLEAN NOT NULL DEFAULT TRUE,
            is_active BOOLEAN NOT NULL DEFAULT TRUE,
            image_url VARCHAR(500) NULL,
            CONSTRAINT fk_products_category FOREIGN KEY (category_id) REFERENCES menu_categories(id)
        );

        CREATE TABLE IF NOT EXISTS discount_offers (
            id INT AUTO_INCREMENT PRIMARY KEY,
            title VARCHAR(180) NOT NULL,
            discount_percent DECIMAL(6,2) NOT NULL DEFAULT 0,
            starts_on DATE NULL,
            ends_on DATE NULL,
            is_active BOOLEAN NOT NULL DEFAULT TRUE
        );

        CREATE TABLE IF NOT EXISTS attendance_records (
            id INT AUTO_INCREMENT PRIMARY KEY,
            employee_id INT NOT NULL,
            attendance_date DATE NOT NULL,
            status VARCHAR(40) NOT NULL,
            check_in TIME NULL,
            check_out TIME NULL,
            notes TEXT NULL,
            UNIQUE KEY uq_attendance_employee_date (employee_id, attendance_date),
            CONSTRAINT fk_attendance_employee FOREIGN KEY (employee_id) REFERENCES employees(id) ON DELETE CASCADE
        );

        CREATE TABLE IF NOT EXISTS salary_payments (
            id INT AUTO_INCREMENT PRIMARY KEY,
            employee_id INT NOT NULL,
            salary_month DATE NOT NULL,
            gross_salary DECIMAL(12,2) NOT NULL DEFAULT 0,
            deductions DECIMAL(12,2) NOT NULL DEFAULT 0,
            net_paid DECIMAL(12,2) NOT NULL DEFAULT 0,
            paid_on DATE NOT NULL,
            notes TEXT NULL,
            CONSTRAINT fk_salary_employee FOREIGN KEY (employee_id) REFERENCES employees(id) ON DELETE CASCADE
        );

        CREATE TABLE IF NOT EXISTS orders (
            id INT AUTO_INCREMENT PRIMARY KEY,
            order_number VARCHAR(40) NOT NULL UNIQUE,
            table_id INT NOT NULL,
            server_employee_id INT NOT NULL,
            status VARCHAR(60) NOT NULL,
            fulfillment_status VARCHAR(40) NOT NULL DEFAULT 'Pending',
            sub_total DECIMAL(12,2) NOT NULL DEFAULT 0,
            discount_amount DECIMAL(12,2) NOT NULL DEFAULT 0,
            parcel_amount DECIMAL(12,2) NOT NULL DEFAULT 0,
            tax_amount DECIMAL(12,2) NOT NULL DEFAULT 0,
            service_charge_amount DECIMAL(12,2) NOT NULL DEFAULT 0,
            total_amount DECIMAL(12,2) NOT NULL DEFAULT 0,
            payment_method VARCHAR(40) NULL,
            paid_amount DECIMAL(12,2) NOT NULL DEFAULT 0,
            return_amount DECIMAL(12,2) NOT NULL DEFAULT 0,
            cancellation_reason TEXT NULL,
            manager_justification TEXT NULL,
            customer_name VARCHAR(160) NULL,
            customer_phone VARCHAR(40) NULL,
            customer_email VARCHAR(254) NULL,
            razorpay_order_id VARCHAR(80) NULL,
            cashier_employee_id INT NULL,
            manager_employee_id INT NULL,
            created_at DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP,
            updated_at DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP ON UPDATE CURRENT_TIMESTAMP,
            KEY ix_orders_status (status),
            KEY ix_orders_updated_at (updated_at),
            CONSTRAINT fk_orders_table FOREIGN KEY (table_id) REFERENCES restaurant_tables(id),
            CONSTRAINT fk_orders_server FOREIGN KEY (server_employee_id) REFERENCES employees(id),
            CONSTRAINT fk_orders_cashier FOREIGN KEY (cashier_employee_id) REFERENCES employees(id) ON DELETE SET NULL,
            CONSTRAINT fk_orders_manager FOREIGN KEY (manager_employee_id) REFERENCES employees(id) ON DELETE SET NULL
        );

        CREATE TABLE IF NOT EXISTS order_items (
            id INT AUTO_INCREMENT PRIMARY KEY,
            order_id INT NOT NULL,
            product_id INT NOT NULL,
            product_name VARCHAR(255) NOT NULL,
            category_name VARCHAR(255) NOT NULL,
            quantity INT NOT NULL,
            unit_price DECIMAL(12,2) NOT NULL DEFAULT 0,
            line_total DECIMAL(12,2) NOT NULL DEFAULT 0,
            parcel_quantity INT NOT NULL DEFAULT 0,
            parcel_option_id INT NULL,
            parcel_option_name VARCHAR(120) NOT NULL DEFAULT '',
            parcel_unit_amount DECIMAL(12,2) NOT NULL DEFAULT 0,
            notes TEXT NULL,
            CONSTRAINT fk_order_items_order FOREIGN KEY (order_id) REFERENCES orders(id) ON DELETE CASCADE,
            CONSTRAINT fk_order_items_product FOREIGN KEY (product_id) REFERENCES products(id)
        );

        CREATE TABLE IF NOT EXISTS order_status_history (
            id INT AUTO_INCREMENT PRIMARY KEY,
            order_id INT NOT NULL,
            status VARCHAR(60) NOT NULL,
            changed_by_employee_id INT NOT NULL,
            comment TEXT NULL,
            created_at DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP,
            CONSTRAINT fk_order_history_order FOREIGN KEY (order_id) REFERENCES orders(id) ON DELETE CASCADE,
            CONSTRAINT fk_order_history_employee FOREIGN KEY (changed_by_employee_id) REFERENCES employees(id)
        );

        INSERT INTO app_config
            (id, app_name, logo_url, hero_title, hero_subtitle, about_content, services_content, contact_phone, contact_email, address, upi_id, upi_payee_name, tax_percent, service_charge_percent, delivery_charge, guest_parcel_ordering_enabled)
        SELECT 1, 'KarshResto', '', 'Modern dining, fast billing',
               'A connected restaurant workflow from table orders to kitchen status, UPI billing, and revenue reporting.',
               'Fresh food, attentive service, and a billing workflow designed for busy restaurant teams.',
               'Dine-in service, quick table ordering, chef notifications, UPI payments, cashier billing, and manager approvals.',
               '+91 98765 43210', 'hello@KarshResto.local', 'Restaurant Street, Chennai', 'admin@upi', 'KarshResto', 5.00, 2.00, 50.00, TRUE
        WHERE NOT EXISTS (SELECT 1 FROM app_config WHERE id = 1);

        INSERT INTO roles (name) VALUES
            ('Super Admin'),
            ('Manager'),
            ('Server'),
            ('Kitchen Chef'),
            ('Cashier')
        ON DUPLICATE KEY UPDATE name = VALUES(name);

        INSERT IGNORE INTO employees (name, username, password_hash, phone, email, salary, is_active) VALUES
            ('Guest orders', 'server', '-', '', '', 0, TRUE);
        INSERT IGNORE INTO employee_roles (employee_id, role_id)
        SELECT e.id, r.id FROM employees e INNER JOIN roles r ON r.name = 'Server' WHERE e.username = 'server';

        INSERT INTO restaurant_tables (table_name, seats, status) VALUES
            ('Table 1', 4, 'Available'),
            ('Table 2', 4, 'Available'),
            ('Table 3', 6, 'Available'),
            ('Table 4', 2, 'Available'),
            ('Family Table', 8, 'Available'),
            ('Parcel Counter', 1, 'Available'),
            ('Online Delivery', 1, 'Available')
        ON DUPLICATE KEY UPDATE seats = VALUES(seats);

        INSERT INTO menu_categories (name, description, is_active) VALUES
            ('Starters', 'Fast-moving appetizers for dine-in guests.', TRUE),
            ('Main Course', 'Signature rice, curry, and meal plates.', TRUE),
            ('Beverages', 'Fresh drinks and hot beverages.', TRUE),
            ('Desserts', 'Sweet finishes for every bill.', TRUE)
        ON DUPLICATE KEY UPDATE description = VALUES(description), is_active = VALUES(is_active);

        INSERT INTO products (category_id, name, description, price, is_veg, is_active)
        SELECT c.id, 'Paneer Tikka', 'Charred paneer with house spice blend.', 220.00, TRUE, TRUE FROM menu_categories c WHERE c.name = 'Starters'
        ON DUPLICATE KEY UPDATE category_id = VALUES(category_id), description = VALUES(description), price = VALUES(price), is_veg = VALUES(is_veg), is_active = VALUES(is_active);
        INSERT INTO products (category_id, name, description, price, is_veg, is_active)
        SELECT c.id, 'Chicken 65', 'Crisp fried chicken tossed with curry leaves.', 240.00, FALSE, TRUE FROM menu_categories c WHERE c.name = 'Starters'
        ON DUPLICATE KEY UPDATE category_id = VALUES(category_id), description = VALUES(description), price = VALUES(price), is_veg = VALUES(is_veg), is_active = VALUES(is_active);
        INSERT INTO products (category_id, name, description, price, is_veg, is_active)
        SELECT c.id, 'Veg Biryani', 'Aromatic basmati rice with vegetables and raita.', 260.00, TRUE, TRUE FROM menu_categories c WHERE c.name = 'Main Course'
        ON DUPLICATE KEY UPDATE category_id = VALUES(category_id), description = VALUES(description), price = VALUES(price), is_veg = VALUES(is_veg), is_active = VALUES(is_active);
        INSERT INTO products (category_id, name, description, price, is_veg, is_active)
        SELECT c.id, 'Chicken Biryani', 'Layered rice and chicken cooked dum style.', 320.00, FALSE, TRUE FROM menu_categories c WHERE c.name = 'Main Course'
        ON DUPLICATE KEY UPDATE category_id = VALUES(category_id), description = VALUES(description), price = VALUES(price), is_veg = VALUES(is_veg), is_active = VALUES(is_active);
        INSERT INTO products (category_id, name, description, price, is_veg, is_active)
        SELECT c.id, 'Fresh Lime Soda', 'Chilled lime soda served sweet, salt, or mixed.', 90.00, TRUE, TRUE FROM menu_categories c WHERE c.name = 'Beverages'
        ON DUPLICATE KEY UPDATE category_id = VALUES(category_id), description = VALUES(description), price = VALUES(price), is_veg = VALUES(is_veg), is_active = VALUES(is_active);
        INSERT INTO products (category_id, name, description, price, is_veg, is_active)
        SELECT c.id, 'Filter Coffee', 'South Indian filter coffee served hot.', 70.00, TRUE, TRUE FROM menu_categories c WHERE c.name = 'Beverages'
        ON DUPLICATE KEY UPDATE category_id = VALUES(category_id), description = VALUES(description), price = VALUES(price), is_veg = VALUES(is_veg), is_active = VALUES(is_active);
        INSERT INTO products (category_id, name, description, price, is_veg, is_active)
        SELECT c.id, 'Gulab Jamun', 'Warm milk-solid dumplings in syrup.', 110.00, TRUE, TRUE FROM menu_categories c WHERE c.name = 'Desserts'
        ON DUPLICATE KEY UPDATE category_id = VALUES(category_id), description = VALUES(description), price = VALUES(price), is_veg = VALUES(is_veg), is_active = VALUES(is_active);

        INSERT INTO discount_offers (title, discount_percent, starts_on, ends_on, is_active)
        SELECT 'Opening Week Offer', 5.00, CURRENT_DATE(), DATE_ADD(CURRENT_DATE(), INTERVAL 30 DAY), TRUE
        WHERE NOT EXISTS (SELECT 1 FROM discount_offers WHERE title = 'Opening Week Offer');
        """;

    private static async Task EnsureColumnsAsync(MySqlConnection connection)
    {
        await EnsureColumnLengthAsync(connection, "menu_categories", "name", 255, "ALTER TABLE menu_categories MODIFY COLUMN name VARCHAR(255) NOT NULL;");
        await EnsureColumnLengthAsync(connection, "products", "name", 255, "ALTER TABLE products MODIFY COLUMN name VARCHAR(255) NOT NULL;");
        await EnsureColumnLengthAsync(connection, "order_items", "product_name", 255, "ALTER TABLE order_items MODIFY COLUMN product_name VARCHAR(255) NOT NULL;");
        await EnsureColumnLengthAsync(connection, "order_items", "category_name", 255, "ALTER TABLE order_items MODIFY COLUMN category_name VARCHAR(255) NOT NULL;");

        await EnsureColumnTypeAsync(connection, "app_config", "logo_url", "LONGTEXT", "ALTER TABLE app_config MODIFY COLUMN logo_url LONGTEXT NULL;");
        await EnsureColumnTypeAsync(connection, "products", "image_url", "LONGTEXT", "ALTER TABLE products MODIFY COLUMN image_url LONGTEXT NULL;");
        await EnsureColumnAsync(connection, "app_config", "delivery_charge", "ALTER TABLE app_config ADD COLUMN delivery_charge DECIMAL(12,2) NOT NULL DEFAULT 0.00;");
        await EnsureColumnAsync(connection, "app_config", "guest_parcel_ordering_enabled", "ALTER TABLE app_config ADD COLUMN guest_parcel_ordering_enabled BOOLEAN NOT NULL DEFAULT TRUE;");
        await EnsureColumnAsync(connection, "orders", "delivery_charge", "ALTER TABLE orders ADD COLUMN delivery_charge DECIMAL(12,2) NOT NULL DEFAULT 0.00;");
        await EnsureColumnAsync(connection, "orders", "parcel_amount", "ALTER TABLE orders ADD COLUMN parcel_amount DECIMAL(12,2) NOT NULL DEFAULT 0;");
        await EnsureFulfillmentStatusColumnAsync(connection);
        await EnsureColumnAsync(connection, "orders", "customer_name", "ALTER TABLE orders ADD COLUMN customer_name VARCHAR(160) NULL;");
        await EnsureColumnAsync(connection, "orders", "customer_phone", "ALTER TABLE orders ADD COLUMN customer_phone VARCHAR(40) NULL;");
        await EnsureColumnAsync(connection, "orders", "customer_email", "ALTER TABLE orders ADD COLUMN customer_email VARCHAR(254) NULL;");
        await EnsureColumnAsync(connection, "orders", "razorpay_order_id", "ALTER TABLE orders ADD COLUMN razorpay_order_id VARCHAR(80) NULL;");
        await EnsureColumnAbsentAsync(connection, "phonepe_merchant_id");
        await EnsureColumnAbsentAsync(connection, "phonepe_salt_key");
        await EnsureColumnAbsentAsync(connection, "phonepe_salt_index");
        await EnsureColumnAbsentAsync(connection, "phonepe_is_live_mode");
        await EnsureColumnAsync(connection, "order_items", "parcel_quantity", "ALTER TABLE order_items ADD COLUMN parcel_quantity INT NOT NULL DEFAULT 0;");
        await EnsureColumnAsync(connection, "order_items", "parcel_option_id", "ALTER TABLE order_items ADD COLUMN parcel_option_id INT NULL;");
        await EnsureColumnAsync(connection, "order_items", "parcel_option_name", "ALTER TABLE order_items ADD COLUMN parcel_option_name VARCHAR(120) NOT NULL DEFAULT '';");
        await EnsureColumnAsync(connection, "order_items", "parcel_unit_amount", "ALTER TABLE order_items ADD COLUMN parcel_unit_amount DECIMAL(12,2) NOT NULL DEFAULT 0;");

        await EnsureTableAsync(
            connection,
            "parcel_options",
            """
            CREATE TABLE IF NOT EXISTS parcel_options (
                id INT AUTO_INCREMENT PRIMARY KEY,
                name VARCHAR(120) NOT NULL,
                amount DECIMAL(12,2) NOT NULL DEFAULT 0,
                is_active BOOLEAN NOT NULL DEFAULT TRUE
            );
            """);

        await EnsureSeedParcelOptionsAsync(connection);

        // Ensure critical indexes are created to optimize query performance on cloud DB
        await EnsureIndexAsync(connection, "discount_offers", "ix_discount_offers_active", "CREATE INDEX ix_discount_offers_active ON discount_offers (is_active, starts_on, ends_on);");
        await EnsureIndexAsync(connection, "employees", "ix_employees_is_active", "CREATE INDEX ix_employees_is_active ON employees (is_active);");
        await EnsureIndexAsync(connection, "products", "ix_products_is_active", "CREATE INDEX ix_products_is_active ON products (is_active);");
        await EnsureIndexAsync(connection, "restaurant_tables", "ix_tables_status", "CREATE INDEX ix_tables_status ON restaurant_tables (status);");
        await EnsureIndexAsync(connection, "orders", "ix_orders_created_at", "CREATE INDEX ix_orders_created_at ON orders (created_at);");
        await EnsureIndexAsync(connection, "order_items", "ix_order_items_category_name", "CREATE INDEX ix_order_items_category_name ON order_items (category_name);");
        await EnsureIndexAsync(connection, "menu_categories", "ix_menu_categories_is_active", "CREATE INDEX ix_menu_categories_is_active ON menu_categories (is_active);");
        await EnsureIndexAsync(connection, "products", "ix_products_category_id", "CREATE INDEX ix_products_category_id ON products (category_id);");
        await EnsureIndexAsync(connection, "products", "ix_products_category_active", "CREATE INDEX ix_products_category_active ON products (category_id, is_active);");
        await EnsureIndexAsync(connection, "products", "ix_products_menu_lookup", "CREATE INDEX ix_products_menu_lookup ON products (category_id, is_active, name);");

        await EnsureTableAsync(
            connection,
            "table_reservations",
            """
            CREATE TABLE IF NOT EXISTS table_reservations (
                id INT AUTO_INCREMENT PRIMARY KEY,
                table_id INT NULL,
                assigned_employee_id INT NULL,
                guest_name VARCHAR(160) NOT NULL,
                guest_phone VARCHAR(40) NOT NULL,
                reservation_at DATETIME NOT NULL,
                guest_count INT NOT NULL DEFAULT 2,
                notes TEXT NULL,
                status VARCHAR(40) NOT NULL DEFAULT 'Pending',
                created_at DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP,
                KEY ix_reservations_date_status (reservation_at, status),
                KEY ix_reservations_assigned_status (assigned_employee_id, status, reservation_at),
                CONSTRAINT fk_reservations_table FOREIGN KEY (table_id) REFERENCES restaurant_tables(id) ON DELETE SET NULL,
                CONSTRAINT fk_reservations_employee FOREIGN KEY (assigned_employee_id) REFERENCES employees(id) ON DELETE SET NULL
            );
            """);
        await EnsureColumnAsync(connection, "table_reservations", "assigned_employee_id", "ALTER TABLE table_reservations ADD COLUMN assigned_employee_id INT NULL;");
        await EnsureIndexAsync(connection, "table_reservations", "ix_reservations_assigned_status", "CREATE INDEX ix_reservations_assigned_status ON table_reservations (assigned_employee_id, status, reservation_at);");

        await EnsureTableAsync(
            connection,
            "print_template",
            """
            CREATE TABLE IF NOT EXISTS print_template (
                id INT PRIMARY KEY,
                header_text VARCHAR(300) NOT NULL DEFAULT 'KarshResto',
                address_text VARCHAR(500) NOT NULL DEFAULT '',
                phone_text VARCHAR(100) NOT NULL DEFAULT '',
                footer_text VARCHAR(500) NOT NULL DEFAULT 'Thank you! Visit again.',
                show_logo BOOLEAN NOT NULL DEFAULT TRUE,
                logo_data_url LONGTEXT NULL,
                paper_width_mm INT NOT NULL DEFAULT 80,
                font_size_px INT NOT NULL DEFAULT 12,
                show_tax_breakup BOOLEAN NOT NULL DEFAULT TRUE,
                show_service_charge BOOLEAN NOT NULL DEFAULT TRUE,
                gstin_number VARCHAR(40) NOT NULL DEFAULT '',
                updated_at DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP ON UPDATE CURRENT_TIMESTAMP
            );
            """);
        await EnsureSeedPrintTemplateAsync(connection);
    }

    private static async Task EnsureIndexAsync(MySqlConnection connection, string tableName, string indexName, string createIndexSql)
    {
        await using var cmd = connection.CreateCommand();
        cmd.CommandText = """
            SELECT COUNT(*)
            FROM information_schema.STATISTICS
            WHERE TABLE_SCHEMA = DATABASE()
              AND TABLE_NAME = @table
              AND INDEX_NAME = @index;
            """;
        Add(cmd, "@table", tableName);
        Add(cmd, "@index", indexName);
        
        var count = Convert.ToInt32(await cmd.ExecuteScalarAsync() ?? 0);
        if (count > 0)
        {
            return;
        }

        await using var alter = connection.CreateCommand();
        alter.CommandText = createIndexSql;
        await alter.ExecuteNonQueryAsync();
    }


    private static async Task EnsureColumnTypeAsync(MySqlConnection connection, string table, string column, string expectedDataType, string ddl)
    {
        await using var cmd = connection.CreateCommand();
        cmd.CommandText = """
            SELECT DATA_TYPE
            FROM information_schema.COLUMNS
            WHERE TABLE_SCHEMA = DATABASE()
              AND TABLE_NAME = @table
              AND COLUMN_NAME = @column
            LIMIT 1;
            """;
        Add(cmd, "@table", table);
        Add(cmd, "@column", column);
        var current = Convert.ToString(await cmd.ExecuteScalarAsync() ?? "") ?? "";
        if (string.IsNullOrWhiteSpace(current))
        {
            return;
        }

        if (string.Equals(current, expectedDataType, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        await using var alter = connection.CreateCommand();
        alter.CommandText = ddl;
        await alter.ExecuteNonQueryAsync();
    }

    private static async Task EnsureColumnLengthAsync(MySqlConnection connection, string table, string column, int expectedLength, string ddl)
    {
        await using var cmd = connection.CreateCommand();
        cmd.CommandText = """
            SELECT CHARACTER_MAXIMUM_LENGTH
            FROM information_schema.COLUMNS
            WHERE TABLE_SCHEMA = DATABASE()
              AND TABLE_NAME = @table
              AND COLUMN_NAME = @column
            LIMIT 1;
            """;
        Add(cmd, "@table", table);
        Add(cmd, "@column", column);
        var currentLenObj = await cmd.ExecuteScalarAsync();
        if (currentLenObj != null && currentLenObj != DBNull.Value)
        {
            var currentLen = Convert.ToInt32(currentLenObj);
            if (currentLen < expectedLength)
            {
                await using var alterCmd = connection.CreateCommand();
                alterCmd.CommandText = ddl;
                await alterCmd.ExecuteNonQueryAsync();
            }
        }
    }

    private static async Task EnsureTableAsync(MySqlConnection connection, string table, string ddl)
    {
        await using var exists = connection.CreateCommand();
        exists.CommandText = """
            SELECT COUNT(*)
            FROM information_schema.TABLES
            WHERE TABLE_SCHEMA = DATABASE()
              AND TABLE_NAME = @table;
            """;
        Add(exists, "@table", table);
        var count = Convert.ToInt32(await exists.ExecuteScalarAsync() ?? 0);
        if (count > 0)
        {
            return;
        }

        await using var create = connection.CreateCommand();
        create.CommandText = ddl;
        await create.ExecuteNonQueryAsync();
    }

    private static async Task EnsureSeedParcelOptionsAsync(MySqlConnection connection)
    {
        await using var cmd = connection.CreateCommand();
        cmd.CommandText = """
            INSERT INTO parcel_options (name, amount, is_active)
            SELECT 'Small parcel', 10.00, TRUE
            WHERE NOT EXISTS (SELECT 1 FROM parcel_options WHERE name = 'Small parcel');

            INSERT INTO parcel_options (name, amount, is_active)
            SELECT 'Large parcel', 20.00, TRUE
            WHERE NOT EXISTS (SELECT 1 FROM parcel_options WHERE name = 'Large parcel');
            """;
        await cmd.ExecuteNonQueryAsync();
    }

    private static async Task EnsureSeedPrintTemplateAsync(MySqlConnection connection)
    {
        await using var cmd = connection.CreateCommand();
        cmd.CommandText = """
            INSERT INTO print_template (id, header_text, address_text, phone_text, footer_text, show_logo, logo_data_url, paper_width_mm, font_size_px, show_tax_breakup, show_service_charge, gstin_number)
            SELECT 1, 'KarshResto', '', '', 'Thank you! Visit again.', TRUE, '', 80, 12, TRUE, TRUE, ''
            WHERE NOT EXISTS (SELECT 1 FROM print_template WHERE id = 1);
            """;
        await cmd.ExecuteNonQueryAsync();
    }

    private static async Task EnsureColumnAsync(MySqlConnection connection, string table, string column, string ddl)
    {
        await using var exists = connection.CreateCommand();
        exists.CommandText = """
            SELECT COUNT(*)
            FROM information_schema.COLUMNS
            WHERE TABLE_SCHEMA = DATABASE()
              AND TABLE_NAME = @table
              AND COLUMN_NAME = @column;
            """;
        Add(exists, "@table", table);
        Add(exists, "@column", column);
        var count = Convert.ToInt32(await exists.ExecuteScalarAsync() ?? 0);
        if (count > 0)
        {
            return;
        }

        await using var alter = connection.CreateCommand();
        alter.CommandText = ddl;
        await alter.ExecuteNonQueryAsync();
    }

    private static async Task EnsureFulfillmentStatusColumnAsync(MySqlConnection connection)
    {
        await using var exists = connection.CreateCommand();
        exists.CommandText = """
            SELECT COUNT(*)
            FROM information_schema.COLUMNS
            WHERE TABLE_SCHEMA = DATABASE()
              AND TABLE_NAME = 'orders'
              AND COLUMN_NAME = 'fulfillment_status';
            """;
        if (Convert.ToInt32(await exists.ExecuteScalarAsync() ?? 0) > 0)
        {
            return;
        }

        await using (var alter = connection.CreateCommand())
        {
            alter.CommandText = "ALTER TABLE orders ADD COLUMN fulfillment_status VARCHAR(40) NOT NULL DEFAULT 'Pending';";
            await alter.ExecuteNonQueryAsync();
        }

        await using var markExistingParcelOrdersDelivered = connection.CreateCommand();
        markExistingParcelOrdersDelivered.CommandText = """
            UPDATE orders o
            INNER JOIN restaurant_tables rt ON rt.id = o.table_id
            SET o.fulfillment_status = 'Delivered'
            WHERE o.status = @settled_status
              AND rt.table_name = @parcel_table;
            """;
        Add(markExistingParcelOrdersDelivered, "@settled_status", OrderStatuses.BillSettled);
        Add(markExistingParcelOrdersDelivered, "@parcel_table", "Parcel Counter");
        await markExistingParcelOrdersDelivered.ExecuteNonQueryAsync();
    }

    private static async Task EnsureColumnAbsentAsync(MySqlConnection connection, string column)
    {
        string[] legacyColumns = ["phonepe_merchant_id", "phonepe_salt_key", "phonepe_salt_index", "phonepe_is_live_mode"];
        if (!legacyColumns.Contains(column, StringComparer.Ordinal))
        {
            throw new ArgumentOutOfRangeException(nameof(column));
        }

        await using var exists = connection.CreateCommand();
        exists.CommandText = """
            SELECT COUNT(*)
            FROM information_schema.COLUMNS
            WHERE TABLE_SCHEMA = DATABASE()
              AND TABLE_NAME = 'app_config'
              AND COLUMN_NAME = @column;
            """;
        Add(exists, "@column", column);
        var count = Convert.ToInt32(await exists.ExecuteScalarAsync() ?? 0);
        if (count == 0)
        {
            return;
        }

        await using var alter = connection.CreateCommand();
        alter.CommandText = $"ALTER TABLE app_config DROP COLUMN `{column}`;";
        await alter.ExecuteNonQueryAsync();
    }

    /// <summary>
    /// Checks if payment has been received for an order.
    /// For demo purposes, this returns true if the order status has been updated to PaymentSubmitted or BillSettled.
    /// In production, this would integrate with a real payment gateway API or webhook handler.
    /// </summary>
    public async Task<bool> CheckPaymentReceivedAsync(int orderId)
    {
        var order = await GetOrderAsync(orderId);
        if (order is null)
        {
            return false;
        }

        // Payment is considered received when the order is marked as PaymentSubmitted or BillSettled
        return order.Status is OrderStatuses.PaymentSubmitted or OrderStatuses.BillSettled;
    }
}
