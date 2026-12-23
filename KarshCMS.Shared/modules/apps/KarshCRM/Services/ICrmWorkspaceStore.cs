namespace KarshCrm.Shared.Services;

public sealed record CrmWorkspaceWriteResult(CrmRecordDto Record, string? Warning = null);

public interface ICrmWorkspaceStore
{
    Task<AuthSessionDto?> GetSessionAsync();
    Task<Dictionary<string, List<CrmRecordDto>>> ReadWorkspaceAsync();
    Task<List<CrmRecordDto>> ReadPasswordResetTargetsAsync();
    Task<CrmWorkspaceWriteResult> CreateAsync(string moduleKey, Dictionary<string, string> values);
    Task<CrmRecordDto> UpdateAsync(string moduleKey, long id, Dictionary<string, string> values);
    Task DeleteAsync(string moduleKey, long id);
    Task<AuthSessionDto> UpdateProfileAsync(string fullName, string email);
    Task ChangePasswordAsync(string currentPassword, string newPassword);
    Task AdminResetPasswordAsync(long userId, string newPassword);
}

public sealed class CrmWorkspaceException(string message) : InvalidOperationException(message);
