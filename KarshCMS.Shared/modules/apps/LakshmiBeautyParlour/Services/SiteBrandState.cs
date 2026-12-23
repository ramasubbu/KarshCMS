namespace LakshmiBeautyParlour.Shared.Services;

/// <summary>Per-user site identity cached by the shared layout.</summary>
public sealed class SiteBrandState
{
    public event Action? Changed;

    public string SiteName { get; private set; } = "Lakshmi Parlour";
    public string? LogoSource { get; private set; }
    public bool IsAdminAuthenticated { get; private set; }

    public void Update(string siteName, ParlourImage? logo)
    {
        SiteName = string.IsNullOrWhiteSpace(siteName) ? "Lakshmi Parlour" : siteName.Trim();
        LogoSource = logo is null ? null : $"data:{logo.ContentType};base64,{logo.Base64Content}";
        Changed?.Invoke();
    }

    public void SetAdminAuthenticated(bool isAuthenticated)
    {
        if (IsAdminAuthenticated == isAuthenticated)
        {
            return;
        }

        IsAdminAuthenticated = isAuthenticated;
        Changed?.Invoke();
    }
}
