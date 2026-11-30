using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using ONIONARCH.Application.Abstractions;
using ONIONARCH.Application.Abstractions.Context;
using ONIONARCH.Domain.Entities;
using ONIONARCH.Persistence.Contexts;
using System.Data;

namespace ONIONARCH.Tests.PersistenceTests;

/// <summary>
/// Tests for <see cref="CommandDbContext"/> and <see cref="QueryDbContext"/> through their Application
/// ports (<see cref="ICommandDbContext"/>, <see cref="IUnitOfWork"/>, <see cref="IQueryDbContext"/>),
/// against an in-memory SQLite database.
/// </summary>
[TestFixture]
public class EfCoreDbContextTests
{
    /// <summary>Keeps the shared in-memory database alive for the duration of a test.</summary>
    private SqliteConnection keepAlive = null!;

    /// <summary>The in-memory database's connection string.</summary>
    private string connectionString = null!;
    private static readonly string[] expected = new[] { "b" };
    private static readonly string[] expectedArray = new[] { "kept" };

    /// <summary>Creates a fresh in-memory database with the EF Core schema.</summary>
    /// <returns>A task representing the asynchronous setup.</returns>
    [SetUp]
    public async Task SetUp()
    {
        connectionString = $"Data Source=efcore-{Guid.NewGuid():N};Mode=Memory;Cache=Shared";
        keepAlive = new SqliteConnection(connectionString);
        await keepAlive.OpenAsync();
        await using var context = CreateCommandContext();
        await context.Database.EnsureCreatedAsync();
    }

    /// <summary>Disposes the in-memory database.</summary>
    /// <returns>A task representing the asynchronous teardown.</returns>
    [TearDown]
    public async Task TearDown()
    {
        await keepAlive.DisposeAsync();
    }

    /// <summary>Verifies that staged inserts are written only when changes are saved.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Insert_And_InsertRange_Should_StageRows_UntilSaveChanges()
    {
        await using var context = CreateCommandContext();
        ICommandDbContext port = context;

        port.Insert(Sample("a"));
        port.InsertRange([Sample("b"), Sample("c")]);
        var beforeSave = await ReadAll();
        int saved = port.SaveChanges();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(beforeSave, Is.Empty);
            Assert.That(saved, Is.EqualTo(3));
            Assert.That((await ReadAll()).Select(r => r.SampleString), Is.EquivalentTo(["a", "b", "c"]));
        }
    }

    /// <summary>Verifies that a detached entity staged with Alter overwrites the stored row.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Alter_Should_PersistADetachedEntitysValues()
    {
        int id = await SeedOne("before");
        await using var context = CreateCommandContext();
        ICommandDbContext port = context;

        port.Alter(new SampleEntityDefinition { SampleId = id, SampleString = "after", SampleInt = 9 });
        int saved = port.SaveChanges();

        var row = (await ReadAll()).Single();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(saved, Is.EqualTo(1));
            Assert.That(row.SampleString, Is.EqualTo("after"));
            Assert.That(row.SampleInt, Is.EqualTo(9));
        }
    }

    /// <summary>Verifies that a detached entity staged with Delete removes the stored row.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Delete_Should_RemoveTheRow()
    {
        int id = await SeedOne("doomed");
        await using var context = CreateCommandContext();
        ICommandDbContext port = context;

        port.Delete(new SampleEntityDefinition { SampleId = id, SampleString = "doomed" });
        int saved = port.SaveChanges();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(saved, Is.EqualTo(1));
            Assert.That(await ReadAll(), Is.Empty);
        }
    }

    /// <summary>Verifies that raw SQL runs immediately with its parameters and reports rows affected.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ExecuteSqlAsync_Should_RunParameterizedSql_Immediately()
    {
        await SeedOne("a");
        await SeedOne("b");
        await using var context = CreateCommandContext();
        string table = context.Model.FindEntityType(typeof(SampleEntityDefinition))!.GetTableName()!;
        IDataParameter[] parameters = [new SqliteParameter("@text", "a")];

        int affected = await ((ICommandDbContext)context).ExecuteSqlAsync(
            $"DELETE FROM \"{table}\" WHERE \"SampleString\" = @text", parameters);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(affected, Is.EqualTo(1));
            Assert.That((await ReadAll()).Select(r => r.SampleString), Is.EqualTo(expected));
        }
    }

    /// <summary>Verifies that work saved inside a committed unit-of-work transaction is persisted.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task UnitOfWork_Should_PersistChanges_WhenTheTransactionIsCommitted()
    {
        await using var context = CreateCommandContext();
        IUnitOfWork unitOfWork = context;

        await using (var transaction = await unitOfWork.BeginTransactionAsync())
        {
            context.Insert(Sample("kept"));
            await unitOfWork.SaveChangesAsync();
            await transaction.CommitAsync();
        }

        Assert.That((await ReadAll()).Select(r => r.SampleString), Is.EqualTo(expectedArray));
    }

    /// <summary>Verifies that work saved inside a rolled-back unit-of-work transaction is discarded.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task UnitOfWork_Should_DiscardChanges_WhenTheTransactionIsRolledBack()
    {
        await using var context = CreateCommandContext();
        IUnitOfWork unitOfWork = context;

        await using (var transaction = await unitOfWork.BeginTransactionAsync())
        {
            context.Insert(Sample("discarded"));
            await unitOfWork.SaveChangesAsync();
            await transaction.RollbackAsync();
        }

        Assert.That(await ReadAll(), Is.Empty);
    }

    /// <summary>Verifies that the query port filters and materializes with SingleOrDefault semantics.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task QueryDbContext_Should_FilterAndMaterialize_ThroughThePort()
    {
        int id = await SeedOne("match");
        await SeedOne("other");
        await using var context = CreateQueryContext();
        IQueryDbContext port = context;

        var all = await port.ToListAsync(port.Set<SampleEntityDefinition>());
        var match = await port.SingleOrDefaultAsync(port.Set<SampleEntityDefinition>().Where(e => e.SampleId == id));
        var none = await port.SingleOrDefaultAsync(port.Set<SampleEntityDefinition>().Where(e => e.SampleId == -1));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(all, Has.Count.EqualTo(2));
            Assert.That(match!.SampleString, Is.EqualTo("match"));
            Assert.That(none, Is.Null);
        }
    }

    /// <summary>
    /// Verifies that the query context does not track what it reads, since nothing read on the query
    /// side is ever saved back through it.
    /// </summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task QueryDbContext_Should_NotTrackQueriedEntities()
    {
        await SeedOne("a");
        await using var context = CreateQueryContext();
        IQueryDbContext port = context;

        await port.ToListAsync(port.Set<SampleEntityDefinition>());

        using (Assert.EnterMultipleScope())
        {
            Assert.That(context.ChangeTracker.QueryTrackingBehavior, Is.EqualTo(QueryTrackingBehavior.NoTracking));
            Assert.That(context.ChangeTracker.Entries(), Is.Empty);
        }
    }

    /// <summary>Verifies that the query port surfaces SingleOrDefault's failure for an ambiguous query.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task QueryDbContext_SingleOrDefaultAsync_Should_Throw_WhenTheQueryMatchesMoreThanOneRow()
    {
        await SeedOne("a");
        await SeedOne("b");
        await using var context = CreateQueryContext();
        IQueryDbContext port = context;

        Assert.That(
            async () => await port.SingleOrDefaultAsync(port.Set<SampleEntityDefinition>()),
            Throws.InvalidOperationException);
    }

    /// <summary>Creates a command context on the test database.</summary>
    /// <returns>The new context.</returns>
    private CommandDbContext CreateCommandContext() =>
        new(new DbContextOptionsBuilder<CommandDbContext>().UseSqlite(connectionString).Options);

    /// <summary>Creates a query context on the test database.</summary>
    /// <returns>The new context.</returns>
    private QueryDbContext CreateQueryContext() =>
        new(new DbContextOptionsBuilder<QueryDbContext>().UseSqlite(connectionString).Options);

    /// <summary>Inserts one row through a separate context.</summary>
    /// <param name="text">The sample string.</param>
    /// <returns>The generated key.</returns>
    private async Task<int> SeedOne(string text)
    {
        await using var context = CreateCommandContext();
        var entity = Sample(text);
        context.SampleEntity.Add(entity);
        await context.SaveChangesAsync();
        return entity.SampleId;
    }

    /// <summary>Reads every row through a separate context.</summary>
    /// <returns>All sample rows.</returns>
    private async Task<List<SampleEntityDefinition>> ReadAll()
    {
        await using var context = CreateQueryContext();
        return await context.SampleEntity.ToListAsync();
    }

    /// <summary>Creates an unsaved sample entity.</summary>
    /// <param name="text">The sample string.</param>
    /// <returns>The new entity.</returns>
    private static SampleEntityDefinition Sample(string text) => new() { SampleString = text };
}
