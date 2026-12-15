using Dapper;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Options;
using ONIONARCH.Domain.Entities;
//#if (SharedPackages)
//~using Microsoft.Extensions.Configuration;
//~using Microsoft.Extensions.DependencyInjection;
//#else
using ONIONARCH.Persistence.ConnectionFactory;
//#endif
//#if (SharedPackages)
//~using Vercuski.BuildingBlocks.Data;
//#else
using ONIONARCH.Persistence.Options;
//#endif
using ONIONARCH.Persistence.Repositories;
using ONIONARCH.Tests.TestSupport;

namespace ONIONARCH.Tests.PersistenceTests;

/// <summary>
/// Tests for the Dapper sample repositories, running their real SQL against an in-memory SQLite
/// <c>SampleTable</c> through the real connection factories.
/// </summary>
[TestFixture]
public class SampleEntityDapperRepositoryTests
{
    /// <summary>Keeps the shared in-memory database alive for the duration of a test.</summary>
    private SqliteConnection keepAlive = null!;

    /// <summary>The write-side repository under test.</summary>
    private SampleEntityDapperCommandRepository commandRepository = null!;

    /// <summary>The read-side repository under test.</summary>
    private SampleEntityDapperQueryRepository queryRepository = null!;
    private static readonly int[] expected = [2];

    /// <summary>Creates a fresh in-memory database with the table the repositories expect.</summary>
    /// <returns>A task representing the asynchronous setup.</returns>
    [SetUp]
    public async Task SetUp()
    {
        string connectionString = $"Data Source=dapper-{Guid.NewGuid():N};Mode=Memory;Cache=Shared";
        keepAlive = new SqliteConnection(connectionString);
        await keepAlive.OpenAsync();
        await keepAlive.ExecuteAsync(
            "CREATE TABLE SampleTable (SampleId INTEGER PRIMARY KEY, SampleString TEXT NOT NULL, " +
            "SampleBoolean INTEGER NOT NULL, SampleInt INTEGER NOT NULL, SampleDecimal NUMERIC NOT NULL)");

//#if (SharedPackages)
//~        // The connection factories are internal to Vercuski.BuildingBlocks.Data, so build them the way a host does.
//~        var services = new ServiceCollection()
//~            .AddReadWriteDatabase(
//~                new ConfigurationBuilder()
//~                    .AddInMemoryCollection(new Dictionary<string, string?>
//~                    {
//~                        ["ConnectionStrings:QueryDbConnection"] = connectionString,
//~                        ["ConnectionStrings:CommandDbConnection"] = connectionString
//~                    })
//~                    .Build(),
//~                new SqliteTestDatabaseProvider())
//~            .BuildServiceProvider();
//~        commandRepository = new SampleEntityDapperCommandRepository(services.GetRequiredService<IDbWriteConnectionFactory>());
//~        queryRepository = new SampleEntityDapperQueryRepository(services.GetRequiredService<IDbReadOnlyConnectionFactory>());
//#else
        var options = Options.Create(new ConnectionStringOptions
        {
            QueryDbConnection = connectionString,
            CommandDbConnection = connectionString
        });
        var provider = new SqliteTestDatabaseProvider();
        commandRepository = new SampleEntityDapperCommandRepository(new DbWriteConnectionFactory(options, provider));
        queryRepository = new SampleEntityDapperQueryRepository(new DbReadOnlyConnectionFactory(options, provider));
//#endif
    }

    /// <summary>Disposes the in-memory database.</summary>
    /// <returns>A task representing the asynchronous teardown.</returns>
    [TearDown]
    public async Task TearDown()
    {
        await keepAlive.DisposeAsync();
    }

    /// <summary>Verifies that create inserts a row that reads back with every value intact.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task CreateAsync_Should_InsertARow_ThatGetByIdReadsBack()
    {
        int inserted = await commandRepository.CreateAsync(Sample(1, "one"));

        var row = await queryRepository.GetByIdAsync(1);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(inserted, Is.EqualTo(1));
            Assert.That(row, Is.Not.Null);
            Assert.That(row!.SampleString, Is.EqualTo("one"));
            Assert.That(row.SampleBoolean, Is.True);
            Assert.That(row.SampleInt, Is.EqualTo(10));
            Assert.That(row.SampleDecimal, Is.EqualTo(2.5m));
        }
    }

    /// <summary>Verifies that get-all returns every row.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task GetAllAsync_Should_ReturnEveryRow()
    {
        await commandRepository.CreateAsync(Sample(1, "one"));
        await commandRepository.CreateAsync(Sample(2, "two"));

        var rows = await queryRepository.GetAllAsync();

        Assert.That(rows.Select(r => r.SampleString), Is.EquivalentTo(["one", "two"]));
    }

    /// <summary>Verifies that get-all returns an empty list, not null, for an empty table.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task GetAllAsync_Should_ReturnAnEmptyList_WhenTheTableIsEmpty()
    {
        Assert.That(await queryRepository.GetAllAsync(), Is.Not.Null.And.Empty);
    }

    /// <summary>Verifies that get-by-id returns null for a missing key.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task GetByIdAsync_Should_ReturnNull_WhenNoRowHasTheKey()
    {
        Assert.That(await queryRepository.GetByIdAsync(42), Is.Null);
    }

    /// <summary>Verifies that update rewrites only the row with the entity's key.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task UpdateAsync_Should_RewriteOnlyTheMatchingRow()
    {
        await commandRepository.CreateAsync(Sample(1, "one"));
        await commandRepository.CreateAsync(Sample(2, "two"));

        int updated = await commandRepository.UpdateAsync(new SampleEntityDefinition
        {
            SampleId = 1, SampleString = "uno", SampleBoolean = false, SampleInt = 11, SampleDecimal = 3.5m
        });

        var one = await queryRepository.GetByIdAsync(1);
        var two = await queryRepository.GetByIdAsync(2);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(updated, Is.EqualTo(1));
            Assert.That(one!.SampleString, Is.EqualTo("uno"));
            Assert.That(one.SampleBoolean, Is.False);
            Assert.That(one.SampleInt, Is.EqualTo(11));
            Assert.That(one.SampleDecimal, Is.EqualTo(3.5m));
            Assert.That(two!.SampleString, Is.EqualTo("two"));
        }
    }

    /// <summary>Verifies that update reports zero rows for a missing key.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task UpdateAsync_Should_ReportZeroRows_WhenNoRowHasTheKey()
    {
        Assert.That(await commandRepository.UpdateAsync(Sample(9, "nine")), Is.Zero);
    }

    /// <summary>Verifies that delete removes only the row with the key, and reports zero for a missing one.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task DeleteAsync_Should_RemoveOnlyTheMatchingRow()
    {
        await commandRepository.CreateAsync(Sample(1, "one"));
        await commandRepository.CreateAsync(Sample(2, "two"));

        int deleted = await commandRepository.DeleteAsync(1);
        int deletedAgain = await commandRepository.DeleteAsync(1);

        var remaining = await queryRepository.GetAllAsync();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(deleted, Is.EqualTo(1));
            Assert.That(deletedAgain, Is.Zero);
            Assert.That(remaining.Select(r => r.SampleId), Is.EqualTo(expected));
        }
    }

    /// <summary>Verifies that an already-cancelled token stops the command before it runs.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Commands_Should_HonorCancellation()
    {
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();

        Assert.That(
            async () => await commandRepository.CreateAsync(Sample(1, "one"), cancelled.Token),
            Throws.InstanceOf<OperationCanceledException>());
        Assert.That(await queryRepository.GetAllAsync(), Is.Empty);
    }

    /// <summary>Creates a sample entity with an explicit key.</summary>
    /// <param name="id">The key.</param>
    /// <param name="text">The sample string.</param>
    /// <returns>The new entity.</returns>
    private static SampleEntityDefinition Sample(int id, string text) =>
        new() { SampleId = id, SampleString = text, SampleBoolean = true, SampleInt = id * 10, SampleDecimal = 2.5m };
}
