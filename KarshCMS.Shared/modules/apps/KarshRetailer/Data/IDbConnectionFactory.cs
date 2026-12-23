using System.Data;

namespace KarshRetailer.Shared.Data;

public interface IDbConnectionFactory
{
    Task<IDbConnection> CreateConnectionAsync();
}
