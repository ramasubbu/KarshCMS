namespace KarshRetailer.Shared.Services;

public class SyncResultDto
{
    public bool IsSuccess { get; set; }
    public int ItemsSynced { get; set; }
    public DateTime SyncTime { get; set; } = DateTime.Now;
    public string Message { get; set; } = string.Empty;
}

public interface ISyncService
{
    Task<SyncResultDto> SyncOfflineDataAsync();
    DateTime? GetLastSyncTime();
}
