using KarshCMS.Core.Products;
using KarshRetailer.Shared.Models;

namespace KarshRetailer.Shared.Services;

public interface IAuthService
{
    User? CurrentUser { get; }
    bool IsLoggedIn { get; }
    event Action? OnAuthStateChanged;
    Task<bool> LoginAsync(string username, string password);
    Task LogoutAsync();
    Task<(bool Success, string Message)> ChangePasswordAsync(string currentPassword, string newPassword);
}

/// <summary>The person is a KarshCMS account. Signing in, signing out and passwords are handled there.</summary>
public class AuthService(ProductAccount account) : IAuthService
{
    public User? CurrentUser { get; } = account.SignedIn ? new User { Id = account.Id, Username = account.User!.Name, FullName = account.FullName, Role = account.Admin ? "Admin" : account.Manager ? "Manager" : "Staff" } : null;
    public bool IsLoggedIn => CurrentUser != null;
    public event Action? OnAuthStateChanged;
    public Task<bool> LoginAsync(string username, string password) { account.SignIn(); return Task.FromResult(false); }
    public async Task LogoutAsync() { account.SignOut(); OnAuthStateChanged?.Invoke(); await Task.Delay(TimeSpan.FromSeconds(20)); }
    public async Task<(bool Success, string Message)> ChangePasswordAsync(string currentPassword, string newPassword)
    {
        var problem = await account.ChangePassword(currentPassword, newPassword);
        return problem == "" ? (true, "Password changed. Sign in again with the new one.") : (false, problem);
    }
}
