//#if (HasEfCore)
using Microsoft.EntityFrameworkCore;
//#endif
using ONIONARCH.Persistence.PostgreSql;
//#if (!SharedPackages || HasEfCore)
using ONIONARCH.Persistence.Providers;
//#endif
//#if (SharedPackages)
//~using Vercuski.BuildingBlocks.Data;
//#endif

namespace ONIONARCH.Tests.PersistenceTests;

/// <summary>
/// Unit tests for the PostgreSQL provider. The provider type is internal, so every test reaches it the
/// way a host does: through <c>AddPostgreSql</c> and the registry.
/// </summary>
[TestFixture]
public class PostgreSqlDatabaseProviderTests
{
    /// <summary>A syntactically valid connection string. No test opens a connection.</summary>
    private const string ConnectionString = "Host=localhost;Database=Sample;Username=user;Password=pass";
    private static readonly string[] expected = ["PostgreSQL"];

    /// <summary>Verifies that registration adds the provider under the documented configuration key.</summary>
    [Test]
    public void AddPostgreSql_Should_RegisterTheProvider_UnderItsPlatformKey()
    {
        var registry = new DatabaseProviderRegistry().AddPostgreSql();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(registry.Platforms, Is.EqualTo(expected));
            Assert.That(Provider().Platform, Is.EqualTo("PostgreSQL"));
        }
    }

    /// <summary>Verifies that registration rejects a null registry.</summary>
    [Test]
    public void AddPostgreSql_Should_Throw_WhenTheRegistryIsNull()
    {
        Assert.Throws<ArgumentNullException>(() => DependencyInjection.AddPostgreSql(null!));
    }
//#if (HasEfCore)

    /// <summary>Verifies that the EF Core path is configured for PostgreSQL with the given connection string.</summary>
    [Test]
    public void ConfigureEfCore_Should_UsePostgreSql_WithTheConnectionString()
    {
        var optionsBuilder = new DbContextOptionsBuilder();

        Provider().ConfigureEfCore(optionsBuilder, ConnectionString);

        // Matched by name: the options extension type lives in an .Internal namespace (EF1001).
        var extension = optionsBuilder.Options.Extensions.Single(e => e.GetType().Name == "NpgsqlOptionsExtension");
        var configured = extension.GetType().GetProperty("ConnectionString")!.GetValue(extension);
        Assert.That(configured, Is.EqualTo(ConnectionString));
    }

    /// <summary>Verifies that entity-list bulk operations are reported as supported (an adapter is referenced).</summary>
    [Test]
    public void SupportsBulkOperations_Should_BeTrue()
    {
        Assert.That(Provider().SupportsBulkOperations, Is.True);
    }
//#endif
//#if (HasDapper)

    /// <summary>Verifies that the Dapper path gets an unopened NpgsqlConnection for the connection string.</summary>
    [Test]
    public void CreateConnection_Should_ReturnAnUnopenedNpgsqlConnection()
    {
        using var connection = Provider().CreateConnection(ConnectionString);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(connection, Is.TypeOf<Npgsql.NpgsqlConnection>());
            Assert.That(connection.State, Is.EqualTo(System.Data.ConnectionState.Closed));
        }
    }
//#endif

    /// <summary>Registers the provider and resolves it back from the registry.</summary>
    /// <returns>The registered provider.</returns>
//#if (SharedPackages && HasEfCore)
//~    private static IEfCoreDatabaseProvider Provider() =>
//~        (IEfCoreDatabaseProvider)new DatabaseProviderRegistry().AddPostgreSql().GetProvider("PostgreSQL");
//#else
    private static IDatabaseProvider Provider() => new DatabaseProviderRegistry().AddPostgreSql().GetProvider("PostgreSQL");
//#endif
}
