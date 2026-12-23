using KarshResto.Shared.Models;

namespace KarshResto.Shared.Services;

public sealed class UserSession
{
    public Employee? CurrentUser { get; private set; }
    public event Action? Changed;
    public bool IsRestorationComplete { get; private set; }
    public string AppLogoUrl { get; private set; } = "";
    public int? CurrentBranchId { get; private set; }
    public string CurrentBranchName { get; private set; } = "";

    public bool IsAuthenticated => CurrentUser is not null;
    public IReadOnlyList<string> Roles => CurrentUser?.RoleNames ?? [];

    public void SignIn(Employee employee)
    {
        CurrentUser = employee;
        if (employee.BranchIds.Count > 0)
        {
            CurrentBranchId = employee.BranchIds[0];
            CurrentBranchName = employee.BranchNames.ElementAtOrDefault(0) ?? "";
        }
        else
        {
            CurrentBranchId = null;
            CurrentBranchName = "";
        }
        Changed?.Invoke();
    }

    public void SignOut()
    {
        CurrentUser = null;
        CurrentBranchId = null;
        CurrentBranchName = "";
        Changed?.Invoke();
    }

    public void SetAppLogo(string logoUrl)
    {
        AppLogoUrl = logoUrl ?? "";
        Changed?.Invoke();
    }

    public bool HasRole(string role)
    {
        return CurrentUser?.RoleNames.Contains(RestoRoles.SuperAdmin, StringComparer.OrdinalIgnoreCase) == true
            || CurrentUser?.RoleNames.Contains(role, StringComparer.OrdinalIgnoreCase) == true;
    }

    public bool HasAnyRole(params string[] roles)
    {
        return roles.Any(HasRole);
    }

    public void SetBranch(int branchId, string branchName)
    {
        CurrentBranchId = branchId;
        CurrentBranchName = branchName ?? "";
        Changed?.Invoke();
    }

    public void CompleteRestoration()
    {
        IsRestorationComplete = true;
        Changed?.Invoke();
    }
}
