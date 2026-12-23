namespace KarshResto.Shared.Services;

public sealed class OrderNotificationTicker : IAsyncDisposable
{
    private readonly PeriodicTimer _timer;
    private readonly CancellationTokenSource _cts = new();
    private Task? _loop;

    public OrderNotificationTicker(TimeSpan interval)
    {
        _timer = new PeriodicTimer(interval);
    }

    public void Start(Func<Task> onTick)
    {
        _loop ??= RunAsync(onTick);
    }

    private async Task RunAsync(Func<Task> onTick)
    {
        try
        {
            while (await _timer.WaitForNextTickAsync(_cts.Token))
            {
                try
                {
                    await onTick();
                }
                catch
                {
                    // Swallow individual tick failures so the timer keeps running.
                }
            }
        }
        catch (OperationCanceledException)
        {
        }
    }

    public async ValueTask DisposeAsync()
    {
        _cts.Cancel();
        _timer.Dispose();

        if (_loop is not null)
        {
            try
            {
                await _loop;
            }
            catch
            {
            }
        }

        _cts.Dispose();
    }
}
