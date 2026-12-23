namespace KarshCrm.Shared.Services;

public sealed record AuthSessionDto(bool IsAuthenticated, string Name, string TenantName, string Email, string Role = "");
public sealed record CrmRecordDto(long Id, Dictionary<string, string> Values, DateTime UpdatedAtUtc);
public interface ICrmAccountFlow
{
    bool IsNative { get; }
    Task SignInAsync(string email, string password, bool rememberMe);
    Task SignOutAsync();
}
