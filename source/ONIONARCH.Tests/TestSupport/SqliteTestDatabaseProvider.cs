//#if (HasEfCore)
using Microsoft.EntityFrameworkCore;
//#endif
//#if (!SharedPackages || HasEfCore)
using ONIONARCH.Persistence.Providers;
//#endif
//#if (SharedPackages)
//~using Vercuski.BuildingBlocks.Data;
//#endif
//#if (HasDapper || SharedPackages)
using Microsoft.Data.Sqlite;
//#endif
//#if (SharedPackages)
//~using System.Data.Common;
//#else
//#if (HasDapper)
using System.Data;
//#endif
//#endif

namespace ONIONARCH.Tests.TestSupport;

/// <summary>
/// Test <see cref="IDatabaseProvider"/> for SQLite, so the persistence tests run real EF Core and Dapper
/// code against an in-memory database instead of a database server. EFCore.BulkExtensions finds its
/// SQLite adapter from the EF Core provider in use, so the platform key can be anything.
/// </summary>
/// <param name="platform">The platform key to register under.</param>
/// <param name="supportsBulkOperations">The value to report for <c>SupportsBulkOperations</c>.</param>
internal sealed class SqliteTestDatabaseProvider(string platform = SqliteTestDatabaseProvider.PlatformKey, bool supportsBulkOperations = true)
//#if (SharedPackages && HasEfCore)
//~    : IEfCoreDatabaseProvider
//#else
    : IDatabaseProvider
//#endif
{
    /// <summary>The default platform key used in the test configuration.</summary>
    public const string PlatformKey = "SQLite";

    /// <inheritdoc />
    public string Platform => platform;

    /// <summary>Gets whether entity-list bulk operations are reported as supported.</summary>
    /// <remarks>Declared outside the EF Core section so the constructor parameter is always used.</remarks>
    public bool SupportsBulkOperations => supportsBulkOperations;
//#if (HasEfCore)

    /// <inheritdoc />
    public void ConfigureEfCore(DbContextOptionsBuilder optionsBuilder, string connectionString)
    {
        optionsBuilder.UseSqlite(connectionString);
    }
//#endif
//#if (HasDapper || SharedPackages)

    /// <inheritdoc />
//#if (SharedPackages)
//~    public DbConnection CreateConnection(string connectionString)
//#else
    public IDbConnection CreateConnection(string connectionString)
//#endif
    {
        return new SqliteConnection(connectionString);
    }
//#endif
}
