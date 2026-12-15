using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using ONIONARCH.Persistence;
using ONIONARCH.Tests.TestSupport;

namespace ONIONARCH.Tests.PersistenceTests;

/// <summary>
/// Tests for the database health check that <c>AddPersistenceRegistrations</c> adds to <c>/health</c>,
/// run through the health check service as a host runs it, against SQLite databases: an in-memory one
/// that answers, and a read-only file that does not exist, which cannot be opened.
/// </summary>
[TestFixture]
public class DatabaseHealthCheckTests
{
    private const string CheckName = "DatabaseHealthCheck";
    private const string Reachable = "Data Source=:memory:";

    /// <summary>A database that cannot be opened: read-only mode does not create a missing file.</summary>
    private static readonly string Unreachable =
        $"Data Source={Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"), "missing.db")};Mode=ReadOnly";

    /// <summary>Verifies that the check is healthy when both databases answer, and names their state.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Check_Should_BeHealthy_WhenBothDatabasesAnswer()
    {
        var entry = await RunAsync(query: Reachable, command: Reachable);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(entry.Status, Is.EqualTo(HealthStatus.Healthy));
            Assert.That(entry.Data["queryDatabase"], Is.EqualTo("Reachable"));
            Assert.That(entry.Data["commandDatabase"], Is.EqualTo("Reachable"));
        }
    }

    /// <summary>
    /// Verifies that the check is unhealthy when either database, or both, cannot be reached, and says which.
    /// </summary>
    /// <param name="queryReachable">Whether the query database answers.</param>
    /// <param name="commandReachable">Whether the command database answers.</param>
    /// <param name="description">The description expected.</param>
    [TestCase(true, false, "The command database is not reachable.")]
    [TestCase(false, true, "The query database is not reachable.")]
    [TestCase(false, false, "Neither database is reachable.")]
    public async Task Check_Should_BeUnhealthy_NamingTheSide_WhenADatabaseDoesNotAnswer(
        bool queryReachable, bool commandReachable, string description)
    {
        var entry = await RunAsync(
            query: queryReachable ? Reachable : Unreachable,
            command: commandReachable ? Reachable : Unreachable);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(entry.Status, Is.EqualTo(HealthStatus.Unhealthy));
            Assert.That(entry.Description, Is.EqualTo(description));
            Assert.That(entry.Data["queryDatabase"], Is.EqualTo(queryReachable ? "Reachable" : "Unreachable"));
            Assert.That(entry.Data["commandDatabase"], Is.EqualTo(commandReachable ? "Reachable" : "Unreachable"));
            // Connection errors can name servers, so they are logged rather than reported.
            Assert.That(entry.Exception, Is.Null);
        }
    }

    /// <summary>
    /// Verifies that a connection string the driver rejects is reported as an unreachable database, so
    /// <c>/health</c> answers 503 rather than failing the request.
    /// </summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Check_Should_BeUnhealthy_WhenAConnectionStringIsRejected()
    {
        var entry = await RunAsync(query: "NotAnOption=1", command: Reachable);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(entry.Status, Is.EqualTo(HealthStatus.Unhealthy));
            Assert.That(entry.Description, Is.EqualTo("The query database is not reachable."));
            Assert.That(entry.Exception, Is.Null);
        }
    }

    /// <summary>Verifies that the data names each side's platform, which may differ.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Check_Should_NameEachSidesPlatform()
    {
        var entry = await RunAsync(query: Reachable, command: Reachable, queryPlatform: "SQLiteReplica");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(entry.Data["queryEngine"], Is.EqualTo("SQLiteReplica"));
            Assert.That(entry.Data["commandEngine"], Is.EqualTo(SqliteTestDatabaseProvider.PlatformKey));
        }
    }

    /// <summary>
    /// Verifies that the check is registered once, with a timeout, so an unreachable database cannot make
    /// <c>/health</c> hang until the driver's own connect timeout.
    /// </summary>
    [Test]
    public void Registration_Should_HaveATimeout()
    {
        using var services = Build(Reachable, Reachable, SqliteTestDatabaseProvider.PlatformKey);

        var registration = services.GetRequiredService<IOptions<HealthCheckServiceOptions>>().Value.Registrations
            .Single(registration => registration.Name == CheckName);

        Assert.That(registration.Timeout, Is.EqualTo(TimeSpan.FromSeconds(5)));
    }

    /// <summary>Runs the registered health checks and returns the database check's entry.</summary>
    /// <param name="query">The query connection string.</param>
    /// <param name="command">The command connection string.</param>
    /// <param name="queryPlatform">The query side's platform key.</param>
    /// <returns>The database check's entry in the report.</returns>
    private static async Task<HealthReportEntry> RunAsync(
        string query, string command, string queryPlatform = SqliteTestDatabaseProvider.PlatformKey)
    {
        await using var services = Build(query, command, queryPlatform);
        var report = await services.GetRequiredService<HealthCheckService>().CheckHealthAsync();
        return report.Entries[CheckName];
    }

    /// <summary>Registers the Persistence layer as a host does, over SQLite.</summary>
    /// <param name="query">The query connection string.</param>
    /// <param name="command">The command connection string.</param>
    /// <param name="queryPlatform">The query side's platform key.</param>
    /// <returns>The root service provider.</returns>
    private static ServiceProvider Build(string query, string command, string queryPlatform)
    {
        var builder = Host.CreateEmptyApplicationBuilder(new HostApplicationBuilderSettings());
        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:QueryDbConnection"] = query,
            ["ConnectionStrings:CommandDbConnection"] = command,
            ["DatabasePlatform:QueryDbPlatform"] = queryPlatform,
            ["DatabasePlatform:CommandDbPlatform"] = SqliteTestDatabaseProvider.PlatformKey,
        });
        builder.Services.AddLogging();
        builder.AddPersistenceRegistrations(providers =>
        {
            providers.Add(new SqliteTestDatabaseProvider());
            if (queryPlatform != SqliteTestDatabaseProvider.PlatformKey)
            {
                providers.Add(new SqliteTestDatabaseProvider(queryPlatform));
            }
        });
        return builder.Services.BuildServiceProvider(validateScopes: true);
    }
}
