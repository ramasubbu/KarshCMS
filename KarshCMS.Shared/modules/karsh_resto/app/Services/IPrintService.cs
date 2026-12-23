namespace KarshResto.Shared.Services;

public interface IPrintService
{
    Task PrintHtmlAsync(string html, string title);
}
