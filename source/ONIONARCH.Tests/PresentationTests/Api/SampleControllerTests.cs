using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using ONIONARCH.Application.Abstractions;
//#if (HasDapper)
using ONIONARCH.Application.Actions.SampleEntityDapper.Commands;
using ONIONARCH.Application.Actions.SampleEntityDapper.Queries;
//#endif
//#if (HasEfCore)
using ONIONARCH.Application.Actions.SampleEntityEFCore.Commands;
using ONIONARCH.Application.Actions.SampleEntityEFCore.Queries;
//#endif
using ONIONARCH.Application.Contracts.Dtos;
using ONIONARCH.Domain.Entities;
using ONIONARCH.Presentation.API.Controllers;

namespace ONIONARCH.Tests.PresentationTests.Api;

/// <summary>
/// Unit tests for <see cref="SampleController"/>: each action must build the right request from its
/// input, dispatch it through <see cref="ISender"/>, and map the result to the right HTTP response.
/// </summary>
[TestFixture]
public class SampleControllerTests
{
    /// <summary>Records dispatched requests and returns canned responses.</summary>
    private StubSender sender = null!;

    /// <summary>The controller under test.</summary>
    private SampleController controller = null!;
    private static readonly string[] expected = new[] { "a", "b" };
    private static readonly int[] expectedArray = new[] { 0, 5 };
    private static readonly int[] expectedArray0 = new[] { 1, 2, 3 };
    private static readonly int[] expectedArray1 = new[] { 7, 8 };

    /// <summary>Creates the controller over a fresh stub sender.</summary>
    [SetUp]
    public void SetUp()
    {
        sender = new StubSender();
        controller = new SampleController(sender).WithHttpContext();
    }
//#if (HasEfCore)

    /// <summary>Verifies that a found entity is returned as a 200 with its DTO.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task GetEFCore_Should_ReturnTheDto_WhenTheEntityExists()
    {
        sender.Returns<GetSingleSampleEntityEFCoreRequest, Result<SampleEntityDefinition>>(
            Result<SampleEntityDefinition>.Success(Entity(4, "four")));

        var response = await controller.GetEFCore(4);

        AssertOkDto(response, 4, "four");
        Assert.That(sender.Single<GetSingleSampleEntityEFCoreRequest>().Id, Is.EqualTo(4));
    }

    /// <summary>Verifies that a missing entity becomes a 404 carrying the error.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task GetEFCore_Should_ReturnNotFound_WhenTheEntityDoesNotExist()
    {
        sender.Returns<GetSingleSampleEntityEFCoreRequest, Result<SampleEntityDefinition>>(
            Result<SampleEntityDefinition>.Failure("missing", ResultErrorType.NotFound));

        var response = await controller.GetEFCore(4);

        Assert.That(response, Is.TypeOf<NotFoundObjectResult>().With.Property(nameof(ObjectResult.Value)).EqualTo("missing"));
    }

    /// <summary>Verifies that create maps the payload onto the entity it sends and returns the count.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task CreateEFCore_Should_SendTheMappedEntity_AndReturnOk()
    {
        sender.Returns<CreateSampleEntityEFCoreRequest, Result<int>>(Result<int>.Success(1));

        var response = await controller.CreateEFCore(new CreateSampleRequestDto("new", true, 3, 1.5m));

        var sent = sender.Single<CreateSampleEntityEFCoreRequest>().SampleEntity;
        using (Assert.EnterMultipleScope())
        {
            AssertOk(response, 1);
            Assert.That(sent.SampleString, Is.EqualTo("new"));
            Assert.That(sent.SampleInt, Is.EqualTo(3));
        }
    }

    /// <summary>Verifies that update maps the payload, including its key, onto the entity it sends.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task UpdateEFCore_Should_SendTheMappedEntity_AndReturnOk()
    {
        sender.Returns<UpdateSampleEntityEFCoreRequest, Result<int>>(Result<int>.Success(1));

        var response = await controller.UpdateEFCore(new UpdateSampleRequestDto(8, "upd", false, 2, 0.5m));

        var sent = sender.Single<UpdateSampleEntityEFCoreRequest>().SampleEntity;
        using (Assert.EnterMultipleScope())
        {
            AssertOk(response, 1);
            Assert.That(sent.SampleId, Is.EqualTo(8));
            Assert.That(sent.SampleString, Is.EqualTo("upd"));
        }
    }

    /// <summary>Verifies that delete loads the entity first, then deletes exactly that entity.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task DeleteEFCore_Should_LoadThenDeleteTheEntity_WhenItExists()
    {
        var entity = Entity(6, "six");
        sender.Returns<GetSingleSampleEntityEFCoreRequest, Result<SampleEntityDefinition>>(Result<SampleEntityDefinition>.Success(entity));
        sender.Returns<DeleteSampleEntityEFCoreRequest, Result<int>>(Result<int>.Success(1));

        var response = await controller.DeleteEFCore(6);

        using (Assert.EnterMultipleScope())
        {
            AssertOk(response, 1);
            Assert.That(sender.Requests.Select(r => r.GetType()), Is.EqualTo(new[]
            {
                typeof(GetSingleSampleEntityEFCoreRequest), typeof(DeleteSampleEntityEFCoreRequest)
            }));
            Assert.That(sender.Single<DeleteSampleEntityEFCoreRequest>().Entity, Is.SameAs(entity));
        }
    }

    /// <summary>
    /// Verifies that when the lookup fails, delete maps that failure to its status code and never
    /// sends the delete command.
    /// </summary>
    /// <param name="errorType">The lookup's failure type.</param>
    /// <param name="expectedStatus">The expected status code.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [TestCase(ResultErrorType.NotFound, StatusCodes.Status404NotFound)]
    [TestCase(ResultErrorType.Validation, StatusCodes.Status400BadRequest)]
    [TestCase(ResultErrorType.Conflict, StatusCodes.Status409Conflict)]
    [TestCase((ResultErrorType)999, StatusCodes.Status500InternalServerError)]
    public async Task DeleteEFCore_Should_MapTheLookupFailure_AndNotDelete(ResultErrorType errorType, int expectedStatus)
    {
        sender.Returns<GetSingleSampleEntityEFCoreRequest, Result<SampleEntityDefinition>>(
            Result<SampleEntityDefinition>.Failure("lookup failed", errorType));

        var response = (ObjectResult)await controller.DeleteEFCore(6);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(response.StatusCode, Is.EqualTo(expectedStatus));
            Assert.That(sender.Requests.OfType<DeleteSampleEntityEFCoreRequest>(), Is.Empty);
        }
    }

    /// <summary>Verifies that bulk create maps every payload and returns the generated keys.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task BulkCreateEFCore_Should_SendEveryMappedEntity_AndReturnTheKeys()
    {
        IReadOnlyList<int> keys = [10, 11];
        sender.Returns<BulkCreateSampleEntityEFCoreRequest, Result<IReadOnlyList<int>>>(Result<IReadOnlyList<int>>.Success(keys));

        var response = await controller.BulkCreateEFCore([new("a", true, 1, 1m), new("b", false, 2, 2m)]);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(response, Is.TypeOf<OkObjectResult>().With.Property(nameof(OkObjectResult.Value)).SameAs(keys));
            Assert.That(sender.Single<BulkCreateSampleEntityEFCoreRequest>().SampleEntities.Select(e => e.SampleString),
                Is.EqualTo(expected));
        }
    }

    /// <summary>Verifies that bulk upsert maps every payload, keys included.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task BulkUpsertEFCore_Should_SendEveryMappedEntity_AndReturnOk()
    {
        sender.Returns<BulkUpsertSampleEntityEFCoreRequest, Result<int>>(Result<int>.Success(2));

        var response = await controller.BulkUpsertEFCore([new(0, "new", true, 1, 1m), new(5, "existing", false, 2, 2m)]);

        using (Assert.EnterMultipleScope())
        {
            AssertOk(response, 2);
            Assert.That(sender.Single<BulkUpsertSampleEntityEFCoreRequest>().SampleEntities.Select(e => e.SampleId),
                Is.EqualTo(expectedArray));
        }
    }

    /// <summary>Verifies that bulk update passes the keys and setter values through unchanged.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task BulkUpdateEFCore_Should_SendTheKeysAndSetterValues_AndReturnOk()
    {
        sender.Returns<BulkUpdateSampleEntityEFCoreRequest, Result<int>>(Result<int>.Success(3));

        var response = await controller.BulkUpdateEFCore(new BulkUpdateSampleRequestDto([1, 2, 3], true, 4));

        var sent = sender.Single<BulkUpdateSampleEntityEFCoreRequest>();
        using (Assert.EnterMultipleScope())
        {
            AssertOk(response, 3);
            Assert.That(sent.SampleIds, Is.EqualTo(expectedArray0));
            Assert.That(sent.SampleBoolean, Is.True);
            Assert.That(sent.SampleIntIncrement, Is.EqualTo(4));
        }
    }

    /// <summary>Verifies that bulk delete passes the keys through and maps a validation failure to 400.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task BulkDeleteEFCore_Should_SendTheKeys_AndMapFailures()
    {
        sender.Returns<BulkDeleteSampleEntityEFCoreRequest, Result<int>>(Result<int>.Failure("no keys", ResultErrorType.Validation));

        var response = await controller.BulkDeleteEFCore([7, 8]);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(response, Is.TypeOf<BadRequestObjectResult>());
            Assert.That(sender.Single<BulkDeleteSampleEntityEFCoreRequest>().SampleIds, Is.EqualTo(expectedArray1));
        }
    }
//#endif
//#if (HasDapper)

    /// <summary>Verifies that a found entity is returned as a 200 with its DTO.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task GetDapper_Should_ReturnTheDto_WhenTheEntityExists()
    {
        sender.Returns<GetSingleSampleEntityDapperRequest, Result<SampleEntityDefinition>>(
            Result<SampleEntityDefinition>.Success(Entity(9, "nine")));

        var response = await controller.GetDapper(9);

        AssertOkDto(response, 9, "nine");
        Assert.That(sender.Single<GetSingleSampleEntityDapperRequest>().Id, Is.EqualTo(9));
    }

    /// <summary>Verifies that a missing entity becomes a 404.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task GetDapper_Should_ReturnNotFound_WhenTheEntityDoesNotExist()
    {
        sender.Returns<GetSingleSampleEntityDapperRequest, Result<SampleEntityDefinition>>(
            Result<SampleEntityDefinition>.Failure("missing", ResultErrorType.NotFound));

        Assert.That(await controller.GetDapper(9), Is.TypeOf<NotFoundObjectResult>());
    }

    /// <summary>Verifies that create maps the payload onto the entity it sends and returns the count.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task CreateDapper_Should_SendTheMappedEntity_AndReturnOk()
    {
        sender.Returns<CreateSampleEntityDapperRequest, Result<int>>(Result<int>.Success(1));

        var response = await controller.CreateDapper(new CreateSampleRequestDto("new", true, 3, 1.5m));

        using (Assert.EnterMultipleScope())
        {
            AssertOk(response, 1);
            Assert.That(sender.Single<CreateSampleEntityDapperRequest>().SampleEntity.SampleString, Is.EqualTo("new"));
        }
    }

    /// <summary>Verifies that update maps the payload, including its key, onto the entity it sends.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task UpdateDapper_Should_SendTheMappedEntity_AndReturnOk()
    {
        sender.Returns<UpdateSampleEntityDapperRequest, Result<int>>(Result<int>.Success(1));

        var response = await controller.UpdateDapper(new UpdateSampleRequestDto(8, "upd", false, 2, 0.5m));

        using (Assert.EnterMultipleScope())
        {
            AssertOk(response, 1);
            Assert.That(sender.Single<UpdateSampleEntityDapperRequest>().SampleEntity.SampleId, Is.EqualTo(8));
        }
    }

    /// <summary>Verifies that delete sends the key and returns the count.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task DeleteDapper_Should_SendTheKey_AndReturnOk()
    {
        sender.Returns<DeleteSampleEntityDapperRequest, Result<int>>(Result<int>.Success(1));

        var response = await controller.DeleteDapper(6);

        using (Assert.EnterMultipleScope())
        {
            AssertOk(response, 1);
            Assert.That(sender.Single<DeleteSampleEntityDapperRequest>().SampleId, Is.EqualTo(6));
        }
    }
//#endif

    /// <summary>Creates a sample entity.</summary>
    /// <param name="id">The key.</param>
    /// <param name="text">The sample string.</param>
    /// <returns>The entity.</returns>
    private static SampleEntityDefinition Entity(int id, string text) => new() { SampleId = id, SampleString = text };

    /// <summary>Asserts a 200 response carrying <paramref name="expected"/>.</summary>
    /// <param name="response">The action result.</param>
    /// <param name="expected">The expected body.</param>
    private static void AssertOk(IActionResult response, int expected) =>
        Assert.That(response, Is.TypeOf<OkObjectResult>().With.Property(nameof(OkObjectResult.Value)).EqualTo(expected));

    /// <summary>Asserts a 200 response carrying the DTO for the given entity values.</summary>
    /// <param name="response">The action result.</param>
    /// <param name="id">The expected key.</param>
    /// <param name="text">The expected sample string.</param>
    private static void AssertOkDto(IActionResult response, int id, string text)
    {
        Assert.That(response, Is.TypeOf<OkObjectResult>());
        var dto = (SampleDtoRecord)((OkObjectResult)response).Value!;
        using (Assert.EnterMultipleScope())
        {
            Assert.That(dto.Id, Is.EqualTo(id));
            Assert.That(dto.DtoSampleString, Is.EqualTo(text));
        }
    }

    /// <summary>
    /// An <see cref="ISender"/> that records every request and answers with the response registered for
    /// the request's type. An unregistered request fails the test.
    /// </summary>
    private sealed class StubSender : ISender
    {
        /// <summary>The canned responses, keyed by request type.</summary>
        private readonly Dictionary<Type, object?> responses = [];

        /// <summary>Gets the requests dispatched so far, in order.</summary>
        public List<object> Requests { get; } = [];

        /// <summary>Registers the response to return for requests of type <typeparamref name="TRequest"/>.</summary>
        /// <typeparam name="TRequest">The request type.</typeparam>
        /// <typeparam name="TResponse">The request's response type.</typeparam>
        /// <param name="response">The response to return.</param>
        public void Returns<TRequest, TResponse>(TResponse response) where TRequest : IAppRequest<TResponse> =>
            responses[typeof(TRequest)] = response;

        /// <summary>Returns the single dispatched request of type <typeparamref name="TRequest"/>.</summary>
        /// <typeparam name="TRequest">The request type.</typeparam>
        /// <returns>The request.</returns>
        public TRequest Single<TRequest>() => Requests.OfType<TRequest>().Single();

        /// <inheritdoc />
        public Task<TResponse> Send<TResponse>(IAppRequest<TResponse> request, CancellationToken cancellationToken = default)
        {
            Requests.Add(request);
            if (!responses.TryGetValue(request.GetType(), out var response))
            {
                Assert.Fail($"Unexpected request {request.GetType().Name}.");
            }

            return Task.FromResult((TResponse)response!);
        }
    }
}
