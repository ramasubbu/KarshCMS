using Microsoft.JSInterop;

namespace KarshRetailer.Shared.Services;

public class JsInteropService : IAsyncDisposable
{
    private readonly IJSRuntime _js;

    public JsInteropService(IJSRuntime js) => _js = js;

    // Chart methods
    public async Task CreateLineChartAsync(string canvasId, string[] labels, object[] datasets, object? options = null)
        => await _js.InvokeVoidAsync("chartInterop.createLineChart", canvasId, labels, datasets, options ?? new { });

    public async Task CreateBarChartAsync(string canvasId, string[] labels, object[] datasets, object? options = null)
        => await _js.InvokeVoidAsync("chartInterop.createBarChart", canvasId, labels, datasets, options ?? new { });

    public async Task CreateHorizontalBarChartAsync(string canvasId, string[] labels, object[] datasets, object? options = null)
        => await _js.InvokeVoidAsync("chartInterop.createHorizontalBarChart", canvasId, labels, datasets, options ?? new { });

    public async Task CreateDoughnutChartAsync(string canvasId, string[] labels, decimal[] data, object? options = null)
        => await _js.InvokeVoidAsync("chartInterop.createDoughnutChart", canvasId, labels, data, options ?? new { });

    public async Task DestroyChartAsync(string canvasId)
        => await _js.InvokeVoidAsync("chartInterop.destroyChart", canvasId);

    // PDF methods
    public async Task ExportElementToPdfAsync(string elementId, string filename)
        => await _js.InvokeVoidAsync("pdfExport.exportElementToPdf", elementId, filename);

    public async Task ExportTableToPdfAsync(string title, string[] headers, object[][] rows, string filename)
        => await _js.InvokeVoidAsync("pdfExport.exportTableToPdf", title, headers, rows, filename);

    public async Task ExportBillToPdfAsync(string billHtml, string filename)
        => await _js.InvokeVoidAsync("pdfExport.exportBillToPdf", billHtml, filename);

    // Print methods
    public async Task PrintBillAsync(object billData, object template)
        => await _js.InvokeVoidAsync("printInterop.printBill", billData, template);

    // OCR methods
    public async Task<string> RecognizeTextAsync(string imageBase64)
    {
        try
        {
            return await _js.InvokeAsync<string>("ocrInterop.recognizeText", imageBase64);
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"OCR Interop error: {ex.Message}");
            return string.Empty;
        }
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;
}
