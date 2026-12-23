using System.Diagnostics;

namespace KarshResto.Shared.Services;

/// <summary>
/// Service to poll payment status and automatically verify when payment is received.
/// For production, this would integrate with a real UPI payment gateway API or webhook.
/// In demo mode, it simulates payment detection after a timeout period.
/// </summary>
public sealed class PaymentPollingService : IAsyncDisposable
{
    private Timer? _pollTimer;
    private DateTime _pollStartTime;
    private TimeSpan _paymentTimeout = TimeSpan.FromSeconds(30); // Demo: assumes payment after 30 seconds
    private Func<Task<bool>>? _checkPaymentCallback;
    private Func<Task>? _onPaymentConfirmedCallback;
    private bool _disposed;

    /// <summary>
    /// Starts polling for payment status at regular intervals.
    /// </summary>
    /// <param name="checkPaymentCallback">Async function that checks if payment has been received</param>
    /// <param name="onPaymentConfirmedCallback">Async function to call when payment is confirmed</param>
    /// <param name="pollIntervalSeconds">Polling interval in seconds (default: 2)</param>
    public void StartPolling(
        Func<Task<bool>> checkPaymentCallback,
        Func<Task> onPaymentConfirmedCallback,
        int pollIntervalSeconds = 2)
    {
        if (_disposed)
            throw new ObjectDisposedException(nameof(PaymentPollingService));

        _checkPaymentCallback = checkPaymentCallback;
        _onPaymentConfirmedCallback = onPaymentConfirmedCallback;
        _pollStartTime = DateTime.UtcNow;

        _pollTimer = new Timer(
            _ => PollPaymentStatusAsync().GetAwaiter().GetResult(),
            null,
            TimeSpan.Zero,
            TimeSpan.FromSeconds(pollIntervalSeconds));
    }

    /// <summary>
    /// Stops polling for payment status.
    /// </summary>
    public async Task StopPollingAsync()
    {
        if (_pollTimer is not null)
        {
            await _pollTimer.DisposeAsync();
            _pollTimer = null;
        }
    }

    /// <summary>
    /// Sets a custom payment timeout. Useful for testing or different payment processors.
    /// </summary>
    public void SetPaymentTimeout(TimeSpan timeout)
    {
        _paymentTimeout = timeout;
    }

    private async Task PollPaymentStatusAsync()
    {
        try
        {
            // Check if we've exceeded the payment timeout (demo mode fallback)
            var elapsedTime = DateTime.UtcNow - _pollStartTime;
            bool paymentReceived;

            if (_checkPaymentCallback is not null)
            {
                // Try to check actual payment status from gateway/backend
                paymentReceived = await _checkPaymentCallback.Invoke();
            }
            else
            {
                // Demo mode: assume payment after timeout
                paymentReceived = elapsedTime >= _paymentTimeout;
            }

            if (paymentReceived)
            {
                // Stop polling once payment is confirmed
                await StopPollingAsync();

                // Trigger the callback
                if (_onPaymentConfirmedCallback is not null)
                {
                    await _onPaymentConfirmedCallback.Invoke();
                }
            }
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"Payment polling error: {ex.Message}");
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (_disposed)
            return;

        if (_pollTimer is not null)
        {
            await _pollTimer.DisposeAsync();
            _pollTimer = null;
        }

        _disposed = true;
    }
}
