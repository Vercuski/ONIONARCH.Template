using Microsoft.Extensions.Options;
using ONIONARCH.Persistence.ConnectionFactory;
using ONIONARCH.Persistence.Options;
using ONIONARCH.Persistence.Providers;
using System.Data;

namespace ONIONARCH.Tests.PersistenceTests;

/// <summary>
/// Unit tests for the Dapper connection factories, which pair each CQRS side's connection string with
/// that side's database provider.
/// </summary>
[TestFixture]
public class DbConnectionFactoryTests
{
    /// <summary>Connection strings that differ per side, so a mix-up is visible.</summary>
    private static readonly IOptions<ConnectionStringOptions> ConnectionStrings = Options.Create(new ConnectionStringOptions
    {
        QueryDbConnection = "query-connection",
        CommandDbConnection = "command-connection"
    });

    /// <summary>Verifies that the read-only factory opens connections with the query connection string.</summary>
    [Test]
    public void DbReadOnlyConnectionFactory_Should_CreateConnections_FromTheQueryConnectionString()
    {
        var provider = A.Fake<IDatabaseProvider>();
        var connection = A.Fake<IDbConnection>();
        A.CallTo(() => provider.CreateConnection("query-connection")).Returns(connection);

        var created = new DbReadOnlyConnectionFactory(ConnectionStrings, provider).CreateConnection();

        Assert.That(created, Is.SameAs(connection));
    }

    /// <summary>Verifies that the write factory opens connections with the command connection string.</summary>
    [Test]
    public void DbWriteConnectionFactory_Should_CreateConnections_FromTheCommandConnectionString()
    {
        var provider = A.Fake<IDatabaseProvider>();
        var connection = A.Fake<IDbConnection>();
        A.CallTo(() => provider.CreateConnection("command-connection")).Returns(connection);

        var created = new DbWriteConnectionFactory(ConnectionStrings, provider).CreateConnection();

        Assert.That(created, Is.SameAs(connection));
    }

    /// <summary>
    /// Verifies that every call creates a new connection (Dapper callers dispose them), rather than
    /// handing out a shared one.
    /// </summary>
    [Test]
    public void ConnectionFactories_Should_CreateANewConnection_OnEveryCall()
    {
        var provider = A.Fake<IDatabaseProvider>();
        A.CallTo(() => provider.CreateConnection(A<string>._)).ReturnsLazily(() => A.Fake<IDbConnection>());
        var factory = new DbWriteConnectionFactory(ConnectionStrings, provider);

        var first = factory.CreateConnection();
        var second = factory.CreateConnection();

        Assert.That(second, Is.Not.SameAs(first));
    }
}
