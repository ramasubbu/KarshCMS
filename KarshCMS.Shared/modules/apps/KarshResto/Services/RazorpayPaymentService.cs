using System.Globalization;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using KarshCMS.Core.Products;
using Microsoft.Extensions.Configuration;
using KarshResto.Shared.Data;
using KarshResto.Shared.Models;

namespace KarshResto.Shared.Services;

public sealed record RazorpayCheckoutOrder(string KeyId, string OrderId, long Amount, string Currency, string Name, string Description, string CustomerName, string CustomerPhone, string CustomerEmail);

public sealed record RazorpayCheckoutResult(bool Success, string Message, string? PaymentId = null);
public sealed record RazorpayAdminSettings(string Mode, string PayoutAccountNumber, string SandboxKeyId, string LiveKeyId, bool SandboxSecretConfigured, bool LiveSecretConfigured);
public sealed record RazorpayAdminSettingsInput(string Mode, string PayoutAccountNumber, string SandboxKeyId, string SandboxKeySecret, string LiveKeyId, string LiveKeySecret);

public sealed class RazorpayPaymentService
{
    private readonly HttpClient _httpClient;
    private readonly IConfiguration _configuration;
    private readonly KarshRestoDataService _dataService;
    private readonly ProductAccount _account;

    public RazorpayPaymentService(HttpClient httpClient, IConfiguration configuration, KarshRestoDataService dataService, ProductAccount account)
    {
        _httpClient = httpClient;
        _configuration = configuration;
        _dataService = dataService;
        _account = account;
    }

    public async Task<RazorpayCheckoutOrder> CreateCheckoutOrderAsync(int orderId)
    {
        var (keyId, keySecret) = await GetCredentialsAsync();
        if (!await _dataService.IsAnonymousGuestOrderAsync(orderId))
        {
            throw new InvalidOperationException("This payment link is not available for the requested order.");
        }

        var order = await _dataService.GetOrderAsync(orderId)
            ?? throw new InvalidOperationException("Order not found.");

        if (order.TotalAmount <= 0)
        {
            throw new InvalidOperationException("The order amount must be greater than zero.");
        }
        if (order.Status != OrderStatuses.PaymentPending)
        {
            throw new InvalidOperationException("This order is not awaiting payment.");
        }

        var amount = checked((long)decimal.Round(order.TotalAmount * 100, 0, MidpointRounding.AwayFromZero));
        var razorpayOrderId = await _dataService.GetRazorpayOrderIdAsync(orderId);
        if (string.IsNullOrWhiteSpace(razorpayOrderId))
        {
            using var request = CreateAuthenticatedRequest(HttpMethod.Post, "orders", keyId, keySecret);
            request.Content = JsonContent.Create(new
            {
                amount,
                currency = "INR",
                receipt = order.OrderNumber,
                notes = new Dictionary<string, string>
                {
                    ["karshresto_order_id"] = orderId.ToString(CultureInfo.InvariantCulture)
                }
            });

            using var response = await _httpClient.SendAsync(request);
            using var responseDocument = await ReadResponseAsync(response);
            razorpayOrderId = responseDocument.RootElement.TryGetProperty("id", out var idElement)
                ? idElement.GetString()
                : null;
            if (!response.IsSuccessStatusCode || string.IsNullOrWhiteSpace(razorpayOrderId))
            {
                throw new InvalidOperationException(GetGatewayError(responseDocument.RootElement, "Could not create the Razorpay order."));
            }

            await _dataService.SetRazorpayOrderIdAsync(orderId, razorpayOrderId);
        }

        return new RazorpayCheckoutOrder(
            keyId,
            razorpayOrderId,
            amount,
            "INR",
            "KarshResto",
            $"Order {order.OrderNumber}",
            order.CustomerName,
            order.CustomerPhone,
            order.CustomerEmail);
    }

    public async Task<RazorpayCheckoutResult> VerifyPaymentAsync(
        int orderId,
        string razorpayOrderId,
        string paymentId,
        string signature)
    {
        var (keyId, keySecret) = await GetCredentialsAsync();
        if (!await _dataService.IsAnonymousGuestOrderAsync(orderId))
        {
            return new(false, "Payment could not be matched to a guest order.");
        }

        var expectedOrderId = await _dataService.GetRazorpayOrderIdAsync(orderId);
        if (string.IsNullOrWhiteSpace(expectedOrderId)
            || !string.Equals(expectedOrderId, razorpayOrderId, StringComparison.Ordinal))
        {
            return new(false, "Payment could not be matched to this order.");
        }

        var signaturePayload = Encoding.UTF8.GetBytes($"{razorpayOrderId}|{paymentId}");
        var secretBytes = Encoding.UTF8.GetBytes(keySecret);
        var expectedSignature = HMACSHA256.HashData(secretBytes, signaturePayload);
        byte[] suppliedSignature;
        try
        {
            suppliedSignature = Convert.FromHexString(signature);
        }
        catch (FormatException)
        {
            return new(false, "Razorpay returned an invalid payment signature.");
        }

        if (!CryptographicOperations.FixedTimeEquals(expectedSignature, suppliedSignature))
        {
            return new(false, "Razorpay payment signature verification failed.");
        }

        var order = await _dataService.GetOrderAsync(orderId)
            ?? throw new InvalidOperationException("Order not found.");
        if (order.Status != OrderStatuses.PaymentPending
            && !(order.Status == OrderStatuses.PaymentSubmitted && order.PaymentMethod == "Razorpay"))
        {
            return new(false, "This order is no longer awaiting payment.");
        }
        using var request = CreateAuthenticatedRequest(
            HttpMethod.Get,
            $"payments/{Uri.EscapeDataString(paymentId)}",
            keyId,
            keySecret);
        using var response = await _httpClient.SendAsync(request);
        using var paymentDocument = await ReadResponseAsync(response);
        var payment = paymentDocument.RootElement;
        if (!response.IsSuccessStatusCode)
        {
            return new(false, GetGatewayError(payment, "Could not verify the Razorpay payment."));
        }

        var paymentMatches = payment.TryGetProperty("order_id", out var paidOrderId)
            && string.Equals(paidOrderId.GetString(), razorpayOrderId, StringComparison.Ordinal)
            && payment.TryGetProperty("amount", out var paidAmount)
            && paidAmount.GetInt64() == checked((long)decimal.Round(order.TotalAmount * 100, 0, MidpointRounding.AwayFromZero))
            && payment.TryGetProperty("currency", out var currency)
            && string.Equals(currency.GetString(), "INR", StringComparison.Ordinal)
            && payment.TryGetProperty("status", out var status)
            && string.Equals(status.GetString(), "captured", StringComparison.Ordinal);

        if (!paymentMatches)
        {
            return new(false, "Razorpay has not confirmed a captured payment for the full order amount.");
        }

        if (order.PaymentMethod != "Razorpay" || order.Status != OrderStatuses.PaymentSubmitted)
        {
            await _dataService.MarkGuestPaymentSubmittedAsync(orderId, $"Paid online via Razorpay. Payment ID: {paymentId}");
        }
        return new(true, "Payment confirmed.", paymentId);
    }

    public async Task<RazorpayAdminSettings> GetAdminSettingsAsync()
    {
        var section = _configuration.GetSection("Razorpay");
        var stored = await _dataService.GetRazorpaySettingsAsync();
        var mode = stored?.Mode ?? section["Mode"]?.Trim() ?? "Not configured";
        var sandbox = section.GetSection("Sandbox");
        var live = section.GetSection("Live");
        return new RazorpayAdminSettings(
            mode,
            stored?.PayoutAccountNumber ?? section["PayoutAccountNumber"]?.Trim() ?? "",
            stored?.SandboxKeyId ?? sandbox["KeyId"]?.Trim() ?? "",
            stored?.LiveKeyId ?? live["KeyId"]?.Trim() ?? "",
            !string.IsNullOrWhiteSpace(stored?.ProtectedSandboxKeySecret) || !string.IsNullOrWhiteSpace(sandbox["KeySecret"]),
            !string.IsNullOrWhiteSpace(stored?.ProtectedLiveKeySecret) || !string.IsNullOrWhiteSpace(live["KeySecret"]));
    }

    public async Task SaveAdminSettingsAsync(RazorpayAdminSettingsInput settings)
    {
        var mode = settings.Mode.Trim();
        if (!string.Equals(mode, "Sandbox", StringComparison.OrdinalIgnoreCase)
            && !string.Equals(mode, "Live", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException("Razorpay mode must be Sandbox or Live.");
        }

        var existing = await _dataService.GetRazorpaySettingsAsync();
        var sandboxSecret = existing?.ProtectedSandboxKeySecret;
        var liveSecret = existing?.ProtectedLiveKeySecret;

        if (!string.IsNullOrWhiteSpace(settings.SandboxKeySecret))
        {
            sandboxSecret = _account.Site.Encrypt(settings.SandboxKeySecret.Trim());
        }
        if (!string.IsNullOrWhiteSpace(settings.LiveKeySecret))
        {
            liveSecret = _account.Site.Encrypt(settings.LiveKeySecret.Trim());
        }

        await _dataService.SaveRazorpaySettingsAsync(new RazorpaySettingsStorage(
            mode,
            settings.PayoutAccountNumber.Trim(),
            settings.SandboxKeyId.Trim(),
            sandboxSecret,
            settings.LiveKeyId.Trim(),
            liveSecret));
    }

    public async Task ValidateConfigurationAsync()
    {
        _ = await GetCredentialsAsync();
    }

    private async Task<(string KeyId, string KeySecret)> GetCredentialsAsync()
    {
        var section = _configuration.GetSection("Razorpay");
        var settings = await _dataService.GetRazorpaySettingsAsync();
        var mode = settings?.Mode ?? section["Mode"]?.Trim();
        if (!string.Equals(mode, "Sandbox", StringComparison.OrdinalIgnoreCase)
            && !string.Equals(mode, "Live", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException("Razorpay mode must be Sandbox or Live.");
        }

        var selectedMode = string.Equals(mode, "Live", StringComparison.OrdinalIgnoreCase) ? "Live" : "Sandbox";
        var credentials = section.GetSection(selectedMode);
        var storedKeyId = selectedMode == "Live" ? settings?.LiveKeyId : settings?.SandboxKeyId;
        var protectedSecret = selectedMode == "Live" ? settings?.ProtectedLiveKeySecret : settings?.ProtectedSandboxKeySecret;
        var keyId = string.IsNullOrWhiteSpace(storedKeyId) ? credentials["KeyId"]?.Trim() : storedKeyId.Trim();
        var keySecret = string.IsNullOrWhiteSpace(protectedSecret)
            ? credentials["KeySecret"]?.Trim()
            : _account.Site.Decrypt(protectedSecret);
        if (string.IsNullOrWhiteSpace(keyId) || string.IsNullOrWhiteSpace(keySecret))
        {
            throw new InvalidOperationException($"Razorpay {selectedMode} credentials are not configured. Configure the key secret using a secure environment variable.");
        }

        return (keyId, keySecret);
    }

    private static HttpRequestMessage CreateAuthenticatedRequest(HttpMethod method, string path, string keyId, string keySecret)
    {
        var request = new HttpRequestMessage(method, $"https://api.razorpay.com/v1/{path}");
        var authorization = Convert.ToBase64String(Encoding.UTF8.GetBytes($"{keyId}:{keySecret}"));
        request.Headers.Authorization = new AuthenticationHeaderValue("Basic", authorization);
        return request;
    }

    private static async Task<JsonDocument> ReadResponseAsync(HttpResponseMessage response)
    {
        var body = await response.Content.ReadAsStringAsync();
        try
        {
            return JsonDocument.Parse(body);
        }
        catch (JsonException)
        {
            throw new InvalidOperationException("Razorpay returned an invalid response.");
        }
    }

    private static string GetGatewayError(JsonElement response, string fallback)
    {
        return response.TryGetProperty("error", out var error)
            && error.TryGetProperty("description", out var description)
            && !string.IsNullOrWhiteSpace(description.GetString())
                ? description.GetString()!
                : fallback;
    }
}
