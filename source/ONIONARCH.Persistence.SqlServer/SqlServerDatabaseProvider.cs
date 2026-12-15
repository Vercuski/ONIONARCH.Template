//#if (HasDapper || SharedPackages)
using Microsoft.Data.SqlClient;
//#endif
//#if (HasEfCore)
using Microsoft.EntityFrameworkCore;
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

namespace ONIONARCH.Persistence.SqlServer;

/// <summary>
/// <see cref="IDatabaseProvider"/> for Microsoft SQL Server, using Microsoft.Data.SqlClient for
/// both EF Core and Dapper connections.
/// Internal so hosts can only obtain it through <see cref="DependencyInjection.AddSqlServer"/>.
/// </summary>
//#if (SharedPackages && HasEfCore)
//~internal sealed class SqlServerDatabaseProvider : IEfCoreDatabaseProvider
//#else
internal sealed class SqlServerDatabaseProvider : IDatabaseProvider
//#endif
{
    /// <summary>
    /// The <c>DatabasePlatform</c> configuration value that selects this provider.
    /// </summary>
    public const string PlatformKey = "MSSQL";

    /// <inheritdoc />
    public string Platform => PlatformKey;
//#if (HasEfCore)

    /// <inheritdoc />
    public void ConfigureEfCore(DbContextOptionsBuilder optionsBuilder, string connectionString)
    {
        optionsBuilder.UseSqlServer(connectionString);
    }

    /// <inheritdoc />
    /// <remarks>Backed by the <c>EFCore.BulkExtensions.SqlServer</c> adapter this project references.</remarks>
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
        return new SqlConnection(connectionString);
    }
//#endif
}
