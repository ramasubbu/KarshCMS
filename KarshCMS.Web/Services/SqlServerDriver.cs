using KarshCMS.Core.Engine;
using Microsoft.Data.SqlClient;

namespace KarshCMS.Web.Services;

/// <summary>Adds SQL Server. Used by the web project and the Windows app; the driver doesn't run on phones.</summary>
public static class SqlServerDriver
{
    public static void Register() => Db.SqlServer = (con => new SqlConnection(con), (server, database, user, password) => new SqlConnectionStringBuilder
    {
        DataSource = server, InitialCatalog = database, IntegratedSecurity = user == "", UserID = user, Password = password, TrustServerCertificate = true, MultipleActiveResultSets = true
    }.ConnectionString);
}
