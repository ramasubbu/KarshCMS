using KarshCMS.Core.Engine;
using KarshCMS.Core.Products;
using KarshErp.Shared.Services;

namespace KarshErp.Cms;

/// <summary>Reads and saves Karsh ERP's records in the KarshCMS database, in the kerp_ tables.</summary>
public sealed class ErpCmsStore(CatalogStore store) : IErpWorkspaceStore
{
    private const string Module = "karsh_erp", Prefix = "kerp", Admin = "ERP Administrator";
    private static readonly CatalogList[] Lists = [.. ModuleCatalog.All.Select(m => new CatalogList(m.Key, [.. m.Fields.Select(f => new CatalogField(f.Name, f.Type))]))];

    private static CatalogList Of(string key) => Lists.FirstOrDefault(l => l.Key.Equals(key, StringComparison.OrdinalIgnoreCase)) ?? throw new ErpWorkspaceException("The requested list was not found.");
    private static ErpRecordDto Dto(CatalogItem i) => new(i.Id, i.Values, i.UpdatedAtUtc);
    private static AuthSessionDto Session(CatalogPerson p) => new(true, p.Name, p.Organisation, p.Email, p.Roles);

    /// <summary>The pages show the reason when something can't be done.</summary>
    private static async Task<T> Try<T>(Func<Task<T>> work)
    {
        try { return await work(); }
        catch (UserError e) { throw new ErpWorkspaceException(e.Message); }
        catch (System.Data.Common.DbException) { throw new ErpWorkspaceException("The database didn't answer. Try again in a moment."); }
    }
    private static Task Try(Func<Task> work) => Try(async () => { await work(); return true; });

    public Task<AuthSessionDto?> GetSessionAsync() => Try(async () => await store.Me(Module, Prefix, Admin) is { } p ? Session(p) : null);
    public Task<Dictionary<string, List<ErpRecordDto>>> ReadWorkspaceAsync() => Try(async () =>
        (await store.ReadAll(Module, Prefix, Lists)).ToDictionary(x => x.Key, x => x.Value.Select(Dto).ToList(), StringComparer.OrdinalIgnoreCase));
    public Task<List<ErpRecordDto>> ReadPasswordResetTargetsAsync() => Try(async () => (await store.Resettable(Module)).Select(Dto).ToList());
    public Task<ErpWorkspaceWriteResult> CreateAsync(string moduleKey, Dictionary<string, string> values) => Try(async () =>
    {
        var (item, note) = await store.Save(Module, Prefix, Of(moduleKey), 0, values);
        return new ErpWorkspaceWriteResult(Dto(item), note);
    });
    public Task<ErpRecordDto> UpdateAsync(string moduleKey, long id, Dictionary<string, string> values) => Try(async () => Dto((await store.Save(Module, Prefix, Of(moduleKey), id, values)).Item));
    public Task DeleteAsync(string moduleKey, long id) => Try(() => store.Delete(Module, Prefix, Of(moduleKey).Key, id));
    public Task<AuthSessionDto> UpdateProfileAsync(string fullName, string email) => Try(async () => Session(await store.SaveMe(Module, Prefix, Admin, fullName, email)));
    public Task ChangePasswordAsync(string currentPassword, string newPassword) => Try(() => store.ChangePassword(Module, currentPassword, newPassword));
    public Task AdminResetPasswordAsync(long userId, string newPassword) => Try(() => store.ResetPassword(Module, userId, newPassword));
}

/// <summary>Signing in and out happens once, in KarshCMS.</summary>
public sealed class ErpCmsAccount(IProductExit exit) : IErpAccountFlow
{
    public bool IsNative => true;
    public Task SignInAsync(string email, string password, bool rememberMe) { exit.Go("user/login?back=/apps/karsh_erp"); return Task.CompletedTask; }
    public async Task SignOutAsync() { exit.Go("user/logout"); await Task.Delay(TimeSpan.FromSeconds(20)); }
}
