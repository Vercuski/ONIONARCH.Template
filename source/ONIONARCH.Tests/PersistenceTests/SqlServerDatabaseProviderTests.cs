//#if (HasEfCore)
using Microsoft.EntityFrameworkCore;
//#endif
using ONIONARCH.Persistence.SqlServer;
//#if (!SharedPackages || HasEfCore)
using ONIONARCH.Persistence.Providers;
//#endif
//#if (SharedPackages)
//~using Vercuski.BuildingBlocks.Data;
//#endif

namespace ONIONARCH.Tests.PersistenceTests;

/// <summary>
/// Unit tests for the SQL Server provider. The provider type is internal, so every test reaches it the
/// way a host does: through <c>AddSqlServer</c> and the registry.
/// </summary>
[TestFixture]
public class SqlServerDatabaseProviderTests
{
    /// <summary>A syntactically valid connection string. No test opens a connection.</summary>
    private const string ConnectionString = "Server=localhost;Database=Sample;Trusted_Connection=True;TrustServerCertificate=True";
    private static readonly string[] expected = ["MSSQL"];

    /// <summary>Verifies that registration adds the provider under the documented configuration key.</summary>
    [Test]
    public void AddSqlServer_Should_RegisterTheProvider_UnderItsPlatformKey()
    {
        var registry = new DatabaseProviderRegistry().AddSqlServer();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(registry.Platforms, Is.EqualTo(expected));
            Assert.That(Provider().Platform, Is.EqualTo("MSSQL"));
        }
    }

    /// <summary>Verifies that registration rejects a null registry.</summary>
    [Test]
    public void AddSqlServer_Should_Throw_WhenTheRegistryIsNull()
    {
        Assert.Throws<ArgumentNullException>(() => DependencyInjection.AddSqlServer(null!));
    }
//#if (HasEfCore)

    /// <summary>Verifies that the EF Core path is configured for SQL Server with the given connection string.</summary>
    [Test]
    public void ConfigureEfCore_Should_UseSqlServer_WithTheConnectionString()
    {
        var optionsBuilder = new DbContextOptionsBuilder();

        Provider().ConfigureEfCore(optionsBuilder, ConnectionString);

        // Matched by name: the options extension type lives in an .Internal namespace (EF1001).
        var extension = optionsBuilder.Options.Extensions.Single(e => e.GetType().Name == "SqlServerOptionsExtension");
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

    /// <summary>Verifies that the Dapper path gets an unopened SqlConnection for the connection string.</summary>
    [Test]
    public void CreateConnection_Should_ReturnAnUnopenedSqlConnection()
    {
        using var connection = Provider().CreateConnection(ConnectionString);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(connection, Is.TypeOf<Microsoft.Data.SqlClient.SqlConnection>());
            Assert.That(connection.State, Is.EqualTo(System.Data.ConnectionState.Closed));
        }
    }
//#endif

    /// <summary>Registers the provider and resolves it back from the registry.</summary>
    /// <returns>The registered provider.</returns>
//#if (SharedPackages && HasEfCore)
//~    private static IEfCoreDatabaseProvider Provider() =>
//~        (IEfCoreDatabaseProvider)new DatabaseProviderRegistry().AddSqlServer().GetProvider("MSSQL");
//#else
    private static IDatabaseProvider Provider() => new DatabaseProviderRegistry().AddSqlServer().GetProvider("MSSQL");
//#endif
}
