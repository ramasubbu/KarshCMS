namespace KarshErp.Shared.Services;

public sealed record ErpWorkspaceWriteResult(ErpRecordDto Record, string? Warning = null);

public interface IErpWorkspaceStore
{
    Task<AuthSessionDto?> GetSessionAsync();
    Task<Dictionary<string, List<ErpRecordDto>>> ReadWorkspaceAsync();
    Task<List<ErpRecordDto>> ReadPasswordResetTargetsAsync();
    Task<ErpWorkspaceWriteResult> CreateAsync(string moduleKey, Dictionary<string, string> values);
    Task<ErpRecordDto> UpdateAsync(string moduleKey, long id, Dictionary<string, string> values);
    Task DeleteAsync(string moduleKey, long id);
    Task<AuthSessionDto> UpdateProfileAsync(string fullName, string email);
    Task ChangePasswordAsync(string currentPassword, string newPassword);
    Task AdminResetPasswordAsync(long userId, string newPassword);
}

public sealed class ErpWorkspaceException(string message) : InvalidOperationException(message);
