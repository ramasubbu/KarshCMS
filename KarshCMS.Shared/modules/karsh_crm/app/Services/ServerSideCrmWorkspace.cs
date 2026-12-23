namespace KarshCrm.Shared.Services;

public sealed class CrmWorkspace(ICrmWorkspaceStore store, ICrmAccountFlow accountFlow)
{
    public event Action? Changed;
    public IReadOnlyList<CrmModule> Modules => ModuleCatalog.All;
    public string Organization { get; private set; } = "";
    public string CurrentUser { get; private set; } = "Guest";
    public string CurrentEmail { get; private set; } = "";
    public string CurrentRole { get; private set; } = "Offline";
    public bool IsAuthenticated { get; private set; }
    public bool CanEdit => CanEditModule("leads");
    public IReadOnlyList<CrmRecord> PasswordResetTargets { get; private set; } = [];
    public bool CanReadModule(string key) =>
        CurrentRoles.Any(role => new[] { "Read-Only User", "Auditor" }.Contains(role, StringComparer.OrdinalIgnoreCase)) ||
        CanEditModule(key);
    public bool IsSuperAdmin => CurrentRoles.Contains("Super Admin", StringComparer.OrdinalIgnoreCase);
    public bool CanManageAdmin => CurrentRoles.Any(role =>
        new[] { "Super Admin", "Tenant Administrator", "CRM Administrator" }.Contains(role, StringComparer.OrdinalIgnoreCase));
    public bool CanEditModule(string key)
    {
        if (!IsAuthenticated || CurrentRoles.Any(role => new[] { "Read-Only User", "Auditor" }.Contains(role, StringComparer.OrdinalIgnoreCase)))
            return false;
        var adminModules = new[] { "tenants", "companies", "branches", "users", "roles", "workflows", "integrations", "settings", "taxation" };
        if (adminModules.Contains(key, StringComparer.OrdinalIgnoreCase))
            return CanManageAdmin;
        return CurrentRoles.Any(role => new[]
        {
            "Super Admin", "Tenant Administrator", "Company Administrator", "CRM Administrator",
            "Sales Director", "Sales Manager", "Sales Executive", "Marketing Manager", "Marketing Executive",
            "Customer Support Manager", "Support Executive", "Finance Manager", "Accountant"
        }.Contains(role, StringComparer.OrdinalIgnoreCase));
    }
    public string? LastApiError { get; private set; }
    private IEnumerable<string> CurrentRoles => CurrentRole.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    private readonly Dictionary<string, List<CrmRecord>> _records =
        ModuleCatalog.All.ToDictionary(m => m.Key, _ => new List<CrmRecord>(), StringComparer.OrdinalIgnoreCase);
    private bool _initialized;

    public IReadOnlyList<CrmRecord> Get(string key) => _records.GetValueOrDefault(key, []);
    public int Count(string key) => _records.GetValueOrDefault(key, []).Count;
    public decimal PipelineValue => Get("opportunities").Sum(x => ParseAmount(x["Amount"]));
    public decimal ParseAmount(string value) => decimal.TryParse(new string(value.Where(char.IsDigit).ToArray()), System.Globalization.NumberStyles.Number, System.Globalization.CultureInfo.InvariantCulture, out var amount) ? amount : 0;

    public async Task InitializeAsync()
    {
        if (_initialized) return;

        _initialized = true;
        AuthSessionDto? session;
        try
        {
            session = await store.GetSessionAsync();
        }
        catch (CrmWorkspaceException exception)
        {
            ClearSession();
            LastApiError = exception.Message;
            Changed?.Invoke();
            return;
        }

        if (session is null)
        {
            ClearSession();
            Changed?.Invoke();
            return;
        }

        SetSession(session);
        try
        {
            var records = await store.ReadWorkspaceAsync();
            foreach (var key in _records.Keys.ToArray())
                _records[key] = records.GetValueOrDefault(key, [])
                    .Select(ToRecord)
                    .ToList();
            PasswordResetTargets = IsSuperAdmin
                ? (await store.ReadPasswordResetTargetsAsync()).Select(ToRecord).ToList()
                : [];
            LastApiError = null;
        }
        catch (CrmWorkspaceException exception)
        {
            LastApiError = exception.Message;
        }

        Changed?.Invoke();
    }

    public async Task<long> CreateAsync(string key, Dictionary<string, string> values)
    {
        EnsureCanEdit(key);
        try
        {
            var result = await store.CreateAsync(key, values);
            var row = ToRecord(result.Record);
            _records[key].Insert(0, row);
            LastApiError = result.Warning;
            Changed?.Invoke();
            return row.Id;
        }
        catch (CrmWorkspaceException exception)
        {
            LastApiError = exception.Message;
            Changed?.Invoke();
            throw;
        }
    }

    public async Task UpdateAsync(string key, long id, Dictionary<string, string> values)
    {
        EnsureCanEdit(key);
        try
        {
            var saved = await store.UpdateAsync(key, id, values);
            var row = _records[key].FirstOrDefault(record => record.Id == id)
                ?? throw new CrmWorkspaceException("The record is no longer available.");
            row.Values = new(saved.Values, StringComparer.OrdinalIgnoreCase);
            row.UpdatedAtUtc = saved.UpdatedAtUtc;
            LastApiError = null;
            Changed?.Invoke();
        }
        catch (CrmWorkspaceException exception)
        {
            LastApiError = exception.Message;
            Changed?.Invoke();
            throw;
        }
    }

    public async Task DeleteAsync(string key, long id)
    {
        EnsureCanEdit(key);
        try
        {
            await store.DeleteAsync(key, id);
            _records[key].RemoveAll(record => record.Id == id);
            LastApiError = null;
            Changed?.Invoke();
        }
        catch (CrmWorkspaceException exception)
        {
            LastApiError = exception.Message;
            Changed?.Invoke();
            throw;
        }
    }

    public async Task SetAsync(string key, long id, string field, string value)
    {
        var row = _records.GetValueOrDefault(key)?.FirstOrDefault(record => record.Id == id)
            ?? throw new CrmWorkspaceException("The record is no longer available.");
        var values = new Dictionary<string, string>(row.Values, StringComparer.OrdinalIgnoreCase) { [field] = value };
        await UpdateAsync(key, id, values);
    }

    public async Task UpdateProfileAsync(string fullName, string email)
    {
        try
        {
            SetSession(await store.UpdateProfileAsync(fullName, email));
            LastApiError = null;
            Changed?.Invoke();
        }
        catch (CrmWorkspaceException exception)
        {
            LastApiError = exception.Message;
            Changed?.Invoke();
            throw;
        }
    }

    public async Task ChangePasswordAsync(string currentPassword, string newPassword)
    {
        try
        {
            await store.ChangePasswordAsync(currentPassword, newPassword);
            LastApiError = null;
            Changed?.Invoke();
        }
        catch (CrmWorkspaceException exception)
        {
            LastApiError = exception.Message;
            Changed?.Invoke();
            throw;
        }
    }

    public async Task AdminResetPasswordAsync(long userId, string newPassword)
    {
        try
        {
            await store.AdminResetPasswordAsync(userId, newPassword);
            LastApiError = null;
            Changed?.Invoke();
        }
        catch (CrmWorkspaceException exception)
        {
            LastApiError = exception.Message;
            Changed?.Invoke();
            throw;
        }
    }

    public async Task SignInAsync(string email, string password, bool rememberMe)
    {
        await accountFlow.SignInAsync(email, password, rememberMe);
        _initialized = false;
        await InitializeAsync();
        if (!IsAuthenticated)
            throw new CrmWorkspaceException(LastApiError ?? "Sign in was not accepted.");
    }

    public async Task SignOutAsync()
    {
        await accountFlow.SignOutAsync();
        ClearSession();
        _initialized = false;
        LastApiError = null;
        Changed?.Invoke();
    }

    private void EnsureCanEdit(string key)
    {
        if (!CanEditModule(key) || ModuleCatalog.Find(key) is null)
            throw new CrmWorkspaceException("Sign in and select a valid CRM module before changing records.");
    }

    private void SetSession(AuthSessionDto session)
    {
        IsAuthenticated = session.IsAuthenticated;
        CurrentUser = session.Name;
        CurrentEmail = session.Email;
        Organization = session.TenantName;
        CurrentRole = session.Role;
    }

    private void ClearSession()
    {
        IsAuthenticated = false;
        CurrentUser = "Guest";
        CurrentEmail = "";
        Organization = "";
        CurrentRole = "Offline";
        foreach (var rows in _records.Values) rows.Clear();
        PasswordResetTargets = [];
    }

    private static CrmRecord ToRecord(CrmRecordDto record) =>
        new() { Id = record.Id, UpdatedAtUtc = record.UpdatedAtUtc, Values = new(record.Values, StringComparer.OrdinalIgnoreCase) };
}
