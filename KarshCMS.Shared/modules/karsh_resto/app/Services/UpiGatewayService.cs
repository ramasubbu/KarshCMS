using System.Text;
using KarshResto.Shared.Models;

namespace KarshResto.Shared.Services;

/// <summary>
/// Service to handle UPI payment gateway integration for mobile/web apps.
/// Generates deep links for supported UPI apps.
/// </summary>
public sealed class UpiGatewayService
{
    /// <summary>
    /// Generate a customer UPI payment request with deep link for the selected gateway.
    /// </summary>
    public CustomerUpiPayment BuildCustomerPaymentRequest(
        RestaurantOrder order,
        AppConfig config,
        string upiGateway,
        string customerUpiId)
    {
        var amount = decimal.Round(order.TotalAmount, 2);
        var transactionRef = $"{order.OrderNumber}_{DateTime.Now:yyyyMMddHHmmss}";
        var note = Uri.EscapeDataString($"Bill {order.OrderNumber}");
        var payeeName = Uri.EscapeDataString(config.UpiPayeeName);
        var payeeUpiId = Uri.EscapeDataString(config.UpiId);

        // Build standard UPI string
        var upiString = $"upi://pay?pa={payeeUpiId}&pn={payeeName}&am={amount:0.00}&cu=INR&tn={note}&tr={Uri.EscapeDataString(transactionRef)}";

        // Generate deep link based on selected gateway
        var deepLink = GetDeepLink(upiGateway, upiString);

        return new CustomerUpiPayment
        {
            OrderId = order.Id,
            OrderNumber = order.OrderNumber,
            UpiGateway = upiGateway,
            CustomerUpiId = customerUpiId,
            Amount = amount,
            PayeeUpiId = config.UpiId,
            PayeeName = config.UpiPayeeName,
            UpiDeepLink = deepLink,
            TransactionReference = transactionRef
        };
    }

    /// <summary>
    /// Generate appropriate deep link based on the selected UPI gateway.
    /// </summary>
    private string GetDeepLink(string gateway, string upiString)
    {
        return gateway switch
        {
            UpiGateways.GooglePay => $"googlepay://upi/pay?{upiString.Replace("upi://pay?", "")}",
            UpiGateways.Paytm => $"paytm://upi/pay?{upiString.Replace("upi://pay?", "")}",
            UpiGateways.BHIM => $"bhim://upi/pay?{upiString.Replace("upi://pay?", "")}",
            _ => upiString
        };
    }

    /// <summary>
    /// Get the app package name/scheme for fallback web-based payment processing.
    /// </summary>
    public string GetGatewayPackageName(string gateway)
    {
        return gateway switch
        {
            UpiGateways.GooglePay => "com.google.android.apps.nbu.paisa.user",
            UpiGateways.Paytm => "com.paytm",
            UpiGateways.BHIM => "in.org.npci.upiapp",
            _ => ""
        };
    }

    /// <summary>
    /// Check if deep linking is likely to work (useful for web platform detection).
    /// Returns true if running on mobile platform.
    /// </summary>
    public bool CanUseDeepLink()
    {
        // This would be enhanced based on platform detection (MAUI, Web, etc.)
        // For now, return true - the JavaScript interop will handle mobile detection
        return true;
    }

    /// <summary>
    /// Get a list of available UPI gateways.
    /// </summary>
    public List<string> GetAvailableGateways()
    {
        return new List<string>(UpiGateways.All);
    }
}
