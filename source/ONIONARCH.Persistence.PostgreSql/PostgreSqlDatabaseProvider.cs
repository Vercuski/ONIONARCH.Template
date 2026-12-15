//#if (HasEfCore)
using Microsoft.EntityFrameworkCore;
//#endif
//#if (HasDapper || SharedPackages)
using Npgsql;
//#endif
//#if (!SharedPackages || HasEfCore)
using ONIONARCH.Persistence.Providers;
//#endif
//#if (SharedPackages)
//~using Vercuski.BuildingBlocks.Data;
//#endif
//#if (SharedPackages)
//~using System.Data.Common;
//#else
//#if (HasDapper)
using System.Data;
//#endif
//#endif

namespace ONIONARCH.Persistence.PostgreSql;

/// <summary>
/// <see cref="IDatabaseProvider"/> for PostgreSQL, using Npgsql for both EF Core and Dapper connections.
/// Internal so hosts can only obtain it through <see cref="DependencyInjection.AddPostgreSql"/>.
/// </summary>
//#if (SharedPackages && HasEfCore)
//~internal sealed class PostgreSqlDatabaseProvider : IEfCoreDatabaseProvider
//#else
internal sealed class PostgreSqlDatabaseProvider : IDatabaseProvider
//#endif
{
    /// <summary>
    /// The <c>DatabasePlatform</c> configuration value that selects this provider.
    /// </summary>
    public const string PlatformKey = "PostgreSQL";

    /// <inheritdoc />
    public string Platform => PlatformKey;
//#if (HasEfCore)

    /// <inheritdoc />
    public void ConfigureEfCore(DbContextOptionsBuilder optionsBuilder, string connectionString)
    {
        optionsBuilder.UseNpgsql(connectionString);
    }

    /// <inheritdoc />
    /// <remarks>Backed by the <c>EFCore.BulkExtensions.PostgreSql</c> adapter this project references.</remarks>
    public bool SupportsBulkOperations => true;
//#endif
//#if (HasDapper || SharedPackages)

    /// <inheritdoc />
//#if (SharedPackages)
//~    public DbConnection CreateConnection(string connectionString)
//#else
    public IDbConnection CreateConnection(string connectionString)
//#endif
    {
        return new NpgsqlConnection(connectionString);
    }
//#endif
}
