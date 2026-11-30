using Microsoft.Extensions.DependencyInjection;
using ONIONARCH.Application.Abstractions;
using ONIONARCH.Application.Abstractions.Context;
using ONIONARCH.Application.Actions.SampleEntityEFCore.Commands;
using ONIONARCH.Application.Actions.SampleEntityEFCore.Queries;
using ONIONARCH.Domain.Entities;
using ONIONARCH.Tests.TestSupport;

namespace ONIONARCH.Tests.ApplicationTests;

/// <summary>
/// Unit tests for the single-entity EF Core sample handlers, dispatched through the real
/// <see cref="ISender"/> and pipeline with the context ports faked. (The bulk handlers run against a
/// real database in <c>BulkCommandDbContextTests</c>.)
/// </summary>
[TestFixture]
public class SampleEntityEFCoreHandlerTests
{
    /// <summary>The faked write-side context port.</summary>
    private ICommandDbContext commandDbContext = null!;

    /// <summary>The faked read-side context port.</summary>
    private IQueryDbContext queryDbContext = null!;

    /// <summary>The root service provider.</summary>
    private ServiceProvider services = null!;

    /// <summary>The scope each test resolves the sender from.</summary>
    private AsyncServiceScope scope;

    /// <summary>The sender under test.</summary>
    private ISender sender = null!;

    /// <summary>Supplies a distinct cancellation token, to verify the caller's token reaches the port.</summary>
    private CancellationTokenSource cancellation = null!;

    /// <summary>The token the tests pass to the sender.</summary>
    private CancellationToken token;

    /// <summary>Creates the fakes and the Application registrations.</summary>
    [SetUp]
    public void SetUp()
    {
        commandDbContext = A.Fake<ICommandDbContext>();
        queryDbContext = A.Fake<IQueryDbContext>();
        services = ApplicationServices.Build(s =>
        {
            s.AddSingleton(commandDbContext);
            s.AddSingleton(queryDbContext);
        });
        scope = services.CreateAsyncScope();
        sender = scope.ServiceProvider.GetRequiredService<ISender>();
        cancellation = new CancellationTokenSource();
        token = cancellation.Token;
    }

    /// <summary>Disposes the scope, the container, and the token source.</summary>
    /// <returns>A task representing the asynchronous teardown.</returns>
    [TearDown]
    public async Task TearDown()
    {
        await scope.DisposeAsync();
        await services.DisposeAsync();
        cancellation.Dispose();
    }

    /// <summary>Verifies that create stages the entity, then saves, and returns the saved count.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Create_Should_InsertThenSave_AndReturnTheSavedCount()
    {
        var entity = new SampleEntityDefinition();
        A.CallTo(() => commandDbContext.SaveChanges()).Returns(1);

        var result = await sender.Send(new CreateSampleEntityEFCoreRequest(entity), token);

        AssertSuccess(result, 1);
        A.CallTo(() => commandDbContext.Insert(entity)).MustHaveHappenedOnceExactly()
            .Then(A.CallTo(() => commandDbContext.SaveChanges()).MustHaveHappenedOnceExactly());
    }

    /// <summary>Verifies that update stages the entity, then saves, and returns the saved count.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Update_Should_AlterThenSave_AndReturnTheSavedCount()
    {
        var entity = new SampleEntityDefinition { SampleId = 2 };
        A.CallTo(() => commandDbContext.SaveChanges()).Returns(1);

        var result = await sender.Send(new UpdateSampleEntityEFCoreRequest(entity), token);

        AssertSuccess(result, 1);
        A.CallTo(() => commandDbContext.Alter(entity)).MustHaveHappenedOnceExactly()
            .Then(A.CallTo(() => commandDbContext.SaveChanges()).MustHaveHappenedOnceExactly());
    }

    /// <summary>Verifies that delete stages the entity, then saves, and returns the saved count.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Delete_Should_DeleteThenSave_AndReturnTheSavedCount()
    {
        var entity = new SampleEntityDefinition { SampleId = 2 };
        A.CallTo(() => commandDbContext.SaveChanges()).Returns(1);

        var result = await sender.Send(new DeleteSampleEntityEFCoreRequest(entity), token);

        AssertSuccess(result, 1);
        A.CallTo(() => commandDbContext.Delete(entity)).MustHaveHappenedOnceExactly()
            .Then(A.CallTo(() => commandDbContext.SaveChanges()).MustHaveHappenedOnceExactly());
    }

    /// <summary>Verifies that get-all materializes the whole set with the caller's token.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task GetMultiple_Should_MaterializeTheWholeSet()
    {
        List<SampleEntityDefinition> rows = [new() { SampleId = 1 }, new() { SampleId = 2 }];
        var set = rows.AsQueryable();
        A.CallTo(() => queryDbContext.Set<SampleEntityDefinition>()).Returns(set);
        A.CallTo(() => queryDbContext.ToListAsync(set, token)).Returns(rows);

        var result = await sender.Send(new GetMultipleSampleEntityEFCoresRequest(), token);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(result.Value, Is.SameAs(rows));
        }
    }

    /// <summary>
    /// Verifies that get-by-id filters the set on the requested key and returns the match. The faked
    /// <c>SingleOrDefaultAsync</c> evaluates the handler's query in memory, so the filter itself is tested.
    /// </summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task GetSingle_Should_FilterOnTheKey_AndReturnTheMatch()
    {
        SeedQueryable(new() { SampleId = 1 }, new() { SampleId = 2, SampleString = "two" }, new() { SampleId = 3 });

        var result = await sender.Send(new GetSingleSampleEntityEFCoreRequest(2), token);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(result.Value!.SampleString, Is.EqualTo("two"));
        }
    }

    /// <summary>Verifies that get-by-id reports a not-found failure when no entity has the key.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task GetSingle_Should_ReturnNotFound_WhenNoEntityHasTheKey()
    {
        SeedQueryable(new SampleEntityDefinition { SampleId = 1 });

        var result = await sender.Send(new GetSingleSampleEntityEFCoreRequest(99), token);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.IsSuccess, Is.False);
            Assert.That(result.ErrorType, Is.EqualTo(ResultErrorType.NotFound));
            Assert.That(result.Error, Is.Not.Empty);
        }
    }

    /// <summary>
    /// Verifies that a save failure is not wrapped in a failed result: infrastructure failures
    /// propagate to the global exception handler.
    /// </summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Commands_Should_PropagateSaveExceptions()
    {
        A.CallTo(() => commandDbContext.SaveChanges()).Throws(new InvalidOperationException("db down"));

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => sender.Send(new CreateSampleEntityEFCoreRequest(new SampleEntityDefinition()), token));
    }

    /// <summary>
    /// Backs the faked query context with an in-memory set and evaluates <c>SingleOrDefaultAsync</c>
    /// against whatever query the handler built.
    /// </summary>
    /// <param name="rows">The rows in the set.</param>
    private void SeedQueryable(params SampleEntityDefinition[] rows)
    {
        A.CallTo(() => queryDbContext.Set<SampleEntityDefinition>()).Returns(rows.AsQueryable());
        A.CallTo(() => queryDbContext.SingleOrDefaultAsync(A<IQueryable<SampleEntityDefinition>>._, token))
            .ReturnsLazily((IQueryable<SampleEntityDefinition> query, CancellationToken _) => query.SingleOrDefault());
    }

    /// <summary>Asserts that <paramref name="result"/> succeeded with <paramref name="expected"/>.</summary>
    /// <param name="result">The result to check.</param>
    /// <param name="expected">The expected count.</param>
    private static void AssertSuccess(Result<int> result, int expected)
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(result.Value, Is.EqualTo(expected));
        }
    }
}
