namespace KarshResto.Shared.Models;

public static class RestoRoles
{
    public const string SuperAdmin = "Super Admin";
    public const string Manager = "Manager";
    public const string Server = "Server";
    public const string KitchenChef = "Kitchen Chef";
    public const string Cashier = "Cashier";

    public static readonly string[] All =
    [
        SuperAdmin,
        Manager,
        Server,
        KitchenChef,
        Cashier
    ];
}

public static class OrderStatuses
{
    public const string PaymentPending = "Payment Pending";
    public const string Confirmed = "Confirmed";
    public const string FoodPreparing = "Food Preparing";
    public const string ReadyToServe = "Ready to Serve";
    public const string ReadyToBill = "Ready to Bill";
    public const string PaymentSubmitted = "Payment Submitted";
    public const string BillSettled = "Bill Settled";
    public const string CancellationRequested = "Cancellation Requested";
    public const string Cancelled = "Cancelled";

    public static readonly string[] BeforeCashier =
    [
        Confirmed,
        FoodPreparing,
        ReadyToServe,
        ReadyToBill
    ];

    public static readonly string[] Active =
    [
        Confirmed,
        FoodPreparing,
        ReadyToServe,
        ReadyToBill,
        PaymentSubmitted,
        CancellationRequested
    ];
}

public static class PaymentMethods
{
    public const string Upi = "UPI";
    public const string Cash = "Cash";
    public const string Card = "Card";
}

public sealed class AppConfig
{
    public int Id { get; set; } = 1;
    public string AppName { get; set; } = "KarshResto";
    public string LogoUrl { get; set; } = "";
    public string HeroTitle { get; set; } = "Modern dining, fast billing";
    public string HeroSubtitle { get; set; } = "A connected restaurant workflow from table orders to kitchen status, UPI billing, and revenue reporting.";
    public string AboutContent { get; set; } = "Fresh food, attentive service, and a billing workflow designed for busy restaurant teams.";
    public string ServicesContent { get; set; } = "Dine-in service, quick table ordering, chef notifications, UPI payments, cashier billing, and manager approvals.";
    public string ContactPhone { get; set; } = "+91 98765 43210";
    public string ContactEmail { get; set; } = "hello@KarshResto.local";
    public string Address { get; set; } = "Restaurant Street, Chennai";
    public string UpiId { get; set; } = "admin@upi";
    public string UpiPayeeName { get; set; } = "KarshResto";
    public decimal TaxPercent { get; set; } = 5;
    public decimal ServiceChargePercent { get; set; } = 2;
    public decimal DeliveryCharge { get; set; } = 0;
    public bool GuestParcelOrderingEnabled { get; set; } = true;
}

public sealed class ParcelOption
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public decimal Amount { get; set; }
    public bool IsActive { get; set; } = true;
}

public sealed class Employee
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public string Username { get; set; } = "";
    public string Phone { get; set; } = "";
    public string Email { get; set; } = "";
    public decimal Salary { get; set; }
    public bool IsActive { get; set; } = true;
    public List<string> RoleNames { get; set; } = [];
    public List<int> AssignedTableIds { get; set; } = [];
    public List<string> AssignedTableNames { get; set; } = [];
    public List<int> BranchIds { get; set; } = [];
    public List<string> BranchNames { get; set; } = [];
}

public sealed class Branch
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public string Code { get; set; } = "";
    public bool IsActive { get; set; } = true;
}

public sealed class DiningTable
{
    public int Id { get; set; }
    public string TableName { get; set; } = "";
    public int Seats { get; set; } = 4;
    public string Status { get; set; } = "Available";
    public int? AssignedEmployeeId { get; set; }
    public string AssignedEmployeeName { get; set; } = "";
}

public sealed class TableReservation
{
    public int Id { get; set; }
    public int? TableId { get; set; }
    public string TableName { get; set; } = "";
    public int? AssignedEmployeeId { get; set; }
    public string AssignedEmployeeName { get; set; } = "";
    public string GuestName { get; set; } = "";
    public string GuestPhone { get; set; } = "";
    public DateTime ReservationAt { get; set; }
    public int GuestCount { get; set; } = 2;
    public string Notes { get; set; } = "";
    public string Status { get; set; } = "Pending";
    public DateTime CreatedAt { get; set; }
}

public sealed class MenuCategory
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public string Description { get; set; } = "";
    public bool IsActive { get; set; } = true;
}

public sealed class Product
{
    public int Id { get; set; }
    public int CategoryId { get; set; }
    public string CategoryName { get; set; } = "";
    public string Name { get; set; } = "";
    public string Description { get; set; } = "";
    public decimal Price { get; set; }
    public bool IsVeg { get; set; } = true;
    public bool IsActive { get; set; } = true;
    public string ImageUrl { get; set; } = "";
}

public sealed class DiscountOffer
{
    public int Id { get; set; }
    public string Title { get; set; } = "";
    public decimal DiscountPercent { get; set; }
    public DateTime? StartsOn { get; set; }
    public DateTime? EndsOn { get; set; }
    public bool IsActive { get; set; } = true;
}

public sealed class AttendanceRecord
{
    public int Id { get; set; }
    public int EmployeeId { get; set; }
    public string EmployeeName { get; set; } = "";
    public DateTime AttendanceDate { get; set; } = DateTime.Today;
    public string Status { get; set; } = "Present";
    public TimeSpan? CheckIn { get; set; }
    public TimeSpan? CheckOut { get; set; }
    public string Notes { get; set; } = "";
}

public sealed class SalaryPayment
{
    public int Id { get; set; }
    public int EmployeeId { get; set; }
    public string EmployeeName { get; set; } = "";
    public DateTime SalaryMonth { get; set; } = new(DateTime.Today.Year, DateTime.Today.Month, 1);
    public decimal GrossSalary { get; set; }
    public decimal Deductions { get; set; }
    public decimal NetPaid { get; set; }
    public DateTime PaidOn { get; set; } = DateTime.Today;
    public string Notes { get; set; } = "";
}

public sealed class OrderDraftItem
{
    public int ProductId { get; set; }
    public string ProductName { get; set; } = "";
    public string CategoryName { get; set; } = "";
    public int Quantity { get; set; } = 1;
    public decimal UnitPrice { get; set; }
    public int ParcelQuantity { get; set; }
    public int? ParcelOptionId { get; set; }
    public string Notes { get; set; } = "";
    public decimal LineTotal => UnitPrice * Quantity;
}

public sealed class OrderItem
{
    public int Id { get; set; }
    public int OrderId { get; set; }
    public int ProductId { get; set; }
    public string ProductName { get; set; } = "";
    public string CategoryName { get; set; } = "";
    public int Quantity { get; set; }
    public decimal UnitPrice { get; set; }
    public decimal LineTotal { get; set; }
    public int ParcelQuantity { get; set; }
    public int? ParcelOptionId { get; set; }
    public string ParcelOptionName { get; set; } = "";
    public decimal ParcelUnitAmount { get; set; }
    public string Notes { get; set; } = "";
    public bool IsCancelled { get; set; }
    public string CancellationReason { get; set; } = "";
    public int? CancelledByEmployeeId { get; set; }
    public DateTime? CancelledAt { get; set; }
}

public sealed class RestaurantOrder
{
    public int Id { get; set; }
    public string OrderNumber { get; set; } = "";
    public string CustomerName { get; set; } = "";
    public string CustomerPhone { get; set; } = "";
    public string CustomerEmail { get; set; } = "";
    public int TableId { get; set; }
    public string TableName { get; set; } = "";
    public int BranchId { get; set; }
    public string BranchName { get; set; } = "";
    public int ServerEmployeeId { get; set; }
    public string ServerName { get; set; } = "";
    public string Status { get; set; } = OrderStatuses.Confirmed;
    public string FulfillmentStatus { get; set; } = "Pending";
    public decimal SubTotal { get; set; }
    public decimal DiscountAmount { get; set; }
    public decimal ParcelAmount { get; set; }
    public decimal TaxAmount { get; set; }
    public decimal ServiceChargeAmount { get; set; }
    public decimal DeliveryCharge { get; set; }
    public decimal TotalAmount { get; set; }
    public string PaymentMethod { get; set; } = "";
    public decimal PaidAmount { get; set; }
    public decimal ReturnAmount { get; set; }
    public string CancellationReason { get; set; } = "";
    public string ManagerJustification { get; set; } = "";
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
    public List<OrderItem> Items { get; set; } = [];
}

public sealed class DashboardStats
{
    public int ActiveOrders { get; set; }
    public int KitchenQueue { get; set; }
    public int ReadyToServe { get; set; }
    public int ReadyToBill { get; set; }
    public int CancellationRequests { get; set; }
    public decimal TodayRevenue { get; set; }
    public int TodaySettledBills { get; set; }
}

public sealed class OrderItemCancellationAlert
{
    public int OrderId { get; set; }
    public string OrderNumber { get; set; } = "";
    public string TableName { get; set; } = "";
    public string ServerName { get; set; } = "";
    public int OrderItemId { get; set; }
    public string ProductName { get; set; } = "";
    public int Quantity { get; set; }
    public string Reason { get; set; } = "";
    public string CancelledBy { get; set; } = "";
    public DateTime CancelledAt { get; set; }
}

public sealed class RevenueReport
{
    public DateTime FromDate { get; set; }
    public DateTime ToDate { get; set; }
    public decimal GrossRevenue { get; set; }
    public decimal Discounts { get; set; }
    public decimal TaxCollected { get; set; }
    public decimal ServiceCharges { get; set; }
    public int SettledBills { get; set; }
    public List<RestaurantOrder> Orders { get; set; } = [];
}

public sealed class SuperAdminDashboardReport
{
    public DateTime FromDate { get; set; }
    public DateTime ToDate { get; set; }
    public int SettledBills { get; set; }
    public decimal GrossRevenue { get; set; }
    public decimal Discounts { get; set; }
    public decimal ParcelRevenue { get; set; }
    public decimal TaxCollected { get; set; }
    public decimal ServiceCharges { get; set; }
    public decimal NetRevenue => GrossRevenue;
    public List<SuperAdminDailyPoint> Daily { get; set; } = [];
    public List<SuperAdminPaymentBreakdown> Payments { get; set; } = [];
    public List<SuperAdminTopItem> TopItems { get; set; } = [];
}

public sealed class SuperAdminDailyPoint
{
    public DateTime Day { get; set; }
    public int Bills { get; set; }
    public decimal Revenue { get; set; }
}

public sealed class SuperAdminPaymentBreakdown
{
    public string PaymentMethod { get; set; } = "";
    public int Bills { get; set; }
    public decimal Revenue { get; set; }
}

public sealed class SuperAdminTopItem
{
    public string ProductName { get; set; } = "";
    public int Quantity { get; set; }
    public decimal Revenue { get; set; }
}

public sealed class BillMergeSelection
{
    public int OrderId { get; set; }
    public bool IsSelected { get; set; }
}

public sealed class BillSplitRequest
{
    public int OrderId { get; set; }
    public int SplitCount { get; set; } = 2;
}

public sealed class BillItemEditRequest
{
    public int OrderId { get; set; }
    public int OrderItemId { get; set; }
    public int ProductId { get; set; }
    public int Quantity { get; set; } = 1;
}

public sealed class UpiPaymentRequest
{
    public int OrderId { get; set; }
    public string OrderNumber { get; set; } = "";
    public decimal Amount { get; set; }
    public string UpiId { get; set; } = "";
    public string PayeeName { get; set; } = "";
    public string UpiUri { get; set; } = "";
    public string QrSvg { get; set; } = "";
}

public static class UpiGateways
{
    public const string GooglePay = "Google Pay";
    public const string Paytm = "Paytm";
    public const string BHIM = "BHIM";

    public static readonly string[] All = [GooglePay, Paytm, BHIM];

    public static string GetDeepLinkScheme(string gateway) => gateway switch
    {
        GooglePay => "googlepay",
        Paytm => "paytm",
        BHIM => "bhim",
        _ => "upi"
    };
}

public sealed class CustomerUpiPayment
{
    public int OrderId { get; set; }
    public string OrderNumber { get; set; } = "";
    public string UpiGateway { get; set; } = UpiGateways.GooglePay;
    public string CustomerUpiId { get; set; } = "";
    public decimal Amount { get; set; }
    public string PayeeUpiId { get; set; } = "";
    public string PayeeName { get; set; } = "";
    public string UpiDeepLink { get; set; } = "";
    public string TransactionReference { get; set; } = "";
}

public sealed class PrintTemplate
{
    public int Id { get; set; } = 1;
    public string HeaderText { get; set; } = "KarshResto";
    public string AddressText { get; set; } = "";
    public string PhoneText { get; set; } = "";
    public string FooterText { get; set; } = "Thank you! Visit again.";
    public bool ShowLogo { get; set; } = true;
    public string LogoDataUrl { get; set; } = "";
    public int PaperWidthMm { get; set; } = 80;
    public int FontSizePx { get; set; } = 12;
    public bool ShowTaxBreakup { get; set; } = true;
    public bool ShowServiceCharge { get; set; } = true;
    public string GstinNumber { get; set; } = "";
}
