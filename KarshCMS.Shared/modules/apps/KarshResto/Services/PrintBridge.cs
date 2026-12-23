using Microsoft.JSInterop;

namespace KarshResto.Shared.Services;

public static class PrintBridge
{
    public static IPrintService? PrintService { get; set; }

    [JSInvokable("PrintNativeHtml")]
    public static async Task PrintNativeHtml(string html, string title)
    {
        if (PrintService != null)
        {
            await PrintService.PrintHtmlAsync(html, title);
        }
        else
        {
            throw new InvalidOperationException("Print service is not registered.");
        }
    }
}
