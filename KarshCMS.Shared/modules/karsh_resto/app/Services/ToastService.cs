namespace KarshResto.Shared.Services;

public sealed class ToastService
{
    public event Action? Changed;

    public ToastMessage? Current { get; private set; }
    private int _toastVersion;

    public void ShowSuccess(string message)
    {
        Show(message, "success");
    }

    public void ShowError(string message)
    {
        Show(message, "danger");
    }

    public void ShowInfo(string message)
    {
        Show(message, "info");
    }

    public void Dismiss()
    {
        if (Current is null)
        {
            return;
        }

        Current = null;
        Changed?.Invoke();
    }

    public void Show(string message, string type)
    {
        if (string.IsNullOrWhiteSpace(message))
        {
            return;
        }

        var toastVersion = Interlocked.Increment(ref _toastVersion);

        Current = new ToastMessage
        {
            Message = message.Trim(),
            Type = string.IsNullOrWhiteSpace(type) ? "info" : type.Trim().ToLowerInvariant()
        };

        Changed?.Invoke();

        _ = AutoDismissAsync(toastVersion);
    }

    private async Task AutoDismissAsync(int toastVersion)
    {
        try
        {
            await Task.Delay(TimeSpan.FromSeconds(3));
        }
        catch
        {
            return;
        }

        if (toastVersion != _toastVersion)
        {
            return;
        }

        Dismiss();
    }
}

public sealed class ToastMessage
{
    public string Message { get; set; } = "";
    public string Type { get; set; } = "info";
}