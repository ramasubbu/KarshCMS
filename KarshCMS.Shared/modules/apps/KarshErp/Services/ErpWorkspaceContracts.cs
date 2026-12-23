namespace KarshErp.Shared.Services;

public sealed record AuthSessionDto(bool IsAuthenticated, string Name, string TenantName, string Email, string Role = "");
public sealed record ErpRecordDto(long Id, Dictionary<string, string> Values, DateTime UpdatedAtUtc);
public sealed record ErpRecordRequestDto(Dictionary<string, string> Values);
public sealed record NativeSignInRequestDto(string Email, string Password, bool RememberMe);
public sealed record NativeProfileUpdateRequestDto(string FullName, string Email);
public sealed record NativePasswordChangeRequestDto(string CurrentPassword, string NewPassword);
public sealed record NativeAdminPasswordResetRequestDto(string NewPassword);

public interface IErpAccountFlow
{
    bool IsNative { get; }
    Task SignInAsync(string email, string password, bool rememberMe);
    Task SignOutAsync();
}
