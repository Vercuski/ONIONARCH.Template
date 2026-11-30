using Microsoft.Extensions.DependencyInjection;
using ONIONARCH.Application.Abstractions;
using ONIONARCH.Application.Abstractions.Repositories;
using ONIONARCH.Application.Actions.SampleEntityDapper.Commands;
using ONIONARCH.Application.Actions.SampleEntityDapper.Queries;
using ONIONARCH.Domain.Entities;
using ONIONARCH.Tests.TestSupport;

namespace ONIONARCH.Tests.ApplicationTests;

/// <summary>
/// Unit tests for the Dapper sample handlers, dispatched through the real <see cref="ISender"/> and
/// pipeline with the repository ports faked.
/// </summary>
[TestFixture]
public class SampleEntityDapperHandlerTests
{
    /// <summary>The faked write-side repository port.</summary>
    private ISampleEntityDapperCommandRepository commandRepository = null!;

    /// <summary>The faked read-side repository port.</summary>
    private ISampleEntityDapperQueryRepository queryRepository = null!;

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
        commandRepository = A.Fake<ISampleEntityDapperCommandRepository>();
        queryRepository = A.Fake<ISampleEntityDapperQueryRepository>();
        services = ApplicationServices.Build(s =>
        {
            s.AddSingleton(commandRepository);
            s.AddSingleton(queryRepository);
        });
        scope = services.CreateAsyncScope();
        sender = scope.ServiceProvider.GetRequiredService<ISender>();
        cancellation = new CancellationTokenSource();
        token = cancellation.Token;
    }

    /// <summary>Disposes the scope and the container.</summary>
    /// <returns>A task representing the asynchronous teardown.</returns>
    [TearDown]
    public async Task TearDown()
    {
        await scope.DisposeAsync();
        await services.DisposeAsync();
        cancellation.Dispose();
    }

    /// <summary>Verifies that create delegates to the repository and returns its row count.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Create_Should_InsertThroughTheRepository_AndReturnRowsAffected()
    {
        var entity = new SampleEntityDefinition { SampleId = 1 };
        A.CallTo(() => commandRepository.CreateAsync(entity, token)).Returns(1);

        var result = await sender.Send(new CreateSampleEntityDapperRequest(entity), token);

        AssertSuccess(result, 1);
    }

    /// <summary>Verifies that update delegates to the repository and returns its row count.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Update_Should_UpdateThroughTheRepository_AndReturnRowsAffected()
    {
        var entity = new SampleEntityDefinition { SampleId = 1 };
        A.CallTo(() => commandRepository.UpdateAsync(entity, token)).Returns(1);

        var result = await sender.Send(new UpdateSampleEntityDapperRequest(entity), token);

        AssertSuccess(result, 1);
    }

    /// <summary>
    /// Verifies that delete delegates to the repository, and that a missing row is reported as a
    /// successful zero-row delete rather than a failure.
    /// </summary>
    /// <param name="rowsAffected">The row count the repository reports.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [TestCase(1)]
    [TestCase(0)]
    public async Task Delete_Should_DeleteThroughTheRepository_AndReturnRowsAffected(int rowsAffected)
    {
        A.CallTo(() => commandRepository.DeleteAsync(5, token)).Returns(rowsAffected);

        var result = await sender.Send(new DeleteSampleEntityDapperRequest(5), token);

        AssertSuccess(result, rowsAffected);
    }

    /// <summary>Verifies that get-all returns exactly what the repository returns.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task GetMultiple_Should_ReturnEveryEntityFromTheRepository()
    {
        List<SampleEntityDefinition> rows = [new() { SampleId = 1 }, new() { SampleId = 2 }];
        A.CallTo(() => queryRepository.GetAllAsync(token)).Returns(rows);

        var result = await sender.Send(new GetMultipleSampleEntityDappersRequest(), token);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(result.Value, Is.SameAs(rows));
        }
    }

    /// <summary>Verifies that get-by-id returns the entity the repository finds.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task GetSingle_Should_ReturnTheEntity_WhenItExists()
    {
        var entity = new SampleEntityDefinition { SampleId = 4 };
        A.CallTo(() => queryRepository.GetByIdAsync(4, token)).Returns(entity);

        var result = await sender.Send(new GetSingleSampleEntityDapperRequest(4), token);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(result.Value, Is.SameAs(entity));
        }
    }

    /// <summary>Verifies that get-by-id reports a not-found failure when the repository finds nothing.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task GetSingle_Should_ReturnNotFound_WhenTheEntityDoesNotExist()
    {
        A.CallTo(() => queryRepository.GetByIdAsync(4, token)).Returns((SampleEntityDefinition?)null);

        var result = await sender.Send(new GetSingleSampleEntityDapperRequest(4), token);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.IsSuccess, Is.False);
            Assert.That(result.ErrorType, Is.EqualTo(ResultErrorType.NotFound));
            Assert.That(result.Error, Is.Not.Empty);
        }
    }

    /// <summary>
    /// Verifies that a repository exception is not wrapped in a failed result: infrastructure failures
    /// propagate to the global exception handler.
    /// </summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Commands_Should_PropagateRepositoryExceptions()
    {
        A.CallTo(() => commandRepository.DeleteAsync(A<int>._, A<CancellationToken>._))
            .ThrowsAsync(new InvalidOperationException("db down"));

        await Assert.ThrowsAsync<InvalidOperationException>(() => sender.Send(new DeleteSampleEntityDapperRequest(1), token));
    }

    /// <summary>Asserts that <paramref name="result"/> succeeded with <paramref name="expected"/>.</summary>
    /// <param name="result">The result to check.</param>
    /// <param name="expected">The expected row count.</param>
    private static void AssertSuccess(Result<int> result, int expected)
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(result.Value, Is.EqualTo(expected));
        }
    }
}
