namespace KarshErp.Shared.Services;

public sealed record ToastMessage(Guid Id, string Text, ToastType Type);

public enum ToastType
{
    Success,
    Error,
    Info
}

public sealed class ToastService
{
    public event Action? Changed;
    public IReadOnlyList<ToastMessage> Messages => _messages;

    private readonly List<ToastMessage> _messages = [];

    public void Success(string text) => Show(text, ToastType.Success);
    public void Error(string text) => Show(text, ToastType.Error);
    public void Info(string text) => Show(text, ToastType.Info);

    private void Show(string text, ToastType type)
    {
        var message = new ToastMessage(Guid.NewGuid(), text, type);
        _messages.Add(message);
        Changed?.Invoke();
        _ = RemoveAfterDelayAsync(message);
    }

    public void Dismiss(ToastMessage message)
    {
        if (_messages.Remove(message))
            Changed?.Invoke();
    }

    private async Task RemoveAfterDelayAsync(ToastMessage message)
    {
        await Task.Delay(TimeSpan.FromSeconds(5));
        Dismiss(message);
    }
}
