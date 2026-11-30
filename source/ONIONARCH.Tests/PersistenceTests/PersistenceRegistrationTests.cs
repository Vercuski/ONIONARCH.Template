using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using ONIONARCH.Persistence;
using ONIONARCH.Tests.TestSupport;

namespace ONIONARCH.Tests.PersistenceTests;

/// <summary>
/// Tests for the startup validation in <c>AddPersistenceRegistrations</c>: a misconfigured database
/// platform must fail the host at startup with a message that says which CQRS side is wrong.
/// </summary>
[TestFixture]
public class PersistenceRegistrationTests
{
    /// <summary>
    /// Verifies that an unregistered platform on either side fails registration, naming the side and
    /// the platforms that are registered.
    /// </summary>
    /// <param name="queryPlatform">The configured query-side platform.</param>
    /// <param name="commandPlatform">The configured command-side platform.</param>
    /// <param name="side">The side expected in the message.</param>
    [TestCase("Oracle", SqliteTestDatabaseProvider.PlatformKey, "Query")]
    [TestCase(SqliteTestDatabaseProvider.PlatformKey, "Oracle", "Command")]
    public void AddPersistenceRegistrations_Should_Throw_NamingTheSide_WhenAPlatformIsNotRegistered(
        string queryPlatform, string commandPlatform, string side)
    {
        var builder = Builder(new()
        {
            ["DatabasePlatform:QueryDbPlatform"] = queryPlatform,
            ["DatabasePlatform:CommandDbPlatform"] = commandPlatform
        });

        var ex = Assert.Throws<NotSupportedException>(
            () => builder.AddPersistenceRegistrations(providers => providers.Add(new SqliteTestDatabaseProvider())));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(ex!.Message, Does.StartWith($"{side} database platform could not be resolved"));
            Assert.That(ex.Message, Does.Contain(SqliteTestDatabaseProvider.PlatformKey));
            Assert.That(ex.InnerException, Is.Not.Null);
        }
    }

    /// <summary>
    /// Verifies that a missing platform value is reported the same way as an unknown one, rather than
    /// surfacing as an unattributed argument exception.
    /// </summary>
    [Test]
    public void AddPersistenceRegistrations_Should_Throw_NamingTheSide_WhenAPlatformIsBlank()
    {
        var builder = Builder(new()
        {
            ["DatabasePlatform:QueryDbPlatform"] = SqliteTestDatabaseProvider.PlatformKey,
            ["DatabasePlatform:CommandDbPlatform"] = ""
        });

        var ex = Assert.Throws<NotSupportedException>(
            () => builder.AddPersistenceRegistrations(providers => providers.Add(new SqliteTestDatabaseProvider())));

        Assert.That(ex!.Message, Does.StartWith("Command database platform could not be resolved"));
    }

    /// <summary>Verifies that a missing <c>DatabasePlatform</c> section fails registration.</summary>
    [Test]
    public void AddPersistenceRegistrations_Should_Throw_WhenTheDatabasePlatformSectionIsMissing()
    {
        var builder = Builder([]);

        var ex = Assert.Throws<InvalidOperationException>(
            () => builder.AddPersistenceRegistrations(providers => providers.Add(new SqliteTestDatabaseProvider())));

        Assert.That(ex!.Message, Does.Contain("DatabasePlatform"));
    }

    /// <summary>Verifies that a null provider callback is rejected.</summary>
    [Test]
    public void AddPersistenceRegistrations_Should_Throw_WhenConfigureProvidersIsNull()
    {
        Assert.Throws<ArgumentNullException>(() => Builder([]).AddPersistenceRegistrations(null!));
    }

    /// <summary>Creates an empty host builder over the given configuration.</summary>
    /// <param name="settings">The configuration values.</param>
    /// <returns>The builder.</returns>
    private static HostApplicationBuilder Builder(Dictionary<string, string?> settings)
    {
        var builder = Host.CreateEmptyApplicationBuilder(new HostApplicationBuilderSettings());
        builder.Configuration.AddInMemoryCollection(settings);
        return builder;
    }
}
